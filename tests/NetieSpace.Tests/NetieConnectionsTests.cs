using System.Net;
using System.Text;
using NetieSpace.Apps.Bridge;

namespace NetieSpace.Tests;

/// <summary>Send to Netie (Crew's Files page) and Ask AirGPT. The answers below were copied from the real servers.</summary>
public class NetieConnectionsTests : IDisposable
{
    private readonly string _file = IoPath.Combine(IoPath.GetTempPath(), "netie-send-" + Guid.NewGuid().ToString("N") + ".pdf");

    public NetieConnectionsTests() => IoFile.WriteAllText(_file, "pdf bytes");

    public void Dispose() => IoFile.Delete(_file);

    private sealed class Fake(Func<HttpRequestMessage, string, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<(string Url, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Seen.Add((request.RequestUri!.PathAndQuery, body));
            var (status, text) = answer(request, body);
            return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8) };
        }
    }

    // ---- Netie

    [Theory]
    [InlineData("http://127.0.0.1:8020", "http://127.0.0.1:8020/")]
    [InlineData("nas.example.ts.net:8806/app#/today", "https://nas.example.ts.net:8806/")]
    [InlineData("  https://nas.example:8806/  ", "https://nas.example:8806/")]
    public void Address_keeps_only_the_server(string typed, string kept)
    {
        Assert.True(NetieDrop.TryParse(typed, out var uri, out _));
        Assert.Equal(kept, uri.ToString());
    }

    [Theory]
    [InlineData("http://nas:8806")]           // plain http off this PC
    [InlineData("https://me:secret@nas")]     // a password in a saved setting
    [InlineData("ftp://nas")]
    [InlineData("file:///c:/x")]
    [InlineData("")]
    public void Unsafe_addresses_are_refused(string typed) => Assert.False(NetieDrop.TryParse(typed, out _, out var why) || why.Length == 0);

    [Fact]
    public void Saved_address_wins_then_environment_then_this_pc()
    {
        Assert.Equal("a", NetieDrop.Resolve(" a ", "b"));
        Assert.Equal("b", NetieDrop.Resolve("", "b"));
        Assert.Equal(NetieDrop.DefaultUrl, NetieDrop.Resolve(null, null));
        Assert.True(new NetieDrop(NetieDrop.DefaultUrl).IsThisPc);
        Assert.False(new NetieDrop("https://nas:8806").IsThisPc);
    }

    [Fact]
    public async Task A_sent_file_gives_the_page_that_shows_it()
    {
        var fake = new Fake((_, _) => (HttpStatusCode.Created, """{"id":"own-f027","name":"r.pdf","size":9,"own":"f027"}"""));
        using var netie = new NetieDrop("https://nas:8806", fake);
        var sent = await netie.SendAsync(_file);
        Assert.True(sent.Ok);
        Assert.Equal("https://nas:8806/app#/docs/file/own-f027", sent.Page);
        Assert.Equal("/crew/docs/files?filename=" + IoPath.GetFileName(_file), fake.Seen.Single().Url);
        Assert.Equal("pdf bytes", fake.Seen.Single().Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, """{"id":"own-1","again":true}""", true, "already in Netie")]
    [InlineData(HttpStatusCode.OK, "<html>some other server</html>", false, "not Netie")]
    [InlineData(HttpStatusCode.Unauthorized, """{"detail":"Please sign in first."}""", false, "sign in")]
    [InlineData(HttpStatusCode.NotFound, """{"detail":"Not Found"}""", false, "no Netie Files page")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, """{"detail":"There is no room for more files."}""", false, "no room")]
    [InlineData(HttpStatusCode.Redirect, "", false, "302")]
    public async Task Every_answer_is_said_plainly(HttpStatusCode status, string body, bool ok, string says)
    {
        using var netie = new NetieDrop(NetieDrop.DefaultUrl, new Fake((_, _) => (status, body)));
        var sent = await netie.SendAsync(_file);
        Assert.Equal(ok, sent.Ok);
        Assert.Contains(says, sent.Message);
    }

    [Fact]
    public async Task Nothing_listening_is_not_a_success()
    {
        using var netie = new NetieDrop("http://127.0.0.1:9");
        var sent = await netie.SendAsync(_file);
        Assert.False(sent.Ok);
        Assert.Contains("does not answer", sent.Message);
    }

    private sealed class NoConnection : HttpMessageHandler
    {
        // What SocketsHttpHandler throws when the server is off and the connect limit passes.
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new TaskCanceledException("connect", new TimeoutException());
    }

    [Fact]
    public async Task A_sleeping_server_is_said_as_not_answering_not_as_maybe_sent()
    {
        using var netie = new NetieDrop("https://nas:8806", new NoConnection());
        var sent = await netie.SendAsync(_file);
        Assert.False(sent.Ok);
        Assert.Equal("Netie does not answer at nas:8806.", sent.Message);
    }

    // ---- AirGPT

    private const string Stream =
        "data: {\"type\":\"thinking\",\"text\":\"Connected\",\"session_id\":7,\"stream_id\":\"a\"}\n\n: keepalive\n\n" +
        "data: {\"type\":\"token\",\"text\":\"Forty \",\"session_id\":7}\n\ndata: {\"type\":\"token\",\"text\":\"kW\",\"session_id\":7}\n\n" +
        "data: {\"type\":\"done\",\"analysis\":\"Forty kW \u4f60\u597d\",\"model\":\"m\",\"session_id\":7}\n\n";

    private static Fake AirGpt(string stream) => new((r, _) => r.RequestUri!.AbsolutePath switch
    {
        "/api/health" => (HttpStatusCode.OK, """{"ok": true, "service": "airgpt", "version": "1.0.0"}"""),
        "/api/sessions" => (HttpStatusCode.OK, """{"session":{"id":7,"title":"x"}}"""),
        "/api/messages" => (HttpStatusCode.OK, """{"ok":true,"message":{"id":31,"session_id":7,"kind":"file"}}"""),
        "/api/chat/stream" => (HttpStatusCode.OK, stream),
        _ => (HttpStatusCode.NotFound, "{}"),
    });

    [Fact]
    public async Task A_question_opens_one_chat_with_the_text_attached_and_the_next_one_uses_it()
    {
        var fake = AirGpt(Stream);
        using var ask = new AirGptAsk(handler: fake);
        Assert.True(await ask.IsUpAsync());
        var path = "/x/" + Guid.NewGuid() + "/\u62a5\u544a.pdf";
        Assert.Equal("Forty kW \u4f60\u597d", await ask.AskAsync(path, "Rack 2 needs 40 kW", "What does rack 2 need?"));
        await ask.AskAsync(path, "Rack 2 needs 40 kW", "And rack 3?");
        Assert.Equal(["/api/health", "/api/sessions", "/api/messages", "/api/chat/stream", "/api/chat/stream"], fake.Seen.Select(s => s.Url));
        Assert.Contains("Rack 2 needs 40 kW", fake.Seen[2].Body);
        Assert.Contains("\"session_id\":7,\"attachment_ids\":[31]", fake.Seen[4].Body);
        Assert.DoesNotContain("Rack 2 needs 40 kW", fake.Seen[4].Body);
    }

    [Theory]
    [InlineData("data: {\"type\":\"token\",\"text\":\"half an ans\"}\n\n", "stopped before")]
    [InlineData("data: {\"type\":\"token\",\"text\":\"half\"}\n\ndata: {\"type\":\"error\",\"text\":\"No key\"}\n\n", "No key")]
    [InlineData("data: {\"type\":\"done\",\"analysis\":\"\"}\n\n", "empty")]
    public async Task A_broken_answer_is_an_error_not_a_short_answer(string stream, string says)
    {
        using var ask = new AirGptAsk(handler: AirGpt(stream));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ask.AskAsync("/x/" + Guid.NewGuid(), "t", "q"));
        Assert.Contains(says, ex.Message);
    }

    [Fact]
    public async Task Another_program_on_the_port_is_not_AirGPT()
    {
        using var ask = new AirGptAsk(handler: new Fake((_, _) => (HttpStatusCode.OK, """{"ok":true,"uptime_s":4}""")));
        Assert.False(await ask.IsUpAsync());
        Assert.Throws<ArgumentException>(() => new AirGptAsk("http://192.168.1.5:8765"));
    }

    [Fact]
    public async Task Long_text_goes_in_parts_AirGPT_reads_whole_and_the_cut_is_said()
    {
        var text = string.Concat(Enumerable.Range(0, 900).Select(i => $"Line {i} rack text for this long file, number {i}.\n"));
        var parts = AirGptAsk.Parts(text);
        Assert.Equal(3, parts.Count);
        Assert.All(parts, p => Assert.True(p.Length <= AirGptAsk.PartChars));
        Assert.Equal(text[..AirGptAsk.MaxChars], string.Concat(parts));
        Assert.EndsWith("\n", parts[0]);
        Assert.Equal(["short"], AirGptAsk.Parts("short"));
        Assert.Empty(AirGptAsk.Parts("  \n"));

        using var ask = new AirGptAsk(handler: AirGpt(Stream));
        Assert.Contains("read the first 29,500 of", await ask.AskAsync("/x/" + Guid.NewGuid(), text, "q"));
    }

    [Theory]
    [InlineData("R&D \"plan\".pdf", "R_D _plan_")]
    [InlineData("\u62a5\u544a.pdf", "file")]
    [InlineData("a\r\nb.pdf", "a__b")]
    public void Header_file_name_is_plain(string name, string kept) => Assert.Equal(kept, AirGptAsk.AsciiName(name));
}
