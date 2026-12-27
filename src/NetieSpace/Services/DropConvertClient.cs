using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using NetieSpace.Helpers;

namespace NetieSpace.Services;

/// <summary>
/// Local DropConvert (and, if that port is AirGPT, the AirGPT prompt view).
/// Loopback only. Never throws for a down server. No WPF types.
/// </summary>
public sealed class DropConvertClient
{
    public const string DefaultBaseUrl = "http://127.0.0.1:8790"; // DropConvert #18 moved off 8765, which is AirGPT's
    public const string UrlEnvName = "NETIE_DROPCONVERT_URL";
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(1200);

    static readonly HashSet<string> LongMediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv",
        ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg"
    };

    public string BaseUrl { get; }
    readonly string? _tokenFile;
    readonly Func<string, bool> _fileExists;
    readonly Func<string, string?> _getEnv;

    public DropConvertClient(
        string? baseUrl = null,
        string? tokenFile = null,
        Func<string, bool>? fileExists = null,
        Func<string, string?>? getEnv = null)
    {
        _getEnv = getEnv ?? Environment.GetEnvironmentVariable;
        _fileExists = fileExists ?? IoFile.Exists;
        var raw = baseUrl;
        if (string.IsNullOrWhiteSpace(raw))
            raw = _getEnv(UrlEnvName);
        if (string.IsNullOrWhiteSpace(raw))
            raw = DefaultBaseUrl;
        raw = raw.Trim().TrimEnd('/');
        if (!IsLoopback(raw))
            throw new ArgumentException("DropConvert URL must be 127.0.0.1 or localhost.");
        BaseUrl = raw;
        _tokenFile = tokenFile;
    }

    string DownMessage() => LocalAppPresence.DropConvertDown(BaseUrl, _getEnv, _fileExists);

    public static bool IsLoopback(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (uri.Scheme != "http" && uri.Scheme != "https")
            return false;
        var host = uri.Host;
        if (host.Length >= 2 && host[0] == '[' && host[^1] == ']')
            host = host[1..^1];
        return host is "127.0.0.1" or "localhost" or "::1";
    }

    public static bool IsLongMedia(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;
        return LongMediaExtensions.Contains(IoPath.GetExtension(filePath));
    }

    public static string DefaultWatchFolder()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return IoPath.Combine(desktop, "DropConvert");
    }

    public async Task<string> ProbeKindAsync(CancellationToken ct = default)
    {
        try
        {
            using var http = NewHttp(ProbeTimeout);
            using var resp = await http.GetAsync(BaseUrl + "/api/health", ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                using var statusResp = await http.GetAsync(BaseUrl + "/api/status", ct).ConfigureAwait(false);
                var statusBody = await statusResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (!statusResp.IsSuccessStatusCode)
                    return "down";
                return ClassifyHealthBody(statusBody);
            }
            if (!resp.IsSuccessStatusCode)
                return "down";
            return ClassifyHealthBody(body);
        }
        catch (Exception)
        {
            return "down";
        }
    }

    static string ClassifyHealthBody(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("service", out var svc)
                && string.Equals(svc.GetString(), "airgpt", StringComparison.OrdinalIgnoreCase))
                return "airgpt";
            if (doc.RootElement.TryGetProperty("uptime_s", out _))
                return "dropconvert";
            if (doc.RootElement.TryGetProperty("active", out _) || doc.RootElement.TryGetProperty("lanes", out _))
                return "dropconvert";
        }
        catch (JsonException)
        {
            return "unknown";
        }
        return "unknown";
    }

    public async Task<string> ReadPromptAsync(CancellationToken ct = default)
    {
        var kind = await ProbeKindAsync(ct).ConfigureAwait(false);
        if (kind == "down")
            return DownMessage() + " Start AirGPT or DropConvert, then try again.";
        try
        {
            using var http = NewHttp(TimeSpan.FromSeconds(8));
            if (kind == "airgpt")
            {
                using var resp = await http.GetAsync(BaseUrl + "/api/prompts", ct).ConfigureAwait(false);
                var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    return "AirGPT did not return the prompt (" + (int)resp.StatusCode + "). Open it on this PC.";
                return FormatAirGptPrompts(body);
            }

            if (kind != "dropconvert")
                return $"{BaseUrl} answered /api/health but it is not DropConvert or AirGPT.";

            using var req = new HttpRequestMessage(HttpMethod.Get, BaseUrl + "/api/airgpt/prompts");
            AddToken(req);
            using var dc = await http.SendAsync(req, ct).ConfigureAwait(false);
            var text = await dc.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!dc.IsSuccessStatusCode)
                return "DropConvert has no AirGPT prompt yet (" + (int)dc.StatusCode + "). " + Trim(text);
            return text;
        }
        catch (Exception ex)
        {
            return "Could not read the AirGPT prompt: " + ex.Message;
        }
    }

    public async Task<string> ExportFileAsync(string filePath, string target, CancellationToken ct = default)
    {
        target = (target ?? "md").Trim().TrimStart('.').ToLowerInvariant();
        if (target is "" or "md" or "markdown")
            return await ConvertFileAsync(filePath, wait: null, watchDir: null, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(filePath) || !IoFile.Exists(filePath))
            return "File is not on disk.";
        var kind = await ProbeKindAsync(ct).ConfigureAwait(false);
        if (kind == "down")
            return await DropToWatchFolderAsync(filePath, watchDir: null, ct).ConfigureAwait(false)
                   ?? DownMessage();
        if (kind == "airgpt")
            return await DropToWatchFolderAsync(filePath, watchDir: null, ct).ConfigureAwait(false)
                   ?? $"{BaseUrl} is AirGPT, so this PC's DropConvert API is on another port.";
        if (kind != "dropconvert")
            return $"{BaseUrl} is not a DropConvert API.";
        try
        {
            var name = IoPath.GetFileName(filePath);
            var bytes = await IoFile.ReadAllBytesAsync(filePath, ct).ConfigureAwait(false);
            using var http = NewHttp(TimeSpan.FromSeconds(180));
            using var req = new HttpRequestMessage(
                HttpMethod.Post,
                BaseUrl + "/api/export?to=" + Uri.EscapeDataString(target)
                    + "&name=" + Uri.EscapeDataString(name));
            req.Content = new ByteArrayContent(bytes);
            AddToken(req);
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return "DropConvert export failed (" + (int)resp.StatusCode + "). " + Trim(err);
            }
            var data = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            var dir = IoPath.GetDirectoryName(filePath) ?? IoPath.GetTempPath();
            var stem = IoPath.GetFileNameWithoutExtension(filePath);
            var dest = IoPath.Combine(dir, stem + "." + target);
            var n = 2;
            while (IoFile.Exists(dest))
            {
                dest = IoPath.Combine(dir, stem + " (" + n + ")." + target);
                n++;
            }
            await IoFile.WriteAllBytesAsync(dest, data, ct).ConfigureAwait(false);
            return "Saved " + dest;
        }
        catch (Exception ex)
        {
            return "DropConvert export failed: " + ex.Message;
        }
    }

  /// <summary>Queue or wait for Markdown in the DropConvert library; falls back to the watch folder when the API is down.</summary>
    public async Task<string> ConvertFileAsync(
        string filePath,
        bool? wait = null,
        string? watchDir = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !IoFile.Exists(filePath))
            return "File is not on disk.";
        var kind = await ProbeKindAsync(ct).ConfigureAwait(false);
        if (kind is "down" or "airgpt")
        {
            var dropped = await DropToWatchFolderAsync(filePath, watchDir, ct).ConfigureAwait(false);
            if (dropped is not null)
                return dropped;
            return kind == "down"
                ? DownMessage()
                : $"{BaseUrl} is AirGPT, so this PC's DropConvert API is on another port.";
        }
        if (kind != "dropconvert")
            return $"{BaseUrl} is not a DropConvert API.";
        try
        {
            var length = new FileInfo(filePath).Length;
            var useWait = wait ?? (!IsLongMedia(filePath) && length <= 25 * 1024 * 1024);
            var name = IoPath.GetFileName(filePath);
            var bytes = await IoFile.ReadAllBytesAsync(filePath, ct).ConfigureAwait(false);
            var timeout = useWait ? TimeSpan.FromMinutes(12) : TimeSpan.FromSeconds(90);
            using var http = NewHttp(timeout);
            var url = BaseUrl + "/api/convert?name=" + Uri.EscapeDataString(name)
                + (useWait ? "&wait=1" : "");
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Content = new ByteArrayContent(bytes);
            AddToken(req);
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.Accepted)
                return "Queued in DropConvert: " + name;
            if (!resp.IsSuccessStatusCode)
                return "DropConvert refused the file (" + (int)resp.StatusCode + "). " + Trim(body);

            var saved = ResolveSavedMarkdown(filePath, body, watchDir);
            if (saved is not null)
                return "Saved " + saved;
            return "Queued in DropConvert: " + name;
        }
        catch (Exception ex)
        {
            return "DropConvert upload failed: " + ex.Message;
        }
    }

    public async Task<string?> DropToWatchFolderAsync(string filePath, string? watchDir, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !IoFile.Exists(filePath))
            return null;
        watchDir ??= DefaultWatchFolder();
        if (!IoDirectory.Exists(watchDir))
            return null;
        try
        {
            var fileName = IoPath.GetFileName(filePath);
            var tmp = IoPath.Combine(watchDir, "." + Guid.NewGuid().ToString("N") + ".tmp");
            await IoFile.WriteAllBytesAsync(tmp, await IoFile.ReadAllBytesAsync(filePath, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            var dest = IoPath.Combine(watchDir, fileName);
            if (IoFile.Exists(dest))
            {
                var stem = IoPath.GetFileNameWithoutExtension(fileName);
                var ext = IoPath.GetExtension(fileName);
                var n = 2;
                while (IoFile.Exists(dest))
                {
                    dest = IoPath.Combine(watchDir, stem + " (" + n + ")" + ext);
                    n++;
                }
            }
            IoFile.Move(tmp, dest);
            return "Dropped into DropConvert folder: " + IoPath.GetFileName(dest);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("watch-folder drop failed: " + ex.Message);
            return null;
        }
    }

    string? ResolveSavedMarkdown(string sourcePath, string body, string? watchDir)
    {
        watchDir ??= DefaultWatchFolder();
        var trimmed = body.Trim();
        if (trimmed.Length > 0 && trimmed[0] == '{')
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                var root = doc.RootElement;
                if (root.TryGetProperty("folder", out var folderEl) && root.TryGetProperty("md", out var mdEl))
                {
                    var folder = folderEl.GetString();
                    var md = mdEl.GetString();
                    if (!string.IsNullOrWhiteSpace(folder) && !string.IsNullOrWhiteSpace(md))
                    {
                        var watchMd = IoPath.Combine(watchDir, folder, md);
                        if (IoFile.Exists(watchMd))
                            return watchMd;
                    }
                }
                foreach (var key in new[] { "path", "output", "saved", "file" })
                {
                    if (!root.TryGetProperty(key, out var el))
                        continue;
                    var value = el.GetString();
                    if (!string.IsNullOrWhiteSpace(value) && IoFile.Exists(value))
                        return value;
                }
                if (root.TryGetProperty("markdown", out var mdText) && mdText.ValueKind == JsonValueKind.String)
                {
                    var text = mdText.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                        return WriteMarkdownBesideSource(sourcePath, text);
                }
            }
            catch (JsonException)
            {
                // fall through to plain-text heuristics
            }
        }

        if (trimmed.Length > 20 && !trimmed.StartsWith('{') && !trimmed.StartsWith('[') && trimmed.Contains('\n'))
            return WriteMarkdownBesideSource(sourcePath, body);

        return TrySavedPath(body);
    }

    static string WriteMarkdownBesideSource(string filePath, string markdown)
    {
        var dir = IoPath.GetDirectoryName(filePath) ?? IoPath.GetTempPath();
        var stem = IoPath.GetFileNameWithoutExtension(filePath);
        var dest = IoPath.Combine(dir, stem + ".md");
        var n = 2;
        while (IoFile.Exists(dest))
        {
            dest = IoPath.Combine(dir, stem + " (" + n + ").md");
            n++;
        }
        IoFile.WriteAllText(dest, markdown);
        return dest;
    }

    static string? TrySavedPath(string body)
    {
        var trimmed = body.Trim();
        if (trimmed.Length == 0 || trimmed[0] != '{')
            return null;
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            foreach (var key in new[] { "path", "file", "output", "saved" })
            {
                if (!doc.RootElement.TryGetProperty(key, out var el))
                    continue;
                var value = el.GetString();
                if (!string.IsNullOrWhiteSpace(value) && IoFile.Exists(value))
                    return value;
            }
        }
        catch (JsonException)
        {
            return null;
        }
        return null;
    }

    void AddToken(HttpRequestMessage req)
    {
        var path = _tokenFile;
        if (string.IsNullOrWhiteSpace(path))
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            path = IoPath.Combine(local, "DropConvert", "api-token.txt");
        }
        if (!IoFile.Exists(path))
            return;
        var token = IoFile.ReadAllText(path).Trim();
        if (token.Length == 0)
            return;
        req.Headers.TryAddWithoutValidation("X-DropConvert-Token", token);
    }

    static HttpClient NewHttp(TimeSpan timeout) => new() { Timeout = timeout };

    static string FormatAirGptPrompts(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("prompts", out var arr))
                return json;
            var sb = new StringBuilder();
            foreach (var p in arr.EnumerateArray())
            {
                var title = p.TryGetProperty("title", out var t) ? t.GetString() : "prompt";
                var text = p.TryGetProperty("text", out var x) ? x.GetString() : "";
                sb.Append("## ").AppendLine(title);
                sb.AppendLine(text);
                sb.AppendLine();
            }
            var rendered = sb.ToString().Trim();
            return rendered.Length == 0 ? json : rendered;
        }
        catch (JsonException)
        {
            return json;
        }
    }

    static string Trim(string text)
    {
        text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= 180 ? text : text[..180];
    }
}