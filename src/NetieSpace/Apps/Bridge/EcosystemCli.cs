using System.IO;
using System.Net.Http;
using NetieSpace.Helpers;
using NetieSpace.Services;

namespace NetieSpace.Apps.Bridge;

/// <summary>
/// Headless DropConvert / AirGPT status and one convert round trip. Epic 359 ticket 7.
/// </summary>
public static class EcosystemCli
{
    public const string StatusFlag = "--ecosystem-status";
    public const string ConvertFlag = "--dropconvert-convert";

    public static bool Wants(string[] args) =>
        args.Any(a => string.Equals(a, StatusFlag, StringComparison.OrdinalIgnoreCase)
                      || string.Equals(a, ConvertFlag, StringComparison.OrdinalIgnoreCase));

    public static int Run(string[] args) =>
        RunAsync(args, Console.Out, Console.Error).GetAwaiter().GetResult();

    public static Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr) =>
        RunAsync(args, stdout, stderr, Environment.GetEnvironmentVariable, IoFile.Exists);

    internal static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        Func<string, string?> getEnv,
        Func<string, bool> fileExists)
    {
        var status = args.Any(a => string.Equals(a, StatusFlag, StringComparison.OrdinalIgnoreCase));
        string? convertPath = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], ConvertFlag, StringComparison.OrdinalIgnoreCase))
                continue;
            if (i + 1 >= args.Length)
            {
                stderr.WriteLine(ConvertFlag + " needs a file");
                return 2;
            }
            convertPath = args[++i].Trim().Trim('"');
        }

        if (status == (convertPath is not null) || (!status && convertPath is null))
        {
            stderr.WriteLine("usage: " + StatusFlag + "  or  " + ConvertFlag + " <FILE>");
            return 2;
        }

        if (status)
        {
            stdout.WriteLine("dropconvert\t" + await DropConvertStateAsync(getEnv, fileExists));
            stdout.WriteLine("airgpt\t" + await AirGptStateAsync(getEnv, fileExists));
            return 0;
        }

        if (!fileExists(convertPath!))
        {
            stderr.WriteLine("File is not on disk.");
            return 2;
        }

        var client = new DropConvertClient(getEnv(DropConvertClient.UrlEnvName), fileExists: fileExists, getEnv: getEnv);
        var msg = await client.ConvertFileAsync(convertPath!).ConfigureAwait(false);
        stdout.WriteLine(msg);
        return msg.StartsWith("Saved ", StringComparison.Ordinal)
               || msg.StartsWith("Queued ", StringComparison.Ordinal)
               || msg.StartsWith("Dropped ", StringComparison.Ordinal)
            ? 0
            : 1;
    }

    static async Task<string> DropConvertStateAsync(Func<string, string?> getEnv, Func<string, bool> fileExists)
    {
        var client = new DropConvertClient(getEnv(DropConvertClient.UrlEnvName), fileExists: fileExists, getEnv: getEnv);
        var kind = await client.ProbeKindAsync().ConfigureAwait(false);
        if (kind == "dropconvert") return "running";
        if (kind == "airgpt") return "airgpt-on-port";
        return LocalAppPresence.FindDropConvertExe(getEnv, fileExists) is null ? "not-installed" : "not-running";
    }

    static async Task<string> AirGptStateAsync(Func<string, string?> getEnv, Func<string, bool> fileExists)
    {
        var url = getEnv("AIRGPT_URL");
        if (string.IsNullOrWhiteSpace(url)) url = AirGptDrop.DefaultUrl;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(1200) };
            using var resp = await http.GetAsync(url.TrimEnd('/') + "/api/health").ConfigureAwait(false);
            if (resp.IsSuccessStatusCode) return "running";
        }
        catch (Exception)
        {
            /* down */
        }

        return LocalAppPresence.FindAirGptExe(getEnv, fileExists) is null ? "not-installed" : "not-running";
    }
}
