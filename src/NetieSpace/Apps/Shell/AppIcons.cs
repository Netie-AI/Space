using System.IO;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NetieSpace.Apps.Tools;
using NetieSpace.Helpers;

namespace NetieSpace.Apps.Shell;

/// <summary>App badges (window, taskbar, Start menu) drawn from the brand, so no icon files ship in the repo.</summary>
public static class AppIcons
{
    public static FrameworkElement Badge(AppBrand brand, double size)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.26),
            Background = brand.BadgeBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = brand.Glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = size * 0.54,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    public static BitmapSource Render(AppBrand brand, int px)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var inset = px * 0.04;
            var rect = new Rect(inset, inset, px - inset * 2, px - inset * 2);
            var radius = px * 0.24;
            dc.DrawRoundedRectangle(brand.BadgeBrush, null, rect, radius, radius);
            var glyph = new FormattedText(
                brand.Glyph,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                px * 0.56,
                Brushes.White,
                1.0);
            dc.DrawText(glyph, new Point((px - glyph.Width) / 2, (px - glyph.Height) / 2));
        }
        var bitmap = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public static ImageSource WindowIcon(AppBrand brand) => Render(brand, 256);

    /// <summary>Writes a multi-size .ico (PNG entries) for shortcuts and returns its path.</summary>
    public static string WriteIco(AppBrand brand, string directory)
    {
        IoDirectory.CreateDirectory(directory);
        var path = IoPath.Combine(directory, $"{brand.Aumid}.ico");
        var sizes = new[] { 16, 24, 32, 48, 64, 256 };
        var pngs = sizes.Select(s =>
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Render(brand, s)));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }).ToList();

        using var fs = IoFile.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0);
        w.Write((short)1);
        w.Write((short)sizes.Length);
        var offset = 6 + 16 * sizes.Length;
        for (var i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((short)1);
            w.Write((short)32);
            w.Write(pngs[i].Length);
            w.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var png in pngs)
            w.Write(png);
        return path;
    }
}

/// <summary>Per-app recent files (local JSON, existing files only).</summary>
public sealed class RecentFiles
{
    private static string PathFor(NetieApp app) =>
        IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetieSpace", "apps", $"recent-{app.ToString().ToLowerInvariant()}.json");

    public IReadOnlyList<string> Get(NetieApp app)
    {
        try
        {
            var file = PathFor(app);
            if (!IoFile.Exists(file))
                return Array.Empty<string>();
            var items = JsonSerializer.Deserialize<List<string>>(IoFile.ReadAllText(file)) ?? new List<string>();
            return items.Where(IoFile.Exists).ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public void Add(NetieApp app, string path)
    {
        try
        {
            var items = Get(app).Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).ToList();
            items.Insert(0, path);
            var file = PathFor(app);
            IoDirectory.CreateDirectory(IoPath.GetDirectoryName(file)!);
            IoFile.WriteAllText(file, JsonSerializer.Serialize(items.Take(12).ToList()));
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Recent files: {ex.Message}");
        }
    }
}

public static class AppTheme
{
    public static ResourceDictionary Load() =>
        new() { Source = new Uri("/NetieSpace;component/Apps/Shell/AppTheme.xaml", UriKind.Relative) };
}
