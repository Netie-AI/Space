using System.Net;
using System.Text;
using NetieSpace.Services;

namespace NetieSpace.Tests;

// The client probes /api/health with a 1.2 s timeout. Under parallel test load a local listener can answer
// later than that and the probe reads "down" (CI run 51720660139). Run these alone.
[Collection(IsolatedMeasurementCollection.Name)]
public class DropConvertClientTests
{
    [Fact]
    public void Default_url_is_loopback_8790()
    {
        var prev = Environment.GetEnvironmentVariable(DropConvertClient.UrlEnvName);
        try
        {
            Environment.SetEnvironmentVariable(DropConvertClient.UrlEnvName, null);
            var client = new DropConvertClient();
            Assert.Equal("http://127.0.0.1:8790", client.BaseUrl);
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
    public async Task Health_404_falls_back_to_status()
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
                    var json = path == "/api/status"
                        ? "{\"active\":2,\"lanes\":{\"doc\":1}}"
                        : "{\"error\":\"no\"}";
                    if (path != "/api/status")
                        ctx.Response.StatusCode = 404;
                    var body = Encoding.UTF8.GetBytes(json);
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = body.Length;
                    await ctx.Response.OutputStream.WriteAsync(body);
                    ctx.Response.Close();
                }
            }
            catch { /* stopped */ }
        });
        try
        {
            var client = new DropConvertClient($"http://127.0.0.1:{port}");
            Assert.Equal("dropconvert", await client.ProbeKindAsync());
        }
        finally
        {
            listener.Stop();
            listener.Close();
        }
    }

    [Fact]
    public async Task Convert_wait1_resolves_watch_folder_md()
    {
        var root = Path.Combine(Path.GetTempPath(), "netie-dc-w-" + Guid.NewGuid().ToString("N"));
        var watch = Path.Combine(root, "watch");
        var folder = Path.Combine(watch, "Q3");
        Directory.CreateDirectory(folder);
        var mdOnDisk = Path.Combine(folder, "Q3.md");
        File.WriteAllText(mdOnDisk, "# from watch");

        var file = Path.Combine(root, "Q3.xlsx");
        File.WriteAllText(file, "xlsx");
        var tokenFile = Path.Combine(root, "api-token.txt");
        File.WriteAllText(tokenFile, "tok");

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
                    byte[] body;
                    if (path == "/api/health")
                        body = Encoding.UTF8.GetBytes("{\"uptime_s\":1}");
                    else if (path == "/api/convert")
                    {
                        body = Encoding.UTF8.GetBytes(
                            "{\"folder\":\"Q3\",\"md\":\"Q3.md\",\"ok\":true,\"markdown\":\"# ignored\"}");
                    }
                    else
                    {
                        ctx.Response.StatusCode = 404;
                        body = Encoding.UTF8.GetBytes("{}");
                    }
                    ctx.Response.ContentType = "application/json";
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
            var msg = await client.ConvertFileAsync(file, wait: true, watchDir: watch);
            Assert.StartsWith("Saved ", msg);
            Assert.Equal(mdOnDisk, msg["Saved ".Length..]);
        }
        finally
        {
            listener.Stop();
            listener.Close();
            try { Directory.Delete(root, true); } catch { /* temp */ }
        }
    }

    [Fact]
    public async Task Media_files_queue_without_wait()
    {
        var dir = Path.Combine(Path.GetTempPath(), "netie-dc-m-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "clip.mp4");
        File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
        var tokenFile = Path.Combine(dir, "api-token.txt");
        File.WriteAllText(tokenFile, "t");
        string? query = null;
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
                    byte[] body;
                    if (path == "/api/health")
                        body = Encoding.UTF8.GetBytes("{\"uptime_s\":2}");
                    else if (path == "/api/convert")
                    {
                        query = ctx.Request.Url?.Query;
                        body = Encoding.UTF8.GetBytes("{\"queued\":true}");
                        ctx.Response.StatusCode = 202;
                    }
                    else
                    {
                        ctx.Response.StatusCode = 404;
                        body = Encoding.UTF8.GetBytes("{}");
                    }
                    ctx.Response.ContentType = "application/json";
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
            var msg = await client.ConvertFileAsync(file);
            Assert.Contains("Queued", msg);
            Assert.NotNull(query);
            Assert.DoesNotContain("wait=1", query);
        }
        finally
        {
            listener.Stop();
            listener.Close();
            try { Directory.Delete(dir, true); } catch { /* temp */ }
        }
    }

    [Fact]
    public async Task Watch_folder_fallback_when_down()
    {
        var root = Path.Combine(Path.GetTempPath(), "netie-dc-fb-" + Guid.NewGuid().ToString("N"));
        var watch = Path.Combine(root, "watch");
        Directory.CreateDirectory(watch);
        var file = Path.Combine(root, "note.pdf");
        File.WriteAllText(file, "pdf");

        try
        {
            var client = new DropConvertClient("http://127.0.0.1:1");
            var msg = await client.ConvertFileAsync(file, watchDir: watch);
            Assert.StartsWith("Dropped into DropConvert folder", msg);
            Assert.True(File.Exists(Path.Combine(watch, "note.pdf")));
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* temp */ }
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
        }
        finally
        {
            listener.Stop();
            listener.Close();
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