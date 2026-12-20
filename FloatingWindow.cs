using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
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
    private readonly TextBlock _hint;
    private readonly TextBox _preview;
    private readonly Border _previewHost;
    private readonly Button _pauseButton;
    private readonly Button _expandButton;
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
        Width = 320;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanMinimize;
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

        var shell = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(10) };
        shell.SetResourceReference(Border.BackgroundProperty, "Surface");
        shell.SetResourceReference(Border.BorderBrushProperty, "Border");
        shell.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.22, Color = Colors.Black, Direction = 270 };

        var root = new StackPanel { Margin = new Thickness(12, 10, 12, 11) };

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

        _status = new TextBlock
        {
            Text = Loc.T("○  Готово к записи"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 6, 0)
        };
        _status.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        header.Children.Add(_status);

        var openButton = new Button
        {
            Content = "Открыть",
            Style = (Style)Application.Current.FindResource("CompactButton"),
            FontSize = 11,
            Padding = new Thickness(7, 4, 7, 4),
            MinHeight = 26,
            Margin = new Thickness(0)
        };
        openButton.ToolTip = "Открыть окно";
        openButton.Click += (_, _) => _openMain();
        Grid.SetColumn(openButton, 1);
        header.Children.Add(openButton);

        var minimizeButton = new Button
        {
            Content = "−",
            Style = (Style)Application.Current.FindResource("CompactButton"),
            Width = 26,
            Height = 26,
            FontSize = 15,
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
            Content = "\uE8BB",
            Style = (Style)Application.Current.FindResource("WindowCloseButton"),
            Width = 26,
            Height = 26,
            FontSize = 9,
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
        var topmostOption = new CheckBox
        {
            Content = Loc.T("Поверх других окон"),
            IsChecked = topmost,
            FontSize = 11,
            Margin = new Thickness(2, 0, 0, 8)
        };
        topmostOption.Checked += (_, _) => { Topmost = true; savePlacement(true, Left, Top); };
        topmostOption.Unchecked += (_, _) => { Topmost = false; savePlacement(false, Left, Top); };
        root.Children.Add(topmostOption);

        _previewHost = new Border { Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(2) };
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
        compact.Children.Add(FloatingButton("●  Запись", () =>
        {
            if (!_isActive) { _start(); }
        }, primary: true, margin: new Thickness(0, 0, 5, 0)));
        compact.Children.Add(FloatingButton("■  Стоп", _stop, margin: new Thickness(0, 0, 5, 0)));
        _expandButton = FloatingButton("Текст  ▾", () => SetExpanded(!_expanded));
        compact.Children.Add(_expandButton);
        root.Children.Add(compact);

        var expanded = new UniformGrid { Columns = 2 };
        _pauseButton = FloatingButton(PauseText(false, false), _toggle, margin: new Thickness(0, 0, 5, 0));
        expanded.Children.Add(_pauseButton);
        expanded.Children.Add(FloatingButton("Стоп и копировать", _insert));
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
        Loaded += (_, _) =>
        {
            if (!SystemParameters.ClientAreaAnimation) { Opacity = 1; return; }
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            BeginAnimation(OpacityProperty, fade);
        };
    }

    private static string PauseText(bool isActive, bool isPaused) =>
        isActive && isPaused ? Loc.T("▶  Продолжить") : Loc.T("Ⅱ  Пауза");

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
        _previewHost.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        _hint.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        RefreshDynamicTexts();
    }

    private static Button FloatingButton(string text, Action action, bool primary = false, Thickness? margin = null)
    {
        var button = new Button
        {
            Content = text,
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
        if (_expandButton is not null) _expandButton.Content = _expanded ? Loc.T("Текст  ▴") : Loc.T("Текст  ▾");
        if (_pauseButton is not null)
        {
            var text = PauseText(_lastRecording, _lastPaused);
            _pauseButton.Content = text;
            AutomationProperties.SetName(_pauseButton, text);
        }
        if (_lastTranscribing)
        {
            _status.Text = Loc.T("…  Распознавание речи");
            _status.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        }
        else if (_lastRecording)
        {
            _status.Text = _lastPaused ? Loc.T("Ⅱ  Пауза") : Loc.T("●  Идёт запись");
            _status.SetResourceReference(TextBlock.ForegroundProperty, _lastPaused ? "Warning" : "Accent");
        }
        else if (_lastNotice is not null)
        {
            var notice = Loc.T(_lastNotice);
            _status.Text = notice;
            _status.SetResourceReference(TextBlock.ForegroundProperty, notice.StartsWith("✓", StringComparison.Ordinal) ? "Accent" : "Ink");
        }
        else
        {
            _status.Text = Loc.T("○  Готово к записи");
            _status.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        }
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
