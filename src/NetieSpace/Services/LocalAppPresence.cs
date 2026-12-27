using NetieSpace.Helpers;

namespace NetieSpace.Services;

/// <summary>
/// Whether DropConvert or AirGPT is on this PC (an exe we can see), distinct from whether
/// anything is listening. Epic 359 ticket 7: "not installed" and "not running" are different.
/// </summary>
public static class LocalAppPresence
{
    public const string DropConvertExeEnv = "NETIE_DROPCONVERT_EXE";
    public const string AirGptExeEnv = "NETIE_AIRGPT_EXE";

    public static string DropConvertDown(
        string baseUrl,
        Func<string, string?>? getEnv = null,
        Func<string, bool>? fileExists = null) =>
        FindDropConvertExe(getEnv, fileExists) is null
            ? "DropConvert is not installed on this PC."
            : $"DropConvert is not running at {baseUrl}.";

    public static string AirGptDown(
        int port,
        Func<string, string?>? getEnv = null,
        Func<string, bool>? fileExists = null) =>
        FindAirGptExe(getEnv, fileExists) is null
            ? "AirGPT is not installed on this PC."
            : $"AirGPT is not running on this PC at port {port}.";

    public static string? FindDropConvertExe(
        Func<string, string?>? getEnv = null,
        Func<string, bool>? fileExists = null) =>
        FindNamed("DropConvert", DropConvertExeEnv, getEnv, fileExists);

    public static string? FindAirGptExe(
        Func<string, string?>? getEnv = null,
        Func<string, bool>? fileExists = null) =>
        FindNamed("AirGPT", AirGptExeEnv, getEnv, fileExists);

    static string? FindNamed(
        string name,
        string envName,
        Func<string, string?>? getEnv,
        Func<string, bool>? fileExists)
    {
        getEnv ??= Environment.GetEnvironmentVariable;
        fileExists ??= IoFile.Exists;

        var fromEnv = getEnv(envName);
        if (!string.IsNullOrWhiteSpace(fromEnv) && fileExists(fromEnv.Trim()))
            return fromEnv.Trim();

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programsX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var exe = name + ".exe";
        foreach (var dir in new[]
                 {
                     IoPath.Combine(local, "Programs", name),
                     IoPath.Combine(local, name),
                     string.IsNullOrWhiteSpace(programs) ? "" : IoPath.Combine(programs, name),
                     string.IsNullOrWhiteSpace(programsX86) ? "" : IoPath.Combine(programsX86, name)
                 })
        {
            if (dir.Length == 0) continue;
            var candidate = IoPath.Combine(dir, exe);
            if (fileExists(candidate)) return candidate;
            var unix = IoPath.Combine(dir, name);
            if (fileExists(unix)) return unix;
        }

        var path = getEnv("PATH") ?? "";
        foreach (var dir in path.Split(IoPath.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = IoPath.Combine(dir.Trim(), exe);
            if (fileExists(candidate)) return candidate;
            candidate = IoPath.Combine(dir.Trim(), name);
            if (fileExists(candidate)) return candidate;
        }

        return null;
    }
}
