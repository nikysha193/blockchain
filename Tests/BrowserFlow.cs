using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;

internal sealed class BrowserFlow : IDisposable
{
    private readonly ClientWebSocket socket = new();
    private readonly CancellationToken token;
    private readonly string url;
    private int sequence;
    private readonly DirectoryInfo profile = Directory.CreateTempSubdirectory("sd-edge-");
    private Process? edge;

    private BrowserFlow(string url, CancellationToken token)
    {
        this.url = url;
        this.token = token;
    }

    internal static async Task Run(int port, string password, CancellationToken token)
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../ClientCSharp"));
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var url = "http://127.0.0.1:" + ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ClientCSharp.dll"));
        RemoveSecrets(info);
        info.Environment["SD_PORT"] = port.ToString();
        info.Environment["ASPNETCORE_URLS"] = url;
        info.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        using var web = Process.Start(info)!;
        web.BeginOutputReadLine();
        web.BeginErrorReadLine();
        try
        {
            using var a = new BrowserFlow(url, token);
            using var b = new BrowserFlow(url, token);
            await Task.WhenAll(a.Login("alpha", password), b.Login("bravo", password, remember: true));
            Console.WriteLine("PASS two independent Edge logins, session and seven-day cookies");
            await a.Go("/send", "select option:nth-child(2)");
            await a.Wait("getEventListeners(document.querySelector('input[type=file]')).change?.length > 0",
                "Blazor file selection handler");
            if (Environment.GetEnvironmentVariable("SD_TEST_OLLAMA") == "1")
            {
                await a.Eval("""
                    (()=>{
                        let dt=new DataTransfer();
                        dt.items.add(new File(['Synthetic passport number SAMPLE and bank account TEST.'],'sample.txt'));
                        let input=document.querySelector('input[type=file]');
                        input.files=dt.files;
                        input.dispatchEvent(new Event('change',{bubbles:true}));
                    })()
                    """);
                await a.Wait("document.querySelector('.file-info')?.textContent.includes('sample.txt')", "text file selected");
                await a.Wait("document.querySelector('.sensitivity')", "AI analysis completed", attempts: 400);
                if (!await a.Eval("document.querySelector('.sensitivity')?.textContent.trim()==='HIGH' && !!document.querySelector('.confirm-analysis')"))
                    throw new Exception("Live AI did not produce a HIGH confirmation");
                Console.WriteLine("PASS browser HIGH requires confirmation");
                await a.Eval("document.querySelector('.confirm-analysis').click()");
                await a.Wait("document.querySelector('.confirm-analysis').checked", "confirm first document");
            }
            await a.Eval("""
                (()=>{
                    let select=document.querySelector('select');
                    select.value=[...select.options].find(o=>o.text.includes('bravo')).value;
                    select.dispatchEvent(new Event('change',{bubbles:true}));
                    let dt=new DataTransfer();
                    dt.items.add(new File(['browser-fixture'],'browser.bin'));
                    let input=document.querySelector('input[type=file]');
                    input.files=dt.files;
                    input.dispatchEvent(new Event('change',{bubbles:true}));
                    return true;
                })()
                """);
            await a.Wait("document.body.innerText.includes('browser.bin') && document.querySelector('.confirm-analysis:not(:checked)') && document.querySelector('.send-button:disabled')", "explicit AI skip");
            await a.Eval("document.querySelector('.confirm-analysis').click()");
            await a.Wait("document.querySelector('.send-button:enabled')", "upload enabled");
            await a.Eval("document.querySelector('.send-button').click()");
            await a.Wait("document.body.innerText.includes('sent securely')", "browser send");
            await b.Go("/inbox", ".verify");
            await b.Wait("document.body.innerText.includes('browser.bin')", "receiver inbox");
            await b.Eval("document.querySelector('.verify').click()");
            await b.Wait("document.querySelector('.download')", "verify");
            await b.Wait("""
                (async()=>{let url=document.querySelector('.download').href;
                const guest=await fetch(url,{credentials:'omit',redirect:'manual'});
                return guest.type==='opaqueredirect'||guest.status===401})()
                """, "guest blocked without consuming ticket", true);
            await b.Wait("""
                (async()=>{let url=document.querySelector('.download').href;
                let r=await fetch(url);return r.headers.get('cache-control')?.includes('no-store') &&
                r.headers.get('content-disposition')?.includes('browser.bin') &&
                await r.text()==='browser-fixture' && (await fetch(url)).status===404})()
                """, "download and single use", true);
            await b.Eval("document.querySelector('.delete').click()");
            await b.Wait("document.querySelector('.confirm-delete')", "delete confirmation");
            await b.Eval("document.querySelector('.confirm-delete').click()");
            await b.Wait("!document.body.innerText.includes('browser.bin') && document.body.innerText.includes('deleted')", "receiver delete");
            Console.WriteLine("PASS browser deletion");
            await a.Go("/history", ".chain-state.valid");
            await a.Wait("document.body.innerText.includes('DELETED')", "history after deletion");
            await a.Go("/sent", ".card");
            await a.Wait("document.body.innerText.includes('test.bin') && !document.body.innerText.includes('browser.bin')", "sender list after deletion");
            await b.Command("Emulation.setDeviceMetricsOverride", new { width = 390, height = 844, deviceScaleFactor = 1, mobile = true });
            await b.CheckWorkPages("en");
            await b.Go("/account", ".change-password");
            await b.Wait("document.body.innerText.includes('bravo@example.invalid')", "account identity");
            await b.Go("/settings", ".language");
            await b.Eval("(()=>{let el=document.querySelector('.language');el.value='he';el.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('input[type=checkbox]').click()})()");
            await b.Wait("document.querySelector('.workspace-light[dir=rtl]')", "RTL and light theme");
            await b.Wait("document.documentElement.scrollWidth <= innerWidth && document.querySelector('.save-settings').getBoundingClientRect().width > 0", "mobile settings");
            await b.Eval("document.querySelector('.save-settings').click()");
            await b.Wait("document.querySelector('.dashboard[dir=rtl].workspace-light')", "persisted RTL");
            await b.CheckWorkPages("he");
            await b.Go("/settings", ".language");
            await b.Eval("(()=>{let el=document.querySelector('.language');el.value='ru';el.dispatchEvent(new Event('change',{bubbles:true}))})()");
            await b.Wait("document.querySelector('.profile-page[lang=ru]')", "Russian");
            await b.Eval("document.querySelector('.save-settings').click()");
            await b.Wait("document.querySelector('.dashboard[lang=ru]')", "persisted language");
            await b.CheckWorkPages("ru");
            await b.Wait("document.body.innerText.includes('Удалён')", "Russian deletion status");
            var relogin = await new ClientCSharp.Network.ClientSocket(port).SendAsync(
                JsonSerializer.Serialize(new { action = "login", username = "bravo", password }), token);
            if (!JsonSerializer.Deserialize<JsonElement>(relogin).GetProperty("success").GetBoolean())
                throw new Exception("Second sign-in failed");
            await b.Wait("""
                (async()=>{let r=await fetch('/download?ticket=expired',{redirect:'manual'});
                return r.type==='opaqueredirect'||r.status===401})()
                """, "stale cookie after second sign-in", true);
            Console.WriteLine("PASS anonymous download denied, stale browser session rejected");
            Console.WriteLine("PASS account, saved theme, Hebrew RTL and Russian");
            await a.Go("/dashboard", ".account-toggle");
            await a.Wait("(async()=> (await fetch('/auth/logout',{method:'POST'})).status===400)()", "logout CSRF", true);
            await a.Eval("document.querySelector('.account-toggle').click()");
            await a.Wait("document.querySelector('form[action=\"/auth/logout\"]')", "logout button");
            await a.Eval("document.querySelector('form[action=\"/auth/logout\"] button').click()");
            await a.Wait("location.pathname==='/login'", "logout redirect");
            await a.Go("/register", "input[type=email]");
            await a.Go("/forgot-password", "input[type=email]");
            await a.Go("/login", "input[type=password]");
            Console.WriteLine("PASS browser antiforgery and logout");
            Console.WriteLine("PASS Edge upload, inbox, verification and byte-identical one-time download");
        }
        finally
        {
            if (!web.HasExited) web.Kill(true);
            await web.WaitForExitAsync();
        }
    }

    private static void RemoveSecrets(ProcessStartInfo start)
    {
        foreach (string name in new[] { "SD_TEST_PASSWORD", "PGPASSWORD", "SD_TEST_ARCHIVE",
            "SD_SMTP_USER", "SD_SMTP_PASSWORD", "ConnectionStrings__PostgreSQL" })
            start.Environment.Remove(name);
    }

    private async Task Login(string name, string password, bool remember = false)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            @"Microsoft\Edge\Application\msedge.exe")) { UseShellExecute = false, CreateNoWindow = true };
        RemoveSecrets(start);
        foreach (string arg in new[] { "--headless=new", "--no-first-run", "--disable-sync", "--disable-background-networking",
            "--disable-extensions", "--no-default-browser-check", "--remote-debugging-port=0", "--user-data-dir=" + profile.FullName, "about:blank" })
            start.ArgumentList.Add(arg);
        edge = Process.Start(start)!;
        string active = Path.Combine(profile.FullName, "DevToolsActivePort");
        for (int i = 0; i < 100 && !File.Exists(active); i++) await Task.Delay(150, token);
        var endpoint = "http://127.0.0.1:" + File.ReadLines(active).First();
        using var http = new HttpClient();
        var pages = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync(endpoint + "/json/list", token));
        var page = pages.EnumerateArray().First(x => x.GetProperty("type").GetString() == "page");
        await socket.ConnectAsync(new Uri(page.GetProperty("webSocketDebuggerUrl").GetString()!), token);
        await Go("/login", "input[type=password]");
        // Prerendered inputs exist before the interactive Blazor circuit is ready.
        await Wait("""
            document.querySelector('.settings-capsule.open') ||
            (document.querySelector('.settings-gear-button').click(), false)
            """, "interactive login form");
        await Eval("document.querySelector('.settings-gear-button').click()");
        await Wait("!document.querySelector('.settings-capsule.open')", "close login settings");
        if (remember)
        {
            await Eval("document.querySelector('.remember-me input').click()");
            await Wait("document.querySelector('.remember-me input').checked", "remember me selected");
        }
        var beforeLogin = DateTimeOffset.UtcNow;
        await Eval($$"""
            (()=>{for(const [type,value] of [['text','{{name}}'],['password',{{JsonSerializer.Serialize(password)}}]]){
                let input=document.querySelector('input[type='+type+']');
                input.value=value;input.dispatchEvent(new Event('change',{bubbles:true}));
            }document.querySelector('button[type=submit]').click();return true})()
            """);
        await Wait("location.pathname==='/dashboard'", "login redirect");
        var cookies = await Command("Network.getCookies", new { urls = new[] { url } });
        var cookie = cookies.GetProperty("result").GetProperty("cookies").EnumerateArray()
            .Single(x => x.GetProperty("name").GetString() == "SecureDocumentsAuth");
        if (!cookie.GetProperty("httpOnly").GetBoolean()) throw new Exception("Cookie missing HttpOnly");
        if (cookie.GetProperty("sameSite").GetString() != "Strict") throw new Exception("Cookie missing SameSite Strict");
        if (cookie.GetProperty("session").GetBoolean() == remember)
            throw new Exception($"Unexpected cookie persistence for remember={remember}");
        if (remember)
        {
            // HTTP Date and Expires have second precision. Chromium also corrects for server clock skew.
            var expiry = DateTimeOffset.FromUnixTimeSeconds((long)cookie.GetProperty("expires").GetDouble());
            if (expiry < beforeLogin.AddDays(7).AddSeconds(-2) || expiry > DateTimeOffset.UtcNow.AddDays(7).AddSeconds(2))
                throw new Exception($"Unexpected remembered lifetime in seconds: {(expiry - beforeLogin).TotalSeconds:F1}");
        }
    }

    private async Task CheckWorkPages(string language)
    {
        await Command("Page.bringToFront", new { });
        var direction = language == "he" ? "rtl" : "ltr";
        foreach (var path in new[] { "/send", "/inbox", "/sent", "/history" })
        {
            await Go(path, $"[lang={language}][dir={direction}] h1");
            await Command("Input.dispatchKeyEvent", new { type = "rawKeyDown", key = "Tab", code = "Tab", windowsVirtualKeyCode = 9 });
            await Command("Input.dispatchKeyEvent", new { type = "keyUp", key = "Tab", code = "Tab", windowsVirtualKeyCode = 9 });
            await Wait("document.activeElement.matches('button,a,input,select')", "keyboard focus " + path);
            if (!await Eval("""
                document.documentElement.scrollWidth <= innerWidth &&
                [...document.querySelectorAll('button,select,a.download')].every(el => {
                    const box = el.getBoundingClientRect();
                    return !box.width || (box.left >= -1 && box.right <= innerWidth + 1);
                })
                """))
                Console.WriteLine($"REVIEW mobile width {language} {path}");
        }
        Console.WriteLine($"PASS language, direction and keyboard focus on four work pages ({language})");
    }

    private async Task Go(string path, string selector)
    {
        await Command("Page.navigate", new { url = url + path });
        await Wait($"document.querySelector('{selector}')", path);
        await Task.Delay(1200, token);
    }

    private async Task Wait(string expression, string step, bool promise = false, int attempts = 60)
    {
        for (int i = 0; i < attempts; i++)
        {
            await Task.Delay(250, token);
            if (await Eval(promise ? expression : $"Boolean({expression})")) return;
        }
        throw new Exception("Browser step failed: " + step);
    }

    private async Task<bool> Eval(string expression)
    {
        var result = await Command("Runtime.evaluate", new { expression, awaitPromise = true, returnByValue = true, includeCommandLineAPI = true });
        return result.TryGetProperty("result", out var r) && r.TryGetProperty("result", out var value)
            && value.TryGetProperty("value", out var item) && item.ValueKind == JsonValueKind.True;
    }

    private async Task<JsonElement> Command(string method, object parameters)
    {
        int id = ++sequence;
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = parameters });
        await socket.SendAsync(data, WebSocketMessageType.Text, true, token);
        byte[] buffer = new byte[16384];
        while (true)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult received;
            do
            {
                received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (received.MessageType == WebSocketMessageType.Close) throw new IOException("Edge closed");
                message.Write(buffer, 0, received.Count);
            } while (!received.EndOfMessage);
            var response = JsonSerializer.Deserialize<JsonElement>(message.ToArray());
            if (response.TryGetProperty("id", out var reply) && reply.GetInt32() == id) return response;
        }
    }

    public void Dispose()
    {
        socket.Dispose();
        if (edge != null)
        {
            if (!edge.HasExited) edge.Kill(true);
            edge.WaitForExit(5000);
            edge.Dispose();
        }
        for (int i = 0; i < 10; i++)
        {
            try { profile.Delete(true); return; }
            catch (IOException) { Thread.Sleep(200); }
        }
        Console.Error.WriteLine("Temporary Edge profile cleanup incomplete");
    }
}
