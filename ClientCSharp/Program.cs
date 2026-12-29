using System.Security.Claims;
using System.Text.Json;
using ClientCSharp;
using ClientCSharp.Auth;
using ClientCSharp.Components;
using ClientCSharp.Network;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddScoped<AppState>();
builder.Services.AddSingleton<LoginTicketStore>();
builder.Services.AddSingleton<DownloadTicketStore>();
builder.Services.AddAntiforgery();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "SecureDocumentsAuth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        options.SlidingExpiration = false;
        options.LoginPath = "/login";
        options.Events.OnValidatePrincipal = async context =>
        {
            if (context.Request.Path == "/auth/logout") return;
            string? session = context.Principal?.FindFirstValue("sessionToken");
            string? id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!await CheckSession(session, id))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync();
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (context.Request.Path.StartsWithSegments("/auth") || context.Request.Path == "/download")
        context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();

app.MapGet("/download", (HttpContext context, string ticket, DownloadTicketStore store) =>
{
    string? token = context.User.FindFirstValue("sessionToken");
    string? owner = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
    if (owner == null || token == null || !store.TryTakeTicket(ticket, owner, token, out var file))
        return Results.NotFound();
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    return Results.File(file.FileBytes, "application/octet-stream", file.FileName);
}).RequireAuthorization();

app.MapPost("/auth/login", async (HttpContext context, IAntiforgery antiforgery, LoginTicketStore tickets) =>
{
    if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
    var form = await context.Request.ReadFormAsync();
    if (!tickets.TryUseTicket(form["ticket"].ToString(), out var ticket) ||
        !await CheckSession(ticket.SessionToken, ticket.UserId.ToString()))
        return Results.Redirect("/login");

    var identity = new ClaimsIdentity(new Claim[]
    {
        new(ClaimTypes.Name, ticket.Username),
        new(ClaimTypes.NameIdentifier, ticket.UserId.ToString()),
        new("language", ticket.Language),
        new("darkTheme", ticket.DarkTheme.ToString()),
        new("sessionToken", ticket.SessionToken)
    }, CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties
    {
        IsPersistent = ticket.RememberMe, ExpiresUtc = ticket.Expires, AllowRefresh = false
    });
    return Results.Redirect("/dashboard");
});

app.MapPost("/auth/logout", async (HttpContext context, IAntiforgery antiforgery) =>
{
    if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();
    var token = context.User.FindFirstValue("sessionToken");
    bool revoked = token == null || await CheckSession(token, null, "logout");
    await context.SignOutAsync();
    return revoked ? Results.Redirect("/login") : Results.Text("Signed out locally. Server revocation could not be confirmed.");
});

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();

static async Task<bool> CheckSession(string? sessionToken, string? owner, string action = "session")
{
    if (string.IsNullOrWhiteSpace(sessionToken)) return false;
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var reply = await new ClientSocket().SendAsync(JsonSerializer.Serialize(new { action, sessionToken }), timeout.Token);
        using var doc = JsonDocument.Parse(reply);
        return doc.RootElement.GetProperty("success").GetBoolean() &&
            (owner == null || doc.RootElement.GetProperty("userId").GetInt32().ToString() == owner);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Session check failed: {ex.GetType().Name}");
        return false;
    }
}
