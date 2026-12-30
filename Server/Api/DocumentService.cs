using System.Text.Json;
using SecureDocuments.Network;
using static Server.Api.AuthService;

namespace Server.Api;

internal sealed class DocumentService(DocumentRepository repository, DocumentStorage storage)
{
    private static string Error(int status, string message) => Reply(status, message);
    private static bool IsBase64(string value, int size)
    {
        Span<byte> buffer = stackalloc byte[32];
        return value.Length == (size + 2) / 3 * 4 &&
            Convert.TryFromBase64String(value, buffer, out int count) && count == size;
    }

    private static bool SafeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.EndsWith('.') ||
            name.EndsWith(' ') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.IndexOfAny(['/', '\\', ':']) >= 0 || name.Any(char.IsControl)) return false;

        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("" or "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !name.Any(ch => ch is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069') &&
            !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
              "123456789¹²³".Contains(stem[3]));
    }

    public async Task<string> UploadAsync(FrameConnection wire, JsonElement data, CancellationToken token)
    {
        string Field(string key) => data.TryGetProperty(key, out var value) ? value.GetString() ?? "" : "";
        string session = Field("sessionToken");


        int receiver = data.GetProperty("receiverId").GetInt32();
        long size = data.GetProperty("fileSize").GetInt64();
        string name = Field("originalFileName");
        string hash = Field("documentHash");
        string key = Field("aesKey");
        string nonce = Field("aesNonce");
        string tag = Field("aesTag");
        if (receiver <= 0 || size is <= 0 or > FrameConnection.UploadLimit || !SafeName(name) ||
            hash.Length != 64 || !hash.All(Uri.IsHexDigit) ||
            !IsBase64(key, 32) || !IsBase64(nonce, 12) || !IsBase64(tag, 16))
            return Error(400, "Invalid document metadata");

        Analysis analysis = Analysis.FromRequest(data);
        if (analysis.NeedsConfirmation &&
            (!data.TryGetProperty("confirmed", out var flag) || flag.ValueKind != JsonValueKind.True))
            return Error(400, "Confirmation required");

        if (!await repository.CanSendToAsync(session, receiver, token))
            return Error(404, "Receiver unavailable");

        await wire.WriteJsonAsync(JsonSerializer.Serialize(new { success = true, status = 100, fileSize = size }));
        int length = await wire.ReadLengthAsync(FrameConnection.UploadLimit);
        if (length != size) return Error(400, "Inconsistent file size");

        string stored = Guid.NewGuid().ToString("N") + ".enc";
        string path = storage.PathFor(stored);
        bool owned = false;
        bool committing = false;
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, useAsync: true))
            {
                owned = true;
                await wire.ReceiveFileAsync(file, length);
            }
            token.ThrowIfCancellationRequested();
            var response = await repository.CreateDocumentTransferAsync(session, receiver, name, stored,
                size, hash, key, nonce, tag, analysis, () => committing = true, token);
            if (!committing || JsonSerializer.Deserialize<JsonElement>(response).GetProperty("success").GetBoolean())
                return response;

            try
            {
                int? id = await repository.ResolveUploadAsync(stored);
                if (id.HasValue)
                    return JsonSerializer.Serialize(new { success = true, status = 200, transferId = id, message = "Upload confirmed" });

                committing = false;
                return Error(503, "Upload was rolled back");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Storage reconciliation pending: {ex.GetType().Name}");
                return response;
            }
        }
        finally
        {
            // Once COMMIT starts, preserve the file even if the acknowledgement is lost.
            if (owned && !committing)
            {
                try { File.Delete(path); }
                catch (Exception ex) { Console.Error.WriteLine($"Upload cleanup failed: {ex.GetType().Name}"); }
            }
        }
    }

    public async Task DownloadAsync(FrameConnection wire, JsonElement data, Action beginResponse)
    {
        string session = data.GetProperty("sessionToken").GetString() ?? "";
        int id = data.GetProperty("transferId").GetInt32();
        var result = await repository.GetDocumentDownloadAsync(session, id);
        if (!result.Success)
        {
            await wire.WriteJsonAsync(Error(result.Status, result.Message));
            return;
        }

        if (!SafeName(result.OriginalFileName))
        {
            await wire.WriteJsonAsync(Error(400, "Invalid stored document name"));
            return;
        }
        string path = storage.PathFor(result.StoredFileName);
        if (!File.Exists(path))
        {
            await wire.WriteJsonAsync(Error(404, "Encrypted file not found"));
            return;
        }
        FileStream input;
        try { input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true); }
        catch (FileNotFoundException)
        {
            await wire.WriteJsonAsync(Error(404, "Document no longer available"));
            return;
        }
        await using var file = input;
        if (file.Length is <= 0 or > FrameConnection.DownloadLimit || file.Length != result.FileSize)
        {
            await wire.WriteJsonAsync(Error(500, "Invalid stored file size"));
            return;
        }

        beginResponse();
        await wire.WriteJsonAsync(JsonSerializer.Serialize(new
        {
            success = true, status = 200, message = "Document ready",
            transferId = id, originalFileName = result.OriginalFileName, fileSize = result.FileSize,
            documentHash = result.DocumentHash, aesKey = result.AesKey,
            aesNonce = result.AesNonce, aesTag = result.AesTag
        }));
        await wire.SendFileAsync(file, (int)file.Length);
        await repository.MarkDocumentDownloadedAsync(session, id);
    }

}
