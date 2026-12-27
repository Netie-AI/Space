using System.Xml.Linq;
using NetieSpace.Helpers;
using NetieSpace.Models;

namespace NetieSpace.Tests;

/// <summary>
/// S50 wave 5 peek chrome: one header row, secondary actions in More, Fit never enlarges,
/// the summary goes to the chat panel and only when asked.
/// </summary>
public class PeekChromeTests
{
    private static string Repo(params string[] parts) =>
        Path.Combine(new[] { ProjectRoot.Find() }.Concat(parts).ToArray());

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument PreviewXaml() => XDocument.Load(Repo("src", "NetieSpace", "Views", "PreviewWindow.xaml"));

    private static XElement Named(XDocument doc, string name) =>
        doc.Descendants().First(e => e.Attribute(X + "Name")?.Value == name);

    private static bool Inside(XElement e, string ancestorName) =>
        e.Ancestors().Any(a => a.Attribute(X + "Name")?.Value == ancestorName);

    // ---- 1. header ----

    [Fact]
    public void Secondary_actions_exist_and_live_in_the_More_sheet()
    {
        var doc = PreviewXaml();
        foreach (var name in new[]
        {
            "SummaryToggleButton", "ContinueChatButton", "ProviderButton", "RemoveBgButton", "OcrImageButton",
            "CopyImageButton", "CompressImageButton", "RotateImageButton", "SendToComfyButton",
            "WindowsAiButton", "EditInAppButton", "PeekSendAirGptButton", "PeekSendNetieButton",
        })
        {
            var b = Named(doc, name);
            Assert.True(Inside(b, "PeekMorePanel"), $"{name} must be a row in the More sheet (moved, not removed)");
            Assert.False(Inside(b, "PeekHeaderRow"), $"{name} must not be in the header row");
        }
    }

    [Fact]
    public void Header_row_is_a_single_non_wrapping_row_with_the_primary_slot_and_icons()
    {
        var doc = PreviewXaml();
        var row = Named(doc, "PeekHeaderRow");
        Assert.Equal("StackPanel", row.Name.LocalName);
        Assert.DoesNotContain(row.Descendants(), e => e.Name.LocalName == "WrapPanel");

        foreach (var name in new[] { "PeekToMarkdownButton", "LookupClipButton", "ShareButton", "SetupHelpButton", "MoreButton", "CloseChromeButton" })
            Assert.True(Inside(Named(doc, name), "PeekHeaderRow"), name);
        foreach (var name in new[] { "OpenInAppButton", "EditModeButton", "TextEditButton" })
            Assert.True(Inside(Named(doc, name), "PeekPrimarySlot"), name);
    }

    [Fact]
    public void More_button_is_named_and_opens_a_popup_that_closes_on_any_click()
    {
        var doc = PreviewXaml();
        var more = Named(doc, "MoreButton");
        Assert.Equal("More", more.Attribute("AutomationProperties.Name")?.Value);
        var popup = Named(doc, "MorePopup");
        Assert.Equal("False", popup.Attribute("StaysOpen")?.Value);
        Assert.NotNull(popup.Descendants().FirstOrDefault(e => e.Attribute("ButtonBase.Click") is not null));
    }

    [Fact]
    public void Zoom_controls_sit_in_the_title_row_and_the_toolbar_row_holds_only_find_and_page()
    {
        // 2026-12-01 (founder: "the top panel too thick"): zoom moved into the one title row, so the second
        // toolbar row under it takes no height. It was "zoom on the right of a content toolbar" (S50 wave 5).
        var doc = PreviewXaml();
        foreach (var name in new[] { "ZoomOutButton", "ZoomLabel", "ZoomInButton", "ZoomFitButton" })
        {
            var e = Named(doc, name);
            Assert.True(Inside(e, "PeekHeaderRow"), name);
            Assert.False(Inside(e, "PeekToolbar"), name);
        }
        // Wave 6 put Ctrl+F and the PDF page number in that row; it is collapsed unless one of them shows.
        var row = Named(doc, "PeekToolbar");
        Assert.Equal("Collapsed", row.Attribute("Visibility")?.Value);
        Assert.Equal(new[] { "PeekFindBar", "PeekPageText" },
            row.Elements().Single().Elements().Select(e => e.Attributes().First(a => a.Name.LocalName == "Name").Value));
    }

    [Fact]
    public void Edit_is_primary_only_without_an_Open_in_Netie_action()
    {
        Assert.False(PeekChromeRules.EditIsPrimary(openInAppShown: true));
        Assert.True(PeekChromeRules.EditIsPrimary(openInAppShown: false));
    }

    // ---- 2. tooltips ----

    [Fact]
    public void Drag_hint_is_not_a_static_tooltip_on_the_picture()
    {
        // A static ToolTip shows under a resting pointer when the window opens (seen in the desktop job).
        // The hint is assigned only after the pointer moves; the XAML keeps a short show duration.
        var img = Named(PreviewXaml(), "PreviewImage");
        Assert.Null(img.Attribute("ToolTip"));
        Assert.True(int.Parse(img.Attribute("ToolTipService.ShowDuration")!.Value) <= 4000);
    }

    [Fact]
    public void Window_withholds_tooltips_until_the_pointer_moves()
    {
        var cs = File.ReadAllText(Repo("src", "NetieSpace", "Views", "PreviewWindow.xaml.cs"));
        Assert.Contains("private const string ImageDragHint = \"Drag out to copy the file\";", cs);
        Assert.Contains("PreviewImage.ToolTip = ImageDragHint;", cs);
        Assert.Contains("PreviewImage.ToolTip = null;", cs);
        Assert.Contains("ToolTipService.SetIsEnabled(this, false);", cs);
        Assert.Contains("ResetTooltipGuard();", cs);
    }

    // ---- 3. summary ----

    [Theory]
    [InlineData(PreviewKind.Image, false)]
    [InlineData(PreviewKind.Video, false)]
    [InlineData(PreviewKind.Audio, false)]
    [InlineData(PreviewKind.Pdf, true)]
    [InlineData(PreviewKind.Office, true)]
    [InlineData(PreviewKind.Markdown, true)]
    [InlineData(PreviewKind.Text, true)]
    public void Auto_summary_leaves_pictures_and_clips_alone(PreviewKind kind, bool expected) =>
        Assert.Equal(expected, PeekChromeRules.SummaryByDefault(kind));

    [Fact]
    public void No_summary_strip_or_docked_summary_panel_is_left()
    {
        // Founder, 25 Dec 2026: the summary on top is useless and the second panel means nothing.
        var names = PreviewXaml().Descendants().Select(e => e.Attribute(X + "Name")?.Value ?? "").ToList();
        foreach (var gone in new[] { "PreviewSummaryHost", "SummaryText", "SummaryRail", "SummaryRailColumn", "SummaryRailText", "SummaryFloatChip", "SummaryDockButton" })
            Assert.DoesNotContain(gone, names);
    }

    [Fact]
    public void News_line_is_outside_the_strip_that_is_never_shown()
    {
        // "Converting..." and "Sent to AirGPT" were written into PeekActionStrip, which is always collapsed.
        var doc = PreviewXaml();
        foreach (var name in new[] { "PeekSayText", "PeekSayButton" })
        {
            var e = Named(doc, name);
            Assert.True(Inside(e, "PeekSayRow"), name);
            Assert.False(Inside(e, "PeekActionStrip"), name);
        }
    }

    [Fact]
    public void Body_columns_match_what_sits_in_them()
    {
        var doc = PreviewXaml();
        var body = Named(doc, "ContentWellBorder").Parent!;
        var columns = body.Elements().First(e => e.Name.LocalName == "Grid.ColumnDefinitions").Elements().Select(e => e.Attribute(X + "Name")?.Value).ToList();
        int At(string name) => int.Parse(Named(doc, name).Attribute("Grid.Column")!.Value);
        Assert.Equal(columns.IndexOf("DocLeftNavColumn"), At("DocLeftNav"));
        Assert.Null(columns[At("ContentWellBorder")]); // the one star column
        Assert.Equal(columns.IndexOf("PdfSpaceRailColumn"), At("PdfSpaceRail"));
        Assert.Equal(columns.IndexOf("ChatColumn"), At("ChatPanel"));
    }

    // ---- 4. Fit ----

    [Theory]
    [InlineData(1200, 800, 64, 64, 1.0)]     // small picture: 100%, never 684%
    [InlineData(1200, 800, 4000, 3000, 0.2667)]
    [InlineData(1200, 800, 1200, 800, 1.0)]
    [InlineData(0, 0, 64, 64, 0.05)]         // pane not laid out yet: floor, not a crash
    public void Fit_shrinks_large_pictures_and_never_enlarges_small_ones(
        double vw, double vh, double iw, double ih, double expected) =>
        Assert.Equal(expected, PeekChromeRules.FitZoom(vw, vh, iw, ih), 3);

    [Fact]
    public void Zoom_label_shows_the_real_rounded_zoom()
    {
        Assert.Equal("100%", PeekChromeRules.ZoomText(1.0));
        Assert.Equal("27%", PeekChromeRules.ZoomText(0.2667));
        Assert.Equal("400%", PeekChromeRules.ZoomText(4.0));
    }

    // ---- 5. video diagnostics ----

    [Fact]
    public void Video_open_logs_what_MediaElement_reports()
    {
        var cs = File.ReadAllText(Repo("src", "NetieSpace", "Views", "PreviewWindow.xaml.cs"));
        Assert.Contains("[video] ", cs);
        Assert.Contains("NaturalVideoWidth", cs);
        Assert.Contains("LogVideoProbe(\"MediaFailed\"", cs);
        Assert.Contains("LogVideoProbe(\"opened\")", cs);
        // The CI runner raised neither MediaOpened nor MediaFailed: the watchdog must not depend on them.
        Assert.Contains("LogVideoProbe(\"watchdog-2000ms\"", cs);
        // MediaElement opened 3.7 s after Play on the runner: the still frame must stand down when it does.
        Assert.Contains("still frame hidden", cs);
    }
}
