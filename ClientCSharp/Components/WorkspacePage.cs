using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace ClientCSharp.Components;

public abstract class WorkspacePage : ComponentBase
{
    // Limit simultaneous whole-file AES-GCM buffers across Blazor circuits.
    protected static readonly SemaphoreSlim FileSlots = new(2, 2);
    [Inject] private AuthenticationStateProvider Authentication { get; set; } = default!;
    protected string Credential { get; private set; } = "";
    protected string Language { get; set; } = "en";
    protected bool Dark { get; set; } = true;
    protected string Theme => Dark ? "workspace-dark" : "workspace-light";
    protected string Direction => Language == "he" ? "rtl" : "ltr";
    protected string L(string en, string ru, string he) => Language switch { "ru" => ru, "he" => he, _ => en };
    protected string ConnectionError => L("Could not connect to the server.", "Не удалось подключиться к серверу.", "לא ניתן להתחבר לשרת.");
    protected string UnconfirmedSend => L("Send not confirmed. Check Sent before retrying.",
        "Отправка не подтверждена. Перед повтором проверьте отправленные документы.",
        "השליחה לא אושרה. בדקו את הדואר היוצא לפני ניסיון נוסף.");

    // Keep protocol values unchanged for storage, comparisons and CSS.
    protected string Label(string code) => code.ToUpperInvariant() switch
    {
        "SENT" => L(code, "Отправлен", "נשלח"),
        "DOWNLOADED" => L(code, "Скачан", "הורד"),
        "VERIFIED" => L(code, "Проверен", "אומת"),
        "DELETED" => L(code, "Удалён", "נמחק"),
        "FAILED" => L(code, "Ошибка", "נכשל"),
        "ANALYZED" => L(code, "Анализ завершён", "הניתוח הושלם"),
        "NOT_ANALYZED" => L(code, "Без анализа", "ללא ניתוח"),
        "UNSUPPORTED" => L(code, "Формат не поддерживается", "פורמט לא נתמך"),
        "ERROR" => L(code, "Ошибка анализа", "שגיאת ניתוח"),
        "UNKNOWN" => L(code, "Нет оценки", "אין הערכה"),
        "LOW" => L(code, "Низкий риск", "סיכון נמוך"),
        "MEDIUM" => L(code, "Средний риск", "סיכון בינוני"),
        "HIGH" => L(code, "Высокий риск", "סיכון גבוה"),
        "GENERAL" => L(code, "Общий документ", "מסמך כללי"),
        "CONTRACT" => L(code, "Договор", "חוזה"),
        "IDENTITY" => L(code, "Удостоверение личности", "תעודה מזהה"),
        "FINANCIAL" => L(code, "Финансы", "כספים"),
        "MEDICAL" => L(code, "Медицинские данные", "מידע רפואי"),
        "OTHER" => L(code, "Другое", "אחר"),
        "NAME" => L(code, "Имя", "שם"),
        "EMAIL" => L(code, "Электронная почта", "דוא״ל"),
        "ADDRESS" => L(code, "Адрес", "כתובת"),
        "PHONE" => L(code, "Телефон", "טלפון"),
        "PASSPORT" => L(code, "Паспорт", "דרכון"),
        "ID" => L(code, "Номер удостоверения", "מספר זהות"),
        "SECRET" => L(code, "Секретные данные", "מידע סודי"),
        _ => code
    };

    protected override async Task OnInitializedAsync()
    {
        var principal = (await Authentication.GetAuthenticationStateAsync()).User;
        Credential = principal.FindFirst("sessionToken")?.Value ?? "";
        Language = principal.FindFirst("language")?.Value ?? "en";
        Dark = true;
        if (string.IsNullOrEmpty(Credential)) return;
        try
        {
            var request = System.Text.Json.JsonSerializer.Serialize(new { action = "session", sessionToken = Credential });
            var response = await new Network.ClientSocket().SendAsync(request);
            using var json = System.Text.Json.JsonDocument.Parse(response);
            if (json.RootElement.TryGetProperty("language", out var language)) Language = language.GetString() ?? Language;
            if (json.RootElement.TryGetProperty("dark", out var dark)) Dark = dark.GetBoolean();
        }
        catch (Exception ex) { Console.Error.WriteLine($"Preferences unavailable: {ex.GetType().Name}"); }
    }
}
