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
        info.Environment.Remove("SD_TEST_PASSWORD");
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
            await Task.WhenAll(a.Login("alpha", password), b.Login("bravo", password));
            Console.WriteLine("PASS two independent Edge logins");
            await a.Go("/send", "select option:nth-child(2)");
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
            await a.Wait("document.querySelector('.confirm-analysis') && document.querySelector('.send-button:disabled')", "explicit AI skip");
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
                let r=await fetch(url);return await r.text()==='browser-fixture' && (await fetch(url)).status===404})()
                """, "download and single use", true);
            await b.Eval("document.querySelector('.delete').click()");
            await b.Wait("document.querySelector('.confirm-delete')", "delete confirmation");
            await b.Eval("document.querySelector('.confirm-delete').click()");
            await b.Wait("!document.body.innerText.includes('browser.bin') && document.body.innerText.includes('deleted')", "receiver delete");
            Console.WriteLine("PASS browser deletion");
            await a.Go("/dashboard", ".account-toggle");
            await a.Wait("(async()=> (await fetch('/auth/logout',{method:'POST'})).status===400)()", "logout CSRF", true);
            await a.Eval("document.querySelector('.account-toggle').click()");
            await a.Wait("document.querySelector('form[action=\"/auth/logout\"]')", "logout button");
            await a.Eval("document.querySelector('form[action=\"/auth/logout\"] button').click()");
            await a.Wait("location.pathname==='/login'", "logout redirect");
            Console.WriteLine("PASS browser antiforgery and logout");
            Console.WriteLine("PASS Edge upload, inbox, verification and byte-identical one-time download");
        }
        finally
        {
            if (!web.HasExited) web.Kill(true);
            await web.WaitForExitAsync();
        }
    }

    private async Task Login(string name, string password)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            @"Microsoft\Edge\Application\msedge.exe")) { UseShellExecute = false, CreateNoWindow = true };
        start.Environment.Remove("SD_TEST_PASSWORD");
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
        await Eval($$"""
            (()=>{for(const [type,value] of [['text','{{name}}'],['password',{{JsonSerializer.Serialize(password)}}]]){
                let input=document.querySelector('input[type='+type+']');
                input.value=value;input.dispatchEvent(new Event('change',{bubbles:true}));
            }document.querySelector('button[type=submit]').click();return true})()
            """);
        await Wait("location.pathname==='/dashboard'", "login redirect");
    }

    private async Task Go(string path, string selector)
    {
        await Command("Page.navigate", new { url = url + path });
        await Wait($"document.querySelector('{selector}')", path);
        await Task.Delay(1200, token);
    }

    private async Task Wait(string expression, string step, bool promise = false)
    {
        for (int i = 0; i < 60; i++)
        {
            await Task.Delay(250, token);
            if (await Eval(promise ? expression : $"Boolean({expression})")) return;
        }
        throw new Exception("Browser step failed: " + step);
    }

    private async Task<bool> Eval(string expression)
    {
        var result = await Command("Runtime.evaluate", new { expression, awaitPromise = true, returnByValue = true });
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
