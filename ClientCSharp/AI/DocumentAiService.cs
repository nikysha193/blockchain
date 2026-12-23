using System.Net.Http.Json;
using System.Text.Json;

namespace ClientCSharp.AI;

public class DocumentAiService
{
    private const string ModelName =
        "qwen3:1.7b";

    private const int MaxTextLength =
        12000;


    private static readonly HttpClient httpClient =
        new HttpClient
        {
            BaseAddress =
                new Uri(
                    "http://localhost:11434"
                ),

            Timeout =
                TimeSpan.FromSeconds(90)
        };


    private static readonly JsonSerializerOptions JsonOptions =
        new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive =
                true
        };


    // ==========================================
    // ANALYZE DOCUMENT TEXT
    // ==========================================

    public async Task<DocumentAiResult>
        AnalyzeAsync(
            string documentText
        )
    {
        if (string.IsNullOrWhiteSpace(
                documentText
            ))
        {
            throw new ArgumentException(
                "Document text is empty.",
                nameof(documentText)
            );
        }


        // Маленькой локальной модели
        // не нужно отправлять огромный документ.
        //
        // Для MVP анализируем первые 12 000 символов.
        string textForAnalysis =
            documentText.Length >
            MaxTextLength

                ? documentText[
                    ..MaxTextLength
                ]

                : documentText;


        // ======================================
        // STRICT JSON SCHEMA
        // ======================================

        var jsonSchema =
            new
            {
                type =
                    "object",

                properties =
                    new
                    {
                        documentType =
                            new
                            {
                                type =
                                    "string"
                            },

                        sensitivity =
                            new
                            {
                                type =
                                    "string",

                                @enum =
                                    new[]
                                    {
                                        "LOW",
                                        "MEDIUM",
                                        "HIGH"
                                    }
                            },

                        detectedData =
                            new
                            {
                                type =
                                    "array",

                                items =
                                    new
                                    {
                                        type =
                                            "string"
                                    }
                            },

                        recommendation =
                            new
                            {
                                type =
                                    "string"
                            }
                    },

                required =
                    new[]
                    {
                        "documentType",
                        "sensitivity",
                        "detectedData",
                        "recommendation"
                    }
            };


        var request =
            new
            {
                model =
                    ModelName,

                stream =
                    false,

                // Убираем Thinking из ответа.
                think =
                    false,

                format =
                    jsonSchema,

                options =
                    new
                    {
                        // Чем ниже temperature,
                        // тем стабильнее классификация.
                        temperature =
                            0
                    },

                messages =
                    new object[]
                    {
                        new
                        {
                            role =
                                "system",

                            content =
                                """
                                You are a document security analyzer.

                                Analyze the document for:
                                - personal information
                                - identity information
                                - financial information
                                - contact information
                                - addresses and locations
                                - passwords, tokens or secrets
                                - medical or other highly sensitive data

                                Do not invent information that is not present.

                                Sensitivity:
                                LOW = little or no sensitive information.
                                MEDIUM = personal information is present but not highly critical.
                                HIGH = identity numbers, financial details, passwords, secrets, medical information, or multiple sensitive identifiers are present.

                                detectedData should contain short category names such as:
                                Full name
                                Passport number
                                Bank account
                                Phone number
                                Email address
                                Address

                                Do not copy full secret values into detectedData.

                                recommendation must be short and practical.
                                """
                        },

                        new
                        {
                            role =
                                "user",

                            content =
                                "Analyze this document:\n\n"
                                + textForAnalysis
                        }
                    }
            };


        // ======================================
        // CALL LOCAL OLLAMA
        // ======================================

        using HttpResponseMessage response =
            await httpClient.PostAsJsonAsync(
                "/api/chat",
                request
            );


        response.EnsureSuccessStatusCode();


        OllamaChatResponse? ollamaResponse =
            await response.Content
                .ReadFromJsonAsync<
                    OllamaChatResponse
                >(
                    JsonOptions
                );


        string aiJson =
            ollamaResponse?
                .Message?
                .Content
            ?? "";


        if (string.IsNullOrWhiteSpace(
                aiJson
            ))
        {
            throw new InvalidOperationException(
                "AI returned an empty response."
            );
        }


        DocumentAiResult? result =
            JsonSerializer.Deserialize<
                DocumentAiResult
            >(
                aiJson,
                JsonOptions
            );


        if (result == null)
        {
            throw new InvalidOperationException(
                "AI response could not be parsed."
            );
        }


        result.Sensitivity =
            NormalizeSensitivity(
                result.Sensitivity
            );


        result.DocumentType =
            string.IsNullOrWhiteSpace(
                result.DocumentType
            )
                ? "Unknown document"
                : result.DocumentType.Trim();


        result.Recommendation =
            result.Recommendation.Trim();


        result.DetectedData =
            result.DetectedData
                .Where(
                    item =>
                        !string.IsNullOrWhiteSpace(
                            item
                        )
                )
                .Select(
                    item =>
                        item.Trim()
                )
                .Distinct(
                    StringComparer.OrdinalIgnoreCase
                )
                .Take(10)
                .ToList();


        return result;
    }


    // ==========================================
    // HELPERS
    // ==========================================

    private static string NormalizeSensitivity(
        string sensitivity
    )
    {
        string value =
            sensitivity
                .Trim()
                .ToUpperInvariant();


        return value
            switch
            {
                "HIGH" =>
                    "HIGH",

                "MEDIUM" =>
                    "MEDIUM",

                _ =>
                    "LOW"
            };
    }


    private class OllamaChatResponse
    {
        public OllamaMessage? Message { get; set; }
    }


    private class OllamaMessage
    {
        public string Content { get; set; } =
            "";
    }
}
