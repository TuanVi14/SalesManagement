using System.Net.Http.Headers;

namespace SalesManagement.Desktop.Forms.Import;

internal static class UploadFile
{
    internal static string? Choose(IWin32Window owner, string title)
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "CSV UTF-8 hoặc Excel (*.csv;*.xlsx)|*.csv;*.xlsx",
            Title = title, CheckFileExists = true, Multiselect = false
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }

    internal static MultipartFormDataContent? Open(string path, params (string Name, string Value)[] fields) =>
        Open(path, out _, fields);

    internal static MultipartFormDataContent? Open(string path, out Stream? file, params (string Name, string Value)[] fields)
    {
        file = null;
        if (Path.GetExtension(path).ToLowerInvariant() is not (".csv" or ".xlsx")) return null;
        var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length is <= 0 or > 5 * 1024 * 1024)
        {
            input.Dispose();
            return null;
        }

        var content = new MultipartFormDataContent();
        foreach (var (name, value) in fields) content.Add(new StringContent(value), name);
        var stream = new StreamContent(input);
        stream.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(stream, "file", Path.GetFileName(path));
        file = input;
        return content;
    }
}
