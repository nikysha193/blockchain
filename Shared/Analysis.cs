using System.Text.Json;

namespace SecureDocuments.Network;

internal sealed record Analysis(string Status, string DocumentType, string Sensitivity, string[] Categories)
{
    public static readonly string[] Types = ["GENERAL", "CONTRACT", "FINANCIAL", "MEDICAL", "IDENTITY", "OTHER"];
    public static readonly string[] Allowed = ["NAME", "EMAIL", "ADDRESS", "PHONE", "PASSPORT", "ID", "FINANCIAL", "SECRET", "MEDICAL"];
    public static Analysis Unknown(string status) => new(status, "UNKNOWN", "UNKNOWN", []);
    public bool NeedsConfirmation => Status != "ANALYZED" || Sensitivity == "HIGH";

    public static Analysis Checked(string type, string level, string[] categories)
    {
        if (!Types.Contains(type) || level is not ("LOW" or "MEDIUM" or "HIGH") ||
            categories.Length > Allowed.Length || categories.Any(x => !Allowed.Contains(x)))
            throw new InvalidDataException();
        if (type is "IDENTITY" or "FINANCIAL" or "MEDICAL" ||
            categories.Any(x => x is "SECRET" or "PASSPORT" or "ID" or "FINANCIAL" or "MEDICAL"))
            level = "HIGH";
        else if (categories.Length != 0 && level == "LOW") level = "MEDIUM";
        return new("ANALYZED", type, level, categories.Distinct().ToArray());
    }

    public static Analysis FromRequest(JsonElement request)
    {
        if (!request.TryGetProperty("analysis", out var analysis)) return Unknown("NOT_ANALYZED");
        var value = analysis.Deserialize<Analysis>() ?? throw new InvalidDataException();
        if (value.Status is "ERROR" or "UNKNOWN" or "UNSUPPORTED" or "NOT_ANALYZED")
            return Unknown(value.Status);
        if (value.Status != "ANALYZED" || value.Categories == null) throw new InvalidDataException();
        return Checked(value.DocumentType, value.Sensitivity, value.Categories);
    }
}
