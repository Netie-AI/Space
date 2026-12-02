using System.Net;
using System.Text;
using NetieSpace.Services;

namespace NetieSpace.Tests;

/// <summary>
/// Loopback client only. Does not call a live DropConvert or AirGPT on :8765.
/// </summary>
public class DropConvertClientTests
{
    [Fact]
    public void Default_url_is_loopback_8765()
    {
        var prev = Environment.GetEnvironmentVariable(DropConvertClient.UrlEnvName);
        try
        {
            Environment.SetEnvironmentVariable(DropConvertClient.UrlEnvName, null);
            var client = new DropConvertClient();
            Assert.Equal("http://127.0.0.1:8765", client.BaseUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable(DropConvertClient.UrlEnvName, prev);
        }
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("http://8.8.8.8:8765")]
    [InlineData("not a url")]
    public void Non_loopback_url_is_rejected(string url)
    {
        Assert.False(DropConvertClient.IsLoopback(url));
        Assert.Throws<ArgumentException>(() => new DropConvertClient(url));
    }

    [Fact]
    public async Task Down_port_returns_a_message_and_does_not_throw()
    {
        var client = new DropConvertClient("http://127.0.0.1:1");
        var kind = await client.ProbeKindAsync();
        Assert.Equal("down", kind);
        var prompt = await client.ReadPromptAsync();
        Assert.Contains("127.0.0.1:1", prompt);
        var missing = await client.ConvertFileAsync(Path.Combine(Path.GetTempPath(), "no-such-netie-file.txt"));
        Assert.Contains("not on disk", missing);
    }

    [Fact]
    public async Task Convert_sends_token_and_file_name()
    {
        var dir = Path.Combine(Path.GetTempPath(), "netie-dc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var tokenFile = Path.Combine(dir, "api-token.txt");
        File.WriteAllText(tokenFile, "sekrit-token");
        var file = Path.Combine(dir, "note.txt");
        File.WriteAllText(file, "hello");

        var listener = new HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        string? seenToken = null;
        string? seenPath = null;
        var gate = new TaskCompletionSource<bool>();
        _ = Task.Run(async () =>
        {
            try
            {
                while (listener.IsListening)
                {
                    var ctx = await listener.GetContextAsync();
                    var path = ctx.Request.Url?.AbsolutePath ?? "";
                    var buf = new byte[256];
                    if (ctx.Request.HasEntityBody)
                        _ = ctx.Request.InputStream.Read(buf, 0, buf.Length);
                    byte[] body;
                    if (path == "/api/health")
                    {
                        body = Encoding.UTF8.GetBytes("{\"ok\":true,\"version\":\"0.5.0\",\"uptime_s\":3}");
                    }
                    else if (path == "/api/convert")
                    {
                        seenToken = ctx.Request.Headers["X-DropConvert-Token"];
                        seenPath = ctx.Request.Url?.Query;
                        body = Encoding.UTF8.GetBytes("{\"state\":\"queued\"}");
                        ctx.Response.StatusCode = 202;
                    }
                    else
                    {
                        ctx.Response.StatusCode = 404;
                        body = Encoding.UTF8.GetBytes("{\"error\":\"no\"}");
                    }
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = body.Length;
                    await ctx.Response.OutputStream.WriteAsync(body);
                    ctx.Response.Close();
                    if (path == "/api/convert")
                        gate.TrySetResult(true);
                }
            }
            catch
            {
                gate.TrySetResult(false);
            }
        });

        try
        {
            var client = new DropConvertClient($"http://127.0.0.1:{port}", tokenFile);
            var msg = await client.ConvertFileAsync(file);
            await gate.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Contains("Queued", msg);
            Assert.Equal("sekrit-token", seenToken);
            Assert.Contains("note.txt", seenPath);
        }
        finally
        {
            listener.Stop();
            listener.Close();
            try { Directory.Delete(dir, true); } catch { /* temp */ }
        }
    }

    [Fact]
    public async Task AirGpt_health_reads_prompt_json()
    {
        var listener = new HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            try
            {
                while (listener.IsListening)
                {
                    var ctx = await listener.GetContextAsync();
                    var path = ctx.Request.Url?.AbsolutePath ?? "";
                    var json = path == "/api/prompts"
                        ? "{\"ok\":true,\"prompts\":[{\"id\":\"text_chat\",\"title\":\"Text chat\",\"text\":\"You are AirGPT.\"}]}"
                        : "{\"ok\":true,\"service\":\"airgpt\",\"version\":\"1\"}";
                    var body = Encoding.UTF8.GetBytes(json);
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = body.Length;
                    await ctx.Response.OutputStream.WriteAsync(body);
                    ctx.Response.Close();
                }
            }
            catch { /* listener stopped */ }
        });

        try
        {
            var client = new DropConvertClient($"http://127.0.0.1:{port}");
            Assert.Equal("airgpt", await client.ProbeKindAsync());
            var text = await client.ReadPromptAsync();
            Assert.Contains("You are AirGPT", text);
            Assert.Contains("Text chat", text);
        }
        finally
        {
            listener.Stop();
            listener.Close();
        }
    }

    [Fact]
    public async Task Export_saves_bytes_next_to_the_source()
    {
        var dir = Path.Combine(Path.GetTempPath(), "netie-dc-ex-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var tokenFile = Path.Combine(dir, "api-token.txt");
        File.WriteAllText(tokenFile, "sekrit-token");
        var file = Path.Combine(dir, "note.txt");
        File.WriteAllText(file, "hello");
        var listener = new HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        string? seen = null;
        _ = Task.Run(async () =>
        {
            try
            {
                while (listener.IsListening)
                {
                    var ctx = await listener.GetContextAsync();
                    var path = ctx.Request.Url?.AbsolutePath ?? "";
                    if (ctx.Request.HasEntityBody)
                    {
                        var dump = new byte[64];
                        _ = ctx.Request.InputStream.Read(dump, 0, dump.Length);
                    }
                    byte[] body;
                    if (path == "/api/health")
                        body = Encoding.UTF8.GetBytes("{\"ok\":true,\"version\":\"0.6.0\",\"uptime_s\":1}");
                    else if (path == "/api/export")
                    {
                        seen = ctx.Request.Url?.Query;
                        body = Encoding.UTF8.GetBytes("DOCX");
                    }
                    else
                    {
                        ctx.Response.StatusCode = 404;
                        body = Encoding.UTF8.GetBytes("{}");
                    }
                    ctx.Response.ContentType = "application/octet-stream";
                    ctx.Response.ContentLength64 = body.Length;
                    await ctx.Response.OutputStream.WriteAsync(body);
                    ctx.Response.Close();
                }
            }
            catch { /* stopped */ }
        });
        try
        {
            var client = new DropConvertClient($"http://127.0.0.1:{port}", tokenFile);
            var msg = await client.ExportFileAsync(file, "docx");
            Assert.Contains("to=docx", seen);
            Assert.Contains("note.docx", msg);
            Assert.Equal("DOCX", File.ReadAllText(Path.Combine(dir, "note.docx")));
        }
        finally
        {
            listener.Stop();
            listener.Close();
            try { Directory.Delete(dir, true); } catch { /* temp */ }
        }
    }

    static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
