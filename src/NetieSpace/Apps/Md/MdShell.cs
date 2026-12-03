using System.IO;
using System.Net;
using System.Security.Cryptography;

namespace NetieSpace.Apps.Md;

/// <summary>
/// The HTML page around a rendered document: an escaped title, a content security policy that allows
/// no script but the page's own (by nonce), no network and pictures only from the document host, and
/// the stylesheet. Pure string work.
/// </summary>
public static class MdShell
{
    /// <summary>Navigation and request rules for the host (WebView2 reads these).</summary>
    public static bool IsAllowedRequest(string uri) =>
        uri.StartsWith(MdPictures.HostOrigin, StringComparison.OrdinalIgnoreCase)
        || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
        || string.Equals(uri, "about:blank", StringComparison.OrdinalIgnoreCase);

    public static string NewNonce() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string Csp(string nonce) =>
        "default-src 'none'; " +
        "img-src " + MdPictures.HostOrigin + " data:; " +
        "style-src 'unsafe-inline'; " +
        $"script-src 'nonce-{nonce}'; " +
        "base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    public static string Page(string title, string bodyHtml, string nonce) =>
        $"<!doctype html>\n<html lang=\"en\" class=\"{NetieSpace.Helpers.NetieTheme.HtmlClass}\"><head><meta charset=\"utf-8\">" +
        $"<meta http-equiv=\"Content-Security-Policy\" content=\"{Csp(nonce)}\">" +
        "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">" +
        $"<title>{WebUtility.HtmlEncode(title)}</title>" +
        $"<style>{Css}</style></head><body><main class=\"md\">{bodyHtml}</main>" +
        $"<script nonce=\"{nonce}\">{Script}</script></body></html>";

    /// <summary>A short page for a file that cannot be shown (too large, unreadable). The text is escaped.</summary>
    public static string Notice(string title, string message, string nonce) =>
        Page(title, $"<p class=\"md-notice\">{WebUtility.HtmlEncode(message)}</p>", nonce);

    /// <summary>Clicks never navigate the page: anchors scroll, everything else goes to the host.</summary>
    public const string Script =
        "document.addEventListener('click',function(e){var a=e.target.closest&&e.target.closest('a');if(!a)return;" +
        "e.preventDefault();var h=a.getAttribute('href');if(!h)return;" +
        "if(h.charAt(0)==='#'){var id=h.slice(1),t=null;try{id=decodeURIComponent(id)}catch(x){}" +
        "t=document.getElementById(id);if(t)t.scrollIntoView();return}" +
        "if(window.chrome&&window.chrome.webview)window.chrome.webview.postMessage('link:'+h)});";

    /// <summary>The shared Netie look (Helpers/NetieTheme.cs): light or dark by the html class.</summary>
    public static readonly string Css =
        NetieSpace.Helpers.NetieTheme.Css +
        NetieSpace.Helpers.NetieTheme.ScrollbarCss +
        "html{-webkit-text-size-adjust:100%}" +
        "body{margin:0;background:var(--n-paper);color:var(--n-ink);font:15px/1.65 var(--n-font)}" +
        "::selection{background:var(--n-selection)}" +
        ".md{max-width:860px;margin:0 auto;padding:32px 40px 72px}" +
        NetieSpace.Helpers.NetieTheme.ProseCss(".md") +
        ".md a.md-blocked-link{color:var(--n-muted);text-decoration:none;cursor:default}" +
        ".md-pic{display:inline-block;border:1px dashed var(--n-line);border-radius:4px;padding:2px 8px;color:var(--n-muted);font-size:.9em}" +
        ".md-tag{font-size:.78em;text-transform:uppercase;letter-spacing:.04em;color:var(--n-muted)}" +
        ".md-notice{color:var(--n-muted);font-size:1.05em;padding:24px 0}";
}
