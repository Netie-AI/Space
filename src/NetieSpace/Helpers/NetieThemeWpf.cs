using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace NetieSpace.Helpers;

/// <summary>
/// Merged first into App.xaml, so every Netie key exists before any App.xaml style or template loads
/// (a template that meets a key added later in code reads it as unset).
/// </summary>
public sealed class NetieThemeDictionary : ResourceDictionary
{
    public NetieThemeDictionary() => NetieThemeWpf.Install(this);
}

/// <summary>
/// Puts <see cref="NetieTheme"/> into WPF and WebView2. <see cref="Install"/> runs once at startup, before
/// any window or view loads, so every StaticResource below reads this process's palette.
/// </summary>
public static class NetieThemeWpf
{
    private static bool _installed;

    /// <summary>
    /// Picks the palette (NETIE_THEME in the environment, then the saved preference, then Windows) and
    /// writes every Netie, peek and app-shell brush into <paramref name="res"/>.
    /// </summary>
    public static void Install(ResourceDictionary res)
    {
        var choice = Environment.GetEnvironmentVariable(NetieTheme.ChoiceKey);
        if (string.IsNullOrWhiteSpace(choice))
        {
            try { choice = UserPrefs.Read(NetieTheme.ChoiceKey); } catch { choice = null; }
        }
        NetieTheme.Use(NetieTheme.Resolve(choice, NetieTheme.SystemPrefersLight()));
        var p = NetieTheme.Current;

        foreach (var (name, hex) in NetieTheme.Colours(p))
            Put(res, "Netie" + Pascal(name), hex);
        Put(res, "NetieGlassTop", p.GlassTop);
        Put(res, "NetieGlassMid", p.GlassMid);
        Put(res, "NetieGlassBottom", p.GlassBottom);
        Put(res, "NetieFloat", p.Float);
        Put(res, "NetieFloatLine", p.FloatLine);

        // See-through veils: the dark theme's white at alpha AA becomes black at about half that on light.
        for (var a = 0; a <= 0xFF; a++)
        {
            var key = "NetieVeil" + a.ToString("X2");
            Put(res, key, p.Dark ? $"#{a:X2}FFFFFF" : $"#{(int)Math.Round(a * 0.55):X2}000000");
        }

        // The peek window's original names (App.xaml).
        Put(res, "GlassFill", p.GlassFill);
        Put(res, "GlassBorder", p.GlassBorder);
        Put(res, "GlassHighlight", p.GlassHighlight);
        Put(res, "ContentWellBrush", p.ContentWell);
        Put(res, "BgBrush", p.Paper);
        Put(res, "PanelBrush", p.Sidebar);
        Put(res, "SurfaceBrush", p.Surface);
        Put(res, "BorderBrush", p.Line);
        Put(res, "AccentBrush", p.Accent);
        Put(res, "Accent2Brush", p.Dark ? p.PrimaryHover : p.Primary);
        Put(res, "TextBrush", p.Ink);
        Put(res, "MutedBrush", p.Muted);
        res[SystemColors.WindowBrushKey] = Brush(p.Sidebar);

        // The app shell's names (AppTheme.xaml reads these from Application.Resources).
        Put(res, "ShellPaper", p.Paper);
        Put(res, "ShellSidebar", p.Sidebar);
        Put(res, "ShellInk", p.Ink);
        Put(res, "ShellMuted", p.Muted);
        Put(res, "ShellLine", p.Line);
        Put(res, "ShellHover", p.Hover);
        Put(res, "ShellPress", p.Press);
        Put(res, "ShellDanger", p.Danger);
        Put(res, "ShellThumb", p.Thumb);
        Put(res, "ShellThumbHover", p.ThumbHover);
        _installed = true;
    }

    /// <summary>True once <see cref="Install"/> has run in this process.</summary>
    public static bool Installed => _installed;

    /// <summary>
    /// Gives a WebView2 this process's theme: prefers-color-scheme follows it, and every page it loads gets
    /// the --n-* custom properties before its own styles run.
    /// </summary>
    public static async Task ApplyAsync(CoreWebView2 core)
    {
        try
        {
            core.Profile.PreferredColorScheme = NetieTheme.IsDark
                ? CoreWebView2PreferredColorScheme.Dark
                : CoreWebView2PreferredColorScheme.Light;
        }
        catch (Exception ex)
        {
            AppLogger.Warn("[theme] colour scheme not set: " + ex.Message);
        }
        try
        {
            var css = JsonSerializer.Serialize(NetieTheme.Css);
            await core.AddScriptToExecuteOnDocumentCreatedAsync(
                "(function(){try{var s=new CSSStyleSheet();s.replaceSync(" + css + ");" +
                "document.adoptedStyleSheets=document.adoptedStyleSheets.concat([s]);}catch(e){}})();");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("[theme] page colours not injected: " + ex.Message);
        }
    }

    /// <summary>
    /// The standard title bar takes the paper colour, ink text and a hairline border, so the window reads as one
    /// flat sheet; dark caption buttons on the dark theme. Windows 10 ignores the colour attributes and keeps
    /// its own bar.
    /// </summary>
    public static void ApplyTitleBar(Window window)
    {
        var p = NetieTheme.Current;
        void Set()
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            if (p.Dark)
            {
                var on = 1;
                // DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 20H1 and later).
                _ = DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int));
            }
            // DWMWA_BORDER_COLOR, DWMWA_CAPTION_COLOR, DWMWA_TEXT_COLOR (Windows 11), as COLORREF 0x00BBGGRR.
            var border = ColorRef(p.Line);
            var caption = ColorRef(p.Paper);
            var text = ColorRef(p.Ink);
            _ = DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
            _ = DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
            _ = DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
        }
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
            Set();
        else
            window.SourceInitialized += (_, _) => Set();
    }

    /// <summary>An opaque System.Drawing colour (WebView2's DefaultBackgroundColor) from #RRGGBB.</summary>
    public static System.Drawing.Color DrawingColor(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        return System.Drawing.Color.FromArgb(255, c.R, c.G, c.B);
    }

    /// <summary>#RRGGBB (or #AARRGGBB, alpha ignored) as a Win32 COLORREF, 0x00BBGGRR.</summary>
    public static int ColorRef(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        return c.R | (c.G << 8) | (c.B << 16);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static void Put(ResourceDictionary res, string key, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        res[key + "Color"] = color;
        res[key] = Brush(hex);
    }

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static string Pascal(string name) =>
        string.Concat(name.Split('-').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
}
