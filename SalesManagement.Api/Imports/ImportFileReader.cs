using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SalesManagement.Api.Imports;

/// <summary>Reads a bounded, data-only CSV or XLSX workbook.</summary>
public static class ImportFileReader
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxExpandedBytes = 25 * 1024 * 1024;
    public const int MaxRows = 10000;
    public const int MaxColumns = 100;
    public const int MaxCellLength = 4000;

    public static async Task<IReadOnlyList<IReadOnlyList<string>>> ReadAsync(
        Stream input, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken)) != 0)
        {
            if (copy.Length + count > MaxFileBytes)
                throw new InvalidDataException("Tệp vượt giới hạn 5 MB.");
            await copy.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
        }
        var bytes = copy.ToArray();
        if (bytes.Length == 0) throw new InvalidDataException("Tệp trống.");
        if (bytes.Length >= 4 && bytes[0] == 0x50 && bytes[1] == 0x4b &&
            bytes[2] == 0x03 && bytes[3] == 0x04)
            return ReadWorkbook(copy, cancellationToken);
        return ReadCsv(bytes, cancellationToken);
    }

    private static IReadOnlyList<IReadOnlyList<string>> ReadCsv(byte[] bytes, CancellationToken cancellationToken)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { throw new InvalidDataException("CSV phải có mã hóa UTF-8 hợp lệ."); }
        if (text.Contains('\0')) throw new InvalidDataException("CSV chứa ký tự không hợp lệ.");
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        var closedQuote = false;
        for (var i = 0; i < text.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (ch == '"') { quoted = false; closedQuote = true; }
                else cell.Append(ch);
            }
            else if (ch == '"' && cell.Length == 0 && !closedQuote) quoted = true;
            else if (ch == ',' || ch == '\r' || ch == '\n')
            {
                AddCell(row, cell.ToString());
                cell.Clear();
                closedQuote = false;
                if (ch is '\r' or '\n')
                {
                    AddRow(rows, row);
                    row = [];
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                }
            }
            else if (ch == '"' || closedQuote) throw new InvalidDataException("CSV có dấu ngoặc kép sai định dạng.");
            else cell.Append(ch);
            if (cell.Length > MaxCellLength) throw new InvalidDataException("Giá trị ô quá dài.");
        }
        if (quoted) throw new InvalidDataException("CSV có trường chưa đóng dấu ngoặc kép.");
        if (cell.Length > 0 || row.Count > 0 || closedQuote)
        {
            AddCell(row, cell.ToString());
            AddRow(rows, row);
        }
        if (rows.Count == 0) throw new InvalidDataException("Tệp không có dòng dữ liệu.");
        return rows;
    }

    private static IReadOnlyList<IReadOnlyList<string>> ReadWorkbook(MemoryStream input, CancellationToken ct)
    {
        input.Position = 0;
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > 256 || archive.Entries.Sum(e => e.Length) > MaxExpandedBytes)
            throw new InvalidDataException("XLSX vượt giới hạn giải nén.");
        if (archive.Entries.Any(e => e.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
            || e.FullName.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Tệp chứa macro hoặc liên kết ngoài.");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
            if (!entries.TryAdd(entry.FullName, entry))
                throw new InvalidDataException("XLSX chứa tên thành phần trùng.");
        if (!entries.ContainsKey("[Content_Types].xml") || !entries.ContainsKey("xl/workbook.xml"))
            throw new InvalidDataException("Tệp XLSX không hợp lệ.");
        foreach (var entry in archive.Entries.Where(e => e.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
            if (LoadXml(entry).Descendants().Any(e => (string?)e.Attribute("TargetMode") == "External"))
                throw new InvalidDataException("Tệp chứa liên kết ngoài.");
        var contentTypes = LoadXml(entries["[Content_Types].xml"]);
        if (contentTypes.Descendants().Any(e => ((string?)e.Attribute("ContentType"))?.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException("Tệp chứa macro.");
        var shared = entries.TryGetValue("xl/sharedStrings.xml", out var sharedEntry)
            ? LoadXml(sharedEntry).Descendants().Where(x => x.Name.LocalName == "si")
                .Select(x => string.Concat(x.Descendants().Where(y => y.Name.LocalName == "t").Select(y => y.Value))).ToArray()
            : [];
        if (!entries.TryGetValue("xl/_rels/workbook.xml.rels", out var workbookRelations))
            throw new InvalidDataException("Thiếu liên kết trang tính.");
        var firstSheet = LoadXml(entries["xl/workbook.xml"]).Descendants()
            .FirstOrDefault(x => x.Name.LocalName == "sheet")
            ?? throw new InvalidDataException("Tệp không có trang tính.");
        var relationId = firstSheet.Attributes().FirstOrDefault(x => x.Name.LocalName == "id")?.Value;
        var relation = LoadXml(workbookRelations).Descendants().SingleOrDefault(x =>
            x.Name.LocalName == "Relationship" && (string?)x.Attribute("Id") == relationId);
        var target = (string?)relation?.Attribute("Target");
        if (target is null || target.Contains("..", StringComparison.Ordinal) || target.Contains('\\'))
            throw new InvalidDataException("Liên kết trang tính không hợp lệ.");
        var sheetPath = target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
        if (!entries.TryGetValue(sheetPath, out var sheet))
            throw new InvalidDataException("Không tìm thấy trang dữ liệu đầu tiên.");
        foreach (var worksheet in archive.Entries.Where(x => x.FullName.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase)
            && x.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            if (LoadXml(worksheet).Descendants().Any(x => x.Name.LocalName == "f"))
                throw new InvalidDataException("Không chấp nhận ô công thức.");
        }
        var document = LoadXml(sheet);
        var rows = new List<IReadOnlyList<string>>();
        foreach (var xmlRow in document.Descendants().Where(x => x.Name.LocalName == "row"))
        {
            ct.ThrowIfCancellationRequested();
            var rowReference = (string?)xmlRow.Attribute("r");
            if (rowReference is not null)
            {
                if (!int.TryParse(rowReference, NumberStyles.None, CultureInfo.InvariantCulture, out var rowNumber)
                    || rowNumber <= rows.Count || rowNumber > MaxRows)
                    throw new InvalidDataException("Số dòng XLSX không hợp lệ hoặc vượt giới hạn.");
                while (rows.Count < rowNumber - 1) AddRow(rows, []);
            }
            var row = new List<string>();
            foreach (var cell in xmlRow.Elements().Where(x => x.Name.LocalName == "c"))
            {
                var reference = (string?)cell.Attribute("r") ?? throw new InvalidDataException("Thiếu địa chỉ ô.");
                var column = 0;
                foreach (var letter in reference.TakeWhile(char.IsLetter))
                {
                    if (letter is < 'A' or > 'Z') throw new InvalidDataException("Địa chỉ ô không hợp lệ.");
                    column = checked(column * 26 + letter - 'A' + 1);
                    if (column > MaxColumns) throw new InvalidDataException("Quá nhiều cột.");
                }
                if (column < 1 || column <= row.Count) throw new InvalidDataException("Địa chỉ ô không hợp lệ.");
                while (row.Count < column - 1) AddCell(row, "");
                var type = (string?)cell.Attribute("t");
                var header = rows.Count > 0 && column <= rows[0].Count ? rows[0][column - 1] : null;
                var identifier = header is not null && (header.EndsWith("Code", StringComparison.OrdinalIgnoreCase)
                    || header.Equals("code", StringComparison.OrdinalIgnoreCase)
                    || header.Equals("barcode", StringComparison.OrdinalIgnoreCase)
                    || header.Equals("phone", StringComparison.OrdinalIgnoreCase)
                    || header.Equals("sourceRef", StringComparison.OrdinalIgnoreCase));
                var rawValue = cell.Elements().FirstOrDefault(x => x.Name.LocalName == "v")?.Value;
                if (rows.Count > 0 && identifier && type is (null or "n") && !string.IsNullOrEmpty(rawValue))
                    throw new InvalidDataException("Cột mã phải được định dạng văn bản trong Excel để giữ số 0 đầu.");
                var value = cell.Elements().FirstOrDefault(x => x.Name.LocalName == "v")?.Value ?? "";
                if (type == "s")
                {
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index < 0 || index >= shared.Length)
                        throw new InvalidDataException("Chuỗi XLSX không hợp lệ.");
                    value = shared[index];
                }
                else if (type == "inlineStr")
                    value = string.Concat(cell.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value));
                else if (type is not (null or "n" or "str" or "b"))
                    throw new InvalidDataException("Kiểu ô XLSX không được hỗ trợ.");
                AddCell(row, value);
            }
            AddRow(rows, row);
        }
        if (rows.Count == 0) throw new InvalidDataException("Tệp không có dòng dữ liệu.");
        return rows;
    }

    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxExpandedBytes
        });
        return XDocument.Load(reader);
    }

    private static void AddCell(List<string> row, string value)
    {
        if (row.Count >= MaxColumns || value.Length > MaxCellLength)
            throw new InvalidDataException("Số cột hoặc độ dài ô vượt giới hạn.");
        row.Add(value);
    }

    private static void AddRow(List<IReadOnlyList<string>> rows, List<string> row)
    {
        if (rows.Count >= MaxRows) throw new InvalidDataException("Tệp vượt giới hạn dòng.");
        rows.Add(row);
    }
}
