using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using Color = System.Windows.Media.Color;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace VoiceDeskStudio;

internal sealed class FloatingWindow : Window
{
    private readonly Action _start;
    private readonly Action _toggle;
    private readonly Action _stop;
    private readonly Action _openMain;
    private readonly Func<string> _transcript;
    private readonly Action _insert;
    private readonly TextBlock _status;
    private readonly Icon _statusIcon;
    private readonly TextBlock _hint;
    private readonly TextBox _preview;
    private readonly Border _previewHost;
    private readonly Button _pauseButton;
    private readonly Button _expandButton;
    private TextBlock? _pauseLabel;
    private Icon? _pauseIcon;
    private TextBlock? _expandLabel;
    private Icon? _expandIcon;
    private bool _isActive;
    private bool _expanded;
    private bool _lastRecording;
    private bool _lastPaused;
    private bool _lastTranscribing;
    private string? _lastNotice;

    public FloatingWindow(Action start, Action toggle, Action stop, Action insert, Action openMain, Func<string> transcript,
        bool topmost, double? left, double? top, Action<bool, double, double> savePlacement)
    {
        _start = start;
        _toggle = toggle;
        _stop = stop;
        _insert = insert;
        _openMain = openMain;
        _transcript = transcript;
        Title = "VoiceDesk Dictation";
        Width = 340;
        MinHeight = 224;
        MaxHeight = 620;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.SingleBorderWindow;
        AllowsTransparency = false;
        SetResourceReference(BackgroundProperty, "WindowBackground");
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/voicedesk.ico"));
        Topmost = topmost;
        FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        SetResourceReference(ForegroundProperty, "Ink");
        var hasVisiblePosition = left is double x && top is double y && double.IsFinite(x) && double.IsFinite(y)
            && x + Width > SystemParameters.VirtualScreenLeft + 60
            && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60
            && y >= SystemParameters.VirtualScreenTop
            && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40;
        WindowStartupLocation = hasVisiblePosition ? WindowStartupLocation.Manual : WindowStartupLocation.CenterScreen;
        if (WindowStartupLocation == WindowStartupLocation.Manual)
        {
            Left = left!.Value;
            Top = top!.Value;
        }
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        // Floating liquid-glass capsule (borderless, transparent around the rounded shell).
        var shell = new GlassBorder
        {
            Variant = GlassVariant.Chrome,
            CornerRadius = new CornerRadius(22),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(18),
            RenderTransformOrigin = new Point(0.5, 0.5)
        };

        var root = new StackPanel { Margin = new Thickness(14, 10, 14, 12) };

        var header = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.MouseLeftButtonDown += (_, args) =>
        {
            if (args.ButtonState != MouseButtonState.Pressed || IsInsideButton(args.OriginalSource)) return;
            DragMove();
            savePlacement(Topmost, Left, Top);
        };

        var statusRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0) };
        _statusIcon = new Icon { Geometry = Icons.Circle, Width = 13, Height = 13, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        _statusIcon.SetResourceReference(VoiceDeskStudio.Icon.ForegroundProperty, "MutedInk");
        statusRow.Children.Add(_statusIcon);
        _status = new TextBlock
        {
            Text = "Готово к записи",
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        statusRow.Children.Add(_status);
        header.Children.Add(statusRow);

        var openButton = new Button
        {
            Content = "Открыть",
            Style = (Style)Application.Current.FindResource("CompactButton"),
            FontSize = 11,
            Padding = new Thickness(8, 4, 8, 4),
            MinHeight = 26,
            Margin = new Thickness(0)
        };
        openButton.ToolTip = "Открыть окно";
        openButton.Click += (_, _) => _openMain();
        Grid.SetColumn(openButton, 1);
        header.Children.Add(openButton);

        var minimizeButton = new Button
        {
            Content = new Icon { Geometry = Icons.Minus, Width = 13, Height = 13 },
            Style = (Style)Application.Current.FindResource("CompactButton"),
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Margin = new Thickness(3, 0, 0, 0),
            ToolTip = "Свернуть панель"
        };
        AutomationProperties.SetName(minimizeButton, "Свернуть панель");
        minimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        Grid.SetColumn(minimizeButton, 2);
        header.Children.Add(minimizeButton);

        var closeButton = new Button
        {
            Content = new Icon { Geometry = Icons.X, Width = 13, Height = 13 },
            Style = (Style)Application.Current.FindResource("WindowCloseButton"),
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Margin = new Thickness(3, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Закрыть панель"
        };
        AutomationProperties.SetName(closeButton, "Закрыть панель");
        closeButton.Click += (_, _) => Close();
        Grid.SetColumn(closeButton, 3);
        header.Children.Add(closeButton);
        root.Children.Add(header);

        _previewHost = new Border { Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(2) };
        _previewHost.SetResourceReference(Border.BackgroundProperty, "SoftSurface");
        _previewHost.SetResourceReference(Border.BorderBrushProperty, "Border");
        _preview = new TextBox
        {
            Text = transcript(),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            Height = 74,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = 11.5,
            Padding = new Thickness(8, 6, 8, 6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0)
        };
        AutomationProperties.SetName(_preview, "Текст расшифровки");
        _previewHost.Child = _preview;
        root.Children.Add(_previewHost);

        var compact = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 5) };
        compact.Children.Add(FloatingButton("Запись", Icons.CircleDot, () =>
        {
            if (!_isActive) { _start(); }
        }, primary: true, margin: new Thickness(0, 0, 5, 0)));
        compact.Children.Add(FloatingButton("Стоп", Icons.Square, _stop, margin: new Thickness(0, 0, 5, 0)));
        _expandButton = FloatingButton("Текст", Icons.ChevronDown, () => SetExpanded(!_expanded), keep: (label, icon) => { _expandLabel = label; _expandIcon = icon; });
        compact.Children.Add(_expandButton);
        root.Children.Add(compact);

        var expanded = new UniformGrid { Columns = 2 };
        _pauseButton = FloatingButton(PauseText(false, false), Icons.Pause, _toggle, margin: new Thickness(0, 0, 5, 0), keep: (label, icon) => { _pauseLabel = label; _pauseIcon = icon; });
        expanded.Children.Add(_pauseButton);
        expanded.Children.Add(FloatingButton("Стоп и копировать", Icons.CheckCheck, _insert));
        root.Children.Add(expanded);

        _hint = new TextBlock
        {
            Text = "Перетащите панель за заголовок · Ctrl + Shift + F9 — показать / скрыть",
            FontSize = 9.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 8, 0, 0)
        };
        _hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        root.Children.Add(_hint);

        shell.Child = root;
        Content = shell;
        SourceInitialized += (_, _) =>
        {
            Loc.Apply(this);
            RefreshDynamicTexts();
        };
        Loaded += (_, _) => AnimateIn();
    }

    private void AnimateIn()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        if (Content is FrameworkElement shell)
        {
            shell.RenderTransformOrigin = new Point(0.5, 0.5);
            Motion.FadeSlideIn(shell, 10, 240);
        }
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = Motion.EaseOut });
    }

    private static string PauseText(bool isActive, bool isPaused) =>
        isActive && isPaused ? Loc.T("Продолжить") : Loc.T("Пауза");

    private static bool IsInsideButton(object source)
    {
        var current = source as DependencyObject;
        while (current is not null)
        {
            if (current is ButtonBase) return true;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private void SetExpanded(bool expanded)
    {
        _expanded = expanded;
        Motion.Reveal(_previewHost, expanded, 10, 220);
        Motion.Reveal(_hint, !expanded, 8, 180);
        RefreshDynamicTexts();
    }

    private static Button FloatingButton(string text, Geometry geometry, Action action, bool primary = false, Thickness? margin = null, Action<TextBlock, Icon>? keep = null)
    {
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        var icon = new Icon { Geometry = geometry, Width = 13, Height = 13, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, StrokeThickness = 1.9 };
        var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(icon);
        content.Children.Add(label);
        keep?.Invoke(label, icon);

        var button = new Button
        {
            Content = content,
            Style = (Style)Application.Current.FindResource(primary ? "SmallPrimaryButton" : "CompactButton"),
            Margin = margin ?? new Thickness(0),
            Padding = new Thickness(6, 4, 6, 4),
            MinHeight = 32,
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => action();
        return button;
    }

    public void SetTranscript(string text)
    {
        Dispatcher.BeginInvoke(() => _preview.Text = text);
    }

    private void RefreshDynamicTexts()
    {
        if (_expandButton is not null)
        {
            if (_expandLabel is not null) _expandLabel.Text = Loc.T("Текст");
            if (_expandIcon is not null) _expandIcon.Geometry = _expanded ? Icons.ChevronUp : Icons.ChevronDown;
            AutomationProperties.SetName(_expandButton, Loc.T("Текст"));
        }
        if (_pauseButton is not null)
        {
            var text = PauseText(_lastRecording, _lastPaused);
            if (_pauseLabel is not null) _pauseLabel.Text = text;
            if (_pauseIcon is not null) _pauseIcon.Geometry = _lastRecording && _lastPaused ? Icons.Play : Icons.Pause;
            AutomationProperties.SetName(_pauseButton, text);
        }
        if (_lastTranscribing)
        {
            SetStatus("Распознавание речи", Icons.Loader, "MutedInk");
        }
        else if (_lastRecording)
        {
            if (_lastPaused) SetStatus("Пауза", Icons.Pause, "Warning");
            else SetStatus("Идёт запись", Icons.CircleDot, "Accent");
        }
        else if (_lastNotice is not null)
        {
            var copied = _lastNotice == "Текст скопирован";
            SetStatus(_lastNotice, copied ? Icons.Check : Icons.Info, copied ? "Accent" : "Ink");
        }
        else
        {
            SetStatus("Готово к записи", Icons.Circle, "MutedInk");
        }
    }

    private void SetStatus(string text, Geometry icon, string brushKey)
    {
        _status.Text = Loc.T(text);
        _statusIcon.Geometry = icon;
        _status.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        _statusIcon.SetResourceReference(VoiceDeskStudio.Icon.ForegroundProperty, brushKey);
    }

    public void ApplyLanguage()
    {
        Loc.Apply(this);
        RefreshDynamicTexts();
    }

    public void SetState(bool isRecording, bool isPaused, bool isTranscribing)
    {
        _isActive = isRecording || isTranscribing;
        _lastRecording = isRecording;
        _lastPaused = isPaused;
        _lastTranscribing = isTranscribing;
        _lastNotice = null;
        Dispatcher.BeginInvoke(RefreshDynamicTexts);
    }

    public void SetNotice(string text)
    {
        _lastNotice = text;
        Dispatcher.BeginInvoke(RefreshDynamicTexts);
    }
}
