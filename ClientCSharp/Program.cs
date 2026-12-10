using System.Security.Claims;

using ClientCSharp;
using ClientCSharp.Auth;
using ClientCSharp.Components;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;


// ==========================================
// CREATE BUILDER
// ==========================================

var builder =
    WebApplication.CreateBuilder(args);


// ==========================================
// BLAZOR
// ==========================================

// Подключаем Blazor
// с интерактивными C# компонентами.
builder.Services
    .AddRazorComponents()
    .AddInteractiveServerComponents();


// ==========================================
// APP STATE
// ==========================================

// Общее состояние языка и темы.
builder.Services.AddScoped<AppState>();


// ==========================================
// LOGIN TICKETS
// ==========================================

// Хранилище одноразовых Login Ticket.
builder.Services.AddSingleton<LoginTicketStore>();


// ==========================================
// DOWNLOAD TICKETS
// ==========================================

// Хранилище одноразовых Download Ticket.
//
// После успешной расшифровки документа
// Inbox временно сохраняет файл здесь,
// а браузер получает его через /download.
builder.Services.AddSingleton<DownloadTicketStore>();


// ==========================================
// COOKIE AUTHENTICATION
// ==========================================

builder.Services
    .AddAuthentication(
        CookieAuthenticationDefaults
            .AuthenticationScheme
    )
    .AddCookie(options =>
    {
        // Имя нашей Cookie.
        options.Cookie.Name =
            "SecureDocumentsAuth";


        // JavaScript не может
        // читать authentication cookie.
        options.Cookie.HttpOnly =
            true;


        // Максимальный срок Remember Me.
        options.ExpireTimeSpan =
            TimeSpan.FromDays(30);


        // При использовании сайта
        // срок Cookie может продлеваться.
        options.SlidingExpiration =
            true;
    });


// ==========================================
// AUTHORIZATION
// ==========================================

builder.Services.AddAuthorization();

builder.Services
    .AddCascadingAuthenticationState();


// ==========================================
// BUILD APP
// ==========================================

var app =
    builder.Build();


// ==========================================
// PRODUCTION ERROR HANDLING
// ==========================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(
        "/Error",
        createScopeForErrors: true
    );


    app.UseHsts();
}


// ==========================================
// HTTPS
// ==========================================

app.UseHttpsRedirection();


// ==========================================
// AUTHENTICATION
// ==========================================

// Читаем Cookie пользователя.
app.UseAuthentication();


// Проверяем права доступа.
app.UseAuthorization();


// ==========================================
// DOWNLOAD DECRYPTED DOCUMENT
// ==========================================

app.MapGet(
    "/download",
    (
        string ticket,
        DownloadTicketStore downloadTicketStore
    ) =>
    {
        // Ищем одноразовый Download Ticket.
        //
        // Если он существует,
        // TryTakeTicket сразу его удалит.
        //
        // Поэтому один Ticket
        // нельзя использовать второй раз.
        if (!downloadTicketStore.TryTakeTicket(
                ticket,
                out DownloadTicketData download
            ))
        {
            return Results.NotFound(
                "Download link is invalid or expired."
            );
        }


        // Возвращаем браузеру
        // уже расшифрованные bytes файла.
        //
        // Браузер скачает файл
        // под его оригинальным именем.
        return Results.File(
            download.FileBytes,
            download.ContentType,
            download.FileName
        );
    }
)
.RequireAuthorization();


// ==========================================
// ANTIFORGERY
// ==========================================

app.UseAntiforgery();


// ==========================================
// STATIC FILES
// ==========================================

app.MapStaticAssets();


// ==========================================
// CREATE LOGIN COOKIE
// ==========================================

app.MapGet(
    "/auth/login",
    async (
        HttpContext httpContext,
        string ticket,
        LoginTicketStore ticketStore
    ) =>
    {
        // Получаем одноразовый Login Ticket.
        if (!ticketStore.TryUseTicket(
                ticket,
                out LoginTicket loginTicket
            ))
        {
            return Results.Redirect(
                "/dashboard"
            );
        }


        // ======================================
        // COOKIE CLAIMS
        // ======================================

        var claims =
            new List<Claim>
            {
                // Username.
                new Claim(
                    ClaimTypes.Name,
                    loginTicket.Username
                ),


                // Language.
                new Claim(
                    "language",
                    loginTicket.Language
                ),


                // Theme.
                new Claim(
                    "darkTheme",
                    loginTicket.DarkTheme
                        .ToString()
                ),


                // Наш TCP Session Token.
                new Claim(
                    "sessionToken",
                    loginTicket.SessionToken
                )
            };


        var identity =
            new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults
                    .AuthenticationScheme
            );


        var principal =
            new ClaimsPrincipal(
                identity
            );


        // ======================================
        // CREATE COOKIE
        // ======================================

        await httpContext.SignInAsync(
            CookieAuthenticationDefaults
                .AuthenticationScheme,

            principal,

            new AuthenticationProperties
            {
                IsPersistent =
                    loginTicket.RememberMe
            }
        );


        // После создания Cookie
        // возвращаем пользователя
        // на главную страницу.
        return Results.Redirect(
            "/"
        );
    }
);


// ==========================================
// BLAZOR ROUTES
// ==========================================

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();


// ==========================================
// LOGOUT
// ==========================================

app.MapGet(
    "/auth/logout",
    async (
        HttpContext context
    ) =>
    {
        // Удаляем Authentication Cookie.
        await context.SignOutAsync(
            CookieAuthenticationDefaults
                .AuthenticationScheme
        );


        return Results.Redirect(
            "/login"
        );
    }
);


// ==========================================
// START CLIENT APP
// ==========================================

app.Run();