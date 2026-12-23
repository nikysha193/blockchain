namespace ClientCSharp.AI;

public class DocumentAiResult
{
    public string DocumentType { get; set; } =
        "";

    public string Sensitivity { get; set; } =
        "LOW";

    public List<string> DetectedData { get; set; } =
        new();

    public string Recommendation { get; set; } =
        "";
}
