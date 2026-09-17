using System.Text.Json;
using System.Text.RegularExpressions;
using NetieSpace.Apps.Tools;
using Xunit;

namespace NetieSpace.Tests.Apps;

/// <summary>
/// The contract every Netie PDF / Image / Video tool binds to. These assert the two promises the
/// apps are built on: a tool that cannot run says why, and a tool that says it wrote a file did.
/// </summary>
public sealed class ToolContractTests : IDisposable
{
    private readonly string _dir = IoPath.Combine(IoPath.GetTempPath(), "netie-tool-tests-" + Guid.NewGuid().ToString("N")[..8]);

    public ToolContractTests() => IoDirectory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { IoDirectory.Delete(_dir, recursive: true); } catch { /* temp */ }
    }

    private static ToolDefinition Tool(
        Func<ToolContext, Task<ToolResult>> run,
        Func<ToolAvailability>? availability = null,
        int minFiles = 0,
        int maxFiles = 1,
        string[]? accepts = null) => new()
    {
        Id = "test-tool",
        App = NetieApp.Pdf,
        Category = "Organize",
        Name = "Test tool",
        Verb = "Run",
        Glyph = "\uE8A5",
        Engine = ToolEngine.Netie,
        MinFiles = minFiles,
        MaxFiles = maxFiles,
        Accepts = accepts ?? Array.Empty<string>(),
        Availability = availability ?? (() => ToolAvailability.Yes),
        Run = run
    };

    private ToolContext Context(params string[] inputs) => new(inputs, null, _dir);

    private string WriteFile(string name, string content = "x")
    {
        var path = IoPath.Combine(_dir, name);
        IoFile.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task Success_without_a_real_file_is_reported_as_failure()
    {
        // R-0011: a tool that returns Ok but wrote nothing is a silent lie. The runner must catch it.
        var tool = Tool(_ => Task.FromResult(ToolResult.Success(IoPath.Combine(_dir, "never-written.pdf"))));

        var result = await ToolRunner.RunAsync(tool, Context());

        Assert.False(result.Ok);
        Assert.Contains("never-written.pdf", result.Error);
    }

    [Fact]
    public async Task Success_with_an_empty_file_is_reported_as_failure()
    {
        var empty = WriteFile("empty.pdf", "");
        var tool = Tool(_ => Task.FromResult(ToolResult.Success(empty)));

        var result = await ToolRunner.RunAsync(tool, Context());

        Assert.False(result.Ok);
    }

    [Fact]
    public async Task Success_with_no_outputs_at_all_is_reported_as_failure()
    {
        var tool = Tool(_ => Task.FromResult(ToolResult.Success(Array.Empty<string>())));

        var result = await ToolRunner.RunAsync(tool, Context());

        Assert.False(result.Ok);
        Assert.Contains("without writing a file", result.Error);
    }

    [Fact]
    public async Task A_real_output_file_passes()
    {
        var real = WriteFile("out.pdf", "%PDF-1.7");
        var tool = Tool(_ => Task.FromResult(ToolResult.Success(real, "1 file")));

        var result = await ToolRunner.RunAsync(tool, Context());

        Assert.True(result.Ok);
        Assert.Equal(real, Assert.Single(result.Outputs));
        Assert.Equal("1 file", result.Summary);
    }

    [Fact]
    public async Task A_missing_engine_answers_with_its_reason_and_never_runs()
    {
        var ran = false;
        var tool = Tool(
            _ => { ran = true; return Task.FromResult(ToolResult.Success("x")); },
            () => ToolAvailability.No("Microsoft Word is not installed on this PC."));

        var result = await ToolRunner.RunAsync(tool, Context());

        Assert.False(result.Ok);
        Assert.Equal("Microsoft Word is not installed on this PC.", result.Error);
        Assert.False(ran);
    }

    [Fact]
    public async Task A_probe_that_throws_becomes_an_unavailable_reason_not_a_crash()
    {
        var tool = Tool(_ => Task.FromResult(ToolResult.Success("x")), () => throw new InvalidOperationException("probe blew up"));

        var result = await ToolRunner.RunAsync(tool, Context());

        Assert.False(result.Ok);
        Assert.Contains("probe blew up", result.Error);
    }

    [Fact]
    public async Task Too_few_files_and_unsupported_types_are_refused_before_the_engine_runs()
    {
        var ran = false;
        var tool = Tool(_ => { ran = true; return Task.FromResult(ToolResult.Success("x")); }, minFiles: 2, maxFiles: 10, accepts: new[] { ".pdf" });
        var one = WriteFile("a.pdf");

        var tooFew = await ToolRunner.RunAsync(tool, Context(one));
        Assert.False(tooFew.Ok);
        Assert.Contains("at least 2", tooFew.Error);

        var wrongType = await ToolRunner.RunAsync(tool, Context(one, WriteFile("b.png")));
        Assert.False(wrongType.Ok);
        Assert.Contains("b.png", wrongType.Error);
        Assert.False(ran);
    }

    [Fact]
    public async Task A_throwing_engine_returns_its_message_instead_of_taking_the_app_down()
    {
        var tool = Tool(_ => throw new InvalidOperationException("ffmpeg exited 1"));

        var result = await ToolRunner.RunAsync(tool, Context());

        Assert.False(result.Ok);
        Assert.Equal("ffmpeg exited 1", result.Error);
    }

    [Fact]
    public void An_output_name_that_exists_is_numbered_instead_of_overwritten()
    {
        var ctx = Context();
        var first = ctx.OutputFor(@"C:\src\report.pdf", "merged", ".pdf");
        IoFile.WriteAllText(first, "one");
        var second = ctx.OutputFor(@"C:\src\report.pdf", "merged", ".pdf");

        Assert.Equal("report-merged.pdf", IoPath.GetFileName(first));
        Assert.Equal("report-merged (2).pdf", IoPath.GetFileName(second));
        Assert.Equal("one", IoFile.ReadAllText(first));
    }

    [Fact]
    public void An_option_is_hidden_until_the_option_it_depends_on_matches()
    {
        var option = new ToolOption("size", "Size", OptionKind.Integer) { ShowWhen = "mode=fixed|exact" };

        Assert.False(option.IsVisible(new Dictionary<string, string> { ["mode"] = "auto" }));
        Assert.True(option.IsVisible(new Dictionary<string, string> { ["mode"] = "fixed" }));
        Assert.True(option.IsVisible(new Dictionary<string, string> { ["mode"] = "exact" }));
        Assert.True(new ToolOption("q", "Q", OptionKind.Integer).IsVisible(new Dictionary<string, string>()));
    }

    [Fact]
    public void Option_values_read_back_in_the_types_engines_expect()
    {
        var ctx = new ToolContext(
            Array.Empty<string>(),
            new Dictionary<string, string> { ["dpi"] = "300", ["scale"] = "1.5", ["keep"] = "true", ["name"] = " Draft " },
            _dir);

        Assert.Equal(300, ctx.GetInt("dpi", 72));
        Assert.Equal(1.5, ctx.GetDouble("scale", 1));
        Assert.True(ctx.GetBool("keep"));
        Assert.Equal("Draft", ctx.Get("name"));
        Assert.Equal(72, ctx.GetInt("missing", 72));
        Assert.False(ctx.GetBool("missing"));
    }

    [Fact]
    public void Every_registered_tool_has_a_usable_id_and_a_named_engine_licence()
    {
        // Runs against the live catalog: whatever the PDF / Image / Video lanes register must stay addressable
        // from the CLI and must declare a licence the shipping gate can read.
        foreach (var tool in ToolCatalog.All)
        {
            Assert.Matches(new Regex("^[a-z][a-z0-9]*(-[a-z0-9]+)+$"), tool.Id);
            Assert.False(string.IsNullOrWhiteSpace(tool.Engine.Name), $"{tool.Id} has no engine name");
            Assert.False(string.IsNullOrWhiteSpace(tool.Engine.License), $"{tool.Id} has no engine licence");
            Assert.False(string.IsNullOrWhiteSpace(tool.Verb), $"{tool.Id} has no action label");
            Assert.True(tool.IsEditor || tool.Run is not null, $"{tool.Id} has neither a run nor an editor");
            Assert.True(tool.MaxFiles >= tool.MinFiles, $"{tool.Id} accepts fewer files than it requires");
        }
    }

    [Fact]
    public void The_catalog_describes_itself_as_json_for_checks_and_verifiers()
    {
        var json = ToolCli.Describe();

        using var doc = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
        Assert.Equal(ToolCatalog.All.Count, doc.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task An_unknown_tool_id_answers_with_a_report_that_names_it()
    {
        var (exit, json) = await ToolCli.RunAsync(new[] { "--tool", "nope-nope", "--out", _dir });

        Assert.Equal(1, exit);
        using var doc = JsonDocument.Parse(json);
        Assert.False(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Contains("nope-nope", doc.RootElement.GetProperty("error").GetString());
    }
}
