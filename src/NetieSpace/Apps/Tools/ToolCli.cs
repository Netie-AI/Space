using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetieSpace.Apps.Tools;

/// <summary>
/// The headless way to run one tool and to list the catalog, so a person - or a check - can see the
/// real output file instead of trusting the window:
///   NetieSpace.exe --tool pdf-merge --in a.pdf --in b.pdf --out D:\out --opt mode=ranges --json result.json
///   NetieSpace.exe --list-tools --json catalog.json
/// </summary>
public static class ToolCli
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static bool WantsTool(string[] args) => Has(args, "--tool");

    public static bool WantsList(string[] args) => Has(args, "--list-tools");

    public static string? JsonPath(string[] args) => Value(args, "--json");

    /// <summary>Runs the tool named by --tool and returns (exit code, JSON report).</summary>
    public static async Task<(int ExitCode, string Json)> RunAsync(string[] args, CancellationToken ct = default)
    {
        var id = Value(args, "--tool") ?? "";
        var tool = ToolCatalog.Find(id);
        var inputs = Values(args, "--in").Select(IoPath.GetFullPath).ToList();
        var outDir = IoPath.GetFullPath(Value(args, "--out") ?? IoPath.Combine(IoPath.GetTempPath(), "netie-tool-out"));
        var options = Values(args, "--opt")
            .Select(o => o.Split('=', 2))
            .Where(p => p.Length == 2)
            .ToDictionary(p => p[0].Trim(), p => p[1], StringComparer.OrdinalIgnoreCase);

        var started = DateTime.UtcNow;
        ToolResult result;
        if (tool is null)
            result = ToolResult.Fail($"Unknown tool '{id}'. Run --list-tools to see the catalog.");
        else if (tool.IsEditor)
            result = ToolResult.Fail($"{tool.Name} opens an editor and cannot run headless.");
        else
            result = await ToolRunner.RunAsync(tool, new ToolContext(inputs, options, outDir, null, ct)).ConfigureAwait(false);

        var report = JsonSerializer.Serialize(new ToolRunReport(
            id,
            result.Ok,
            result.Outputs,
            result.Summary,
            result.Error,
            (long)(DateTime.UtcNow - started).TotalMilliseconds), Json);
        return (result.Ok ? 0 : 1, report);
    }

    /// <summary>Every tool with what it accepts, its engine and licence, and whether it can run here.</summary>
    public static string Describe()
    {
        var rows = ToolCatalog.All.Select(t =>
        {
            var availability = ToolRunner.SafeAvailability(t);
            return new ToolCatalogRow(
                t.Id,
                t.App.ToString().ToLowerInvariant(),
                t.Category,
                t.Name,
                t.Engine.Name,
                t.Engine.License,
                t.Engine.Delivery.ToString(),
                t.IsEditor,
                t.SendsContentOffThisPc,
                availability.Ok,
                availability.Reason,
                t.Accepts,
                t.MinFiles,
                t.MaxFiles,
                t.Options.Select(o => new ToolOptionRow(
                    o.Key,
                    o.Kind.ToString(),
                    o.Default,
                    o.Choices.Select(c => c.Value).ToList())).ToList());
        }).ToList();
        return JsonSerializer.Serialize(rows, Json);
    }

    public static void WriteJsonFile(string[] args, string json)
    {
        var path = Value(args, "--json");
        if (path is null)
            return;
        var full = IoPath.GetFullPath(path);
        IoDirectory.CreateDirectory(IoPath.GetDirectoryName(full)!);
        IoFile.WriteAllText(full, json);
    }

    private static bool Has(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? Value(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1].Trim('"');
        return null;
    }

    private static IEnumerable<string> Values(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                yield return args[i + 1].Trim('"');
    }
}

public sealed record ToolRunReport(
    string Tool,
    bool Ok,
    IReadOnlyList<string> Outputs,
    string? Summary,
    string? Error,
    long Ms);

public sealed record ToolCatalogRow(
    string Id,
    string App,
    string Category,
    string Name,
    string Engine,
    string License,
    string Delivery,
    bool Editor,
    bool SendsContentOffThisPc,
    bool Available,
    string? Reason,
    IReadOnlyList<string> Accepts,
    int MinFiles,
    int MaxFiles,
    IReadOnlyList<ToolOptionRow> Options);

public sealed record ToolOptionRow(string Key, string Kind, string? Default, IReadOnlyList<string> Choices);
