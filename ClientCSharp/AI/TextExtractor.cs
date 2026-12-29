using System.IO.Compression;
using System.Text;
using System.Xml;

namespace ClientCSharp.AI;

internal static class TextExtractor
{
    public const int MaxInput = 4 * 1024 * 1024;
    internal static bool Supported(string extension) =>
        extension is ".txt" or ".md" or ".csv" or ".json" or ".xml" or ".log" or ".rtf" or ".docx";

    public static async Task<string> ReadAsync(byte[] data, string extension, CancellationToken token)
    {
        if (data.Length > MaxInput) throw new InvalidDataException();
        using var input = new MemoryStream(data, false);
        if (extension != ".docx")
        {
            using var reader = new StreamReader(input, new UTF8Encoding(false, true), true);
            var chars = new char[12001];
            int count = await reader.ReadBlockAsync(chars, token);
            string text = new(chars, 0, count);
            if (text.Contains('\0')) throw new InvalidDataException();
            return text;
        }
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        if (archive.Entries.Count > 512) throw new InvalidDataException();
        var entry = archive.GetEntry("word/document.xml");
        if (entry == null || entry.Length > MaxInput) throw new InvalidDataException();
        using var xml = XmlReader.Create(entry.Open(), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxInput,
            Async = true, CloseInput = true
        });
        var result = new StringBuilder();
        while (await xml.ReadAsync())
        {
            token.ThrowIfCancellationRequested();
            if (xml.Depth > 100) throw new InvalidDataException();
            if (xml.NodeType != XmlNodeType.Text) continue;
            result.Append(xml.Value.AsSpan(0, Math.Min(xml.Value.Length, 12001 - result.Length)));
            if (result.Length >= 12000) return result.ToString() + " ";
            result.Append(' ');
        }
        return result.ToString();
    }
}
