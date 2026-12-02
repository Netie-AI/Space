using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace NetieSpace.Services;

/// <summary>
/// Local DropConvert (and, if that port is AirGPT, the AirGPT prompt view).
/// Loopback only. Never throws for a down server. No WPF types.
/// </summary>
public sealed class DropConvertClient
{
    public const string DefaultBaseUrl = "http://127.0.0.1:8765";
    public const string UrlEnvName = "NETIE_DROPCONVERT_URL";
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromMilliseconds(1200);

    public string BaseUrl { get; }
    readonly string? _tokenFile;

    public DropConvertClient(string? baseUrl = null, string? tokenFile = null)
    {
        var raw = baseUrl;
        if (string.IsNullOrWhiteSpace(raw))
            raw = Environment.GetEnvironmentVariable(UrlEnvName);
        if (string.IsNullOrWhiteSpace(raw))
            raw = DefaultBaseUrl;
        raw = raw.Trim().TrimEnd('/');
        if (!IsLoopback(raw))
            throw new ArgumentException("DropConvert URL must be 127.0.0.1 or localhost.");
        BaseUrl = raw;
        _tokenFile = tokenFile;
    }

    public static bool IsLoopback(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (uri.Scheme != "http" && uri.Scheme != "https")
            return false;
        return uri.Host is "127.0.0.1" or "localhost" or "::1";
    }

    public async Task<string> ProbeKindAsync(CancellationToken ct = default)
    {
        try
        {
            using var http = NewHttp(ProbeTimeout);
            using var resp = await http.GetAsync(BaseUrl + "/api/health", ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return "down";
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("service", out var svc)
                && string.Equals(svc.GetString(), "airgpt", StringComparison.OrdinalIgnoreCase))
                return "airgpt";
            if (doc.RootElement.TryGetProperty("uptime_s", out _))
                return "dropconvert";
            return "unknown";
        }
        catch (Exception)
        {
            return "down";
        }
    }

    /// <summary>
    /// AirGPT system prompt when :8765 is AirGPT.
    /// The DropConvert AirGPT prompt file when :8765 is DropConvert.
    /// </summary>
    public async Task<string> ReadPromptAsync(CancellationToken ct = default)
    {
        var kind = await ProbeKindAsync(ct).ConfigureAwait(false);
        if (kind == "down")
            return $"Nothing is answering at {BaseUrl}. Start AirGPT or DropConvert, then try again.";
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

    /// <summary>
    /// md uses the DropConvert library. Any other target uses Space export-as via DropConvert.
    /// The saved file is written next to the source.
    /// </summary>
    public async Task<string> ExportFileAsync(string filePath, string target, CancellationToken ct = default)
    {
        target = (target ?? "md").Trim().TrimStart('.').ToLowerInvariant();
        if (target is "" or "md" or "markdown")
            return await ConvertFileAsync(filePath, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(filePath) || !IoFile.Exists(filePath))
            return "File is not on disk.";
        var kind = await ProbeKindAsync(ct).ConfigureAwait(false);
        if (kind == "down")
            return $"DropConvert is not running at {BaseUrl}.";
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

    /// <summary>Queue the file as Markdown in the DropConvert library.</summary>
    public async Task<string> ConvertFileAsync(string filePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !IoFile.Exists(filePath))
            return "File is not on disk.";
        var kind = await ProbeKindAsync(ct).ConfigureAwait(false);
        if (kind == "down")
            return $"DropConvert is not running at {BaseUrl}.";
        if (kind == "airgpt")
            return $"{BaseUrl} is AirGPT, so this PC's DropConvert API is on another port. Conversion stays in DropConvert.";
        if (kind != "dropconvert")
            return $"{BaseUrl} is not a DropConvert API.";
        try
        {
            var name = IoPath.GetFileName(filePath);
            var bytes = await IoFile.ReadAllBytesAsync(filePath, ct).ConfigureAwait(false);
            using var http = NewHttp(TimeSpan.FromSeconds(60));
            using var req = new HttpRequestMessage(
                HttpMethod.Post,
                BaseUrl + "/api/convert?name=" + Uri.EscapeDataString(name));
            req.Content = new ByteArrayContent(bytes);
            AddToken(req);
            using var resp = await http.SendAsync(req, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.Accepted || resp.IsSuccessStatusCode)
            {
                var saved = TrySavedPath(body);
                if (saved is not null)
                    return "Saved " + saved;
                var trimmed = body.Trim();
                if (trimmed.Length > 20 && !trimmed.StartsWith('{') && !trimmed.StartsWith('[') && trimmed.Contains('\n'))
                {
                    var dir = IoPath.GetDirectoryName(filePath) ?? IoPath.GetTempPath();
                    var dest = IoPath.Combine(dir, IoPath.GetFileNameWithoutExtension(filePath) + ".md");
                    var n = 2;
                    while (IoFile.Exists(dest))
                    {
                        dest = IoPath.Combine(dir, IoPath.GetFileNameWithoutExtension(filePath) + " (" + n + ").md");
                        n++;
                    }
                    await IoFile.WriteAllTextAsync(dest, body, ct).ConfigureAwait(false);
                    return "Saved " + dest;
                }
                return "Queued in DropConvert: " + name;
            }
            return "DropConvert refused the file (" + (int)resp.StatusCode + "). " + Trim(body);
        }
        catch (Exception ex)
        {
            return "DropConvert upload failed: " + ex.Message;
        }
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
