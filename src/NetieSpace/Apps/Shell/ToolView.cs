using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using NetieSpace.Apps.Tools;
using NetieSpace.Helpers;

namespace NetieSpace.Apps.Shell;

/// <summary>A tool page: files on the left, options and the one action on the right, result in place.</summary>
public sealed class ToolView : UserControl
{
    private readonly AppWindow _window;
    private readonly ToolDefinition _tool;
    private readonly ObservableCollection<string> _files = new();
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ToolOption, FrameworkElement> _optionRows = new();

    private readonly Grid _left = new();
    private readonly Border _dropZone;
    private readonly Grid _filesPanel = new();
    private readonly WrapPanel _fileCards = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _fileCount = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _progressPanel;
    private readonly ProgressBar _progress = new() { Width = 320, Minimum = 0, Maximum = 1 };
    private readonly TextBlock _progressText = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
    private readonly ScrollViewer _donePanel = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };

    private readonly StackPanel _options = new();
    private readonly Border _error = new();
    private readonly TextBlock _errorText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5 };
    private readonly Button _run;
    private readonly Button _saveTo;
    private string? _outputDir;
    private CancellationTokenSource? _cts;

    public ToolView(AppWindow window, ToolDefinition tool)
    {
        _window = window;
        _tool = tool;
        foreach (var option in tool.Options)
            _values[option.Key] = option.Default ?? option.Choices.FirstOrDefault()?.Value ?? "";

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(348) });

        // Left: files / progress / result
        _left.Margin = new Thickness(28, 4, 24, 24);
        _dropZone = BuildDropZone();
        _left.Children.Add(_dropZone);
        BuildFilesPanel();
        _left.Children.Add(_filesPanel);
        _progressPanel = BuildProgressPanel();
        _left.Children.Add(_progressPanel);
        _left.Children.Add(_donePanel);
        root.Children.Add(_left);

        // Right: options + action
        _run = new Button
        {
            Style = (Style)window.Resources["PrimaryButton"],
            Content = tool.Verb,
            Height = 46,
            FontSize = 14.5,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _run.Click += async (_, _) => await RunAsync();
        _saveTo = new Button
        {
            Style = (Style)window.Resources["SecondaryButton"],
            HorizontalContentAlignment = HorizontalAlignment.Left,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _saveTo.Click += (_, _) => ChooseOutputFolder();
        var side = BuildSidePanel();
        Grid.SetColumn(side, 1);
        root.Children.Add(side);

        Content = root;
        _files.CollectionChanged += (_, _) => SyncFiles();
        SyncFiles();
        ShowAvailability();
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        var accepted = paths.Where(p => IoFile.Exists(p) && _tool.AcceptsFile(p)).ToList();
        var rejected = paths.Count(p => !accepted.Contains(p));
        foreach (var path in accepted)
        {
            if (_files.Count >= _tool.MaxFiles)
            {
                if (_tool.MaxFiles == 1)
                    _files.Clear();
                else
                    break;
            }
            if (!_files.Contains(path, StringComparer.OrdinalIgnoreCase))
                _files.Add(path);
        }
        if (rejected > 0)
            ShowError(rejected == 1 ? "That file type is not supported here." : $"{rejected} files skipped (unsupported type).");
        else
            HideError();
        ShowWork();
    }

    // ---------- left side ----------

    private Border BuildDropZone()
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new Border
        {
            Width = 76,
            Height = 76,
            CornerRadius = new CornerRadius(22),
            Background = (Brush)_window.Resources["AccentTint"],
            Child = new TextBlock
            {
                Text = _tool.Glyph,
                FontFamily = (FontFamily)_window.Resources["IconFont"],
                FontSize = 34,
                Foreground = (Brush)_window.Resources["Accent"],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
        var choose = new Button
        {
            Style = (Style)_window.Resources["PrimaryButton"],
            Content = _tool.MaxFiles > 1 ? "Choose files" : "Choose file",
            Margin = new Thickness(0, 22, 0, 0),
            Padding = new Thickness(26, 11, 26, 11),
            FontSize = 14.5,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        choose.Click += (_, _) => AddFiles(_window.PickFiles(_tool.Accepts, _tool.MaxFiles > 1));
        stack.Children.Add(choose);
        if (_tool.Accepts.Count > 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = string.Join("  ", _tool.Accepts.Select(a => a.TrimStart('.').ToUpperInvariant()).Distinct().Take(8)),
                Foreground = (Brush)_window.Resources["AppMuted"],
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            });
        }

        var dashed = new Rectangle
        {
            RadiusX = 16,
            RadiusY = 16,
            Stroke = (Brush)_window.Resources["AppBorderStrong"],
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 5, 4 },
            IsHitTestVisible = false
        };
        var grid = new Grid();
        grid.Children.Add(dashed);
        grid.Children.Add(stack);
        return new Border
        {
            Background = (Brush)_window.Resources["AppSurfaceAlt"],
            CornerRadius = new CornerRadius(16),
            Child = grid
        };
    }

    private void BuildFilesPanel()
    {
        _filesPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _filesPanel.RowDefinitions.Add(new RowDefinition());

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = false };
        header.Children.Add(_fileCount);
        var clear = new Button { Content = "Clear", Margin = new Thickness(6, 0, 0, 0) };
        clear.Click += (_, _) => { _files.Clear(); ShowWork(); };
        DockPanel.SetDock(clear, Dock.Right);
        header.Children.Add(clear);
        var add = new Button
        {
            Style = (Style)_window.Resources["SecondaryButton"],
            Content = IconText(Glyphs.Add, "Add")
        };
        add.Click += (_, _) => AddFiles(_window.PickFiles(_tool.Accepts, _tool.MaxFiles > 1));
        DockPanel.SetDock(add, Dock.Right);
        header.Children.Add(add);
        _filesPanel.Children.Add(header);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _fileCards };
        Grid.SetRow(scroll, 1);
        _filesPanel.Children.Add(scroll);
    }

    private Border BuildProgressPanel()
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = _tool.Name,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 18)
        });
        stack.Children.Add(_progress);
        _progressText.Foreground = (Brush)_window.Resources["AppText2"];
        stack.Children.Add(_progressText);
        var cancel = new Button { Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        cancel.Click += (_, _) => _cts?.Cancel();
        stack.Children.Add(cancel);
        return new Border
        {
            Background = (Brush)_window.Resources["AppBg"],
            Visibility = Visibility.Collapsed,
            Child = stack
        };
    }

    private void SyncFiles()
    {
        _fileCards.Children.Clear();
        for (var i = 0; i < _files.Count; i++)
            _fileCards.Children.Add(BuildFileCard(_files[i], i));
        _fileCount.Text = _files.Count == 1 ? "1 file" : $"{_files.Count} files";
        _run.IsEnabled = _files.Count >= _tool.MinFiles && ToolRunner.SafeAvailability(_tool).Ok;
        if (_tool.Accepts.Count == 0 && _tool.MinFiles == 0)
            _run.IsEnabled = ToolRunner.SafeAvailability(_tool).Ok;
        if (_outputDir is null && _files.Count > 0)
            SetOutputDir(IoPath.GetDirectoryName(_files[0]));
        ShowWork();
    }

    private void ShowWork()
    {
        var noInput = _tool.Accepts.Count == 0 && _tool.MinFiles == 0;
        _dropZone.Visibility = !noInput && _files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _filesPanel.Visibility = !noInput && _files.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _donePanel.Visibility = Visibility.Collapsed;
        _progressPanel.Visibility = Visibility.Collapsed;
        if (noInput && _outputDir is null)
            SetOutputDir(null);
    }

    private FrameworkElement BuildFileCard(string path, int index)
    {
        var thumb = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
        var thumbHost = new Border
        {
            Height = 132,
            Background = (Brush)_window.Resources["AppSurfaceAlt"],
            CornerRadius = new CornerRadius(9, 9, 0, 0),
            Child = new Grid
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = _tool.Glyph,
                        FontFamily = (FontFamily)_window.Resources["IconFont"],
                        FontSize = 28,
                        Foreground = (Brush)_window.Resources["AppBorderStrong"],
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    thumb
                }
            }
        };
        _ = AppThumbnails.LoadIntoAsync(thumb, path, 220);

        var info = new StackPanel { Margin = new Thickness(10, 8, 10, 10) };
        info.Children.Add(new TextBlock
        {
            Text = IoPath.GetFileName(path),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = path
        });
        info.Children.Add(new TextBlock
        {
            Text = FormatSize(SafeLength(path)),
            FontSize = 11.5,
            Foreground = (Brush)_window.Resources["AppMuted"],
            Margin = new Thickness(0, 2, 0, 0)
        });

        var body = new StackPanel();
        body.Children.Add(thumbHost);
        body.Children.Add(info);

        var overlay = new Grid { Visibility = Visibility.Collapsed };
        var remove = SmallIconButton(Glyphs.Close, "Remove");
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        remove.Margin = new Thickness(0, 6, 6, 0);
        remove.Click += (_, _) => { _files.Remove(path); ShowWork(); };
        overlay.Children.Add(remove);

        if (_tool.MaxFiles > 1 && _files.Count > 1)
        {
            var order = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6, 6, 0, 0) };
            if (index > 0)
            {
                var left = SmallIconButton("\uE76B", "Move left");
                left.Click += (_, _) => _files.Move(index, index - 1);
                order.Children.Add(left);
            }
            if (index < _files.Count - 1)
            {
                var right = SmallIconButton("\uE76C", "Move right");
                right.Margin = new Thickness(4, 0, 0, 0);
                right.Click += (_, _) => _files.Move(index, index + 1);
                order.Children.Add(right);
            }
            overlay.Children.Add(order);
        }

        var grid = new Grid();
        grid.Children.Add(body);
        grid.Children.Add(overlay);
        var card = new Border
        {
            Width = 164,
            Margin = new Thickness(0, 0, 14, 14),
            Background = (Brush)_window.Resources["AppSurface"],
            BorderBrush = (Brush)_window.Resources["AppBorder"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Child = grid
        };
        card.MouseEnter += (_, _) => { overlay.Visibility = Visibility.Visible; card.BorderBrush = (Brush)_window.Resources["AppBorderStrong"]; };
        card.MouseLeave += (_, _) => { overlay.Visibility = Visibility.Collapsed; card.BorderBrush = (Brush)_window.Resources["AppBorder"]; };
        return card;
    }

    // ---------- right side ----------

    private Border BuildSidePanel()
    {
        var dock = new DockPanel { LastChildFill = true };

        var footer = new StackPanel { Margin = new Thickness(22, 12, 22, 22) };
        _error.Background = (Brush)_window.Resources["AppDangerTint"];
        _error.CornerRadius = new CornerRadius(8);
        _error.Padding = new Thickness(12, 9, 12, 9);
        _error.Margin = new Thickness(0, 0, 0, 12);
        _error.Visibility = Visibility.Collapsed;
        _errorText.Foreground = (Brush)_window.Resources["AppDanger"];
        _error.Child = _errorText;
        footer.Children.Add(_error);

        footer.Children.Add(Label("Save to"));
        footer.Children.Add(_saveTo);
        _run.Margin = new Thickness(0, 16, 0, 0);
        footer.Children.Add(_run);
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);

        _options.Margin = new Thickness(22, 20, 22, 8);
        foreach (var option in _tool.Options)
        {
            var row = BuildOptionRow(option);
            _optionRows[option] = row;
            _options.Children.Add(row);
        }
        UpdateOptionVisibility();
        dock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _options });

        return new Border
        {
            Background = (Brush)_window.Resources["AppSurface"],
            BorderBrush = (Brush)_window.Resources["AppBorder"],
            BorderThickness = new Thickness(1, 0, 0, 0),
            Child = dock
        };
    }

    private FrameworkElement BuildOptionRow(ToolOption option)
    {
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        if (option.Kind != OptionKind.Toggle)
            row.Children.Add(Label(option.Label));
        row.Children.Add(BuildOptionControl(option));
        return row;
    }

    private FrameworkElement BuildOptionControl(ToolOption option)
    {
        switch (option.Kind)
        {
            case OptionKind.Choice when option.Choices.Count <= 4 && option.Choices.Sum(c => c.Label.Length) <= 30:
            {
                var grid = new UniformGrid { Rows = 1 };
                foreach (var choice in option.Choices)
                {
                    var rb = new RadioButton
                    {
                        Style = (Style)_window.Resources["SegmentItem"],
                        Content = choice.Label,
                        GroupName = "opt-" + option.Key,
                        IsChecked = string.Equals(_values[option.Key], choice.Value, StringComparison.OrdinalIgnoreCase)
                    };
                    var value = choice.Value;
                    rb.Checked += (_, _) => SetValue(option, value);
                    grid.Children.Add(rb);
                }
                return new Border { Background = (Brush)_window.Resources["AppHover"], CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = grid };
            }
            case OptionKind.Choice:
            {
                var combo = new ComboBox { Height = 36 };
                foreach (var choice in option.Choices)
                {
                    var item = new ComboBoxItem { Content = choice.Label, Tag = choice.Value };
                    combo.Items.Add(item);
                    if (string.Equals(_values[option.Key], choice.Value, StringComparison.OrdinalIgnoreCase))
                        combo.SelectedItem = item;
                }
                if (combo.SelectedIndex < 0 && combo.Items.Count > 0)
                    combo.SelectedIndex = 0;
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedItem is ComboBoxItem { Tag: string v })
                        SetValue(option, v);
                };
                return combo;
            }
            case OptionKind.Toggle:
            {
                var toggle = new CheckBox
                {
                    Style = (Style)_window.Resources["SwitchToggle"],
                    Content = new TextBlock { Text = option.Label, FontSize = 13 },
                    IsChecked = IsTrue(_values[option.Key])
                };
                toggle.Checked += (_, _) => SetValue(option, "true");
                toggle.Unchecked += (_, _) => SetValue(option, "false");
                return toggle;
            }
            case OptionKind.Integer:
            case OptionKind.Number:
                return BuildNumber(option);
            case OptionKind.Password:
            {
                var box = new PasswordBox { Height = 36 };
                box.PasswordChanged += (_, _) => SetValue(option, box.Password);
                return box;
            }
            case OptionKind.Color:
                return BuildColor(option);
            case OptionKind.Position:
                return BuildPosition(option);
            case OptionKind.File:
                return BuildFilePicker(option);
            default:
            {
                var box = new TextBox { Text = _values[option.Key], Height = 36 };
                box.TextChanged += (_, _) => SetValue(option, box.Text);
                if (option.Kind is OptionKind.Pages or OptionKind.Time)
                    return WithPlaceholder(box, option.Kind == OptionKind.Pages ? "All pages" : "00:00:00");
                return box;
            }
        }
    }

    private FrameworkElement BuildNumber(ToolOption option)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
        var box = new TextBox { Text = _values[option.Key], Height = 34, TextAlignment = TextAlignment.Right };
        var hasRange = option.Min > double.MinValue && option.Max < double.MaxValue && option.Max - option.Min <= 10000;
        if (hasRange)
        {
            var slider = new Slider
            {
                Minimum = option.Min,
                Maximum = option.Max,
                SmallChange = option.Step,
                LargeChange = option.Step * 10,
                IsSnapToTickEnabled = option.Kind == OptionKind.Integer,
                TickFrequency = option.Step,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
                Value = double.TryParse(_values[option.Key], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : option.Min
            };
            slider.ValueChanged += (_, _) =>
            {
                var text = option.Kind == OptionKind.Integer
                    ? ((int)Math.Round(slider.Value)).ToString(CultureInfo.InvariantCulture)
                    : Math.Round(slider.Value, 2).ToString(CultureInfo.InvariantCulture);
                if (box.Text != text)
                    box.Text = text;
            };
            box.TextChanged += (_, _) =>
            {
                if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var typed))
                    slider.Value = Math.Clamp(typed, option.Min, option.Max);
            };
            grid.Children.Add(slider);
        }
        else
        {
            Grid.SetColumnSpan(box, 2);
        }
        box.TextChanged += (_, _) => SetValue(option, box.Text.Trim());
        Grid.SetColumn(box, hasRange ? 1 : 0);
        grid.Children.Add(box);
        if (!string.IsNullOrWhiteSpace(option.Unit))
        {
            var unit = new TextBlock
            {
                Text = option.Unit,
                Foreground = (Brush)_window.Resources["AppMuted"],
                FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(9, 0, 0, 0),
                IsHitTestVisible = false
            };
            Grid.SetColumn(unit, hasRange ? 1 : 0);
            grid.Children.Add(unit);
        }
        return grid;
    }

    private FrameworkElement BuildColor(ToolOption option)
    {
        var swatches = new[] { "#000000", "#FFFFFF", "#E03E36", "#F59E0B", "#10B981", "#256EEB", "#7C4DFF", "#6B7280" };
        var panel = new WrapPanel();
        var box = new TextBox { Text = _values[option.Key], Width = 92, Height = 30, Margin = new Thickness(0, 0, 0, 0) };
        foreach (var hex in swatches)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var b = new Button
            {
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 6, 6),
                ToolTip = hex,
                Content = new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(color),
                    BorderBrush = (Brush)_window.Resources["AppBorderStrong"],
                    BorderThickness = new Thickness(1)
                }
            };
            var value = hex;
            b.Click += (_, _) => box.Text = value;
            panel.Children.Add(b);
        }
        box.TextChanged += (_, _) => SetValue(option, box.Text.Trim());
        panel.Children.Add(box);
        return panel;
    }

    private FrameworkElement BuildPosition(ToolOption option)
    {
        var codes = new[] { "top-left", "top", "top-right", "left", "center", "right", "bottom-left", "bottom", "bottom-right" };
        var grid = new UniformGrid { Rows = 3, Columns = 3, Width = 108, Height = 108, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var code in codes)
        {
            var rb = new RadioButton
            {
                GroupName = "pos-" + option.Key,
                IsChecked = string.Equals(_values[option.Key], code, StringComparison.OrdinalIgnoreCase),
                ToolTip = code,
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = PositionCellTemplate()
            };
            var value = code;
            rb.Checked += (_, _) => SetValue(option, value);
            grid.Children.Add(rb);
        }
        return new Border
        {
            BorderBrush = (Brush)_window.Resources["AppBorderStrong"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = grid
        };
    }

    private ControlTemplate PositionCellTemplate()
    {
        var template = new ControlTemplate(typeof(RadioButton));
        var border = new FrameworkElementFactory(typeof(Border), "Cell");
        border.SetValue(Border.MarginProperty, new Thickness(3));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.BackgroundProperty, _window.Resources["AppHover"]);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, _window.Resources["AppPressed"], "Cell"));
        var check = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        check.Setters.Add(new Setter(Border.BackgroundProperty, _window.Resources["Accent"], "Cell"));
        template.Triggers.Add(hover);
        template.Triggers.Add(check);
        return template;
    }

    private FrameworkElement BuildFilePicker(ToolOption option)
    {
        var label = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(_values[option.Key]) ? "Choose..." : IoPath.GetFileName(_values[option.Key]),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var button = new Button
        {
            Style = (Style)_window.Resources["SecondaryButton"],
            HorizontalContentAlignment = HorizontalAlignment.Left,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = label
        };
        button.Click += (_, _) =>
        {
            var picked = _window.PickFiles(option.FileExtensions, multi: false);
            if (picked.Count == 0)
                return;
            label.Text = IoPath.GetFileName(picked[0]);
            SetValue(option, picked[0]);
        };
        return button;
    }

    private Grid WithPlaceholder(TextBox box, string placeholder)
    {
        var grid = new Grid();
        grid.Children.Add(box);
        var hint = new TextBlock
        {
            Text = placeholder,
            Foreground = (Brush)_window.Resources["AppMuted"],
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed
        };
        box.TextChanged += (_, _) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        grid.Children.Add(hint);
        return grid;
    }

    private void SetValue(ToolOption option, string value)
    {
        _values[option.Key] = value;
        UpdateOptionVisibility();
    }

    private void UpdateOptionVisibility()
    {
        foreach (var (option, row) in _optionRows)
            row.Visibility = option.IsVisible(_values) ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- run ----------

    private void ShowAvailability()
    {
        var availability = ToolRunner.SafeAvailability(_tool);
        if (!availability.Ok)
        {
            ShowError(availability.Reason ?? "Not available on this PC.");
            _run.IsEnabled = false;
        }
    }

    private async Task RunAsync()
    {
        if (_outputDir is null)
            SetOutputDir(_files.Count > 0 ? IoPath.GetDirectoryName(_files[0]) : null);

        HideError();
        _cts = new CancellationTokenSource();
        _progress.IsIndeterminate = true;
        _progressText.Text = "";
        _dropZone.Visibility = Visibility.Collapsed;
        _filesPanel.Visibility = Visibility.Collapsed;
        _progressPanel.Visibility = Visibility.Visible;
        _run.IsEnabled = false;
        _options.IsEnabled = false;

        var progress = new Progress<ToolProgress>(p =>
        {
            _progress.IsIndeterminate = false;
            _progress.Value = p.Fraction;
            if (!string.IsNullOrWhiteSpace(p.Status))
                _progressText.Text = p.Status;
        });

        var visibleValues = _tool.Options
            .Where(o => o.IsVisible(_values))
            .ToDictionary(o => o.Key, o => _values[o.Key], StringComparer.OrdinalIgnoreCase);

        ToolResult result;
        var sw = Stopwatch.StartNew();
        try
        {
            var ctx = new ToolContext(_files.ToList(), visibleValues, _outputDir!, progress, _cts.Token);
            result = await ToolRunner.RunAsync(_tool, ctx);
        }
        catch (Exception ex)
        {
            result = ToolResult.Fail(ex.GetBaseException().Message);
        }
        AppLogger.Info($"Tool {_tool.Id} ok={result.Ok} outputs={result.Outputs.Count} ms={sw.ElapsedMilliseconds} err={result.Error}");

        _options.IsEnabled = true;
        _run.IsEnabled = true;
        _progressPanel.Visibility = Visibility.Collapsed;
        if (result.Ok)
        {
            foreach (var input in _files)
                _window.Recent.Add(_window.Brand.App, input);
            ShowDone(result);
        }
        else
        {
            ShowWork();
            ShowError(result.Error ?? "Something went wrong.");
        }
    }

    private void ShowDone(ToolResult result)
    {
        var stack = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 36, 0, 24) };
        stack.Children.Add(new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(32),
            Background = (Brush)_window.Resources["AppSuccessTint"],
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock
            {
                Text = Glyphs.Check,
                FontFamily = (FontFamily)_window.Resources["IconFont"],
                FontSize = 28,
                Foreground = (Brush)_window.Resources["AppSuccess"],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
        stack.Children.Add(new TextBlock
        {
            Text = "Done",
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            FontFamily = (FontFamily)_window.Resources["UiDisplayFont"],
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 14, 0, 4)
        });
        if (!string.IsNullOrWhiteSpace(result.Summary))
        {
            stack.Children.Add(new TextBlock
            {
                Text = result.Summary,
                Foreground = (Brush)_window.Resources["AppText2"],
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            });
        }

        var list = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
        foreach (var output in result.Outputs.Take(50))
            list.Children.Add(BuildOutputRow(output));
        if (result.Outputs.Count > 50)
            list.Children.Add(new TextBlock { Text = $"+{result.Outputs.Count - 50} more", Foreground = (Brush)_window.Resources["AppMuted"], Margin = new Thickness(4, 6, 0, 0) });
        stack.Children.Add(list);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        var folder = new Button { Style = (Style)_window.Resources["SecondaryButton"], Content = IconText(Glyphs.FolderOpen, "Show in folder") };
        var first = result.Outputs.FirstOrDefault();
        folder.Click += (_, _) => RevealInExplorer(first);
        actions.Children.Add(folder);
        var again = new Button { Content = "Start over", Margin = new Thickness(8, 0, 0, 0) };
        again.Click += (_, _) => { _files.Clear(); ShowWork(); };
        actions.Children.Add(again);
        stack.Children.Add(actions);

        _donePanel.Content = stack;
        _dropZone.Visibility = Visibility.Collapsed;
        _filesPanel.Visibility = Visibility.Collapsed;
        _donePanel.Visibility = Visibility.Visible;
    }

    private FrameworkElement BuildOutputRow(string path)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock
        {
            Text = IoDirectory.Exists(path) ? Glyphs.Folder : Glyphs.Document,
            FontFamily = (FontFamily)_window.Resources["IconFont"],
            FontSize = 18,
            Foreground = (Brush)_window.Resources["Accent"],
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = IoPath.GetFileName(path), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = path });
        names.Children.Add(new TextBlock { Text = IoDirectory.Exists(path) ? "Folder" : FormatSize(SafeLength(path)), FontSize = 11.5, Foreground = (Brush)_window.Resources["AppMuted"] });
        Grid.SetColumn(names, 1);
        grid.Children.Add(names);
        var open = new Button { Style = (Style)_window.Resources["SecondaryButton"], Content = "Open", Margin = new Thickness(12, 0, 0, 0) };
        open.Click += (_, _) => OpenWithShell(path);
        Grid.SetColumn(open, 2);
        grid.Children.Add(open);
        return new Border
        {
            Background = (Brush)_window.Resources["AppSurface"],
            BorderBrush = (Brush)_window.Resources["AppBorder"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 10, 10),
            Margin = new Thickness(0, 0, 0, 8),
            Child = grid
        };
    }

    // ---------- helpers ----------

    private void ChooseOutputFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = _outputDir ?? "" };
        if (dialog.ShowDialog(_window) == true)
            SetOutputDir(dialog.FolderName);
    }

    private void SetOutputDir(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !IoDirectory.Exists(dir))
            dir = IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), _window.Brand.Name);
        _outputDir = dir;
        _saveTo.Content = IconText(Glyphs.Folder, new System.IO.DirectoryInfo(dir).Name is { Length: > 0 } n ? n : dir);
        _saveTo.ToolTip = dir;
    }

    private void ShowError(string message)
    {
        _errorText.Text = message;
        _error.Visibility = Visibility.Visible;
    }

    private void HideError() => _error.Visibility = Visibility.Collapsed;

    private TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = 12.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = (Brush)_window.Resources["AppText2"],
        Margin = new Thickness(0, 0, 0, 7)
    };

    private StackPanel IconText(string glyph, string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)_window.Resources["IconFont"], FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = text, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return row;
    }

    private Button SmallIconButton(string glyph, string tip) => new()
    {
        Content = glyph,
        ToolTip = tip,
        FontFamily = (FontFamily)_window.Resources["IconFont"],
        FontSize = 10,
        Width = 24,
        Height = 24,
        Padding = new Thickness(0),
        Background = (Brush)_window.Resources["AppSurface"],
        BorderBrush = (Brush)_window.Resources["AppBorder"]
    };

    private static bool IsTrue(string? v) =>
        string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) || v == "1";

    private static long SafeLength(string path)
    {
        try { return new System.IO.FileInfo(path).Length; } catch { return 0; }
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.0} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.00} GB"
    };

    public static void OpenWithShell(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Open {path}: {ex.Message}");
        }
    }

    public static void RevealInExplorer(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;
        try
        {
            if (IoDirectory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Reveal {path}: {ex.Message}");
        }
    }
}
