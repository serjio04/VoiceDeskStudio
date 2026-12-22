using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace VoiceDeskStudio;

internal sealed class FloatingWindow : Window
{
    private const int WmExitSizeMove = 0x0232;

    private readonly TextBlock _status;
    private readonly Icon _statusIcon;
    private readonly TextBox _preview;
    private readonly StackPanel _previewHost;
    private readonly (Button Button, TextBlock Label, Icon Icon) _recordControl;
    private readonly (Button Button, TextBlock Label, Icon Icon) _textControl;
    private readonly (Button Button, TextBlock Label, Icon Icon) _copyControl;
    private readonly Button _stopButton;
    private bool _expanded;
    private bool _lastRecording;
    private bool _lastPaused;
    private bool _lastTranscribing;
    private string? _lastNotice;

    public FloatingWindow(Action toggleRecording, Action stop, Action stopAndCopy, Action openMain, string transcript,
        bool topmost, double? left, double? top, Action<bool, double, double> savePlacement)
    {
        Title = "VoiceDesk Dictation";
        Width = 340;
        MaxHeight = 620;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.SingleBorderWindow;
        AllowsTransparency = false;
        SetResourceReference(BackgroundProperty, "WindowBackground");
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

        var root = new StackPanel { Margin = new Thickness(12) };

        var header = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var statusRow = new DockPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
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

        var openButton = FloatingButton("Открыть", Icons.ExternalLink, openMain).Button;
        openButton.ToolTip = "Открыть окно";
        AutomationProperties.SetName(openButton, "Открыть окно");
        Grid.SetColumn(openButton, 1);
        header.Children.Add(openButton);

        root.Children.Add(header);

        var controls = new Grid();
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _recordControl = FloatingButton("Начать", Icons.CircleDot, toggleRecording, primary: true, margin: new Thickness(0, 0, 6, 0));
        _stopButton = FloatingButton("Стоп", Icons.Square, stop, margin: new Thickness(0, 0, 6, 0)).Button;
        _textControl = FloatingButton("Текст", Icons.ChevronDown, () => SetExpanded(!_expanded));
        Grid.SetColumn(_stopButton, 1);
        Grid.SetColumn(_textControl.Button, 2);
        controls.Children.Add(_recordControl.Button);
        controls.Children.Add(_stopButton);
        controls.Children.Add(_textControl.Button);
        root.Children.Add(controls);

        _previewHost = new StackPanel { Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        _preview = new TextBox
        {
            Text = transcript,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            Height = 74,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = 11.5,
            Padding = new Thickness(8, 6, 8, 6)
        };
        _preview.SetResourceReference(BackgroundProperty, "SoftSurface");
        _preview.SetResourceReference(BorderBrushProperty, "Border");
        AutomationProperties.SetName(_preview, "Текст расшифровки");
        _previewHost.Children.Add(_preview);
        _copyControl = FloatingButton("Копировать", Icons.Copy, stopAndCopy, margin: new Thickness(0, 6, 0, 0));
        _copyControl.Button.HorizontalAlignment = HorizontalAlignment.Right;
        _previewHost.Children.Add(_copyControl.Button);
        root.Children.Add(_previewHost);

        Content = root;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle)?.AddHook((IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                {
                    if (message == WmExitSizeMove && WindowState == WindowState.Normal)
                        savePlacement(Topmost, Left, Top);
                    return IntPtr.Zero;
                });
            ApplyLanguage();
        };
    }

    private void SetExpanded(bool expanded)
    {
        _expanded = expanded;
        _previewHost.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        RefreshTextControl();
    }

    private static (Button Button, TextBlock Label, Icon Icon) FloatingButton(
        string text, Geometry geometry, Action action, bool primary = false, Thickness? margin = null)
    {
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        var icon = new Icon { Geometry = geometry, Width = 13, Height = 13, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, StrokeThickness = 1.9 };
        var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(icon);
        content.Children.Add(label);

        var button = new Button
        {
            Content = content,
            Style = (Style)Application.Current.FindResource(primary ? "SmallPrimaryButton" : "CompactButton"),
            Margin = margin ?? new Thickness(0),
            Padding = new Thickness(6, 4, 6, 4),
            MinHeight = 32,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => action();
        return (button, label, icon);
    }

    public void SetTranscript(string text)
    {
        Dispatcher.BeginInvoke(() => _preview.Text = text);
    }

    private void RefreshDynamicTexts()
    {
        RefreshTextControl();
        var recordText = !_lastRecording ? "Начать" : _lastPaused ? "Продолжить" : "Пауза";
        var recordIcon = !_lastRecording ? Icons.CircleDot : _lastPaused ? Icons.Play : Icons.Pause;
        UpdateControl(_recordControl, recordText, recordIcon);
        if (!_lastRecording)
            AutomationProperties.SetName(_recordControl.Button, Loc.T("Начать запись"));
        _recordControl.Button.IsEnabled = !_lastTranscribing;
        _stopButton.IsEnabled = _lastRecording;
        UpdateControl(_copyControl, _lastRecording ? "Стоп и копировать" : "Копировать", Icons.Copy);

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

    private void RefreshTextControl()
    {
        var action = Loc.T(_expanded ? "Скрыть текст" : "Показать текст");
        UpdateControl(_textControl, "Текст", _expanded ? Icons.ChevronUp : Icons.ChevronDown);
        _textControl.Button.ToolTip = action;
        AutomationProperties.SetName(_textControl.Button, action);
    }

    private static void UpdateControl((Button Button, TextBlock Label, Icon Icon) control, string text, Geometry geometry)
    {
        control.Label.Text = Loc.T(text);
        control.Icon.Geometry = geometry;
        AutomationProperties.SetName(control.Button, control.Label.Text);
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
