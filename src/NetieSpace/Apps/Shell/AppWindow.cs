using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using NetieSpace.Apps.Tools;
using NetieSpace.Helpers;

namespace NetieSpace.Apps.Shell;

/// <summary>
/// One independent app of the Netie family (PDF, Image or Video): its own window, home, tools and identity.
/// </summary>
public sealed class AppWindow : Window
{
    private readonly AppBrand _brand;
    private readonly StackPanel _nav = new();
    private readonly ContentControl _host = new();
    private readonly TextBlock _title = new();
    private readonly Button _back;
    private readonly TextBox _search = new();
    private readonly Grid _searchBox = new();
    private HomeView? _home;

    public AppWindow(NetieApp app)
    {
        _brand = AppBrand.For(app);
        Resources.MergedDictionaries.Add(AppTheme.Load());
        Resources["Accent"] = _brand.AccentBrush;
        Resources["AccentDark"] = _brand.AccentDarkBrush;
        Resources["AccentTint"] = _brand.AccentTintBrush;

        Title = _brand.Name;
        Width = 1280;
        Height = 820;
        MinWidth = 980;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = (Brush)Resources["AppBg"];
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Icon = AppIcons.WindowIcon(_brand);

        _back = IconButton(Glyphs.Back, "Back");
        _back.Click += (_, _) => ShowHome();
        Content = BuildLayout();

        AllowDrop = true;
        Drop += OnDropFiles;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _host.Content is ToolView)
            {
                ShowHome();
                e.Handled = true;
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _search.Focus();
                e.Handled = true;
            }
        };

        SourceInitialized += (_, _) => AppShortcuts.ApplyWindowIdentity(this, _brand);
        ShowHome();
    }

    public AppBrand Brand => _brand;

    public RecentFiles Recent { get; } = new();

    private UIElement BuildLayout()
    {
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) });
        root.ColumnDefinitions.Add(new ColumnDefinition());

        // Sidebar
        var sidebar = new Border
        {
            Background = (Brush)Resources["AppSurface"],
            BorderBrush = (Brush)Resources["AppBorder"],
            BorderThickness = new Thickness(0, 0, 1, 0)
        };
        var side = new DockPanel { LastChildFill = true };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 18, 18, 18) };
        header.Children.Add(AppIcons.Badge(_brand, 34));
        header.Children.Add(new TextBlock
        {
            Text = _brand.Name,
            FontFamily = (FontFamily)Resources["UiDisplayFont"],
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        });
        DockPanel.SetDock(header, Dock.Top);
        side.Children.Add(header);

        var switcher = BuildAppSwitcher();
        DockPanel.SetDock(switcher, Dock.Bottom);
        side.Children.Add(switcher);

        _nav.Margin = new Thickness(12, 0, 12, 12);
        side.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _nav
        });
        sidebar.Child = side;
        root.Children.Add(sidebar);

        // Main column
        var main = new Grid();
        Grid.SetColumn(main, 1);
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
        main.RowDefinitions.Add(new RowDefinition());

        var top = new Grid { Margin = new Thickness(28, 0, 28, 0) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _back.VerticalAlignment = VerticalAlignment.Center;
        _back.Margin = new Thickness(-8, 0, 6, 0);
        top.Children.Add(_back);

        _title.FontFamily = (FontFamily)Resources["UiDisplayFont"];
        _title.FontSize = 20;
        _title.FontWeight = FontWeights.SemiBold;
        _title.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_title, 1);
        top.Children.Add(_title);

        BuildSearchBox();
        Grid.SetColumn(_searchBox, 2);
        top.Children.Add(_searchBox);
        main.Children.Add(top);

        Grid.SetRow(_host, 1);
        main.Children.Add(_host);
        root.Children.Add(main);
        return root;
    }

    private void BuildSearchBox()
    {
        _searchBox.Width = 300;
        _searchBox.VerticalAlignment = VerticalAlignment.Center;
        _search.Padding = new Thickness(32, 7, 8, 7);
        _search.TextChanged += (_, _) => _home?.Filter(_search.Text);
        _searchBox.Children.Add(_search);
        _searchBox.Children.Add(new TextBlock
        {
            Text = Glyphs.Search,
            FontFamily = (FontFamily)Resources["IconFont"],
            FontSize = 13,
            Foreground = (Brush)Resources["AppMuted"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(11, 0, 0, 0),
            IsHitTestVisible = false
        });
        var hint = new TextBlock
        {
            Text = "Search tools",
            Foreground = (Brush)Resources["AppMuted"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(33, 0, 0, 0),
            IsHitTestVisible = false
        };
        _search.TextChanged += (_, _) => hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _searchBox.Children.Add(hint);
    }

    private UIElement BuildAppSwitcher()
    {
        var panel = new StackPanel { Margin = new Thickness(12, 8, 12, 14) };
        panel.Children.Add(new Border
        {
            Height = 1,
            Background = (Brush)Resources["AppBorder"],
            Margin = new Thickness(4, 0, 4, 10)
        });
        foreach (var brand in AppBrand.All)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(AppIcons.Badge(brand, 22));
            row.Children.Add(new TextBlock
            {
                Text = brand.Name,
                FontSize = 13,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = brand.App == _brand.App ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = (Brush)Resources[brand.App == _brand.App ? "AppText" : "AppText2"]
            });
            var button = new Button
            {
                Content = row,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 1, 0, 1),
                Tag = brand.App
            };
            if (brand.App == _brand.App)
            {
                button.IsHitTestVisible = false;
            }
            else
            {
                var target = brand.App;
                button.Click += (_, _) => AppHost.LaunchApp(target);
            }
            panel.Children.Add(button);
        }
        return panel;
    }

    private void BuildNav(IReadOnlyList<string> categories)
    {
        _nav.Children.Clear();
        var home = NavItem(Glyphs.Home, "Home");
        home.IsChecked = true;
        home.Checked += (_, _) => _home?.ScrollToTop();
        _nav.Children.Add(home);

        _nav.Children.Add(new TextBlock
        {
            Text = "Tools",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Resources["AppMuted"],
            Margin = new Thickness(10, 16, 0, 6)
        });

        foreach (var category in categories)
        {
            var item = NavItem(CategoryGlyph(category), category);
            var name = category;
            item.Checked += (_, _) => _home?.ScrollTo(name);
            _nav.Children.Add(item);
        }
    }

    private RadioButton NavItem(string glyph, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = glyph,
            FontFamily = (FontFamily)Resources["IconFont"],
            FontSize = 14,
            Width = 22,
            VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
        foreach (TextBlock t in row.Children)
            t.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1) });
        return new RadioButton
        {
            Style = (Style)Resources["NavItem"],
            GroupName = "nav",
            Content = row
        };
    }

    public static string CategoryGlyph(string category) => category switch
    {
        "Organize" => Glyphs.Tiles,
        "Optimize" => Glyphs.Shrink,
        "Convert to PDF" => Glyphs.Pdf,
        "Convert from PDF" => Glyphs.Swap,
        "Convert" => Glyphs.Swap,
        "Edit" => Glyphs.Edit,
        "Security" => Glyphs.Lock,
        "Create" => Glyphs.Add,
        "Audio" => Glyphs.Music,
        _ => Glyphs.Tiles
    };

    public void ShowHome()
    {
        _home ??= new HomeView(this);
        _home.Refresh();
        _host.Content = _home;
        _title.Text = "Home";
        _back.Visibility = Visibility.Collapsed;
        _searchBox.Visibility = Visibility.Visible;
        BuildNav(_home.Categories);
        _home.Filter(_search.Text);
    }

    public void ShowTool(ToolDefinition tool, IEnumerable<string>? files = null)
    {
        if (tool.IsEditor)
        {
            OpenEditor(tool, files?.FirstOrDefault());
            return;
        }

        var view = new ToolView(this, tool);
        if (files is not null)
            view.AddFiles(files);
        _host.Content = view;
        _title.Text = tool.Name;
        _back.Visibility = Visibility.Visible;
        _searchBox.Visibility = Visibility.Collapsed;
        foreach (var child in _nav.Children.OfType<RadioButton>())
            child.IsChecked = false;
    }

    /// <summary>Opens the app's editor for this file (PDF workbench, photo editor, video editor).</summary>
    public void OpenPath(string path)
    {
        if (!IoFile.Exists(path))
            return;
        var editor = ToolCatalog.For(_brand.App).FirstOrDefault(t => t.IsEditor && t.AcceptsFile(path));
        if (editor is not null)
        {
            OpenEditor(editor, path);
            return;
        }
        var tool = ToolCatalog.For(_brand.App).FirstOrDefault(t => !t.IsEditor && t.AcceptsFile(path));
        if (tool is not null)
            ShowTool(tool, new[] { path });
    }

    public void OpenEditor(ToolDefinition tool, string? path)
    {
        path ??= PickFiles(tool.Accepts, multi: false).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(path))
            return;
        Recent.Add(_brand.App, path);
        try
        {
            AppEditors.Open(tool.Editor!, path);
        }
        catch (Exception ex)
        {
            AppLogger.Error(ex, $"Open editor {tool.Id}");
            MessageBox.Show(this, ex.GetBaseException().Message, _brand.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        _home?.Refresh();
    }

    public IReadOnlyList<string> PickFiles(IReadOnlyList<string> accepts, bool multi)
    {
        var filter = accepts.Count == 0
            ? "All files (*.*)|*.*"
            : $"{string.Join(", ", accepts.Select(a => a.TrimStart('.').ToUpperInvariant()).Distinct())}|{string.Join(";", accepts.Select(a => "*" + a))}";
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter, Multiselect = multi };
        return dialog.ShowDialog(this) == true ? dialog.FileNames : Array.Empty<string>();
    }

    private void OnDropFiles(object sender, DragEventArgs e)
    {
        if (e.Handled || !e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
            return;
        if (_host.Content is ToolView tv)
            tv.AddFiles(files);
        else
            OpenPath(files[0]);
        e.Handled = true;
    }

    public Button IconButton(string glyph, string tip)
    {
        return new Button
        {
            Style = (Style)Resources["IconButton"],
            Content = glyph,
            ToolTip = tip
        };
    }
}
