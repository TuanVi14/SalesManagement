using System.IO.Compression;
using System.Text;
using SalesManagement.Api.Imports;

namespace SalesManagement.Tests.Unit;

public sealed class ImportFileReaderTests
{
    [Fact]
    public async Task CsvPreservesUnicodeAndLeadingZero()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("Code,Name\r\n00123,\"Nước ép, ổi\"\r\n"));
        var rows = await ImportFileReader.ReadAsync(input, CancellationToken.None);
        Assert.Equal("00123", rows[1][0]);
        Assert.Equal("Nước ép, ổi", rows[1][1]);
    }

    [Theory]
    [InlineData("Code,Name\n001,\"unclosed")]
    [InlineData("Code,Name\n001,abc\"bad")]
    public async Task InvalidCsvIsRejected(string csv)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        await Assert.ThrowsAsync<InvalidDataException>(() => ImportFileReader.ReadAsync(input, CancellationToken.None));
    }

    [Fact]
    public async Task OversizedFileIsRejected()
    {
        using var input = new MemoryStream(new byte[ImportFileReader.MaxFileBytes + 1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => ImportFileReader.ReadAsync(input, CancellationToken.None));
    }

    [Fact]
    public async Task CsvTooManyRowsIsRejected()
    {
        var csv = string.Concat(Enumerable.Repeat("a,b\n", ImportFileReader.MaxRows + 1));
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        await Assert.ThrowsAsync<InvalidDataException>(() => ImportFileReader.ReadAsync(input, CancellationToken.None));
    }

    [Fact]
    public async Task MacroWorkbookIsRejected()
    {
        using var input = Workbook("<c r=\"A2\" t=\"inlineStr\"><is><t>001</t></is></c>", macro: true);
        await Assert.ThrowsAsync<InvalidDataException>(() => ImportFileReader.ReadAsync(input, CancellationToken.None));
    }

    [Fact]
    public async Task ExcessiveExpandedWorkbookIsRejected()
    {
        using var input = new MemoryStream();
        using (var zip = new ZipArchive(input, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var content = zip.CreateEntry("xl/huge.xml").Open();
            var block = new byte[8192];
            for (var i = 0; i <= ImportFileReader.MaxExpandedBytes / block.Length; i++)
                content.Write(block);
        }
        input.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => ImportFileReader.ReadAsync(input, CancellationToken.None));
    }

    [Fact]
    public async Task XlsxReadsFirstSheetByRelationshipAndPreservesTextCode()
    {
        using var input = Workbook("<c r=\"A2\" t=\"inlineStr\"><is><t>00123</t></is></c><c r=\"B2\" t=\"inlineStr\"><is><t>Chai</t></is></c>");
        var rows = await ImportFileReader.ReadAsync(input, CancellationToken.None);
        Assert.Equal("00123", rows[1][0]);
        Assert.Equal("Chai", rows[1][1]);
    }

    [Fact]
    public async Task XlsxPreservesSparsePhysicalRows()
    {
        using var input = Workbook("<c r=\"A5\" t=\"inlineStr\"><is><t>00123</t></is></c>", rowNumber: 5);
        var rows = await ImportFileReader.ReadAsync(input, CancellationToken.None);
        Assert.Equal(5, rows.Count);
        Assert.Empty(rows[1]);
        Assert.Empty(rows[2]);
        Assert.Empty(rows[3]);
        Assert.Equal("00123", rows[4][0]);
    }

    [Theory]
    [InlineData("<c r=\"A2\"><v>123</v></c>")]
    [InlineData("<c r=\"A2\"><f>1+1</f><v>2</v></c>")]
    public async Task XlsxRejectsNumericCodesAndFormulas(string cell)
    {
        using var input = Workbook(cell);
        await Assert.ThrowsAsync<InvalidDataException>(() => ImportFileReader.ReadAsync(input, CancellationToken.None));
    }

    private static MemoryStream Workbook(string dataCell, int rowNumber = 2, bool macro = false)
    {
        var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
            Add(zip, "xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add(zip, "xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Target=\"worksheets/sheet2.xml\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\"/></Relationships>");
            Add(zip, "xl/worksheets/sheet2.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Code</t></is></c></row><row r=\"" + rowNumber + "\">" + dataCell + "</row></sheetData></worksheet>");
            if (macro) Add(zip, "xl/vbaProject.bin", "macro fixture");
        }
        output.Position = 0;
        return output;
    }

    private static void Add(ZipArchive archive, string path, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(path).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
