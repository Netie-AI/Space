using System.Net;
using System.Text;
using NetieSpace.Apps.Bridge;
using NetieSpace.Services;

namespace NetieSpace.Tests;

// Probes a loopback listener with a 1.2 s timeout; under parallel load it can read "down" (same as DropConvertClientTests).
[Collection(IsolatedMeasurementCollection.Name)]
public class LightShareServiceTests
{
    [Fact]
    public async Task Send_refuses_without_confirm()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "hi");
            var msg = await LightShareService.SendToAirGptWithConfirmAsync(file, _ => false);
            Assert.Equal("Send cancelled.", msg);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Send_with_confirm_uses_airgpt_drop()
    {
        var file = Path.GetTempFileName();
        var listener = new HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            try
            {
                var ctx = await listener.GetContextAsync();
                var body = Encoding.UTF8.GetBytes("{\"ok\":true,\"id\":\"m1\"}");
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = body.Length;
                await ctx.Response.OutputStream.WriteAsync(body);
                ctx.Response.Close();
            }
            catch { /* stop */ }
        });
        try
        {
            File.WriteAllText(file, "payload");
            var msg = await LightShareService.SendToAirGptWithConfirmAsync(
                file,
                _ => true,
                $"http://127.0.0.1:{port}");
            Assert.Equal("Sent to AirGPT", msg);
        }
        finally
        {
            listener.Stop();
            listener.Close();
            File.Delete(file);
        }
    }

    [Fact]
    public async Task ConvertToMarkdown_delegates_to_dropconvert()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ls-md-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "a.txt");
        File.WriteAllText(file, "txt");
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
                    var json = path == "/api/health"
                        ? "{\"uptime_s\":1}"
                        : "{\"markdown\":\"# Hi\\n\",\"ok\":true}";
                    var body = System.Text.Encoding.UTF8.GetBytes(json);
                    ctx.Response.ContentType = "application/json";
                    ctx.Response.ContentLength64 = body.Length;
                    await ctx.Response.OutputStream.WriteAsync(body);
                    ctx.Response.Close();
                }
            }
            catch { /* stop */ }
        });
        try
        {
            var client = new DropConvertClient($"http://127.0.0.1:{port}");
            var msg = await LightShareService.ConvertToMarkdownAsync(file, client);
            Assert.StartsWith("Saved ", msg);
            Assert.True(File.Exists(Path.Combine(dir, "a.md")));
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