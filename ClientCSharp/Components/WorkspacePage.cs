using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace ClientCSharp.Components;

public abstract class WorkspacePage : ComponentBase
{
    [Inject] private AuthenticationStateProvider Authentication { get; set; } = default!;
    protected string Credential { get; private set; } = "";
    protected string Language { get; set; } = "en";
    protected bool Dark { get; set; } = true;
    protected string Theme => Dark ? "workspace-dark" : "workspace-light";
    protected string Direction => Language == "he" ? "rtl" : "ltr";
    protected string L(string en, string ru, string he) => Language switch { "ru" => ru, "he" => he, _ => en };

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
