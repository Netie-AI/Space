using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Shell;

/// <summary>App home: open a file, recent files, and every tool grouped by category.</summary>
public sealed class HomeView : UserControl
{
    private readonly AppWindow _window;
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly StackPanel _stack = new() { Margin = new Thickness(28, 4, 28, 32) };
    private readonly Dictionary<string, FrameworkElement> _sections = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(ToolDefinition Tool, Button Card)> _cards = new();
    private readonly StackPanel _recentRow = new() { Orientation = Orientation.Horizontal };
    private readonly Border _hero;
    private readonly TextBlock _noResults;

    public HomeView(AppWindow window)
    {
        _window = window;
        Categories = window.Brand.Categories
            .Where(c => ToolCatalog.For(window.Brand.App).Any(t => t.Category == c))
            .ToList();

        _hero = BuildHero();
        _stack.Children.Add(_hero);

        foreach (var category in Categories)
        {
            var section = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
            section.Children.Add(new TextBlock
            {
                Text = category,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)window.Resources["AppText2"],
                Margin = new Thickness(2, 0, 0, 10)
            });
            var wrap = new WrapPanel();
            foreach (var tool in ToolCatalog.For(window.Brand.App).Where(t => t.Category == category))
            {
                var card = BuildCard(tool);
                _cards.Add((tool, card));
                wrap.Children.Add(card);
            }
            section.Children.Add(wrap);
            _sections[category] = section;
            _stack.Children.Add(section);
        }

        _noResults = new TextBlock
        {
            Text = "No tools found",
            Foreground = (Brush)window.Resources["AppMuted"],
            Margin = new Thickness(2, 28, 0, 0),
            Visibility = Visibility.Collapsed
        };
        _stack.Children.Add(_noResults);

        _scroll.Content = _stack;
        Content = _scroll;
    }

    public IReadOnlyList<string> Categories { get; }

    public void Refresh()
    {
        _recentRow.Children.Clear();
        foreach (var path in _window.Recent.Get(_window.Brand.App).Take(6))
            _recentRow.Children.Add(BuildRecentChip(path));
        _recentRow.Visibility = _recentRow.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var (tool, card) in _cards)
            ApplyAvailability(tool, card);
    }

    public void ScrollToTop() => _scroll.ScrollToTop();

    public void ScrollTo(string category)
    {
        if (!_sections.TryGetValue(category, out var section))
            return;
        var point = section.TransformToAncestor(_stack).Transform(new Point(0, 0));
        _scroll.ScrollToVerticalOffset(Math.Max(0, point.Y - 8));
    }

    public void Filter(string text)
    {
        var q = (text ?? "").Trim();
        var any = false;
        foreach (var (tool, card) in _cards)
        {
            var hit = q.Length == 0 ||
                      tool.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                      tool.Summary.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                      tool.Category.Contains(q, StringComparison.OrdinalIgnoreCase);
            card.Visibility = hit ? Visibility.Visible : Visibility.Collapsed;
            any |= hit;
        }
        foreach (var (category, section) in _sections)
        {
            var visible = _cards.Any(c => c.Tool.Category == category && c.Card.Visibility == Visibility.Visible);
            section.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
        _hero.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        // Only a search miss says so. An app with no tools yet stays quiet.
        _noResults.Visibility = !any && q.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Border BuildHero()
    {
        var brand = _window.Brand;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        var open = new Button
        {
            Style = (Style)_window.Resources["PrimaryButton"],
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(18, 10, 20, 10),
            Content = IconLabel(Glyphs.FolderOpen, brand.OpenLabel, Brushes.White)
        };
        open.Click += (_, _) =>
        {
            var editor = ToolCatalog.For(brand.App).FirstOrDefault(t => t.IsEditor);
            var files = _window.PickFiles(brand.OpenExtensions, multi: false);
            if (files.Count == 0)
                return;
            if (editor is not null)
                _window.OpenEditor(editor, files[0]);
            else
                _window.OpenPath(files[0]);
        };
        grid.Children.Add(open);

        var recentScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(18, 0, 0, 0),
            Content = _recentRow
        };
        Grid.SetColumn(recentScroll, 1);
        grid.Children.Add(recentScroll);

        return new Border
        {
            Background = (Brush)_window.Resources["AppSurface"],
            BorderBrush = (Brush)_window.Resources["AppBorder"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18),
            Child = grid
        };
    }

    private UIElement BuildRecentChip(string path)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = _window.Brand.App switch
            {
                NetieApp.Pdf => Glyphs.Document,
                NetieApp.Image => Glyphs.Photo,
                _ => Glyphs.Film
            },
            FontFamily = (FontFamily)_window.Resources["IconFont"],
            FontSize = 14,
            Foreground = (Brush)_window.Resources["Accent"],
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(new TextBlock
        {
            Text = IoPath.GetFileName(path),
            MaxWidth = 180,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        var chip = new Button
        {
            Style = (Style)_window.Resources["SecondaryButton"],
            Content = row,
            Margin = new Thickness(0, 0, 8, 0),
            Padding = new Thickness(12, 8, 14, 8),
            ToolTip = path
        };
        chip.Click += (_, _) => _window.OpenPath(path);
        return chip;
    }

    private Button BuildCard(ToolDefinition tool)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());

        var badge = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(10),
            Background = (Brush)_window.Resources["AccentTint"],
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = tool.Glyph,
                FontFamily = (FontFamily)_window.Resources["IconFont"],
                FontSize = 19,
                Foreground = (Brush)_window.Resources["Accent"],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        grid.Children.Add(badge);

        var name = new TextBlock
        {
            Text = tool.Name,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        Grid.SetRow(name, 1);
        grid.Children.Add(name);

        var card = new Button
        {
            Style = (Style)_window.Resources["ToolCard"],
            Content = grid,
            ToolTip = string.IsNullOrWhiteSpace(tool.Summary) ? null : tool.Summary,
            Tag = badge
        };
        card.Click += (_, _) => _window.ShowTool(tool);
        return card;
    }

    private void ApplyAvailability(ToolDefinition tool, Button card)
    {
        var availability = ToolRunner.SafeAvailability(tool);
        card.Opacity = availability.Ok ? 1 : 0.55;
        if (card.Tag is Border badge)
            badge.Background = (Brush)_window.Resources[availability.Ok ? "AccentTint" : "AppHover"];
        card.ToolTip = availability.Ok
            ? (string.IsNullOrWhiteSpace(tool.Summary) ? null : tool.Summary)
            : availability.Reason;
    }

    private StackPanel IconLabel(string glyph, string label, Brush foreground)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = glyph,
            FontFamily = (FontFamily)_window.Resources["IconFont"],
            FontSize = 15,
            Foreground = foreground,
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = foreground,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
            Margin = new Thickness(9, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        return row;
    }
}
