using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;

namespace NetieSpace.Apps.Bridge;

/// <summary>Outcome of one send to Netie. <see cref="Page"/> is where the person can open what was sent, or sign in.</summary>
public sealed record NetieSent(bool Ok, string Message, string? Page);

/// <summary>
/// Puts one file into the person's own Netie (the Crew app, personal or business): the same call its Files page makes
/// (<c>POST /crew/docs/files?filename=</c>). Netie may run on this PC or on a server of theirs, so the address is a
/// setting (<c>Netie:Url</c>). Plain http is accepted for this PC only. One attempt, no redirect followed.
/// </summary>
public sealed class NetieDrop : IDisposable
{
    public const string DefaultUrl = "http://127.0.0.1:8020";
    public const string UrlKey = "Netie:Url";
    public const string UrlEnvName = "NETIE_URL";
    public const long MaxBytes = 30L * 1024 * 1024; // docs_files.MAX_FILE in Cortex

    private readonly HttpClient _http;

    public Uri BaseUri { get; }

    /// <summary>False means the file leaves this PC, so the host asks first and names the server.</summary>
    public bool IsThisPc => IsLoopback(BaseUri);

    public NetieDrop(string baseUrl, HttpMessageHandler? handler = null)
    {
        if (!TryParse(baseUrl, out var uri, out var error))
            throw new ArgumentException(error, nameof(baseUrl));
        BaseUri = uri;
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(6),
        })
        { Timeout = TimeSpan.FromMinutes(3) };
    }

    /// <summary>The saved address, then the environment, then this PC.</summary>
    public static string Resolve(string? saved, string? env) =>
        !string.IsNullOrWhiteSpace(saved) ? saved.Trim() : !string.IsNullOrWhiteSpace(env) ? env.Trim() : DefaultUrl;

    public static bool TryParse(string? text, out Uri uri, out string error)
    {
        uri = null!;
        error = "";
        var s = (text ?? "").Trim();
        if (s.Length > 0 && !s.Contains("://", StringComparison.Ordinal))
            s = "https://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var got) || got.Host.Length == 0 || got.Scheme is not ("http" or "https"))
        {
            error = "That is not a web address.";
            return false;
        }
        if (got.UserInfo.Length > 0)
        {
            error = "Leave the name and password out of the address.";
            return false;
        }
        if (got.Scheme == "http" && !IsLoopback(got))
        {
            error = "Use https for a server. Plain http is only for this PC.";
            return false;
        }
        uri = new Uri(got.GetLeftPart(UriPartial.Authority) + "/"); // a pasted page link is fine: only the server is kept
        return true;
    }

    private static bool IsLoopback(Uri uri) =>
        uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));

    public string FilesPage => BaseUri + "app#/docs/files";

    public async Task<NetieSent> SendAsync(string path, CancellationToken ct = default)
    {
        var name = IoPath.GetFileName(path);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
                return new(false, "File is not on disk.", null);
            if (info.Length == 0)
                return new(false, "This file is empty.", null);
            if (info.Length > MaxBytes)
                return new(false, $"Too big for Netie. The limit is {MaxBytes / 1048576} MB.", null);

            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 81920, useAsync: true);
            using var body = new StreamContent(file);
            body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            using var answer = await _http.PostAsync(new Uri(BaseUri, "crew/docs/files?filename=" + Uri.EscapeDataString(name)), body, ct).ConfigureAwait(false);
            var text = await answer.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (answer.IsSuccessStatusCode)
            {
                var (id, again) = ReadId(text);
                if (id is null)
                    return new(false, $"{BaseUri.Authority} answered, but it is not Netie.", null);
                return new(true, again ? $"{name} was already in Netie." : $"{name} is in Netie.", BaseUri + "app#/docs/file/" + Uri.EscapeDataString(id));
            }
            return answer.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new(false, "Netie wants you to sign in. Add the file on its Files page.", FilesPage),
                HttpStatusCode.Forbidden => new(false, "This Netie does not let you add files.", FilesPage),
                HttpStatusCode.NotFound => new(false, $"{BaseUri.Authority} has no Netie Files page.", null),
                _ => new(false, $"Netie did not take the file ({(int)answer.StatusCode}). {Detail(text)}".Trim(), null),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Before the overall limit only the connect limit can have passed: the server is off and nothing was sent.
            return clock.Elapsed < _http.Timeout
                ? new(false, $"Netie does not answer at {BaseUri.Authority}.", null)
                : new(false, "Netie took too long to answer. The file may or may not be there.", FilesPage);
        }
        catch (HttpRequestException ex)
        {
            return new(false, ex.InnerException is SocketException ? $"Netie does not answer at {BaseUri.Authority}." : $"Could not reach Netie at {BaseUri.Authority}.", null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(false, "The file could not be read.", null);
        }
    }

    private static (string? Id, bool Again) ReadId(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                ? (id.GetString(), root.TryGetProperty("again", out var a) && a.ValueKind == JsonValueKind.True)
                : (null, false);
        }
        catch (JsonException)
        {
            return (null, false);
        }
    }

    private static string Detail(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var d = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("detail", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            return d.Length <= 160 ? d : d[..160];
        }
        catch (JsonException)
        {
            return "";
        }
    }

    public void Dispose() => _http.Dispose();
}
