using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Globalization;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using NAudio.Wave;
using Button = System.Windows.Controls.Button;
using Panel = System.Windows.Controls.Panel;
using TextBox = System.Windows.Controls.TextBox;
using ProgressBar = System.Windows.Controls.ProgressBar;
using Brush = System.Windows.Media.Brush;
using Application = System.Windows.Application;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using UniformGrid = System.Windows.Controls.Primitives.UniformGrid;
using ClipboardDataObject = System.Windows.IDataObject;
using PixelFormats = System.Windows.Media.PixelFormats;

namespace VoiceDeskStudio;

public partial class MainWindow : Window
{
    private readonly string _dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceDesk", "Studio");
    private readonly ObservableCollection<DictationSession> _sessions = [];
    private readonly ObservableCollection<DictationSession> _trash = [];
    private readonly HashSet<int> _hotkeyRegistrations = [];
    private readonly ObservableCollection<string> _dictionary = [];
    private readonly HashSet<string> _selectedSessionIds = [];
    private int _historyLimit = 100;
    private int _historySort;
    private int _historyPeriod;
    private int _historyStatus;
    private StackPanel? _dictionaryList;
    private SpeechRecognitionService _speechRu = new("ru");
    private SpeechRecognitionService _activeSpeech;
    private CancellationTokenSource? _recognitionCancellation;
    private StudioSettings _settings = new();
    private readonly List<string> _storageNotices = [];
    private string _language = "ru";
    private Task<SpeechRecognitionOutcome>? _transcriptionTask;
    private DictationSession? _transcriptionSession;
    private bool _transcriptionFromRecording;
    private readonly DispatcherTimer _recordingTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _splashTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private WaveInEvent? _capture;
    private WaveFileWriter? _writer;
    private TaskCompletionSource? _captureStopped;
    private MediaPlayer? _audioPlayer;
    private Window? _audioPlayerWindow;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private ContextMenu? _trayMenu;
    private FloatingWindow? _floatingWindow;
    private ScrollViewer? _settingsScrollViewer;
    private bool _floatingTopmost = true;
    private double? _floatingLeft;
    private double? _floatingTop;
    private TextBox? _editor;
    private DictationSession? _editorSession;
    private readonly DispatcherTimer _editorSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly DispatcherTimer _copyNoticeTimer = new() { Interval = TimeSpan.FromMilliseconds(1800) };
    private TextBlock? _liveTranscript;
    private Button? _copyTranscriptButton;
    private Button? _historySelectAllBtn;
    private Button? _historySelectNoneBtn;
    private Button? _historyDeleteSelectedBtn;
    private TextBlock? _recordingState;
    private Icon? _recordingStateIcon;
    private TextBlock? _recordingClock;
    private TextBlock? _levelLabel;
    private ProgressBar? _levelBar;
    private ProgressBar? _recordingWaveform;
    private Button? _recordButton;
    private Button? _stopButton;
    private Icon? _recordButtonIcon;
    private TextBlock? _recordButtonLabel;
    private WindowState _restoreWindowState = WindowState.Normal;
    private string _currentTranscript = "";
    private string? _activeAudioPath;
    private DateTime _recordingStarted;
    private int _recordedSeconds;
    private bool _isRecording;
    private bool _isTranscribing;
    private int _selectedMicrophoneIndex;
    private int _sampleRate = 16000;
    private int _channels = 1;
    private int _lastMicrophoneLevel;
    private readonly List<double> _waveformLevels = [];
    private bool _autoPlayLatest;
    private bool _normalizePunctuation = true;
    private bool _removeFillers;
    private bool _isPaused;
    private bool _closeToTray;
    private bool _autoInsert;
    private bool _copyAfterTranscription;
    private bool _targetFocusChanged;
    private bool _finishingRecording;
    private string _currentPage = "Главная";
    private IntPtr _targetWindow;
    private IntPtr _lastExternalWindow;
    private IntPtr _lastRecordedWindow;
    private WinEventDelegate? _foregroundEventHandler;
    private IntPtr _foregroundEventHook;

    private bool _allowExit;
    private bool _exitRequested;
    private Task? _finishingTask;
    private Task? _batchTask;
    private bool _batchPaused;
    private bool _batchRunning;
    private bool _isFullScreen;
    private WindowState _stateBeforeFullScreen;

    private readonly List<(Button Button, Icon Icon, TextBlock Label)> _navButtons = [];
    private readonly List<Border> _statCards = [];
    private UniformGrid? _statGrid;
    private UIElement? _dashCenter;
    private Border? _dashHero;
    private Border? _dashRight;
    private Border? _dashRecent;
    private bool? _dashWide;
    private UniformGrid? _statsGrid;
    private int _sidebarTier = -1;
    private bool _studioStackedLayout;
    private bool _inResponsiveLayout;
    private bool _responsiveInitialized;

    private const int HotkeyId = 0x5151;
    private const int FinishHotkeyId = 0x5152;
    private const int HotkeyCheckId = 0x5153;
    private const int FinishHotkeyCheckId = 0x5154;
    private const int FloatingHotkeyId = 0x5155;
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModAlt = 0x0001;
    private const uint VkSpace = 0x20;
    private const uint VkEnter = 0x0D;
    private const uint VkF9 = 0x78;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, [In] NativeInput[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)] private struct NativeInput { public uint Type; public NativeInputUnion Data; }
    [StructLayout(LayoutKind.Explicit)] private struct NativeInputUnion { [FieldOffset(0)] public KeyboardInput Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort VirtualKey; public ushort ScanCode; public uint Flags; public uint Time; public IntPtr ExtraInfo; }
    private const uint InputKeyboard = 1;
    private const uint KeyEventKeyUp = 0x0002;
    private const ushort VkControl = 0x11;
    private const ushort VkV = 0x56;
    private const uint EventSystemForeground = 0x0003;
    private const uint WineventOutOfContext = 0x0000;

    private delegate void WinEventDelegate(IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint threadId, uint eventTime);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr eventHook, WinEventDelegate callback, uint processId, uint threadId, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    public MainWindow()
    {
        _activeSpeech = _speechRu;
        InitializeComponent();
        UpdateMaximizeGlyph();
        AllowDrop = true;
        PreviewDragOver += (_, e) => { if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } };
        Drop += (_, e) => { if (e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] files) { e.Handled = true; ImportAudioFiles(files); } };
        _copyNoticeTimer.Tick += (_, _) => { _copyNoticeTimer.Stop(); HideCopyNotice(); };
        CommandManager.AddPreviewExecutedHandler(this, (_, args) =>
        {
            if (args.Command == ApplicationCommands.Copy)
                Dispatcher.BeginInvoke(() => ShowCopyNotice(), DispatcherPriority.Background);
        });

        Directory.CreateDirectory(Path.Combine(_dataDirectory, "Audio"));

        // Load data asynchronously to avoid blocking UI
        Loaded += async (_, _) =>
        {
            await LoadDataAsync();
            ThemeManager.Apply(_settings.DarkTheme);
            if (_storageNotices.Count > 0)
                Dialogs.Warn(this, "Локальные данные", string.Join("\n", _storageNotices));
            Loc.SetLanguage(_language);
            Loc.ApplyCulture();
            _speechRu.Dispose();
            _speechRu = new SpeechRecognitionService(_settings.SpeechLanguage, _settings.ModelDirectory);
            _activeSpeech = _speechRu;
            CollectNavButtons();
            Loc.Apply(this);
            Navigate("Главная");
            RecoverEditorDraft();

            _responsiveInitialized = true;
            ApplyResponsiveLayout();

            // Start splash timer after data is loaded
            _splashTimer.Start();
        };

        _recordingTimer.Tick += (_, _) => UpdateRecordingClock();
        _splashTimer.Tick += (_, _) => { _splashTimer.Stop(); HideSplash(); };
        _editorSaveTimer.Tick += (_, _) => SaveEditorDraft();

        // Create the tray icon and hotkeys as soon as the native window exists
        SourceInitialized += (_, _) => InitializeWindowsIntegration();

        SplashScreen.Visibility = Visibility.Visible;
        if (SystemParameters.ClientAreaAnimation)
        {
            Motion.FadeSlideIn(SplashCard, 8, 240);
        }
    }

    private void HideSplash()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            SplashScreen.Visibility = Visibility.Collapsed;
            return;
        }
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = Motion.EaseOut };
        fade.Completed += (_, _) => SplashScreen.Visibility = Visibility.Collapsed;
        SplashScreen.BeginAnimation(OpacityProperty, fade);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void UpdateMaximizeGlyph()
    {
        if (MaximizeGlyph is null) return;
        var maximized = WindowState == WindowState.Maximized;
        MaximizeGlyph.Geometry = maximized ? Icons.Copy : Icons.Square;
        var tip = maximized ? "Восстановить" : "Развернуть";
        MaximizeButton.ToolTip = tip;
        AutomationProperties.SetName(MaximizeButton, tip);
    }

    private void UpdateNavIndicator(bool animate)
    {
        if (NavIndicator is null || NavStack is null) return;
        var active = _navButtons.FirstOrDefault(entry => (string?)entry.Button.Tag == _currentPage);
        if (active.Button is null)
        {
            NavIndicator.Opacity = 0;
            return;
        }
        NavStack.UpdateLayout();
        var y = active.Button.TranslatePoint(new Point(0, 0), NavStack).Y;
        NavIndicator.Height = active.Button.ActualHeight;
        NavIndicator.Opacity = 1;
        var shift = NavIndicatorShift;
        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            shift.BeginAnimation(TranslateTransform.YProperty, null);
            shift.Y = y;
            return;
        }
        var animation = new DoubleAnimation(y, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = Motion.EaseOut
        };
        shift.BeginAnimation(TranslateTransform.YProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private void AnimatePageTransition()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            PageHost.Opacity = 1;
            PageHost.RenderTransform = Transform.Identity;
            return;
        }
        var shift = new TranslateTransform(0, 8);
        PageHost.RenderTransform = shift;
        PageHost.Opacity = 0;
        var duration = TimeSpan.FromMilliseconds(220);
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = Motion.EaseOut });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, duration) { EasingFunction = Motion.EaseOut });
    }

    private async Task LoadDataAsync()
    {
        await Task.Run(() => { RecoverStorage(); LoadData(); });
    }

    private void RecoverStorage()
    {
        Directory.CreateDirectory(_dataDirectory);
        foreach (var name in new[] { "settings.json", "sessions.json", "dictionary.json", "trash.json" })
        {
            var path = Path.Combine(_dataDirectory, name);
            bool Valid(string candidate)
            {
                if (!File.Exists(candidate)) return false;
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(candidate));
                    return name == "settings.json" ? document.RootElement.ValueKind == JsonValueKind.Object
                        : document.RootElement.ValueKind is JsonValueKind.Array or JsonValueKind.Object;
                }
                catch (JsonException) { return false; }
            }
            if (Valid(path)) continue;
            if (File.Exists(path))
            {
                var preserved = path + ".corrupt-" + Guid.NewGuid().ToString("N");
                File.Move(path, preserved);
                _storageNotices.Add("Повреждённый файл сохранён: " + preserved);
            }
            var recovery = new[] { path + ".tmp", path + ".bak" }.FirstOrDefault(Valid);
            if (recovery is not null)
            {
                File.Copy(recovery, path, overwrite: false);
                _storageNotices.Add("Данные восстановлены: " + name);
            }
        }
    }

    private void InitializeWindowsIntegration()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(handle);
        source?.AddHook(WindowMessageHook);
        _foregroundEventHandler = ForegroundWindowChanged;
        _foregroundEventHook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _foregroundEventHandler, 0, 0, WineventOutOfContext);
        RegisterHotKeys(handle);

        _trayMenu = BuildTrayMenu();
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "VoiceDesk Studio",
            Icon = LoadTrayIcon(),
            Visible = true
        };
        _trayIcon.MouseClick += (_, args) =>
        {
            if (args.Button == System.Windows.Forms.MouseButtons.Left) Dispatcher.Invoke(ShowFromTray);
        };
        _trayIcon.MouseUp += (_, args) =>
        {
            if (args.Button == System.Windows.Forms.MouseButtons.Right) Dispatcher.Invoke(() => ShowTrayMenu());
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowFromTray);
        RefreshMicrophoneStatus();
        UpdateWindowChromeTheme();
        if (!IsHotkeyRegistered(HotkeyId) || !IsHotkeyRegistered(FinishHotkeyId) || !IsHotkeyRegistered(FloatingHotkeyId))
        {
            MicrophoneStatus.Text = Loc.T("⚠  Одна или несколько глобальных клавиш заняты");
            MicrophoneStatus.SetResourceReference(TextBlock.ForegroundProperty, "Warning");
        }
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/voicedesk.ico"));
            if (resource != null)
            {
                using var stream = resource.Stream;
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                copy.Position = 0;
                return new System.Drawing.Icon(copy, System.Windows.Forms.SystemInformation.SmallIconSize);
            }
        }
        catch
        {
        }
        return System.Drawing.SystemIcons.Application;
    }

    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(TrayMenuItem(Icons.PanelTop, Loc.T("Показать"), ShowFromTray));
        menu.Items.Add(TrayMenuItem(Icons.Mic, Loc.T("Начать запись"), StartNewSessionFromTray));
        menu.Items.Add(TrayMenuItem(Icons.PictureInPicture2, Loc.T("Плавающая панель"), ToggleFloatingWindow));
        menu.Items.Add(new Separator());
        var exit = TrayMenuItem(Icons.X, Loc.T("Выход"), ExitApplication);
        exit.SetResourceReference(Control.ForegroundProperty, "Error");
        menu.Items.Add(exit);
        return menu;
    }

    private void RebuildTrayMenu()
    {
        if (_trayMenu is not null) _trayMenu.IsOpen = false;
        _trayMenu = BuildTrayMenu();
        Loc.Apply(_trayMenu);
    }

    private static MenuItem TrayMenuItem(Geometry geometry, string text, Action action)
    {
        var icon = new Icon
        {
            Geometry = geometry,
            Width = 15,
            Height = 15,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(icon);
        header.Children.Add(label);
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void ShowTrayMenu(UIElement? anchor = null)
    {
        if (_trayMenu is null) return;
        _trayMenu.IsOpen = false;
        _trayMenu.PlacementTarget = anchor ?? this;
        if (anchor is not null)
        {
            _trayMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            _trayMenu.HorizontalOffset = -64;
            _trayMenu.VerticalOffset = 6;
        }
        else
        {
            _trayMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            _trayMenu.HorizontalOffset = 0;
            _trayMenu.VerticalOffset = 0;
        }
        _trayMenu.IsOpen = true;
    }

    private IntPtr WindowMessageHook(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            Dispatcher.Invoke(ToggleRecording);
            handled = true;
        }
        else if (message == WmHotkey && wParam.ToInt32() == FinishHotkeyId)
        {
            Dispatcher.Invoke(() => { if (_isRecording) StopRecording(); });
            handled = true;
        }
        else if (message == WmHotkey && wParam.ToInt32() == FloatingHotkeyId)
        {
            Dispatcher.Invoke(ToggleFloatingWindow);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void LoadData()
    {
        // Load settings first (most critical)
        var settingsPath = Path.Combine(_dataDirectory, "settings.json");
        if (File.Exists(settingsPath))
        {
            try
            {
                var settings = JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(settingsPath));
                if (settings is not null)
                {
                    _settings = settings;
                    _closeToTray = settings.CloseToTray;
                    _autoInsert = settings.AutoInsert;
                    _selectedMicrophoneIndex = settings.MicrophoneIndex;
                    _sampleRate = settings.SampleRate is 44100 or 48000 ? settings.SampleRate : 16000;
                    _channels = settings.Channels == 2 ? 2 : 1;
                    _autoPlayLatest = settings.AutoPlayLatest;
                    _normalizePunctuation = settings.NormalizePunctuation;
                    _removeFillers = settings.RemoveFillers;
                    _language = string.Equals(settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
                    _floatingTopmost = settings.FloatingTopmost;
                    _floatingLeft = settings.FloatingLeft;
                    _floatingTop = settings.FloatingTop;
                }
            }
            catch (JsonException) { }
        }

        // Load sessions in parallel with other data
        LoadSessionsAsync().Wait();

        // Load dictionary
        var dictionaryPath = Path.Combine(_dataDirectory, "dictionary.json");
        if (File.Exists(dictionaryPath))
        {
            try
            {
                var content = File.ReadAllText(dictionaryPath);
                if (content.TrimStart().StartsWith('[')) foreach (var word in JsonSerializer.Deserialize<List<string>>(content) ?? []) _dictionary.Add(word);
                else if (content.TrimStart().StartsWith('{'))
                {
                    using var document = JsonDocument.Parse(content);
                    if (document.RootElement.TryGetProperty("Items", out var items) && items.ValueKind == JsonValueKind.Array)
                        foreach (var item in items.EnumerateArray()) if (item.ValueKind == JsonValueKind.String && item.GetString() is { } word) _dictionary.Add(word);
                }
            }
            catch (JsonException) { }
        }

        // Load trash
        var trashPath = Path.Combine(_dataDirectory, "trash.json");
        if (File.Exists(trashPath))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(trashPath));
                if (document.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var element in document.RootElement.EnumerateArray())
                        if (TryReadSession(element, out var session)) _trash.Add(session);
            }
            catch (JsonException) { }
        }
    }

    private async Task LoadSessionsAsync()
    {
        var sessionsPath = Path.Combine(_dataDirectory, "sessions.json");
        if (!File.Exists(sessionsPath)) return;

        await Task.Run(() =>
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(sessionsPath));
                if (document.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var element in document.RootElement.EnumerateArray())
                        if (TryReadSession(element, out var session)) _sessions.Add(session);
            }
            catch (JsonException) { }
        });
    }

    private void SaveData()
    {
        Directory.CreateDirectory(_dataDirectory);
        WriteJsonAtomically(Path.Combine(_dataDirectory, "sessions.json"), _sessions);
        WriteJsonAtomically(Path.Combine(_dataDirectory, "dictionary.json"), _dictionary);
        SaveSettings();
        WriteJsonAtomically(Path.Combine(_dataDirectory, "trash.json"), _trash);
    }

    private void SaveSettings()
    {
        _settings.CloseToTray = _closeToTray;
        _settings.AutoInsert = _autoInsert;
        _settings.MicrophoneIndex = _selectedMicrophoneIndex;
        _settings.SampleRate = _sampleRate;
        _settings.Channels = _channels;
        _settings.AutoPlayLatest = _autoPlayLatest;
        _settings.NormalizePunctuation = _normalizePunctuation;
        _settings.RemoveFillers = _removeFillers;
        _settings.Language = _language;
        _settings.FloatingTopmost = _floatingTopmost;
        _settings.FloatingLeft = _floatingLeft;
        _settings.FloatingTop = _floatingTop;
        Directory.CreateDirectory(_dataDirectory);
        WriteJsonAtomically(Path.Combine(_dataDirectory, "settings.json"), _settings);
    }

    private static void WriteJsonAtomically<T>(string path, T value)
    {
        var temporaryPath = path + ".tmp";
        try
        {
            var json = JsonSerializer.Serialize(value, JsonOptions);
            if (File.Exists(path) && File.ReadAllText(path) == json) return;
            File.WriteAllText(temporaryPath, json);
            if (File.Exists(path)) File.Replace(temporaryPath, path, path + ".bak");
            else File.Move(temporaryPath, path);
        }
        catch
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            throw;
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static bool TryReadSession(JsonElement element, out DictationSession session)
    {
        session = new DictationSession();
        if (element.ValueKind != JsonValueKind.Object) return false;
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        session.Id = ReadString(element, "Id", "id", "SessionId", "session_id") ?? Guid.NewGuid().ToString("N");
        session.Title = ReadString(element, "Title", "title", "Name", "name") ?? "Сессия VoiceDesk";
        session.CreatedAt = ReadDate(element, "CreatedAt", "createdAt", "Created", "Date", "Timestamp") ?? DateTime.Now;
        session.UpdatedAt = ReadDate(element, "UpdatedAt", "ModifiedAt", "Updated") ?? session.CreatedAt;
        session.OriginalText = ReadString(element, "OriginalText", "originalText", "Transcript", "Text", "text") ?? "";
        session.EditedText = ReadString(element, "EditedText", "editedText", "ProcessedText") ?? session.OriginalText;
        session.DurationSeconds = ReadInt(element, "DurationSeconds", "durationSeconds", "Duration", "duration");
        session.AudioPath = ReadString(element, "AudioPath", "audioPath", "RecordingPath", "AudioFile");
        session.Engine = ReadString(element, "Engine", "Recognizer", "RecognitionEngine") ?? "Imported session";
        session.SampleRate = ReadInt(element, "SampleRate", "sampleRate");
        var statusProperty = element.EnumerateObject().FirstOrDefault(property => property.Name.Equals("RecognitionStatus", StringComparison.OrdinalIgnoreCase));
        if (statusProperty.Value.ValueKind == JsonValueKind.Number && statusProperty.Value.TryGetInt32(out var statusNumber) && Enum.IsDefined(typeof(RecognitionStatus), statusNumber))
            session.RecognitionStatus = (RecognitionStatus)statusNumber;
        else if (Enum.TryParse<RecognitionStatus>(ReadString(element, "RecognitionStatus"), out var status)) session.RecognitionStatus = status;
        else if (!string.IsNullOrWhiteSpace(session.EditedText)) session.RecognitionStatus = RecognitionStatus.Success;
        var failuresProperty = element.EnumerateObject().FirstOrDefault(property => property.Name.Equals("RecognitionFailures", StringComparison.OrdinalIgnoreCase));
        if (failuresProperty.Value.ValueKind == JsonValueKind.Array)
            session.RecognitionFailures = JsonSerializer.Deserialize<List<RecognitionInterval>>(failuresProperty.Value.GetRawText(), options) ?? [];
        var segmentsProperty = element.EnumerateObject().FirstOrDefault(property => property.Name.Equals("Segments", StringComparison.OrdinalIgnoreCase));
        if (segmentsProperty.Value.ValueKind == JsonValueKind.Array)
            session.Segments = JsonSerializer.Deserialize<List<TranscriptSegment>>(segmentsProperty.Value.GetRawText(), options) ?? [];
        if (session.AudioPath is not null && !Path.IsPathRooted(session.AudioPath)) session.AudioPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? "", session.AudioPath));
        return true;
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        foreach (var property in element.EnumerateObject())
            if (names.Contains(property.Name, StringComparer.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String) return property.Value.GetString();
        return null;
    }

    private static int ReadInt(JsonElement element, params string[] names)
    {
        foreach (var property in element.EnumerateObject())
            if (names.Contains(property.Name, StringComparer.OrdinalIgnoreCase) && property.Value.TryGetInt32(out var value)) return Math.Max(0, value);
        return 0;
    }

    private static DateTime? ReadDate(JsonElement element, params string[] names)
    {
        foreach (var property in element.EnumerateObject())
            if (names.Contains(property.Name, StringComparer.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String && property.Value.TryGetDateTime(out var date)) return date;
        return null;
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public uint Size; public RECT Monitor; public RECT Work; public uint Flags; }
    private const uint MonitorDefaultToNearest = 2;

    private void FixMaximizedBounds()
    {
        // A maximized borderless WPF window is one pixel per edge larger than the work area;
        // clamp it so the right and bottom of the interface are never hidden off-screen.
        if (WindowState != WindowState.Maximized) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero) return;
        var info = new MONITORINFO { Size = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return;
        var bounds = _isFullScreen ? info.Monitor : info.Work;
        var source = PresentationSource.FromVisual(this);
        var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var topLeft = transform.Transform(new Point(bounds.Left, bounds.Top));
        var bottomRight = transform.Transform(new Point(bounds.Right, bounds.Bottom));
        var width = bottomRight.X - topLeft.X;
        var height = bottomRight.Y - topLeft.Y;
        if (width <= 0 || height <= 0) return;
        Left = topLeft.X;
        Top = topLeft.Y;
        Width = width;
        Height = height;
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized) _restoreWindowState = WindowState;
        UpdateMaximizeGlyph();
        if (!_isFullScreen) UpdateWindowChromeTheme();
    }


    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_allowExit)
        {
            // Closing the window only hides it to the tray; the app keeps running in the background.
            e.Cancel = true;

            if (IsExternalWindow(GetForegroundWindow())) _lastExternalWindow = GetForegroundWindow();
            FlushEditorDraft();
            if (_isRecording) StopRecording();
            if (_trayMenu is not null) _trayMenu.IsOpen = false;
            if (!IsVisible) return;
            Hide();
            return;
        }



        _editorSaveTimer.Stop();
        _recordingTimer.Stop();
        if (IsExternalWindow(GetForegroundWindow())) _lastExternalWindow = GetForegroundWindow();
        if (_foregroundEventHook != IntPtr.Zero) { UnhookWinEvent(_foregroundEventHook); _foregroundEventHook = IntPtr.Zero; }
        if (_trayIcon is not null) { _trayIcon.Visible = false; _trayIcon.Dispose(); _trayIcon = null; }
        if (_isRecording || _finishingRecording)
        {
            try { _capture?.StopRecording(); } catch { }
            try { _captureStopped?.Task.Wait(TimeSpan.FromSeconds(2)); } catch { }
            _capture?.Dispose(); _capture = null;
            _writer?.Dispose(); _writer = null;
            _captureStopped = null;
            _isRecording = false; _isPaused = false; _finishingRecording = false;
        }
        if (_transcriptionTask is not null || _isTranscribing)
        {
            try { _transcriptionTask?.Wait(TimeSpan.FromSeconds(3)); } catch { }
            _speechRu.Dispose();
        }
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            UnregisterHotKeys(handle);
        }
        _hotkeyRegistrations.Clear();
        if (_floatingWindow is not null) { try { _floatingWindow.Close(); } catch { } _floatingWindow = null; }
        if (_audioPlayer is not null) { try { _audioPlayer.Close(); } catch { } _audioPlayer = null; }
        try { SaveData(); } catch { }
    }

    private void RegisterHotKeys(IntPtr handle)
    {
        // Unregister any previously registered hotkeys first to avoid conflicts
        UnregisterHotKeys(handle);
        var hotkeyRegistered = RegisterHotKey(handle, HotkeyId, (uint)_settings.HotkeyRecordModifiers, (uint)_settings.HotkeyRecordKey);
        var finishHotkeyRegistered = RegisterHotKey(handle, FinishHotkeyId, (uint)_settings.FinishHotkeyModifiers, (uint)_settings.FinishHotkeyKey);
        if (!finishHotkeyRegistered) finishHotkeyRegistered = RegisterHotKey(handle, FinishHotkeyId, (uint)_settings.FinishHotkeyAltModifiers, (uint)_settings.FinishHotkeyKey);
        if (hotkeyRegistered) _hotkeyRegistrations.Add(HotkeyId);
        if (finishHotkeyRegistered) _hotkeyRegistrations.Add(FinishHotkeyId);
        if (RegisterHotKey(handle, FloatingHotkeyId, (uint)_settings.FloatingHotkeyModifiers, (uint)_settings.FloatingHotkeyKey))
            _hotkeyRegistrations.Add(FloatingHotkeyId);
    }

    private void UnregisterHotKeys(IntPtr handle)
    {
        foreach (var id in _hotkeyRegistrations)
        {
            try { UnregisterHotKey(handle, id); } catch { }
        }
        _hotkeyRegistrations.Clear();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (_allowExit) Application.Current.Shutdown();
    }

    public bool IsAllowingExit => _allowExit;

    private async void ExitApplication()
    {
        if (_allowExit || _exitRequested) return;
        _exitRequested = true;
        try
        {
            if (_isRecording) StopRecording();
            if (_finishingTask is not null) await _finishingTask;
            if (_batchTask is not null) { _recognitionCancellation?.Cancel(); await _batchTask; }
            if (_transcriptionTask is { } task && _transcriptionSession is { } session)
            {
                _recognitionCancellation?.Cancel();
                var outcome = await task;
                if (ReferenceEquals(_transcriptionTask, task))
                    ApplyTranscription(session, outcome, null, _transcriptionFromRecording);
            }
            FlushEditorDraft();
            _allowExit = true;
            Close();
        }
        catch (Exception exception)
        {
            _exitRequested = false;
            Dialogs.Warn(this, "Выход", Loc.F("Не удалось завершить работу: {0}", exception.Message));
        }
    }

    private void StartNewSessionFromTray()
    {
        ShowFromTray();
        if (_isRecording || _finishingRecording || _isTranscribing) { Navigate("Голосовая студия"); return; }
        _currentTranscript = "";
        Navigate("Голосовая студия");
        StartRecording();
    }

    private void StopAndCopyFromFloating()
    {
        if (_isRecording) { _copyAfterTranscription = true; StopRecording(); return; }
        if (_isTranscribing || _finishingRecording) { _copyAfterTranscription = true; FloatingStatus("Ожидание расшифровки"); return; }
        if (string.IsNullOrWhiteSpace(_currentTranscript) || _currentTranscript.StartsWith("Готово к записи", StringComparison.Ordinal) || _currentTranscript.StartsWith("Аудио", StringComparison.Ordinal))
        {
            FloatingStatus("Нет текста для копирования");
            return;
        }
        if (CopyToClipboard(_currentTranscript)) FloatingStatus("Текст скопирован");
    }

    private void FloatingStatus(string text) => _floatingWindow?.SetNotice(text);

    private void ShowCopyNotice()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        CopyNoticeText.Text = Loc.T("Текст скопирован");
        CopyNotice.Visibility = Visibility.Visible;
        Motion.ToastIn(CopyNotice);
        _copyNoticeTimer.Stop();
        _copyNoticeTimer.Start();
    }

    private void HideCopyNotice()
    {
        if (CopyNotice.Visibility != Visibility.Visible) return;
        Motion.ToastOut(CopyNotice, () => CopyNotice.Visibility = Visibility.Collapsed);
    }

    private bool CopyToClipboard(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            System.Windows.Clipboard.SetText(text);
            ShowCopyNotice();
            return true;
        }
        catch (Exception exception)
        {
            Dialogs.Warn(this, "Буфер обмена", Loc.F("Не удалось скопировать текст в буфер обмена.\n\n{0}", exception.Message));
            return false;
        }
    }

    private void ShowFromTray()
    {
        Dispatcher.Invoke(() =>
        {
            var wasVisible = IsVisible;
            var wasMinimized = WindowState == WindowState.Minimized;
            if (!wasVisible) Show();
            if (WindowState == WindowState.Minimized)
            {

                WindowState = _restoreWindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;

            }
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                ShowWindow(handle, 9);
                SetForegroundWindow(handle);
            }
            Activate();

        });
    }

    public void ActivateFromAnotherInstance() => ShowFromTray();
    public void ShowAndStartRecording() => Dispatcher.Invoke(StartNewSessionFromTray);

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page }) Navigate(page);
    }

    private void Navigate(string page)
    {
        if (_currentPage == "Текстовый редактор" && page != "Текстовый редактор") FlushEditorDraft();
        _currentPage = page;
        HeaderActions.Visibility = page == "Голосовая студия" ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = Loc.PageTitle(page);
        foreach (var button in FindVisualChildren<Button>(this).Where(button => button.Tag is string))
        {
            var active = (string)button.Tag == page;
            button.Background = Brushes.Transparent;
            button.SetResourceReference(Control.ForegroundProperty, active ? "Accent" : "Ink");
            button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
        UpdateNavIndicator(true);
        UpdateWindowChromeTheme();

        switch (page)
        {
            case "Главная": ShowDashboard(); break;
            case "Голосовая студия": ShowStudio(); break;
            case "Плавающая панель": ShowFloatingPage(); break;
            case "История диктовок": ShowHistory(); break;
            case "Текстовый редактор": ShowEditor(); break;
            case "Словарь": ShowDictionary(); break;
            case "Статистика": ShowStatistics(); break;
            case "Настройки": ShowSettings(); break;
            case "О программе": ShowAbout(); break;
        }
        AnimatePageTransition();
    }

    private void NewDictation_Click(object sender, RoutedEventArgs e) => Navigate("Голосовая студия");

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F11 && !(e.Key == Key.Escape && _isFullScreen)) return;
        e.Handled = true;
        if (e.IsRepeat) return;
        if (!_isFullScreen)
        {
            _stateBeforeFullScreen = WindowState;
            _isFullScreen = true;
            TitleBar.Visibility = Visibility.Collapsed;
            TitleBarRow.Height = new GridLength(0);
            WindowState = WindowState.Maximized;
        }
        else
        {
            _isFullScreen = false;
            TitleBar.Visibility = Visibility.Visible;
            TitleBarRow.Height = new GridLength(46);
            WindowState = WindowState.Normal;
            WindowState = _stateBeforeFullScreen == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        }
    }
    private void Window_SizeChanged(object sender, SizeChangedEventArgs e) => ApplyResponsiveLayout();

    private void ShowDashboard()
    {
        ResetPageState();
        var allSessions = _sessions.ToList();
        var words = allSessions.Sum(session => CountWords(session.EditedText));
        var seconds = allSessions.Sum(session => session.DurationSeconds);
        var todayWords = allSessions.Where(session => session.CreatedAt.Date == DateTime.Today).Sum(session => CountWords(session.EditedText));
        var latestSession = allSessions.OrderByDescending(session => session.CreatedAt).FirstOrDefault();

        var windowWidth = LayoutWindowWidth;
        var isNarrow = windowWidth < 940;

        var content = new StackPanel();

        // ---- Stats row ----
        var stats = new UniformGrid { Columns = isNarrow ? 2 : 4, Margin = new Thickness(0, 0, 0, isNarrow ? 6 : 16) };
        _statGrid = stats;
        AddStatCard(stats, "Сессии", _sessions.Count.ToString(), "сохранённых диктовок");
        AddStatCard(stats, "Распознано слов", words.ToString("N0"), "во всех сессиях");
        AddStatCard(stats, "Время записи", FormatDuration(seconds), "аудио на устройстве");
        AddStatCard(stats, "Сегодня", todayWords.ToString("N0"), "слов в новых заметках", last: true);
        content.Children.Add(stats);

        // ---- Hero ----
        var hero = Card();
        hero.Padding = new Thickness(isNarrow ? 20 : 24);
        var heroContent = new StackPanel();
        heroContent.Children.Add(new TextBlock { Text = "Голос в текст", FontSize = 12, FontWeight = FontWeights.Medium, Foreground = Brush("Accent") });
        heroContent.Children.Add(new TextBlock { Text = "Дайте словам прозвучать.", FontSize = isNarrow ? 22 : 28, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 8), TextWrapping = TextWrapping.Wrap });
        heroContent.Children.Add(new TextBlock { Text = "Записывайте идеи, расшифровывайте речь локально и возвращайтесь к работе, не переключаясь между инструментами.", TextWrapping = TextWrapping.Wrap, Foreground = Brush("MutedInk"), FontSize = isNarrow ? 12.5 : 13, LineHeight = isNarrow ? 19 : 20, Margin = new Thickness(0, 0, 0, 16) });
        var heroActions = new WrapPanel();
        heroActions.Children.Add(IconActionButton(Icons.Mic, "Начать диктовку", () => StartRecording(), primary: true, margin: new Thickness(0, 0, 8, 8)));
        heroActions.Children.Add(IconActionButton(Icons.PictureInPicture2, "Плавающая панель", EnsureFloatingWindow, margin: new Thickness(0, 0, 0, 8)));
        heroContent.Children.Add(heroActions);
        var privacy = new Border { Background = Brushes.Transparent, Padding = new Thickness(0, 4, 0, 0), Margin = new Thickness(0, 8, 0, 0) };
        privacy.Child = new TextBlock { Text = "Локальная обработка  ·  Записи и тексты хранятся в папке пользователя.", Foreground = Brush("MutedInk"), FontSize = 11, TextWrapping = TextWrapping.Wrap };
        heroContent.Children.Add(privacy);
        hero.Child = heroContent;

        // ---- Quick access ----
        var right = Card();
        right.Padding = new Thickness(isNarrow ? 16 : 20);
        var rightContent = new StackPanel();
        rightContent.Children.Add(new TextBlock { Text = "Быстрый доступ", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        AddQuickAction(rightContent, Icons.Mic, "Голосовая студия", "Запись и расшифровка", () => Navigate("Голосовая студия"));
        AddQuickAction(rightContent, Icons.History, "История", "Найти прошлые заметки", () => Navigate("История диктовок"));
        AddQuickAction(rightContent, Icons.FileText, "Редактор", "Продолжить работу с текстом", () => Navigate("Текстовый редактор"));
        AddQuickAction(rightContent, Icons.Settings, "Микрофон", "Устройства и параметры", () => Navigate("Настройки"));
        if (latestSession is not null) AddQuickAction(rightContent, Icons.History, "Продолжить последнюю", latestSession.Title, () => OpenSessionInEditor(latestSession));
        AddQuickAction(rightContent, Icons.BookOpen, "Словарь", Loc.F("Пользовательских замен: {0}", _dictionary.Count), () => Navigate("Словарь"));
        right.Child = rightContent;

        // ---- Recent sessions ----
        var recent = Card();
        recent.Padding = new Thickness(12, 12, 12, 0);
        var recentStack = new StackPanel();
        var recentHeader = new DockPanel { LastChildFill = true, Margin = new Thickness(4, 0, 0, 0) };
        var historyButton = IconActionButton(Icons.ArrowRight, "Вся история", () => Navigate("История диктовок"), margin: new Thickness(6, 0, 0, 0), compact: true);
        DockPanel.SetDock(historyButton, Dock.Right); recentHeader.Children.Add(historyButton);
        recentHeader.Children.Add(new TextBlock { Text = "Недавние сессии", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        recentStack.Children.Add(recentHeader);
        var recentSessions = _sessions.OrderByDescending(session => session.CreatedAt).Take(2).ToList();
        if (recentSessions.Count == 0)
        {
            var empty = EmptyStatePanel("Здесь появятся ваши голосовые заметки", "Создайте первую сессию, чтобы сохранить расшифровку и исходную аудиозапись.");
            empty.Margin = new Thickness(8, 16, 8, 20);
            recentStack.Children.Add(empty);
        }
        else
        {
            for (var index = 0; index < recentSessions.Count; index++)
            {
                var row = SessionRow(recentSessions[index], false);
                if (index == recentSessions.Count - 1 && row is FrameworkElement element) element.Margin = new Thickness(0);
                recentStack.Children.Add(row);
            }
        }
        recent.Child = recentStack;

        var center = new Grid();
        center.Children.Add(hero);
        center.Children.Add(recent);
        center.Children.Add(right);
        _dashCenter = center;
        _dashHero = hero;
        _dashRight = right;
        _dashRecent = recent;
        _dashWide = null;
        content.Children.Add(center);

        PageHost.Content = ScrollContent(content);
        LocalizeCurrentPage();
    }

    private void ShowStudio()
    {
        ResetPageState();
        var statusCard = Card(); statusCard.Padding = new Thickness(16, 12, 16, 12); statusCard.Margin = new Thickness(0, 0, 0, 16);
        var statusLine = new DockPanel();
        var statePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _recordingStateIcon = new Icon { Geometry = Icons.Circle, Width = 12, Height = 12, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("Accent") };
        _recordingState = new TextBlock { Text = Loc.T(_isRecording ? (_isPaused ? "Пауза" : "Идёт запись") : "Готово к записи"), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        statePanel.Children.Add(_recordingStateIcon);
        statePanel.Children.Add(_recordingState);
        statusLine.Children.Add(statePanel);
        _recordingClock = new TextBlock { Text = FormatDuration(_isRecording ? (int)(DateTime.Now - _recordingStarted).TotalSeconds : 0), FontSize = 13, FontFamily = ResFont("MonoFont"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush("MutedInk") };
        DockPanel.SetDock(_recordingClock, Dock.Right); statusLine.Children.Add(_recordingClock);
        statusCard.Child = statusLine;

        var transcript = Card(); transcript.Padding = new Thickness(24);
        var transcriptPanel = new Grid();
        transcriptPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        transcriptPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        transcriptPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var transcriptHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = true };
        var titleBlock = new TextBlock { Text = "Расшифровка", FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        transcriptHeader.Children.Add(titleBlock);
        _copyTranscriptButton = IconActionButton(Icons.Copy, "Копировать", () => CopyToClipboard(_currentTranscript), compact: true, margin: new Thickness(8, 0, 0, 0));
        _copyTranscriptButton.ToolTip = string.IsNullOrWhiteSpace(_currentTranscript) ? Loc.T("Нет текста для копирования") : Loc.T("Скопировать расшифровку в буфер обмена");
        _copyTranscriptButton.IsEnabled = !string.IsNullOrWhiteSpace(_currentTranscript);
        DockPanel.SetDock(_copyTranscriptButton, Dock.Right);
        transcriptHeader.Children.Add(_copyTranscriptButton);
        var offlineBadge = new Border { Background = Brush("SoftSurface"), CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 4, 9, 4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        offlineBadge.Margin = new Thickness(8, 0, 0, 0);
        offlineBadge.Child = new TextBlock { Text = "Только локально", FontSize = 11, Foreground = Brush("MutedInk") };
        transcriptHeader.Children.Add(offlineBadge);
        Grid.SetRow(transcriptHeader, 0); transcriptPanel.Children.Add(transcriptHeader);
        _liveTranscript = new TextBlock { Text = string.IsNullOrWhiteSpace(_currentTranscript) ? "Готово к записи. Результат распознавания появится здесь." : Loc.T(_currentTranscript), FontSize = 14, LineHeight = 23, Foreground = string.IsNullOrWhiteSpace(_currentTranscript) ? Brush("MutedInk") : Brush("Ink"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Top };
        var transcriptScroll = new ScrollViewer { Content = _liveTranscript, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 4, 0) };
        Grid.SetRow(transcriptScroll, 1); transcriptPanel.Children.Add(transcriptScroll);
        var waveform = new ProgressBar { Minimum = 0, Maximum = 100, Height = 4, Margin = new Thickness(0, 12, 0, 0), Value = _lastMicrophoneLevel, Foreground = Brush("Accent") };
        Grid.SetRow(waveform, 2); transcriptPanel.Children.Add(waveform);
        _recordingWaveform = waveform;
        transcript.Child = transcriptPanel;

        var controls = Card(); controls.Padding = new Thickness(20);
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Параметры записи", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 16) });
        panel.Children.Add(FieldLabel("Микрофон", 12));
        var micRow = new Grid { Margin = new Thickness(0, 6, 0, 16) };
        micRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        micRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var microphonePicker = new System.Windows.Controls.ComboBox { ItemsSource = GetMicrophoneNames(), SelectedIndex = GetSelectedMicrophoneIndex() };
        microphonePicker.SelectionChanged += (_, _) => { if (microphonePicker.SelectedIndex >= 0) { SelectedMicrophoneIndex = microphonePicker.SelectedIndex; RefreshMicrophoneStatus(); } };
        micRow.Children.Add(microphonePicker);
        var refresh = IconActionButton(Icons.RefreshCw, "Обновить", () => { RefreshMicrophoneStatus(); ShowStudio(); }, margin: new Thickness(8, 0, 0, 0), compact: true);
        refresh.Height = 38; refresh.ToolTip = "Обновить список устройств записи";
        Grid.SetColumn(refresh, 1); micRow.Children.Add(refresh);
        panel.Children.Add(micRow);

        var pair = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var rateStack = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        rateStack.Children.Add(FieldLabel("Частота, Гц", 12));
        var sampleRatePicker = new System.Windows.Controls.ComboBox { ItemsSource = new[] { 16000, 44100, 48000 }, SelectedItem = _sampleRate, Margin = new Thickness(0, 6, 0, 0) };
        sampleRatePicker.SelectionChanged += (_, _) => { if (sampleRatePicker.SelectedItem is int sampleRate) { _sampleRate = sampleRate; SaveSettings(); } };
        rateStack.Children.Add(sampleRatePicker);
        Grid.SetColumn(rateStack, 0); pair.Children.Add(rateStack);
        var channelStack = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
        channelStack.Children.Add(FieldLabel("Каналы", 12));
        var channelsPicker = new System.Windows.Controls.ComboBox { ItemsSource = new[] { Loc.T("Моно"), Loc.T("Стерео") }, SelectedIndex = _channels - 1, Margin = new Thickness(0, 6, 0, 0) };
        channelsPicker.SelectionChanged += (_, _) => { if (channelsPicker.SelectedIndex >= 0) { _channels = channelsPicker.SelectedIndex + 1; SaveSettings(); } };
        channelStack.Children.Add(channelsPicker);
        Grid.SetColumn(channelStack, 1); pair.Children.Add(channelStack);
        panel.Children.Add(pair);

        panel.Children.Add(FieldLabel("Входящий сигнал", 12));
        _levelBar = new ProgressBar { Height = 6, Maximum = 100, Value = 0, Margin = new Thickness(0, 9, 0, 6), Foreground = Brush("Accent") }; panel.Children.Add(_levelBar);
        _levelLabel = new TextBlock { Text = "Ожидание сигнала", FontSize = 11, Foreground = Brush("MutedInk"), Margin = new Thickness(0, 0, 0, 16) }; panel.Children.Add(_levelLabel);

        panel.Children.Add(new Border { Height = 1, Background = Brush("Border"), Margin = new Thickness(0, 0, 0, 16) });
        var recordRow = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        _recordButton = ActionButton("", ToggleRecording, primary: true, compact: true, margin: new Thickness(0, 0, 0, 8));
        _recordButton.Content = IconLabel(Icons.Mic, "", out var recordLabel, out var recordIcon);
        _recordButtonLabel = recordLabel;
        _recordButtonIcon = recordIcon;
        _recordButton.MinHeight = 40;
        _recordButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        recordRow.Children.Add(_recordButton);
        _stopButton = IconActionButton(Icons.Square, "Завершить и сохранить", () => StopRecording(), compact: true, margin: new Thickness(0, 0, 0, 8));
        _stopButton.MinHeight = 40;
        _stopButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        recordRow.Children.Add(_stopButton);
        if (_isTranscribing)
        {
            var cancelRecognition = ActionButton("Отменить распознавание", () => _recognitionCancellation?.Cancel(), compact: true, margin: new Thickness(0, 0, 0, 8));
            recordRow.Children.Add(cancelRecognition);
        }
        panel.Children.Add(recordRow);
        var quickRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 0) };
        var playLatest = IconActionButton(Icons.Play, "Прослушать", () => { var recent = _sessions.FirstOrDefault(session => session.AudioPath is not null && File.Exists(session.AudioPath)); if (recent is not null) PlayAudio(recent); else Dialogs.Info(this, "VoiceDesk Studio", "Сохранённых аудиозаписей пока нет."); }, compact: true, margin: new Thickness(0, 0, 8, 8));
        playLatest.ToolTip = "Прослушать последнюю сохранённую запись";
        playLatest.MinHeight = 36;
        var floatingButton = IconActionButton(Icons.PictureInPicture2, "Плавающая панель", EnsureFloatingWindow, compact: true, margin: new Thickness(0, 0, 8, 8));
        floatingButton.ToolTip = "Открыть плавающую панель диктовки";
        floatingButton.MinHeight = 36;
        quickRow.Children.Add(playLatest); quickRow.Children.Add(floatingButton);
        var importButton = IconActionButton(Icons.Upload, "Импорт WAV…", ChooseAudioFiles, compact: true, margin: new Thickness(0, 0, 8, 8));
        importButton.MinHeight = 36;
        quickRow.Children.Add(importButton);
        if (_batchRunning) quickRow.Children.Add(ActionButton(_batchPaused ? "Продолжить очередь" : "Пауза очереди", () => { _batchPaused = !_batchPaused; ShowStudio(); }, compact: true));
        panel.Children.Add(quickRow);

        var engineKey = _isTranscribing
            ? $"Локальная модель {_activeSpeech.ModelDisplayName} распознаёт запись…"
            : $"Офлайн-распознавание: {_activeSpeech.EngineName}. Интернет и языковые пакеты Windows не требуются.";
        var engineNote = new Border { Background = Brush("SoftSurface"), CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 16, 0, 0) };
        engineNote.Child = new TextBlock { Text = Loc.T(engineKey), TextWrapping = TextWrapping.Wrap, FontSize = 11, LineHeight = 16, Foreground = Brush("MutedInk") }; panel.Children.Add(engineNote);
        controls.Child = panel;

        if (_studioStackedLayout)
        {
            statusCard.Margin = new Thickness(0, 0, 0, 12);
            transcript.Margin = new Thickness(0, 0, 0, 12);
            transcript.Height = 240;
            var stack = new StackPanel();
            stack.Children.Add(statusCard);
            stack.Children.Add(transcript);
            stack.Children.Add(controls);
            PageHost.Content = ScrollContent(stack);
        }
            else
            {
                var layout = new Grid();
                layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                Grid.SetRow(statusCard, 0); layout.Children.Add(statusCard);
                var work = new Grid();
                work.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.65, GridUnitType.Star) });
                work.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
                transcript.Margin = new Thickness(0, 0, 14, 0);
                controls.Child = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
                Grid.SetColumn(transcript, 0); work.Children.Add(transcript);
                Grid.SetColumn(controls, 1); work.Children.Add(controls);
                var workScroll = new ScrollViewer { Content = work, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
                Grid.SetRow(workScroll, 1); layout.Children.Add(workScroll);
                PageHost.Content = layout;
            }
        UpdateStudioState();
        LocalizeCurrentPage();
    }

    private static TextBlock FieldLabel(string text, double fontSize) => new() { Text = text, FontSize = fontSize, FontWeight = FontWeights.Medium, Foreground = Application.Current.MainWindow.FindResource("MutedInk") as Brush };

    private void ShowFloatingPage()
    {
        var panel = new StackPanel();
        var hero = Card(); hero.Padding = new Thickness(24);
        var heroContent = new StackPanel();
        heroContent.Children.Add(new TextBlock { Text = "Диктовка поверх других окон", FontSize = 24, FontWeight = FontWeights.SemiBold });
        heroContent.Children.Add(new TextBlock { Text = "Компактная панель остаётся поверх приложений: записывайте, ставьте паузу и копируйте текст, не переключая окна.", TextWrapping = TextWrapping.Wrap, Foreground = Brush("MutedInk"), FontSize = 13, LineHeight = 20, Margin = new Thickness(0, 6, 0, 0) });
        var keys = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        keys.Children.Add(KeyHint("Ctrl + Shift + Space", "запись / пауза"));
        keys.Children.Add(KeyHint("Ctrl + Shift + Enter", "завершить"));
        keys.Children.Add(KeyHint("Ctrl + Shift + F9", "показать / скрыть панель"));
        heroContent.Children.Add(keys);
        heroContent.Children.Add(IconActionButton(Icons.PictureInPicture2, "Открыть плавающую панель", EnsureFloatingWindow, primary: true, margin: new Thickness(0, 16, 0, 0)));
        hero.Child = heroContent;
        panel.Children.Add(hero);
        panel.Children.Add(SettingRow("Быстрый запуск", "Открыть компактную панель поверх активного приложения и сразу перейти к записи.", "Показать и начать", () => { if (_floatingWindow is null) ToggleFloatingWindow(); StartNewSessionFromTray(); }));
        PageHost.Content = ScrollContent(panel);
        LocalizeCurrentPage();
    }

    private static Border KeyHint(string key, string meaning)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = key, FontFamily = ResFont("MonoFont"), FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = "  ·  " + Loc.T(meaning), FontSize = 11, Foreground = Application.Current.MainWindow.FindResource("MutedInk") as Brush, VerticalAlignment = VerticalAlignment.Center });
        return new Border { Style = (Style)Application.Current.FindResource("KeyPill"), Margin = new Thickness(0, 0, 8, 8), Child = content };
    }

    private void ShowHistory()
    {
        var stack = new StackPanel();

        // ---- Search bar ----
        var bar = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 10) };

        var searchField = SearchField("Поиск по названию или тексту…", out var search);
        searchField.MinWidth = 200; searchField.Margin = new Thickness(0, 0, 8, 8); searchField.VerticalAlignment = VerticalAlignment.Center;
        searchField.HorizontalAlignment = HorizontalAlignment.Stretch;

        DockPanel.SetDock(searchField, Dock.Right);

        var sort = new System.Windows.Controls.ComboBox { Height = 40, Margin = new Thickness(0, 0, 8, 8), ItemsSource = new[] { Loc.T("Сначала новые"), Loc.T("Сначала старые"), Loc.T("По названию"), Loc.T("По числу слов") }, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        sort.MinWidth = 140;
        sort.HorizontalContentAlignment = HorizontalAlignment.Left;

        bar.Children.Add(sort);

        var restore = IconActionButton(Icons.Trash2, Loc.F("Корзина ({0})", _trash.Count), ShowTrash, margin: new Thickness(0, 0, 8, 8));
        restore.Height = 40; restore.VerticalAlignment = VerticalAlignment.Center;
        restore.ToolTip = "Открыть корзину удалённых диктовок";
        DockPanel.SetDock(restore, Dock.Right);
        bar.Children.Add(restore);

        var export = IconActionButton(Icons.Upload, "Экспорт…", () => ExportSelectedSession(), margin: new Thickness(0, 0, 0, 8));
        export.Height = 40; export.VerticalAlignment = VerticalAlignment.Center;
        export.ToolTip = "Экспортировать выбранную диктовку";
        DockPanel.SetDock(export, Dock.Right);
        bar.Children.Add(export);

        // ---- Bulk action bar (top) ----
        var bulkBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
        _historySelectAllBtn = ActionButton("Выбрать всё", () =>
        {
            foreach (var s in _sessions) _selectedSessionIds.Add(s.Id);
            RefreshHistory(stack, search.Text, sort.SelectedIndex, bulkBar, _historySelectAllBtn, _historySelectNoneBtn, _historyDeleteSelectedBtn);
        }, compact: true, margin: new Thickness(0, 0, 6, 0));
        _historySelectNoneBtn = ActionButton("Снять выделение", () =>
        {
            _selectedSessionIds.Clear();
            RefreshHistory(stack, search.Text, sort.SelectedIndex, bulkBar, _historySelectAllBtn, _historySelectNoneBtn, _historyDeleteSelectedBtn);
        }, compact: true, margin: new Thickness(0, 0, 6, 0));
        _historyDeleteSelectedBtn = ActionButton("Удалить выбранные", () =>
        {
            var toDelete = _sessions.Where(s => _selectedSessionIds.Contains(s.Id)).ToList();
            if (toDelete.Count == 0) return;
            if (!Dialogs.Confirm(this, "Удаление сессий", Loc.F("Переместить {0} сессий в корзину?", toDelete.Count), "В корзину", "Отмена")) return;
            foreach (var s in toDelete)
            {
                _sessions.Remove(s);
                _trash.Add(s);
            }
            _selectedSessionIds.Clear();
            SaveData();
            RefreshHistory(stack, search.Text, sort.SelectedIndex, bulkBar, _historySelectAllBtn, _historySelectNoneBtn, _historyDeleteSelectedBtn);
        }, compact: true, margin: new Thickness(0, 0, 0, 0));
        _historyDeleteSelectedBtn.Style = (Style)FindResource("SmallDangerButton");
        bulkBar.Children.Add(_historySelectAllBtn);
        bulkBar.Children.Add(_historySelectNoneBtn);
        bulkBar.Children.Add(_historyDeleteSelectedBtn);
        stack.Children.Add(bulkBar);
        stack.Children.Add(bar);

        var period = new System.Windows.Controls.ComboBox { ItemsSource = new[] { Loc.T("Весь период"), Loc.T("Сегодня"), Loc.T("Последние 7 дней"), Loc.T("Последние 30 дней") }, SelectedIndex = _historyPeriod, Margin = new Thickness(0, 0, 8, 8) };
        var status = new System.Windows.Controls.ComboBox { ItemsSource = new[] { Loc.T("Все состояния"), Loc.T("Успешно"), Loc.T("Нет речи"), Loc.T("Частично"), Loc.T("Ошибка") }, SelectedIndex = _historyStatus, Margin = new Thickness(0, 0, 8, 8) };
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        filters.Children.Add(period);
        filters.Children.Add(status);
        bar.Children.Add(filters);
        void RefreshFiltered()
        {
            _historyLimit = 100;
            RefreshHistory(stack, search.Text, _historySort, bulkBar, _historySelectAllBtn, _historySelectNoneBtn, _historyDeleteSelectedBtn);
        }
        search.TextChanged += (_, _) => RefreshFiltered();
        sort.SelectionChanged += (_, _) => { _historySort = sort.SelectedIndex; RefreshFiltered(); };
        period.SelectionChanged += (_, _) => { _historyPeriod = period.SelectedIndex; RefreshFiltered(); };
        status.SelectionChanged += (_, _) => { _historyStatus = status.SelectedIndex; RefreshFiltered(); };
        sort.SelectedIndex = _historySort;
        RefreshHistory(stack, "", _historySort, bulkBar, _historySelectAllBtn, _historySelectNoneBtn, _historyDeleteSelectedBtn); PageHost.Content = ScrollContent(stack);
        LocalizeCurrentPage();
    }

    private void UpdateBulkBar(StackPanel? bulkBar, Button? selectAll, Button? selectNone, Button? deleteSelected)
    {
        if (bulkBar is null || selectAll is null || selectNone is null || deleteSelected is null) return;
        bulkBar.Visibility = _selectedSessionIds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_selectedSessionIds.Count == _sessions.Count && _sessions.Count > 0)
        {
            selectAll.IsEnabled = false;
            selectNone.IsEnabled = true;
        }
        else
        {
            selectAll.IsEnabled = true;
            selectNone.IsEnabled = true;
        }
        deleteSelected.IsEnabled = _selectedSessionIds.Count > 0;
    }

    private void RefreshHistory(StackPanel stack, string query, int sortOrder = 0, StackPanel? bulkBar = null, Button? selectAll = null, Button? selectNone = null, Button? deleteSelected = null)
    {
        // Remove only session rows (keep bulkBar at index 0 and bar at index 1)
        while (stack.Children.Count > 2) stack.Children.RemoveAt(2);
        var matches = _sessions.Where(session => session.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) || session.EditedText.Contains(query, StringComparison.CurrentCultureIgnoreCase));
        if (_historyPeriod > 0)
        {
            var since = _historyPeriod == 1 ? DateTime.Today : DateTime.Now.AddDays(_historyPeriod == 2 ? -7 : -30);
            matches = matches.Where(session => session.CreatedAt >= since);
        }
        if (_historyStatus > 0)
        {
            var status = _historyStatus switch { 1 => RecognitionStatus.Success, 2 => RecognitionStatus.NoSpeech, 3 => RecognitionStatus.Partial, _ => RecognitionStatus.Error };
            matches = matches.Where(session => session.RecognitionStatus == status);
        }
        matches = sortOrder switch
        {
            1 => matches.OrderBy(session => session.CreatedAt),
            2 => matches.OrderBy(session => session.Title, StringComparer.CurrentCultureIgnoreCase),
            3 => matches.OrderByDescending(session => CountWords(session.EditedText)),
            _ => matches.OrderByDescending(session => session.CreatedAt)
        };
        var matchingSessions = matches.Take(_historyLimit + 1).ToList();
        if (matchingSessions.Count == 0)
        {
            stack.Children.Add(EmptyState(Loc.T(query.Length == 0 ? "Пока нет сохранённых диктовок" : "Ничего не найдено"), Loc.T(query.Length == 0 ? "Начните диктовку в голосовой студии — сессия появится здесь вместе с аудио и текстом." : "Попробуйте изменить запрос или выбрать другой порядок сортировки.")));
        }
        else
        {
            foreach (var session in matchingSessions.Take(_historyLimit))
                stack.Children.Add(SessionRow(session, true, bulkBar, selectAll, selectNone, deleteSelected));
            if (matchingSessions.Count > _historyLimit)
                stack.Children.Add(ActionButton("Показать ещё", () =>
                {
                    _historyLimit += 100;
                    RefreshHistory(stack, query, sortOrder, bulkBar, selectAll, selectNone, deleteSelected);
                }, compact: true));
        }
        Loc.Apply(stack);
        UpdateBulkBar(bulkBar, selectAll, selectNone, deleteSelected);
    }

    private void UpdateTrashBulkBar(Button emptyTrash, Button selectAll, Button selectNone, Button deleteSelected)
    {
        selectAll.IsEnabled = _selectedSessionIds.Count < _trash.Count && _trash.Count > 0;
        selectNone.IsEnabled = _selectedSessionIds.Count > 0;
        deleteSelected.IsEnabled = _selectedSessionIds.Count > 0;
    }

    private void ShowTrash()
    {
        var panel = new StackPanel();
        panel.Children.Add(IconActionButton(Icons.ArrowLeft, "Назад в историю", () => Navigate("История диктовок"), margin: new Thickness(0, 0, 0, 16), compact: true));
        if (_trash.Count == 0)
        {
            panel.Children.Add(EmptyState("Корзина пуста", "Удалённые диктовки появятся здесь. Их можно восстановить вместе с аудио или удалить навсегда."));
        }
        else
        {
            // ---- Trash bulk actions ----
            var trashBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var emptyTrash = ActionButton("Очистить корзину", () =>
            {
                if (!Dialogs.Confirm(this, "Очистить корзину", Loc.F("Удалить навсегда {0} сессий без возможности восстановления?", _trash.Count), "Очистить", "Отмена")) return;
                foreach (var s in _trash.ToList())
                {
                    if (s.AudioPath is not null && File.Exists(s.AudioPath)) File.Delete(s.AudioPath);
                }
                _trash.Clear();
                _selectedSessionIds.Clear();
                SaveData();
                ShowTrash();
            }, compact: true, margin: new Thickness(0, 0, 6, 0));
            emptyTrash.Style = (Style)FindResource("SmallDangerButton");
            var selectAllTrash = ActionButton("Выбрать всё", () =>
            {
                foreach (var s in _trash) _selectedSessionIds.Add(s.Id);
                ShowTrash();
            }, compact: true, margin: new Thickness(0, 0, 6, 0));
            var selectNoneTrash = ActionButton("Снять выделение", () =>
            {
                _selectedSessionIds.Clear();
                ShowTrash();
            }, compact: true, margin: new Thickness(0, 0, 6, 0));
            var deleteSelectedTrash = ActionButton("Удалить выбранные навсегда", () =>
            {
                var toDelete = _trash.Where(s => _selectedSessionIds.Contains(s.Id)).ToList();
                if (toDelete.Count == 0) return;
                if (!Dialogs.Confirm(this, "Удалить навсегда", Loc.F("Удалить {0} сессий без возможности восстановления?", toDelete.Count), "Удалить", "Отмена")) return;
                foreach (var s in toDelete)
                {
                    _trash.Remove(s);
                    if (s.AudioPath is not null && File.Exists(s.AudioPath)) File.Delete(s.AudioPath);
                }
                _selectedSessionIds.Clear();
                SaveData();
                ShowTrash();
            }, compact: true, margin: new Thickness(0, 0, 0, 0));
            deleteSelectedTrash.Style = (Style)FindResource("SmallDangerButton");
            trashBar.Children.Add(emptyTrash);
            trashBar.Children.Add(selectAllTrash);
            trashBar.Children.Add(selectNoneTrash);
            trashBar.Children.Add(deleteSelectedTrash);
            UpdateTrashBulkBar(emptyTrash, selectAllTrash, selectNoneTrash, deleteSelectedTrash);
            panel.Children.Add(trashBar);

            panel.Children.Add(new TextBlock { Text = "Удалённые диктовки хранятся вместе с аудио, пока вы не удалите их навсегда.", FontSize = 12, Foreground = Brush("MutedInk"), Margin = new Thickness(2, 0, 0, 12), TextWrapping = TextWrapping.Wrap });
            foreach (var session in _trash.ToList())
            {
                var bodyPanel = new StackPanel { Orientation = Orientation.Vertical };
                bodyPanel.Children.Add(SessionSummary(session));

                // Styled checkbox for trash multi-select
                var selectCheck = new CheckBox
                {
                    IsChecked = _selectedSessionIds.Contains(session.Id),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Style = (Style)Application.Current.FindResource("SelectionCheck"),
                };
                void ToggleTrashSelection()
                {
                    if (selectCheck.IsChecked == true) _selectedSessionIds.Add(session.Id);
                    else _selectedSessionIds.Remove(session.Id);
                    UpdateTrashBulkBar(emptyTrash, selectAllTrash, selectNoneTrash, deleteSelectedTrash);
                }
                selectCheck.Click += (_, _) => ToggleTrashSelection();

                var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
                actions.Children.Add(IconActionButton(Icons.RotateCcw, "Восстановить", () =>
                {
                    _trash.Remove(session);
                    _sessions.Add(session);
                    _selectedSessionIds.Remove(session.Id);
                    SaveData();
                    ShowTrash();
                }, primary: true, margin: new Thickness(0, 0, 8, 8), compact: true));
                var delete = ActionButton("Удалить навсегда", () =>
                {
                    if (!Dialogs.Confirm(this, "Удалить навсегда", "Текст и аудиозапись будут удалены без возможности восстановления.", "Удалить навсегда", "Отмена")) return;
                    _trash.Remove(session);
                    if (session.AudioPath is not null && File.Exists(session.AudioPath)) File.Delete(session.AudioPath);
                    _selectedSessionIds.Remove(session.Id);
                    SaveData();
                    ShowTrash();
                }, margin: new Thickness(0, 0, 8, 8), compact: true);
                delete.SetResourceReference(Control.ForegroundProperty, "Error");
                actions.Children.Add(delete);

                var card = new Border
                {
                    Style = (Style)FindResource("RowCard"),
                    Padding = new Thickness(16, 16, 16, 12),
                    Margin = new Thickness(0, 0, 0, 12),
                    Cursor = Cursors.Hand,
                };
                var cardContent = new StackPanel { Orientation = Orientation.Vertical };
                cardContent.Children.Add(bodyPanel);
                cardContent.Children.Add(actions);

                var rowContainer = new Grid();
                rowContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowContainer.Children.Add(cardContent);
                selectCheck.Margin = new Thickness(12, 0, 0, 0);
                selectCheck.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(selectCheck, 1);
                rowContainer.Children.Add(selectCheck);
                card.Child = rowContainer;

                // Click on card toggles selection (unless clicking a button)
                card.PreviewMouseLeftButtonDown += (_, args) =>
                {
                    if (IsInteractiveSource(args.OriginalSource)) return;
                    selectCheck.IsChecked = selectCheck.IsChecked != true;
                    ToggleTrashSelection();
                    args.Handled = true;
                };

                panel.Children.Add(card);
            }
        }
        PageTitle.Text = Loc.T("Корзина"); PageHost.Content = ScrollContent(panel);
        LocalizeCurrentPage();
    }

    private void ShowEditor(string? text = null, DictationSession? session = null)
    {
        _editorSaveTimer.Stop();
        _editorSession = session;
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var toolbar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tools = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
        tools.Children.Add(IconActionButton(Icons.Copy, "Копировать", () => { if (_editor is not null) CopyToClipboard(_editor.SelectedText.Length > 0 ? _editor.SelectedText : _editor.Text); }, margin: new Thickness(0, 0, 8, 0)));
        tools.Children.Add(IconActionButton(Icons.FileText, Loc.T("Шаблоны…"), ShowTextTemplates, margin: new Thickness(0, 0, 8, 0)));
        tools.Children.Add(IconActionButton(Icons.FolderOpen, "Открыть текст…", ImportEditorText, margin: new Thickness(0, 0, 8, 0)));
        tools.Children.Add(IconActionButton(Icons.Upload, "Экспорт…", ExportEditorText, margin: new Thickness(0, 0, 8, 0)));
        if (session?.AudioPath is not null && session.Segments.Count > 0)
        {
            var segments = new System.Windows.Controls.ComboBox { MinWidth = 140, Margin = new Thickness(0, 0, 8, 0) };
            foreach (var segment in session.Segments)
                segments.Items.Add(new ComboBoxItem { Content = $"{FormatDuration((int)segment.StartSeconds)} · {FirstWords(segment.Text, 4)}", Tag = segment });
            segments.SelectionChanged += (_, _) =>
            {
                if (segments.SelectedItem is ComboBoxItem { Tag: TranscriptSegment segment })
                    PlayAudio(session, segment.StartSeconds);
            };
            tools.Children.Add(segments);
        }
        toolbar.Children.Add(tools);
        var save = IconActionButton(Icons.Save, "Сохранить", () => SaveEditorDraft(), primary: true, margin: new Thickness(0));
        save.MinWidth = 124; save.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(save, 1); toolbar.Children.Add(save);
        Grid.SetRow(toolbar, 0); grid.Children.Add(toolbar);

        _editor = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            FontSize = 15, Padding = new Thickness(19, 17, 13, 17), BorderThickness = new Thickness(1), Text = text ?? ""
        };
        var hint = new TextBlock { Text = "Начните печатать или вставьте текст…", FontSize = 14, Foreground = Brush("MutedInk"), IsHitTestVisible = false, Margin = new Thickness(21, 18, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        var editorHost = new Grid();
        editorHost.Children.Add(_editor);
        editorHost.Children.Add(hint);
        Grid.SetRow(editorHost, 1); grid.Children.Add(editorHost);

        var footer = new DockPanel { Margin = new Thickness(2, 12, 2, 0) };
        var autoSave = new TextBlock { Text = "Автосохранение включено", FontSize = 12, Foreground = Brush("MutedInk"), VerticalAlignment = VerticalAlignment.Center };
        autoSave.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        DockPanel.SetDock(autoSave, Dock.Right); footer.Children.Add(autoSave);
        var count = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        count.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        footer.Children.Add(count);
        Grid.SetRow(footer, 2); grid.Children.Add(footer);

        void RefreshEditorMeta()
        {
            var current = _editor.Text ?? "";
            count.Text = $"{WordCountText(CountWords(current))}   ·   {CharacterCountText(current.Length)}   ·   {ParagraphCountText(current.Split('\n').Length)}";
            hint.Visibility = string.IsNullOrEmpty(current) && !_editor.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        }
        _editor.PreviewKeyDown += Editor_PreviewKeyDown;
        _editor.GotKeyboardFocus += (_, _) => hint.Visibility = Visibility.Collapsed;
        _editor.LostKeyboardFocus += (_, _) => RefreshEditorMeta();
        _editor.TextChanged += (_, _) =>
        {
            RefreshEditorMeta();
            autoSave.Text = Loc.T("Есть несохранённые изменения");
            WriteEditorDraft();
            _editorSaveTimer.Stop();
            _editorSaveTimer.Start();
        };
        RefreshEditorMeta();
        PageHost.Content = ScrollContent(grid);
        LocalizeCurrentPage();
    }

    private void ShowDictionary()
    {
        var panel = new StackPanel();

        var inputCard = Card();
        inputCard.Padding = new Thickness(20);
        inputCard.Margin = new Thickness(0, 0, 0, 16);
        var inputStack = new StackPanel();
        inputStack.Children.Add(new TextBlock { Text = "Новая замена", FontSize = 15, FontWeight = FontWeights.SemiBold });
        inputStack.Children.Add(new TextBlock
        {
            Text = "Термины и фразы применяются к итоговой расшифровке после распознавания. Формат: «как распознано => как писать».",
            FontSize = 12,
            LineHeight = 18,
            Foreground = Brush("MutedInk"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0)
        });
        var inputRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var input = new TextBox { ToolTip = "Например: vosk => Vosk", MinHeight = 38, Height = 38 };
        AutomationProperties.SetName(input, "Новая замена");
        inputRow.Children.Add(input);
        var add = IconActionButton(Icons.Plus, "Добавить слово", () =>
        {
            if (_dictionary.Contains(input.Text.Trim())) { Dialogs.Info(this, "Словарь", "Такая замена уже есть в словаре."); return; }
            if (!string.IsNullOrWhiteSpace(input.Text)) { _dictionary.Add(input.Text.Trim()); SaveData(); ShowDictionary(); }
        }, primary: true, margin: new Thickness(8, 0, 0, 0));
        add.MinHeight = 38;
        add.Height = 38;
        Grid.SetColumn(add, 1);
        inputRow.Children.Add(add);
        inputStack.Children.Add(inputRow);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        actions.Children.Add(IconActionButton(Icons.Upload, "Импортировать TXT…", () => ImportDictionary(panel, input), compact: true, margin: new Thickness(0, 0, 8, 8)));
        actions.Children.Add(IconActionButton(Icons.Download, "Экспорт…", ExportDictionary, compact: true, margin: new Thickness(0, 0, 8, 8)));
        actions.Children.Add(IconActionButton(Icons.Search, "Предпросмотр", () => PreviewDictionary(input.Text), compact: true, margin: new Thickness(0, 0, 0, 8)));
        inputStack.Children.Add(actions);
        inputCard.Child = inputStack;
        panel.Children.Add(inputCard);

        _dictionaryList = new StackPanel();
        panel.Children.Add(_dictionaryList);
        RenderDictionary(panel, input);
        PageHost.Content = ScrollContent(panel);
        LocalizeCurrentPage();
    }

    private void PreviewDictionary(string pending)
    {
        var dialog = new AppDialog(this, Loc.T("Предпросмотр замен"), 520);
        dialog.Body.Children.Add(DialogUi.Label(Loc.T("Исходный текст")));
        var input = DialogUi.Input();
        input.AcceptsReturn = true;
        input.MinHeight = 90;
        input.TextWrapping = TextWrapping.Wrap;
        dialog.Body.Children.Add(input);
        dialog.Body.Children.Add(DialogUi.Label(Loc.T("Результат")));
        var output = DialogUi.MutedText("");
        dialog.Body.Children.Add(output);
        input.TextChanged += (_, _) =>
        {
            var entries = _dictionary.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(pending) && !_dictionary.Contains(pending.Trim())) entries = entries.Append(pending.Trim());
            output.Text = TranscriptProcessor.Apply(input.Text, entries, _removeFillers, _normalizePunctuation);
        };
        var close = DialogUi.PrimaryButton(Loc.T("Закрыть"));
        close.Click += (_, _) => dialog.Accept();
        dialog.Footer.Children.Add(close);
        dialog.ShowModal();
    }

    private void RenderDictionary(StackPanel panel, TextBox input)
    {
        if (_dictionaryList is null) return;
        _dictionaryList.Children.Clear();
        if (_dictionary.Count == 0)
        {
            _dictionaryList.Children.Add(EmptyState("Словарь пока пуст", "Добавьте термины или фразы, чтобы расшифровка сразу писала их правильно."));
            return;
        }
        _dictionaryList.Children.Add(new TextBlock
        {
            Text = Loc.F("Пользовательские замены · {0}", _dictionary.Count),
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = Brush("MutedInk"),
            Margin = new Thickness(3, 0, 0, 8)
        });
        foreach (var word in _dictionary.ToList())
        {
            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            if (word.Contains("=>", StringComparison.Ordinal))
            {
                var parts = word.Split("=>", 2, StringSplitOptions.TrimEntries);
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(new TextBlock { Text = parts[0], FontSize = 12, Foreground = Brush("MutedInk"), VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(new Icon { Geometry = Icons.ArrowRight, Width = 14, Height = 14, Foreground = Brush("MutedInk"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) });
                line.Children.Add(new TextBlock { Text = parts[1], FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                label.Children.Add(line);
            }
            else label.Children.Add(new TextBlock { Text = word, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            if (word.Contains("=>", StringComparison.Ordinal))
            {
                var parts = word.Split("=>", 2, StringSplitOptions.TrimEntries);
                actions.Children.Add(ActionButton("Изменить", () =>
                {
                    var dialog = new AppDialog(this, "Изменить замену", 440);
                    dialog.Body.Children.Add(DialogUi.Label("Распознанное слово или фраза"));
                    var source = DialogUi.Input(parts[0]);
                    dialog.Body.Children.Add(source);
                    dialog.Body.Children.Add(DialogUi.Label("Правильное написание"));
                    var replacement = DialogUi.Input(parts[1]);
                    dialog.Body.Children.Add(replacement);
                    var cancel = DialogUi.SecondaryButton("Отмена");
                    cancel.IsCancel = true;
                    cancel.Click += (_, _) => dialog.Close();
                    var save = DialogUi.PrimaryButton("Сохранить");
                    save.IsDefault = true;
                    save.Click += (_, _) =>
                    {
                        if (string.IsNullOrWhiteSpace(source.Text) || string.IsNullOrWhiteSpace(replacement.Text)) return;
                        dialog.Accept();
                    };
                    dialog.Footer.Children.Add(cancel);
                    dialog.Footer.Children.Add(save);
                    if (!dialog.ShowModal() || string.IsNullOrWhiteSpace(source.Text) || string.IsNullOrWhiteSpace(replacement.Text)) return;
                    var index = _dictionary.IndexOf(word);
                    if (index >= 0) _dictionary[index] = $"{source.Text.Trim()} => {replacement.Text.Trim()}";
                    SaveData();
                    ShowDictionary();
                }, compact: true, margin: new Thickness(0, 0, 8, 0)));
            }
            actions.Children.Add(ActionButton("Удалить", () =>
            {
                if (!Dialogs.Confirm(this, "Удалить замену", Loc.F("Удалить «{0}» из словаря?", word), "Удалить", "Отмена")) return;
                _dictionary.Remove(word);
                SaveData();
                ShowDictionary();
            }, compact: true, margin: new Thickness(0)));

            var row = new DockPanel();
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);
            row.Children.Add(label);
            _dictionaryList.Children.Add(new Border
            {
                Style = (Style)FindResource("RowCard"),
                Padding = new Thickness(16, 12, 12, 12),
                Margin = new Thickness(0, 0, 0, 8),
                Child = row
            });
        }
    }

    private void ShowStatistics()
    {
        var panel = new StackPanel(); var grid = new UniformGrid { Columns = 3 };
        _statsGrid = grid;
        AddStatCard(grid, "Диктовки", _sessions.Count.ToString(), "в сохранённой истории");
        AddStatCard(grid, "Всего слов", _sessions.Sum(session => CountWords(session.EditedText)).ToString("N0"), "из реальных расшифровок");
        AddStatCard(grid, "Длительность", FormatDuration(_sessions.Sum(session => session.DurationSeconds)), "сумма записей");
        panel.Children.Add(grid);
        var activity = Card(); activity.Margin = new Thickness(0, 16, 0, 0); activity.Padding = new Thickness(20);
        var activityPanel = new StackPanel(); activityPanel.Children.Add(new TextBlock { Text = "Количество сессий по дням", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 13) });
        var since = DateTime.Today.AddDays(-6);
        var dailyCounts = _sessions.Where(session => session.CreatedAt.Date >= since)
            .GroupBy(session => session.CreatedAt.Date)
            .ToDictionary(group => group.Key, group => group.Count());
        var daily = Enumerable.Range(0, 7).Select(offset =>
        {
            var day = since.AddDays(offset);
            return (Day: day, Count: dailyCounts.GetValueOrDefault(day));
        }).ToList();
        if (!_sessions.Any()) activityPanel.Children.Add(EmptyState("График появится после первой сессии", "Здесь отображается реальная история активности, без сгенерированных значений."));
        else
        {
            var max = Math.Max(1, daily.Max(day => day.Count));
            var chart = new UniformGrid { Columns = 7, Height = 118 };
            foreach (var day in daily)
            {
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 6, 4) };
                column.Children.Add(new TextBlock { Text = day.Count.ToString(), FontSize = 11, Foreground = Brush("MutedInk"), HorizontalAlignment = HorizontalAlignment.Center, FontFamily = ResFont("MonoFont") });
                column.Children.Add(new Border { Height = day.Count == 0 ? 4 : Math.Max(8, 64d * day.Count / max), Background = day.Count == 0 ? Brush("Border") : Brush("Accent"), CornerRadius = new CornerRadius(5), Margin = new Thickness(2, 5, 2, 5), VerticalAlignment = VerticalAlignment.Bottom });
                column.Children.Add(new TextBlock { Text = day.Day.ToString("dd MMM"), FontSize = 11, Foreground = Brush("MutedInk"), HorizontalAlignment = HorizontalAlignment.Center });
                chart.Children.Add(column);
            }
            activityPanel.Children.Add(chart);
        }
        activity.Child = activityPanel; panel.Children.Add(activity); PageHost.Content = ScrollContent(panel);
        LocalizeCurrentPage();
    }

    private void ShowSettings()
    {
        var previousOffset = ReferenceEquals(PageHost.Content, _settingsScrollViewer)
            ? _settingsScrollViewer?.VerticalOffset ?? 0
            : 0;
        var panel = new StackPanel();
        var introduction = new TextBlock
        {
            Text = "Настройте VoiceDesk под свой рабочий ритм — изменения сохраняются автоматически.",
            FontSize = 13,
            Margin = new Thickness(2, 0, 0, 16),
            TextWrapping = TextWrapping.Wrap
        };
        introduction.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        panel.Children.Add(introduction);

        var uiLanguagePicker = new System.Windows.Controls.ComboBox { MinWidth = 140, ItemsSource = new[] { Loc.T("Русский"), "English" }, SelectedIndex = _language == "en" ? 1 : 0, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(uiLanguagePicker, Loc.T("Язык интерфейса"));
        uiLanguagePicker.SelectionChanged += (_, _) =>
        {
            if (uiLanguagePicker.SelectedIndex < 0) return;
            var target = uiLanguagePicker.SelectedIndex == 1 ? "en" : "ru";
            if (target != _language) Dispatcher.BeginInvoke(() => SwitchUiLanguage(target));
        };
        panel.Children.Add(SettingsGroup("Запуск и окно",
            ("Запуск вместе с Windows", "Автоматически запускать VoiceDesk в трее при входе в систему для текущей учётной записи.", ActionButton(IsStartupEnabled() ? "Отключить" : "Включить", ToggleStartup, margin: new Thickness(0))),
            ("Трей и фоновая работа", "Кнопка закрытия скрывает окно в трей, кнопка сворачивания оставляет приложение на панели задач. Значок в трее остаётся доступен.", ActionButton("Меню трея", ShowTrayMenuFromSettings, margin: new Thickness(0))),
            ("Внешний вид", "Переключить светлую или тёмную тему оформления.", ActionButton("Сменить тему", ToggleTheme, margin: new Thickness(0)))));

        panel.Children.Add(SettingsGroup("Язык",
            ("Язык интерфейса", "Язык меню, страниц и диалогов приложения.", uiLanguagePicker)));

        panel.Children.Add(SettingsGroup("Плавающая панель",
            ("Поверх других окон", "Показывать плавающую панель поверх остальных окон.", SwitchToggle(_floatingTopmost, () =>
            {
                _floatingTopmost = !_floatingTopmost;
                if (_floatingWindow is not null) _floatingWindow.Topmost = _floatingTopmost;
                SaveSettings();
            }))));

        panel.Children.Add(SettingsGroup("Расшифровка",
            ("Вставка в активное окно", "Вставлять готовый текст, только если целевое приложение осталось активным.", SwitchToggle(_autoInsert, () => { _autoInsert = !_autoInsert; SaveSettings(); })),
            ("Чистый текст", "Убирать слова-паразиты из итоговой расшифровки.", SwitchToggle(_removeFillers, () => { _removeFillers = !_removeFillers; SaveSettings(); })),
            ("Пунктуация", "Нормализовать пробелы перед знаками препинания.", SwitchToggle(_normalizePunctuation, () => { _normalizePunctuation = !_normalizePunctuation; SaveSettings(); })),
            ("Автовоспроизведение записи", "Начинать прослушивание после расшифровки в голосовой студии.", SwitchToggle(_autoPlayLatest, () => { _autoPlayLatest = !_autoPlayLatest; SaveSettings(); }))));

        panel.Children.Add(SettingsGroup("Горячие клавиши",
            ("Клавиша записи/паузы", Loc.T("Горячая клавиша для начала диктовки или паузы."), (FrameworkElement)HotkeySettingRow(_settings.HotkeyRecordModifiers, _settings.HotkeyRecordKey, () => EditHotkey("Запись/пауза", () => _settings.HotkeyRecordModifiers, v => _settings.HotkeyRecordModifiers = v, () => _settings.HotkeyRecordKey, v => _settings.HotkeyRecordKey = v))),
            ("Клавиша завершения", Loc.T("Горячая клавиша для завершения записи и сохранения. Используется вторая комбинация, если первая занята."), (FrameworkElement)HotkeySettingRow(_settings.FinishHotkeyModifiers, _settings.FinishHotkeyKey, () => EditHotkey("Завершение", () => _settings.FinishHotkeyModifiers, v => _settings.FinishHotkeyModifiers = v, () => _settings.FinishHotkeyKey, v => _settings.FinishHotkeyKey = v))),
            ("Альтернативная клавиша завершения", Loc.T("Альтернативная горячая клавиша для завершения записи."), (FrameworkElement)HotkeySettingRow(_settings.FinishHotkeyAltModifiers, _settings.FinishHotkeyKey, () => EditHotkey("Завершение (альтернатива)", () => _settings.FinishHotkeyAltModifiers, v => _settings.FinishHotkeyAltModifiers = v, () => _settings.FinishHotkeyKey, v => _settings.FinishHotkeyKey = v))),
            ("Клавиша плавающей панели", Loc.T("Горячая клавиша для показа/скрытия плавающей панели."), (FrameworkElement)HotkeySettingRow(_settings.FloatingHotkeyModifiers, _settings.FloatingHotkeyKey, () => EditHotkey("Плавающая панель", () => _settings.FloatingHotkeyModifiers, v => _settings.FloatingHotkeyModifiers = v, () => _settings.FloatingHotkeyKey, v => _settings.FloatingHotkeyKey = v))),
            ("Проверка сочетаний", "Проверяет, доступны ли глобальные клавиши или их уже использует другое приложение.", ActionButton("Проверить", CheckHotkeys, margin: new Thickness(0)))));

        var speechLanguage = new System.Windows.Controls.ComboBox
        {
            ItemsSource = new[] { "Русский", "English" },
            SelectedIndex = _settings.SpeechLanguage == "en" ? 1 : 0,
            MinWidth = 120
        };
        speechLanguage.SelectionChanged += (_, _) =>
        {
            if (_isRecording || _finishingRecording || _isTranscribing)
            {
                speechLanguage.SelectedIndex = _settings.SpeechLanguage == "en" ? 1 : 0;
                return;
            }
            _settings.SpeechLanguage = speechLanguage.SelectedIndex == 1 ? "en" : "ru";
            _settings.ModelDirectory = null;
            ReloadSpeechModel();
            SaveSettings();
            ShowSettings();
        };
        panel.Children.Add(SettingsGroup("Распознавание",
            ("Язык речи", "Язык локальной модели распознавания.", speechLanguage),
            ("Активная модель", _activeSpeech.EngineName + "\n" + _activeSpeech.ModelDirectory + (_activeSpeech.FallbackReason is { } reason ? "\n" + reason : ""), ActionButton("Выбрать папку", SelectSpeechModel, margin: new Thickness(0))),
            ("Проверка модели", _activeSpeech.IsLoaded ? "Модель загружена" : "Модель ещё не загружена", ActionButton("Проверить", CheckSpeechEngine, margin: new Thickness(0))),
            ("Стандартная модель", "Использовать автоматический выбор модели.", ActionButton("Сбросить", ResetSpeechModel, margin: new Thickness(0)))));

        panel.Children.Add(SettingsGroup("Данные",
            ("Локальные данные", _dataDirectory, ActionButton("Открыть папку", OpenDataFolder, margin: new Thickness(0))),
            ("Автосохранение", "Сессии, аудио и словарь сохраняются в профиле пользователя автоматически.", ActionButton("Открыть папку", OpenDataFolder, margin: new Thickness(0))),
            ("Резервная копия", "Экспорт и восстановление сессий, аудио, словаря и настроек.", BackupButtons())));

        var viewer = ScrollContent(panel);
        _settingsScrollViewer = viewer;
        PageHost.Content = viewer;
        LocalizeCurrentPage();
        if (previousOffset > 0)
        {
            viewer.Loaded += (_, _) => viewer.Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(PageHost.Content, viewer)) viewer.ScrollToVerticalOffset(previousOffset);
            }, DispatcherPriority.Loaded);
        }
    }

    private void ShowTrayMenuFromSettings() => ShowTrayMenu();

    private UIElement HotkeySettingRow(int modifiers, int key, Action editAction)
    {
        var keyText = HotkeyToString(modifiers, key);
        var button = ActionButton(keyText, () => editAction(), compact: true, margin: new Thickness(0, 0, 8, 0));
        button.MinHeight = 36;
        button.MinWidth = 220;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        return button;
    }

    private string HotkeyToString(int modifiers, int key)
    {
        var parts = new List<string>();
        if ((modifiers & 0x0002) != 0) parts.Add("Ctrl");
        if ((modifiers & 0x0001) != 0) parts.Add("Alt");
        if ((modifiers & 0x0004) != 0) parts.Add("Shift");
        if ((modifiers & 0x0008) != 0) parts.Add("Win");
        parts.Add(KeyToString(key));
        return string.Join(" + ", parts);
    }

    private string KeyToString(int key)
    {
        return key switch
        {
            0x20 => "Пробел",
            0x0D => "Enter",
            0x78 => "F9",
            0x70 => "F1",
            0x71 => "F2",
            0x72 => "F3",
            0x73 => "F4",
            0x74 => "F5",
            0x75 => "F6",
            0x76 => "F7",
            0x77 => "F8",
            _ => key.ToString()
        };
    }

    private void EditHotkey(string actionName, Func<int> getModifiers, Action<int> setModifiers, Func<int> getKey, Action<int> setKey)
    {
        var modifiers = getModifiers();
        var key = getKey();
        var dialog = new AppDialog(this, Loc.T("Горячая клавиша"), 480);
        dialog.Body.Children.Add(DialogUi.MutedText(Loc.T("Нажмите нужную комбинацию клавиш."), 0));
        var input = DialogUi.Input(HotkeyToString(modifiers, key));
        input.IsReadOnly = true;
        dialog.Body.Children.Add(input);
        var message = DialogUi.MutedText("");
        dialog.Body.Children.Add(message);
        input.PreviewKeyDown += (_, e) =>
        {
            var pressed = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            if (pressed is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            var mods = 0;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= 2;
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= 1;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= 4;
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) mods |= 8;
            if (mods == 0) { message.Text = Loc.T("Добавьте клавишу-модификатор."); return; }
            modifiers = mods;
            key = KeyInterop.VirtualKeyFromKey(pressed);
            input.Text = HotkeyToString(modifiers, key);
            message.Text = "";
        };
        var reset = DialogUi.SecondaryButton(Loc.T("По умолчанию"));
        reset.Click += (_, _) =>
        {
            modifiers = actionName == "Завершение (альтернатива)" ? 3 : 6;
            key = actionName == "Запись/пауза" ? 0x20 : actionName == "Плавающая панель" ? 0x78 : 0x0D;
            input.Text = HotkeyToString(modifiers, key);
            message.Text = "";
        };
        var cancel = DialogUi.SecondaryButton(Loc.T("Отмена"));
        cancel.Click += (_, _) => dialog.Close();
        var save = DialogUi.PrimaryButton(Loc.T("Сохранить"));
        save.Click += (_, _) =>
        {
            var existing = new[]
            {
                ("Запись/пауза", _settings.HotkeyRecordModifiers, _settings.HotkeyRecordKey),
                ("Завершение", _settings.FinishHotkeyModifiers, _settings.FinishHotkeyKey),
                ("Завершение (альтернатива)", _settings.FinishHotkeyAltModifiers, _settings.FinishHotkeyKey),
                ("Плавающая панель", _settings.FloatingHotkeyModifiers, _settings.FloatingHotkeyKey)
            };
            if (existing.Any(item => item.Item1 != actionName && item.Item2 == modifiers && item.Item3 == key))
            {
                message.Text = Loc.T("Эта комбинация уже назначена другой команде.");
                return;
            }
            var handle = new WindowInteropHelper(this).Handle;
            UnregisterHotKeys(handle);
            var available = RegisterHotKey(handle, HotkeyCheckId, (uint)modifiers, (uint)key);
            if (available) UnregisterHotKey(handle, HotkeyCheckId);
            if (!available)
            {
                RegisterHotKeys(handle);
                message.Text = Loc.T("Комбинация занята другим приложением.");
                return;
            }
            setModifiers(modifiers);
            setKey(key);
            RegisterHotKeys(handle);
            SaveSettings();
            dialog.Accept();
        };
        dialog.Footer.Children.Add(reset);
        dialog.Footer.Children.Add(cancel);
        dialog.Footer.Children.Add(save);
        dialog.Loaded += (_, _) => input.Focus();
        if (dialog.ShowModal()) ShowSettings();
    }

    private FrameworkElement BackupButtons()
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(ActionButton("Экспорт", ExportBackup, compact: true));
        buttons.Children.Add(ActionButton("Восстановить", RestoreBackup, compact: true));
        return buttons;
    }

    private sealed class BackupManifest
    {
        public int Version { get; set; } = 1;
        public List<DictationSession> Sessions { get; set; } = [];
        public List<DictationSession> Trash { get; set; } = [];
        public List<string> Dictionary { get; set; } = [];
        public StudioSettings Settings { get; set; } = new();
    }

    private void ExportBackup()
    {
        if (_isRecording || _finishingRecording || _isTranscribing) return;
        FlushEditorDraft();
        var dialog = new SaveFileDialog { Filter = "ZIP (*.zip)|*.zip", FileName = "VoiceDesk-backup.zip" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            using var archive = ZipFile.Open(dialog.FileName, ZipArchiveMode.Create);
            var manifest = new BackupManifest { Sessions = _sessions.ToList(), Trash = _trash.ToList(), Dictionary = _dictionary.ToList(), Settings = _settings };
            var index = 0;
            foreach (var session in manifest.Sessions.Concat(manifest.Trash))
            {
                if (session.AudioPath is not null && File.Exists(session.AudioPath))
                    archive.CreateEntryFromFile(session.AudioPath, $"audio/{index}.wav");
                index++;
            }
            WriteArchiveText(archive, "manifest.json", JsonSerializer.Serialize(manifest, JsonOptions));
            Dialogs.Info(this, "Резервная копия", "Экспорт завершён.");
        }
        catch (Exception exception) { Dialogs.Warn(this, "Резервная копия", exception.Message); }
    }

    private void RestoreBackup()
    {
        if (_isRecording || _finishingRecording || _isTranscribing) return;
        var dialog = new OpenFileDialog { Filter = "ZIP (*.zip)|*.zip" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            using var archive = ZipFile.OpenRead(dialog.FileName);
            var entry = archive.GetEntry("manifest.json") ?? throw new InvalidDataException("Нет файла manifest.json.");
            using var reader = new StreamReader(entry.Open());
            var manifest = JsonSerializer.Deserialize<BackupManifest>(reader.ReadToEnd()) ?? throw new InvalidDataException("Пустая копия.");
            if (manifest.Version != 1) throw new InvalidDataException("Версия копии не поддерживается.");
            if (!Dialogs.Confirm(this, "Восстановление", "Добавить отсутствующие сессии и слова? Настройки будут заменены.", "Восстановить", "Отмена", false)) return;
            var ids = _sessions.Concat(_trash).Select(s => s.Id).ToHashSet();
            var index = 0;
            foreach (var session in manifest.Sessions.Concat(manifest.Trash))
            {
                var inTrash = index >= manifest.Sessions.Count;
                var audio = archive.GetEntry($"audio/{index++}.wav");
                if (string.IsNullOrWhiteSpace(session.Id) || !ids.Add(session.Id)) continue;
                session.AudioPath = null;
                if (audio is not null)
                {
                    var path = Path.Combine(_dataDirectory, "Audio", Guid.NewGuid().ToString("N") + ".wav");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using var source = audio.Open();
                    using var output = File.Create(path);
                    source.CopyTo(output);
                    session.AudioPath = path;
                }
                (inTrash ? _trash : _sessions).Add(session);
            }
            foreach (var word in manifest.Dictionary) if (!_dictionary.Contains(word)) _dictionary.Add(word);
            _settings = manifest.Settings;
            _language = SpeechRecognitionService.NormalizeLanguage(_settings.Language);
            _closeToTray = _settings.CloseToTray; _autoInsert = _settings.AutoInsert;
            _selectedMicrophoneIndex = _settings.MicrophoneIndex;
            _sampleRate = _settings.SampleRate is 44100 or 48000 ? _settings.SampleRate : 16000;
            _channels = _settings.Channels == 2 ? 2 : 1;
            _autoPlayLatest = _settings.AutoPlayLatest; _normalizePunctuation = _settings.NormalizePunctuation; _removeFillers = _settings.RemoveFillers;
            _floatingTopmost = _settings.FloatingTopmost; _floatingLeft = _settings.FloatingLeft; _floatingTop = _settings.FloatingTop;
            ReloadSpeechModel();
            SaveData();
            RegisterHotKeys(new WindowInteropHelper(this).Handle);
            Dialogs.Info(this, "Резервная копия", "Данные восстановлены. Перезапустите приложение для применения оформления и языка.");
        }
        catch (Exception exception) { Dialogs.Warn(this, "Резервная копия", exception.Message); }
    }

    private void OpenDataFolder()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_dataDirectory}\"") { UseShellExecute = true }); }
        catch (Exception exception) { Dialogs.Warn(this, "Папка данных", Loc.F("Не удалось открыть папку:\n{0}\n\n{1}", _dataDirectory, exception.Message)); }
    }

    private void ShowAbout()
    {
        var panel = new StackPanel();
        panel.Children.Add(EmptyState("VoiceDesk Studio 1.3", "Рабочее пространство голосовой диктовки для Windows: локальное хранение, офлайн-распознавание и горячая клавиша Ctrl + Shift + Space."));
        panel.Children.Add(SettingRow("Приватность", "Аудио обрабатывается локальной моделью sherpa-onnx; файлы остаются в LocalAppData и не отправляются в облако.", "Открыть папку данных", OpenDataFolder));
        panel.Children.Add(SettingRow("Речевая модель", SpeechAppDescription(), "Проверить", CheckSpeechEngine));
        panel.Children.Add(SettingRow("Горячие клавиши", "Ctrl + Shift + Space — запись или пауза, Ctrl + Shift + Enter — завершить и сохранить.", "Проверить", CheckHotkeys));
        PageHost.Content = ScrollContent(panel);
        LocalizeCurrentPage();
    }

    private void StartRecording()
    {
        if (_isRecording || _finishingRecording || _exitRequested) return;
        if (_isTranscribing)
        {
            Dialogs.Info(this, "Запись", "Дождитесь завершения распознавания предыдущей записи.");
            return;
        }
        try
        {
            Directory.CreateDirectory(Path.Combine(_dataDirectory, "Audio"));
            if (WaveIn.DeviceCount == 0) throw new InvalidOperationException(Loc.T("Windows не обнаружила устройство записи."));
            if (_currentPage != "Голосовая студия") Navigate("Голосовая студия");
            _selectedMicrophoneIndex = Math.Clamp(_selectedMicrophoneIndex, 0, WaveIn.DeviceCount - 1);
            _activeAudioPath = Path.Combine(_dataDirectory, "Audio", $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.wav");
            _capture = new WaveInEvent { DeviceNumber = _selectedMicrophoneIndex, WaveFormat = new WaveFormat(_sampleRate, 16, _channels), BufferMilliseconds = 100 };
            _writer = new WaveFileWriter(_activeAudioPath, _capture.WaveFormat);
            _captureStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _capture.DataAvailable += Capture_DataAvailable;
            _capture.RecordingStopped += Capture_RecordingStopped;
            _recordedSeconds = 0;
            _recordingStarted = DateTime.Now;
            var foreground = GetForegroundWindow();
            _targetWindow = IsExternalWindow(foreground) ? foreground : _lastExternalWindow;
            _lastRecordedWindow = _targetWindow;
            _targetFocusChanged = false;
            _currentTranscript = "Говорите в микрофон — русская речь распознаётся локально после остановки записи.";
            if (_liveTranscript is not null) _liveTranscript.Text = Loc.T(_currentTranscript);
            _capture.StartRecording();
            _isRecording = true; _isPaused = false; _recordingTimer.Start();
            _levelBar?.SetCurrentValue(System.Windows.Controls.Primitives.RangeBase.ValueProperty, 0d);
            UpdateStudioState();
            _floatingWindow?.SetTranscript(Loc.T(_currentTranscript));
            if (_trayIcon is not null) _trayIcon.ShowBalloonTip(1800, "VoiceDesk Studio", Loc.T("Идёт запись с микрофона."), System.Windows.Forms.ToolTipIcon.Info);
        }
        catch (Exception exception)
        {
            try { _capture?.StopRecording(); } catch { }
            _capture?.Dispose(); _capture = null;
            _writer?.Dispose(); _writer = null;
            _captureStopped = null;
            _isRecording = false; _isPaused = false; _recordingTimer.Stop();
            if (_activeAudioPath is not null && File.Exists(_activeAudioPath)) File.Delete(_activeAudioPath);
            _activeAudioPath = null;
            UpdateStudioState();
            Dialogs.Warn(this, "Проблема с микрофоном", Loc.F("Не удалось начать запись. Проверьте разрешение Windows на доступ к микрофону.\n\n{0}", exception.Message));
        }
    }

    private void BeginTranscription(DictationSession session, bool fromRecording)
    {
        if (session.AudioPath is null || !File.Exists(session.AudioPath))
        {
            Dialogs.Warn(this, "Распознавание речи", "Аудиофайл записи не найден — распознавание невозможно.");
            return;
        }
        _isTranscribing = true;
        _transcriptionSession = session;
        _transcriptionFromRecording = fromRecording;
        _currentTranscript = fromRecording ? "Запись сохранена. Распознавание речи выполняется локально…" : "Распознавание сохранённого аудио выполняется локально…";
        if (_liveTranscript is not null) _liveTranscript.Text = Loc.T(_currentTranscript);
        _floatingWindow?.SetTranscript(Loc.T(_currentTranscript));
        UpdateStudioState();

        var audioPath = session.AudioPath;
        var speech = _activeSpeech;
        _recognitionCancellation?.Dispose();
        _recognitionCancellation = new CancellationTokenSource();
        var token = _recognitionCancellation.Token;
        var progress = new Progress<double>(seconds =>
        {
            if (!_isTranscribing || _transcriptionSession != session) return;
            _currentTranscript = $"Распознавание · {FormatDuration((int)seconds)}";
            if (_liveTranscript is not null) _liveTranscript.Text = Loc.T(_currentTranscript);
        });
        var task = Task.Run(() => speech.Transcribe(audioPath, token, progress));
        _transcriptionTask = task;
        _ = ObserveTranscriptionAsync(task, session, fromRecording);
    }

    private async Task ObserveTranscriptionAsync(Task<SpeechRecognitionOutcome> task, DictationSession session, bool fromRecording)
    {
        try
        {
            var outcome = await task.ConfigureAwait(true);
            if (ReferenceEquals(_transcriptionTask, task)) ApplyTranscription(session, outcome, null, fromRecording);
        }
        catch (Exception exception)
        {
            if (ReferenceEquals(_transcriptionTask, task)) ApplyTranscription(session, null, exception, fromRecording);
        }
    }

    private void ApplyTranscription(DictationSession session, SpeechRecognitionOutcome? outcome, Exception? error, bool fromRecording)
    {
        _transcriptionTask = null;
        _recognitionCancellation?.Dispose();
        _recognitionCancellation = null;
        _transcriptionSession = null;
        _isTranscribing = false;
        var copy = _copyAfterTranscription;
        _copyAfterTranscription = false;
        var autoInsert = fromRecording && _autoInsert;
        if (outcome?.Status != RecognitionStatus.Cancelled) session.RecognitionStatus = outcome?.Status ?? RecognitionStatus.Error;
        if (outcome?.Status != RecognitionStatus.Cancelled) session.RecognitionFailures = outcome?.Failures.ToList() ?? [];
        var hasText = outcome is not null && outcome.Status != RecognitionStatus.Cancelled && !string.IsNullOrWhiteSpace(outcome.Text);

        if (hasText)
        {
            var processed = ProcessTranscript(outcome!.Text, final: true);
            session.Title = FirstWords(processed, 7);
            session.OriginalText = outcome.Text;
            session.EditedText = processed;
            session.Engine = _activeSpeech.EngineName;
            session.Segments = outcome.Segments.ToList();
            session.DurationSeconds = outcome.DurationSeconds;
            session.UpdatedAt = DateTime.Now;
            SaveData();
            if (copy) CopyToClipboard(processed);
            if (autoInsert) InsertTranscript(processed);
            if (_editorSession == session && _editor is not null) _editor.Text = processed;
            _currentTranscript = outcome.Status == RecognitionStatus.Partial
                ? processed + "\n\n" + Loc.T("Часть аудио не распознана.") + " " +
                  string.Join(", ", outcome.Failures.Select(f => $"{FormatDuration((int)f.StartSeconds)}–{FormatDuration((int)f.EndSeconds)}: {f.Error}"))
                : processed;
            if (_trayIcon is not null) _trayIcon.ShowBalloonTip(1600, "VoiceDesk Studio", Loc.T("Расшифровка готова."), System.Windows.Forms.ToolTipIcon.Info);
            if (fromRecording && _autoPlayLatest && _currentPage == "Голосовая студия") PlayAudio(session);
        }
        else
        {
            session.Engine = _activeSpeech.EngineName;
            if (outcome is not null && outcome.Status != RecognitionStatus.Cancelled && outcome.Status != RecognitionStatus.Error)
            {
                session.DurationSeconds = outcome.DurationSeconds;
                session.Segments = outcome.Segments.ToList();
            }
            session.UpdatedAt = DateTime.Now;
            SaveData();
            _currentTranscript = outcome?.Status == RecognitionStatus.Cancelled
                ? Loc.T("Распознавание отменено. Аудио сохранено.")
                : outcome?.Status == RecognitionStatus.Error
                ? Loc.T("Ошибка распознавания речи.") + " " + outcome.Error
                : error is not null
                ? Loc.T("Аудио и сессия сохранены, но распознавание не удалось:") + " " + error.Message
                : Loc.T("Аудио и сессия сохранены. Речь в записи не распознана — проверьте микрофон и попробуйте сказать фразу ближе к нему.");
            if (_trayIcon is not null) _trayIcon.ShowBalloonTip(1800, "VoiceDesk Studio", Loc.T(error is not null ? "Ошибка распознавания речи." : "Речь в записи не распознана."), System.Windows.Forms.ToolTipIcon.Warning);
        }
        _lastRecordedWindow = IntPtr.Zero;
        UpdateStudioState();
        _floatingWindow?.SetTranscript(Loc.T(_currentTranscript));
        if (copy && hasText) FloatingStatus("Текст скопирован");
        RefreshAfterTranscription();
    }

    private void RefreshAfterTranscription()
    {
        switch (_currentPage)
        {
            case "Главная": ShowDashboard(); break;
            case "Голосовая студия": ShowStudio(); break;
            case "История диктовок": ShowHistory(); break;
            case "Статистика": ShowStatistics(); break;
        }
    }

    private void ChooseAudioFiles()
    {
        var dialog = new OpenFileDialog { Filter = "WAV (*.wav)|*.wav", Multiselect = true };
        if (dialog.ShowDialog() == true) ImportAudioFiles(dialog.FileNames);
    }

    private void ImportAudioFiles(IEnumerable<string> files)
    {
        if (_isRecording || _finishingRecording || _isTranscribing || _exitRequested) return;
        var sessions = new List<DictationSession>();
        foreach (var file in files)
        {
            try
            {
                if (!string.Equals(Path.GetExtension(file), ".wav", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Поддерживаются только файлы WAV.");
                using (var reader = new WaveFileReader(file))
                {
                    if (reader.WaveFormat.Channels is < 1 or > 2)
                        throw new InvalidDataException("Поддерживается моно или стерео.");
                }
                Directory.CreateDirectory(Path.Combine(_dataDirectory, "Audio"));
                var destination = Path.Combine(_dataDirectory, "Audio", Guid.NewGuid().ToString("N") + ".wav");
                File.Copy(file, destination);
                var session = SaveSession("", destination);
                session.Title = Path.GetFileNameWithoutExtension(file);
                sessions.Add(session);
            }
            catch (Exception exception)
            {
                Dialogs.Warn(this, "Импорт аудио", file + "\n" + exception.Message);
            }
        }
        if (sessions.Count == 0) return;
        SaveData();
        Navigate("Голосовая студия");
        _batchRunning = true;
        _batchPaused = false;
        _isTranscribing = true;
        _recognitionCancellation = new CancellationTokenSource();
        _batchTask = ProcessAudioBatchAsync(sessions, _recognitionCancellation.Token);
        ShowStudio();
    }

    private async Task ProcessAudioBatchAsync(List<DictationSession> sessions, CancellationToken token)
    {
        try
        {
            for (var index = 0; index < sessions.Count; index++)
            {
                while (_batchPaused && !token.IsCancellationRequested) await Task.Delay(150);
                if (token.IsCancellationRequested) break;
                var session = sessions[index];
                _currentTranscript = $"Импорт · {index + 1} / {sessions.Count} · {session.Title}";
                if (_liveTranscript is not null) _liveTranscript.Text = Loc.T(_currentTranscript);
                var speech = _activeSpeech;
                var outcome = await Task.Run(() => speech.Transcribe(session.AudioPath!, token));
                session.RecognitionStatus = outcome.Status;
                session.RecognitionFailures = outcome.Failures.ToList();
                session.DurationSeconds = outcome.DurationSeconds;
                session.Engine = speech.EngineName;
                if (outcome.Status != RecognitionStatus.Cancelled && outcome.Text.Length > 0)
                {
                    session.OriginalText = outcome.Text;
                    session.EditedText = ProcessTranscript(outcome.Text, true);
                    session.Segments = outcome.Segments.ToList();
                }
                session.UpdatedAt = DateTime.Now;
                SaveData();
            }
        }
        catch (Exception exception)
        {
            Dialogs.Warn(this, "Импорт аудио", exception.Message);
        }
        finally
        {
            _batchRunning = false;
            _batchTask = null;
            _batchPaused = false;
            _isTranscribing = false;
            _recognitionCancellation?.Dispose();
            _recognitionCancellation = null;
            _currentTranscript = Loc.T("Очередь завершена. Результаты доступны в истории.");
            if (_currentPage == "Голосовая студия") ShowStudio();
        }
    }

    private void RetranscribeSession(DictationSession session)
    {
        if (_isTranscribing || _isRecording || _finishingRecording)
        {
            Dialogs.Info(this, "Распознавание речи", "Дождитесь завершения текущей записи или распознавания.");
            return;
        }
        if (session.AudioPath is null || !File.Exists(session.AudioPath))
        {
            Dialogs.Warn(this, "Распознавание речи", "Аудиофайл этой сессии не найден.");
            return;
        }
        _copyAfterTranscription = false;
        Navigate("Голосовая студия");
        BeginTranscription(session, fromRecording: false);
    }

    private string ProcessTranscript(string text, bool final) =>
        TranscriptProcessor.Apply(text, _dictionary, _removeFillers && final, _normalizePunctuation);

    private void Capture_DataAvailable(object? sender, WaveInEventArgs e)
    {
        if (_isPaused) return;
        _writer?.Write(e.Buffer, 0, e.BytesRecorded);
        long total = 0;
        for (var index = 0; index < e.BytesRecorded - 1; index += 2)
        {
            var sample = (short)(e.Buffer[index] | (e.Buffer[index + 1] << 8));
            total += (long)sample * sample;
        }
        var sampleCount = e.BytesRecorded / 2;
        var rms = sampleCount > 0 ? Math.Sqrt(total / (double)sampleCount) / short.MaxValue : 0;
        _lastMicrophoneLevel = (int)Math.Clamp(rms * 300, 0, 100);
        _waveformLevels.Add(rms);
        if (_waveformLevels.Count > 64) _waveformLevels.RemoveAt(0);
        Dispatcher.BeginInvoke(() =>
        {
            if (_levelBar is not null) _levelBar.Value = _lastMicrophoneLevel;
            if (_recordingWaveform is not null) _recordingWaveform.Value = _lastMicrophoneLevel;
            if (_levelLabel is not null) _levelLabel.Text = rms < 0.008 ? Loc.T("Тишина или очень тихий сигнал") : Loc.F("Входящий сигнал  ·  {0}%", (int)(rms * 1000));
        });
    }

    private void Capture_RecordingStopped(object? sender, StoppedEventArgs e)
    {
        _writer?.Dispose(); _writer = null;
        _captureStopped?.TrySetResult();
        if (e.Exception is not null) Dispatcher.BeginInvoke(() =>
        {
            if (ReferenceEquals(sender, _capture) && _isRecording) StopRecording();
            Dialogs.Warn(this, "Ошибка аудиозаписи", Loc.F("Микрофон недоступен. Записанное аудио будет сохранено.\n{0}", e.Exception.Message));
        });
    }

    private void ToggleRecording()
    {
        if (!_isRecording) { StartRecording(); return; }
        if (!_isPaused)
        {
            _isPaused = true; _recordingTimer.Stop();
        }
        else
        {
            try { _isPaused = false; _recordingTimer.Start(); }
            catch (Exception exception) { Dialogs.Warn(this, "Запись", Loc.F("Не удалось продолжить запись: {0}", exception.Message)); return; }
        }
        UpdateStudioState();
    }

    private void StopRecording()
    {
        if (!_isRecording || _finishingRecording) return;
        _finishingTask = StopRecordingAsync();
    }

    private async Task StopRecordingAsync()
    {
        if (!_isRecording || _finishingRecording) return;
        _finishingRecording = true;
        _isRecording = false; _isPaused = false; _recordingTimer.Stop();
        try
        {
            try { _capture?.StopRecording(); } catch { }
            var captureStopped = _captureStopped?.Task;
            if (captureStopped is { IsCompleted: false })
            {
                // WaveInEvent raises RecordingStopped asynchronously; wait for the WAV writer to be flushed.
                await Task.WhenAny(captureStopped, Task.Delay(TimeSpan.FromSeconds(5)));
            }
        }
        catch { }
        _capture?.Dispose(); _capture = null;
        _writer?.Dispose(); _writer = null;
        _captureStopped = null;
        var audioPath = _activeAudioPath;
        _activeAudioPath = null;
        try
        {
            if (audioPath is not null && File.Exists(audioPath))
            {
                var session = SaveSession("", audioPath);
                if (!_exitRequested) BeginTranscription(session, fromRecording: true);
                if (_currentPage == "Голосовая студия") ShowStudio();
            }
            else
            {
                UpdateStudioState();
                if (_currentPage == "Голосовая студия") ShowStudio();
                Dialogs.Warn(this, "Сохранение записи", "Не удалось сохранить аудиозапись: файл записи не найден.");
            }
        }
        catch (Exception exception)
        {
            UpdateStudioState();
            if (_currentPage == "Голосовая студия") ShowStudio();
            Dialogs.Warn(this, "Сохранение записи", Loc.F("Не удалось сохранить сессию: {0}", exception.Message));
        }
        finally { _finishingRecording = false; }
    }

    private DictationSession SaveSession(string text, string? audioPath, List<TranscriptSegment>? segments = null, string? originalText = null)
    {
        var content = string.IsNullOrWhiteSpace(text) ? "" : text.Trim();
        var duration = (int)(DateTime.Now - _recordingStarted).TotalSeconds;
        if (audioPath is not null && File.Exists(audioPath))
        {
            using var reader = new WaveFileReader(audioPath);
            duration = (int)reader.TotalTime.TotalSeconds;
        }
        var session = new DictationSession
        {
            Id = Guid.NewGuid().ToString("N"), Title = string.IsNullOrWhiteSpace(content) ? Loc.F("Голосовая заметка · {0}", $"{DateTime.Now:dd MMM, HH:mm}") : FirstWords(content, 7),
            CreatedAt = DateTime.Now, EditedText = content, OriginalText = originalText ?? content,
            DurationSeconds = duration,
            AudioPath = audioPath, Engine = _activeSpeech.EngineName, SampleRate = _sampleRate,
            Segments = segments ?? []
        };
        _sessions.Insert(0, session);
        SaveData();
        return session;
    }

    private void UpdateStudioState()
    {
        if (_recordingState is not null)
        {
            _recordingState.Text = Loc.T(!_isRecording ? "Готово к записи" : _isPaused ? "Пауза" : "Идёт запись");
            _recordingState.Foreground = !_isRecording ? Brush("Ink") : _isPaused ? Brush("Warning") : Brush("Accent");
        }
        if (_recordingStateIcon is not null)
        {
            _recordingStateIcon.Geometry = !_isRecording ? Icons.Circle : _isPaused ? Icons.Pause : Icons.CircleDot;
            _recordingStateIcon.Foreground = !_isRecording ? Brush("MutedInk") : _isPaused ? Brush("Warning") : Brush("Accent");
        }
        var recordText = Loc.T(!_isRecording ? "Начать диктовку" : _isPaused ? "Продолжить" : "Пауза");
        if (_recordButtonLabel is not null) _recordButtonLabel.Text = recordText;
        if (_recordButtonIcon is not null) _recordButtonIcon.Geometry = !_isRecording ? Icons.Mic : _isPaused ? Icons.Play : Icons.Pause;
        if (_recordButton is not null) AutomationProperties.SetName(_recordButton, recordText);
        if (_levelBar is not null && !_isRecording) _levelBar.Value = 0;
        if (_levelLabel is not null && !_isRecording) _levelLabel.Text = Loc.T("Ожидание сигнала");
        _floatingWindow?.SetState(_isRecording, _isPaused, _isTranscribing);
        if (_copyTranscriptButton is not null)
        {
            var hasText = !string.IsNullOrWhiteSpace(_currentTranscript);
            _copyTranscriptButton.IsEnabled = hasText;
            _copyTranscriptButton.ToolTip = hasText ? Loc.T("Скопировать расшифровку в буфер обмена") : Loc.T("Нет текста для копирования");
        }
    }

    private void UpdateRecordingClock()
    {
        _recordedSeconds++;
        if (_recordingClock is not null) _recordingClock.Text = FormatDuration(_recordedSeconds);
    }

    private void RefreshMicrophoneStatus()
    {
        try
        {
            MicrophoneStatus.Text = WaveIn.DeviceCount > 0 ? GetMicrophoneName() : Loc.T("Микрофон не найден");
            MicrophoneStatus.SetResourceReference(TextBlock.ForegroundProperty, WaveIn.DeviceCount > 0 ? "MutedInk" : "Error");
            if (MicrophoneIcon is not null) MicrophoneIcon.Geometry = WaveIn.DeviceCount > 0 ? Icons.Mic : Icons.MicOff;
        }
        catch
        {
            MicrophoneStatus.Text = Loc.T("Микрофон недоступен");
            if (MicrophoneIcon is not null) MicrophoneIcon.Geometry = Icons.MicOff;
        }
    }

    private static IReadOnlyList<string> GetMicrophoneNames()
    {
        try { return Enumerable.Range(0, WaveIn.DeviceCount).Select(index => WaveIn.GetCapabilities(index).ProductName).ToArray(); }
        catch { return []; }
    }

    private int GetSelectedMicrophoneIndex() => WaveIn.DeviceCount == 0 ? -1 : Math.Clamp(_selectedMicrophoneIndex, 0, WaveIn.DeviceCount - 1);
    private int SelectedMicrophoneIndex { set { _selectedMicrophoneIndex = value; SaveSettings(); } }
    private string GetMicrophoneName()
    {
        var index = GetSelectedMicrophoneIndex();
        return index >= 0 ? GetMicrophoneNames().ElementAtOrDefault(index) ?? Loc.T("Устройство записи недоступно") : Loc.T("Устройство записи не найдено");
    }

    private void EnsureFloatingWindow()
    {
        if (_floatingWindow is null) ToggleFloatingWindow();
        else
        {
            if (_floatingWindow.WindowState == WindowState.Minimized) _floatingWindow.WindowState = WindowState.Normal;
            _floatingWindow.Activate();
        }
    }

    private void ToggleFloatingWindow()
    {
        if (_floatingWindow is not null)
        {
            if (_floatingWindow.WindowState == WindowState.Minimized)
            {
                _floatingWindow.WindowState = WindowState.Normal;
                _floatingWindow.Activate();
            }
            else _floatingWindow.Close();
            return;
        }
        _floatingWindow = new FloatingWindow(StartRecording, ToggleRecording, StopRecording, StopAndCopyFromFloating, () => ShowFromTray(), () => Loc.T(_currentTranscript),
            _floatingTopmost, _floatingLeft, _floatingTop, (topmost, left, top) =>
            {
                _floatingTopmost = topmost;
                _floatingLeft = left;
                _floatingTop = top;
                SaveSettings();
            });
        _floatingWindow.Closed += (_, _) => _floatingWindow = null;
        _floatingWindow.SetState(_isRecording, _isPaused, _isTranscribing);
        _floatingWindow.SetTranscript(Loc.T(_currentTranscript));
        _floatingWindow.Show();
    }

    private void ExportSelectedSession()
    {
        if (_sessions.Count == 0) { Dialogs.Info(this, "Экспорт", "История пока пуста — экспортировать нечего."); return; }
        var picker = new AppDialog(this, "Экспорт сессии", 470);
        picker.Body.Children.Add(new TextBlock { Text = "Выберите диктовку для экспорта", FontSize = 13, FontWeight = FontWeights.SemiBold });
        picker.Body.Children.Add(DialogUi.MutedText("Далее откроется окно сохранения: текст, JSON, архив сессии с аудио или отдельный WAV-файл.", 4));
        var selector = new System.Windows.Controls.ComboBox
        {
            ItemsSource = _sessions.ToList(),
            DisplayMemberPath = nameof(DictationSession.Title),
            SelectedIndex = 0,
            Margin = new Thickness(0, 12, 0, 2),
            MinWidth = 380
        };
        AutomationProperties.SetName(selector, "Диктовка для экспорта");
        picker.Body.Children.Add(selector);
        var cancel = DialogUi.SecondaryButton("Отмена");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => picker.Close();
        var confirm = DialogUi.PrimaryButton("Выбрать файл…");
        confirm.IsDefault = true;
        confirm.Click += (_, _) => picker.Accept();
        picker.Footer.Children.Add(cancel);
        picker.Footer.Children.Add(confirm);
        if (!picker.ShowModal() || selector.SelectedItem is not DictationSession session) return;

        var dialog = new SaveFileDialog
        {
            Title = Loc.T("Сохранить экспорт"),
            Filter = Loc.T("Текстовый файл (*.txt)|*.txt|JSON (*.json)|*.json|Архив сессии (*.zip)|*.zip|Аудиофайл WAV (*.wav)|*.wav"),
            FileName = $"VoiceDesk_{DateTime.Now:yyyyMMdd-HHmmss}.txt"
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            if (dialog.FilterIndex == 2) File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(session, JsonOptions));
            else if (dialog.FilterIndex == 3) ExportSessionArchive(session, dialog.FileName);
            else if (dialog.FilterIndex == 1) File.WriteAllText(dialog.FileName, session.EditedText);
            else if (dialog.FilterIndex == 4 && session.AudioPath is not null && File.Exists(session.AudioPath)) File.Copy(session.AudioPath, dialog.FileName, overwrite: true);
            else if (dialog.FilterIndex == 4) Dialogs.Info(this, "Экспорт", "У сессии нет сохранённого аудиофайла.");
        }
        catch (Exception exception)
        {
            Dialogs.Warn(this, "Экспорт", Loc.F("Не удалось сохранить файл.\n\n{0}", exception.Message));
        }
    }

    private static void ExportSessionArchive(DictationSession session, string outputPath)
    {
        using var archive = ZipFile.Open(outputPath, ZipArchiveMode.Create);
        var metadata = new { session.Id, session.Title, session.CreatedAt, session.DurationSeconds, session.Engine, session.SampleRate, AudioFile = session.AudioPath is null ? null : Path.GetFileName(session.AudioPath), WordCount = CountWords(session.EditedText) };
        WriteArchiveText(archive, "VoiceDesk_Session/metadata.json", JsonSerializer.Serialize(metadata, JsonOptions));
        WriteArchiveText(archive, "VoiceDesk_Session/transcript/original.txt", session.OriginalText);
        WriteArchiveText(archive, "VoiceDesk_Session/transcript/edited.txt", session.EditedText);
        WriteArchiveText(archive, "VoiceDesk_Session/transcript/transcript.json", JsonSerializer.Serialize(new { session.Id, session.Title, session.CreatedAt, session.UpdatedAt, session.DurationSeconds, session.Engine, session.SampleRate, session.Segments, session.OriginalText, session.EditedText }, JsonOptions));
        if (session.AudioPath is not null && File.Exists(session.AudioPath)) archive.CreateEntryFromFile(session.AudioPath, "VoiceDesk_Session/audio/recording.wav", CompressionLevel.NoCompression);
    }

    private static void WriteArchiveText(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new System.Text.UTF8Encoding(false));
        writer.Write(content);
    }

    private void SaveEditorText()
    {
        if (_editor is null) return;
        var dialog = new SaveFileDialog { Filter = Loc.T("Текст (*.txt)|*.txt|Markdown (*.md)|*.md|JSON (*.json)|*.json"), FileName = "VoiceDesk_note.txt" };
        if (dialog.ShowDialog() != true) return;
        if (dialog.FilterIndex == 3) File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(new { Text = _editor.Text, WordCount = CountWords(_editor.Text), ExportedAt = DateTime.Now }, JsonOptions));
        else if (_editorSession is not null && _editorSession.AudioPath is not null && File.Exists(_editorSession.AudioPath)) ExportSessionArchive(_editorSession, dialog.FileName);
        else File.WriteAllText(dialog.FileName, _editor.Text);
    }

    private void FlushEditorDraft()
    {
        if (_editorSaveTimer.IsEnabled) SaveEditorDraft();
    }

    private void WriteEditorDraft()
    {
        if (_editor is null) return;
        try
        {
            WriteJsonAtomically(Path.Combine(_dataDirectory, "editor-draft.json"),
                new { SessionId = _editorSession?.Id, Text = _editor.Text });
        }
        catch (IOException) { }
    }

    private void RecoverEditorDraft()
    {
        var path = Path.Combine(_dataDirectory, "editor-draft.json");
        if (!File.Exists(path)) return;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var text = ReadString(document.RootElement, "Text");
            var id = ReadString(document.RootElement, "SessionId");
            if (string.IsNullOrEmpty(text)) return;
            if (!Dialogs.Confirm(this, "Черновик", "Восстановить черновик редактора?", "Восстановить", "Пропустить", false)) return;
            _currentPage = "Текстовый редактор";
            Navigate("Текстовый редактор");
            ShowEditor(text, _sessions.FirstOrDefault(session => session.Id == id));
        }
        catch (JsonException) { _storageNotices.Add("Не удалось прочитать черновик: " + path); }
    }

    private void SaveEditorDraft()
    {
        _editorSaveTimer.Stop();
        if (_editor is null) return;
        var text = _editor.Text;
        if (_editorSession is null)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _editorSession = new DictationSession { Id = Guid.NewGuid().ToString("N"), Title = FirstWords(text, 7), CreatedAt = DateTime.Now, OriginalText = text, Engine = "Текстовый редактор" };
            _sessions.Insert(0, _editorSession);
        }
        var editorCreated = string.Equals(_editorSession.Engine, "Текстовый редактор", StringComparison.Ordinal);
        if (editorCreated)
            _editorSession.Title = string.IsNullOrWhiteSpace(text) ? Loc.F("Текстовая заметка · {0}", $"{DateTime.Now:dd MMM, HH:mm}") : FirstWords(text, 7);
        else if (string.IsNullOrWhiteSpace(_editorSession.Title))
            _editorSession.Title = FirstWords(text, 7);
        _editorSession.EditedText = text;
        _editorSession.UpdatedAt = DateTime.Now;
        SaveData();
        var draftPath = Path.Combine(_dataDirectory, "editor-draft.json");
        if (File.Exists(draftPath)) File.Delete(draftPath);
    }

    private void Editor_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_editor is null) return;
        if (e.Key == System.Windows.Input.Key.F3 && System.Windows.Clipboard.ContainsText())
        {
            _editor.SelectedText = System.Windows.Clipboard.GetText();
            e.Handled = true;
        }
    }

    private void ShowTextTemplates()
    {
        if (_editor is null) return;
        var dialog = new AppDialog(this, Loc.T("Шаблоны текста"), 520);
        var list = new System.Windows.Controls.ListBox { MinHeight = 100, MaxHeight = 240, ItemsSource = _settings.TextTemplates };
        var preview = DialogUi.MutedText(Loc.T("Выберите шаблон для просмотра."));
        list.SelectionChanged += (_, _) => preview.Text = list.SelectedItem as string ?? "";
        dialog.Body.Children.Add(list);
        dialog.Body.Children.Add(preview);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var add = DialogUi.SecondaryButton(Loc.T("Добавить"));
        add.Click += (_, _) =>
        {
            var edit = new AppDialog(dialog, Loc.T("Новый шаблон"), 480);
            var input = DialogUi.Input();
            input.AcceptsReturn = true;
            input.MinHeight = 80;
            input.TextWrapping = TextWrapping.Wrap;
            edit.Body.Children.Add(input);
            var accept = DialogUi.PrimaryButton(Loc.T("Сохранить"));
            accept.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(input.Text)) edit.Accept(); };
            edit.Footer.Children.Add(accept);
            if (!edit.ShowModal()) return;
            _settings.TextTemplates.Add(input.Text.Trim());
            list.Items.Refresh();
            list.SelectedIndex = _settings.TextTemplates.Count - 1;
            SaveSettings();
        };
        var remove = DialogUi.SecondaryButton(Loc.T("Удалить"));
        remove.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            _settings.TextTemplates.RemoveAt(list.SelectedIndex);
            list.Items.Refresh();
            SaveSettings();
        };
        actions.Children.Add(add);
        actions.Children.Add(remove);
        dialog.Body.Children.Add(actions);
        var insert = DialogUi.PrimaryButton(Loc.T("Вставить"));
        insert.Click += (_, _) => { if (list.SelectedItem is string) dialog.Accept(); };
        dialog.Footer.Children.Add(insert);
        if (dialog.ShowModal() && list.SelectedItem is string selected)
            _editor.SelectedText = selected;
    }

    private void ImportEditorText()
    {
        var dialog = new OpenFileDialog { Filter = Loc.T("Текст и Markdown (*.txt;*.md)|*.txt;*.md|Все файлы (*.*)|*.*") };
        if (dialog.ShowDialog() != true) return;
        var content = File.ReadAllText(dialog.FileName);
        if (PageHost.Content is not Grid editorGrid || FindVisualChildren<TextBox>(editorGrid).FirstOrDefault() is not { } editor)
        {
            var currentPage = _currentPage;
            _currentPage = "Текстовый редактор";
            ShowEditor(content);
            _currentPage = currentPage;
            return;
        }
        editor.Text = content;
    }

    private void ExportEditorText()
    {
        if (_editor is null) return;
        var dialog = new SaveFileDialog { Filter = Loc.T("Текст (*.txt)|*.txt|Markdown (*.md)|*.md|JSON (*.json)|*.json|Полный архив сессии (*.zip)|*.zip"), FileName = "VoiceDesk_note.txt" };
        if (dialog.ShowDialog() != true) return;
        if (dialog.FilterIndex == 4 && _editorSession is not null) ExportSessionArchive(_editorSession, dialog.FileName);
        else if (dialog.FilterIndex == 4) File.WriteAllText(dialog.FileName + ".txt", _editor.Text);
        else if (dialog.FilterIndex == 3) File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(new { Text = _editor.Text, WordCount = CountWords(_editor.Text), ExportedAt = DateTime.Now }, JsonOptions));
        else File.WriteAllText(dialog.FileName, _editor.Text);
    }

    private void PlayAudio(DictationSession session, double startSeconds = 0)
    {
        if (session.AudioPath is null || !File.Exists(session.AudioPath)) return;
        if (_audioPlayerWindow is not null) { try { _audioPlayerWindow.Close(); } catch { } _audioPlayerWindow = null; }
        if (_audioPlayer is not null) { try { _audioPlayer.Close(); } catch { } _audioPlayer = null; }

        var player = new MediaPlayer();
        _audioPlayer = player;
        var playerWindow = new PlayerWindow(this, string.IsNullOrWhiteSpace(session.Title) ? Loc.T("Прослушивание записи") : session.Title, 490);
        _audioPlayerWindow = playerWindow;

        var content = new StackPanel();
        var progress = new Slider
        {
            Minimum = 0,
            Maximum = Math.Max(1, session.DurationSeconds),
            Margin = new Thickness(0, 4, 0, 16),
            IsMoveToPointEnabled = true
        };
        AutomationProperties.SetName(progress, "Позиция воспроизведения");
        content.Children.Add(progress);

        var controlRow = new DockPanel { LastChildFill = true };
        var clock = new TextBlock
        {
            Text = $"00:00 / {FormatDuration(session.DurationSeconds)}",
            FontSize = 12,
            FontFamily = ResFont("MonoFont"),
            Foreground = Brush("MutedInk"),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12, 0, 2, 0)
        };
        DockPanel.SetDock(clock, Dock.Right);
        controlRow.Children.Add(clock);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var play = new Button { Content = IconLabel(Icons.Pause, Loc.T("Пауза"), out var playLabel, out var playIcon), Style = (Style)FindResource("PrimaryButton"), MinWidth = 124 };
        var speed = new System.Windows.Controls.ComboBox
        {
            ItemsSource = new[] { "0.5×", "0.75×", "1×", "1.25×", "1.5×", "2×" },
            SelectedIndex = 2,
            Width = 88,
            Margin = new Thickness(8, 0, 0, 0)
        };
        AutomationProperties.SetName(speed, "Скорость воспроизведения");
        buttons.Children.Add(play);
        buttons.Children.Add(speed);
        controlRow.Children.Add(buttons);
        content.Children.Add(controlRow);

        var segmentButtons = new List<Button>();
        if (session.Segments.Count > 0)
        {
            content.Children.Add(new TextBlock
            {
                Text = "Фрагменты записи",
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = Brush("MutedInk"),
                Margin = new Thickness(2, 16, 0, 8)
            });
            var segmentList = new StackPanel { Margin = new Thickness(4, 2, 4, 4) };
            foreach (var segment in session.Segments)
            {
                var jump = new Button
                {
                    Content = $"{FormatDuration((int)segment.StartSeconds)}   {FirstWords(segment.Text, 12)}",
                    Style = (Style)FindResource("NavButton"),
                    FontSize = 12,
                    Padding = new Thickness(10, 7, 10, 7),
                    MinHeight = 32,
                    Margin = new Thickness(0, 1, 0, 1),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left
                };
                jump.Click += (_, _) =>
                {
                    if (!ReferenceEquals(_audioPlayer, player)) return;
                    player.Position = TimeSpan.FromSeconds(Math.Min(Math.Max(0, segment.StartSeconds), Math.Max(0, session.DurationSeconds)));
                    player.Play();
                    playLabel.Text = Loc.T("Пауза");
                    playIcon.Geometry = Icons.Pause;
                };
                segmentButtons.Add(jump);
                segmentList.Children.Add(jump);
            }
            var segmentCard = new Border
            {
                Background = Brush("SoftSurface"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(4),
                MaxHeight = 230,
                Child = new ScrollViewer { Content = segmentList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }
            };
            content.Children.Add(segmentCard);
        }

        playerWindow.Body.Children.Add(content);
        playerWindow.Body.Margin = new Thickness(22, 6, 22, 20);

        var movingSlider = false;
        progress.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent, new System.Windows.Controls.Primitives.DragStartedEventHandler((_, _) => movingSlider = true));
        progress.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent, new System.Windows.Controls.Primitives.DragCompletedEventHandler((_, _) =>
        {
            movingSlider = false;
            if (ReferenceEquals(_audioPlayer, player)) player.Position = TimeSpan.FromSeconds(progress.Value);
        }));
        progress.ValueChanged += (_, _) =>
        {
            if (movingSlider && ReferenceEquals(_audioPlayer, player))
                clock.Text = $"{FormatDuration((int)progress.Value)} / {FormatDuration(session.DurationSeconds)}";
        };
        play.Click += (_, _) =>
        {
            if (!ReferenceEquals(_audioPlayer, player)) return;
            var pauseLabel = Loc.T("Пауза");
            if (player.CanPause && playLabel.Text == pauseLabel) { player.Pause(); playLabel.Text = Loc.T("Продолжить"); playIcon.Geometry = Icons.Play; }
            else { player.Play(); playLabel.Text = pauseLabel; playIcon.Geometry = Icons.Pause; }
        };
        speed.SelectionChanged += (_, _) =>
        {
            if (ReferenceEquals(_audioPlayer, player))
                player.SpeedRatio = speed.SelectedIndex switch { 0 => 0.5, 1 => 0.75, 3 => 1.25, 4 => 1.5, 5 => 2, _ => 1 };
        };
        player.MediaOpened += (_, _) => { if (ReferenceEquals(_audioPlayer, player)) { player.Position = TimeSpan.FromSeconds(Math.Max(0, startSeconds)); player.Play(); } };
        player.MediaEnded += (_, _) => Dispatcher.BeginInvoke(() => { if (ReferenceEquals(_audioPlayer, player)) playerWindow.Close(); });
        player.MediaFailed += (_, args) => Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(_audioPlayer, player)) return;
            playerWindow.Close();
            Dialogs.Warn(this, "Воспроизведение", Loc.F("Не удалось воспроизвести запись: {0}", args.ErrorException?.Message));
        });

        var progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        progressTimer.Tick += (_, _) =>
        {
            if (!ReferenceEquals(_audioPlayer, player)) { progressTimer.Stop(); return; }
            if (!movingSlider) progress.Value = player.Position.TotalSeconds;
            clock.Text = $"{FormatDuration((int)player.Position.TotalSeconds)} / {FormatDuration(session.DurationSeconds)}";
            if (segmentButtons.Count > 0)
            {
                var position = player.Position.TotalSeconds;
                var activeIndex = session.Segments.FindIndex(segment => position >= segment.StartSeconds && position <= segment.EndSeconds);
                for (var index = 0; index < segmentButtons.Count; index++)
                {
                    var active = index == activeIndex;
                    segmentButtons[index].Background = active ? Brush("AccentSoft") : Brushes.Transparent;
                    segmentButtons[index].Foreground = active ? Brush("Accent") : Brush("Ink");
                }
            }
        };
        progressTimer.Start();
        playerWindow.Closed += (_, _) =>
        {
            progressTimer.Stop();
            if (ReferenceEquals(_audioPlayer, player)) { try { player.Close(); } catch { } _audioPlayer = null; }
            if (ReferenceEquals(_audioPlayerWindow, playerWindow)) _audioPlayerWindow = null;
        };
        player.Open(new Uri(session.AudioPath));
        playerWindow.Show();
    }

    private void RemoveSessionAudio(DictationSession session)
    {
        if (!Dialogs.Confirm(this, "Удалить аудио", "Удалить оригинальную аудиозапись? Текст сессии останется доступен.", "Удалить аудио", "Отмена")) return;
        if (session.AudioPath is not null && File.Exists(session.AudioPath)) File.Delete(session.AudioPath);
        session.AudioPath = null;
        SaveData();
        Navigate("История диктовок");
    }

    private void InsertTranscript(string transcript)
    {
        if (_lastRecordedWindow == IntPtr.Zero || !IsWindow(_lastRecordedWindow))
        {
            System.Windows.Clipboard.SetText(transcript);
            Dialogs.Info(this, "Вставка текста", "Целевое окно недоступно. Расшифровка скопирована в буфер обмена.");
            return;
        }
        if (_targetFocusChanged || GetForegroundWindow() != _lastRecordedWindow)
        {
            System.Windows.Clipboard.SetText(transcript);
            Dialogs.Info(this, "Фокус изменился", "Активное окно изменилось во время диктовки. Текст скопирован в буфер обмена и не вставлен в другое приложение.");
            return;
        }

        ClipboardDataObject? previousClipboard = null;
        try
        {
            previousClipboard = System.Windows.Clipboard.GetDataObject();
            System.Windows.Clipboard.SetText(transcript);
            var ownSequence = GetClipboardSequenceNumber();
            NativeInput Key(ushort code, bool release = false) => new() { Type = InputKeyboard, Data = new NativeInputUnion { Keyboard = new KeyboardInput { VirtualKey = code, Flags = release ? KeyEventKeyUp : 0 } } };
            NativeInput[] events = [Key(VkControl), Key(VkV), Key(VkV, true), Key(VkControl, true)];
            if (SendInput((uint)events.Length, events, Marshal.SizeOf<NativeInput>()) != events.Length)
                throw new InvalidOperationException(Loc.T("Windows не приняла команду вставки."));
            if (previousClipboard is not null)
            {
                var restoreTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                restoreTimer.Tick += (_, _) =>
                {
                    restoreTimer.Stop();
                    try
                    {
                        if (GetClipboardSequenceNumber() == ownSequence) System.Windows.Clipboard.SetDataObject(previousClipboard, true);
                    }
                    catch (ExternalException) { }
                };
                restoreTimer.Start();
            }
        }
        catch (Exception exception)
        {
            System.Windows.Clipboard.SetText(transcript);
            Dialogs.Warn(this, "Вставка текста", Loc.F("Автоматическая вставка не удалась. Текст скопирован в буфер обмена.\n\n{0}", exception.Message));
        }
    }

    private void ImportDictionary(StackPanel panel, TextBox input)
    {
        var dialog = new OpenFileDialog { Filter = Loc.T("Текстовый файл (*.txt)|*.txt") };
        if (dialog.ShowDialog() != true) return;
        foreach (var word in File.ReadAllLines(dialog.FileName).Select(line => line.Trim()).Where(line => line.Length > 0)) if (!_dictionary.Contains(word)) _dictionary.Add(word);
        SaveData(); RenderDictionary(panel, input);
    }

    private void ExportDictionary()
    {
        var dialog = new SaveFileDialog { Filter = Loc.T("Текст (*.txt)|*.txt|JSON (*.json)|*.json"), FileName = "VoiceDesk_dictionary.txt" };
        if (dialog.ShowDialog() != true) return;
        if (dialog.FilterIndex == 2) File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(_dictionary, JsonOptions));
        else File.WriteAllLines(dialog.FileName, _dictionary);
    }

    private void ReloadSpeechModel()
    {
        _speechRu.Dispose();
        _speechRu = new SpeechRecognitionService(_settings.SpeechLanguage, _settings.ModelDirectory);
        _activeSpeech = _speechRu;
    }

    private void SelectSpeechModel()
    {
        if (_isRecording || _finishingRecording || _isTranscribing) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("Папка модели распознавания") };
        if (dialog.ShowDialog() != true) return;
        using var candidate = new SpeechRecognitionService(_settings.SpeechLanguage, dialog.FolderName);
        if (!candidate.IsModelAvailable)
        {
            Dialogs.Warn(this, "Распознавание речи", Loc.F("В папке отсутствуют файлы модели.\n{0}", dialog.FolderName));
            return;
        }
        _settings.ModelDirectory = dialog.FolderName;
        ReloadSpeechModel();
        SaveSettings();
        ShowSettings();
    }

    private void ResetSpeechModel()
    {
        if (_isRecording || _finishingRecording || _isTranscribing) return;
        _settings.ModelDirectory = null;
        ReloadSpeechModel();
        SaveSettings();
        ShowSettings();
    }

    private async void CheckSpeechEngine()
    {
        try
        {
            Cursor = Cursors.Wait;
            await _activeSpeech.PreloadAsync();
            if (!_activeSpeech.IsLoaded)
            {
                Dialogs.Warn(this, "Распознавание речи", Loc.F("Не удалось загрузить модель распознавания речи.\n\n{0}", _activeSpeech.LoadError ?? Loc.T("Неизвестная ошибка")));
                return;
            }
            Dialogs.Info(this, "Распознавание речи", Loc.F("Модель распознавания речи готова к работе.\n\nДвижок: {0}\nМодель: {1}\nПапка модели: {2}", _activeSpeech.EngineName, _activeSpeech.ModelDisplayName, _activeSpeech.ModelDirectory));
        }
        finally { Cursor = Cursors.Arrow; }
    }

    private static bool IsStartupEnabled()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: false);
        return key?.GetValue("VoiceDeskStudio") is string;
    }

    private void ToggleStartup()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (IsStartupEnabled()) key.DeleteValue("VoiceDeskStudio", throwOnMissingValue: false);
        else
        {
            var executable = Environment.ProcessPath;
            if (executable is null) return;
            key.SetValue("VoiceDeskStudio", $"\"{executable}\" --minimized");
        }
        ShowSettings();
    }

    private void CheckHotkeys()
    {
        var handle = new WindowInteropHelper(this).Handle;
        // Release our own shortcuts first so the check reports conflicts with other apps, not with VoiceDesk itself.
        UnregisterHotKeys(handle);
        var recordAvailable = false;
        var finishAvailable = false;
        var finishAltAvailable = false;
        var floatingAvailable = false;
        try
        {
            recordAvailable = RegisterHotKey(handle, HotkeyCheckId, (uint)_settings.HotkeyRecordModifiers, (uint)_settings.HotkeyRecordKey);
            if (recordAvailable) UnregisterHotKey(handle, HotkeyCheckId);
            finishAvailable = RegisterHotKey(handle, FinishHotkeyCheckId, (uint)_settings.FinishHotkeyModifiers, (uint)_settings.FinishHotkeyKey);
            if (finishAvailable) UnregisterHotKey(handle, FinishHotkeyCheckId);
            finishAltAvailable = RegisterHotKey(handle, FinishHotkeyCheckId, (uint)_settings.FinishHotkeyAltModifiers, (uint)_settings.FinishHotkeyKey);
            if (finishAltAvailable) UnregisterHotKey(handle, FinishHotkeyCheckId);

            var available = Loc.T("доступно");
            var busy = Loc.T("занято другим приложением");
            var report = $"Запись ({_settings.HotkeyRecordModifiers}+{_settings.HotkeyRecordKey}): {(recordAvailable ? available : busy)}\n" +
                         $"Завершение ({_settings.FinishHotkeyModifiers}+{_settings.FinishHotkeyKey}): {(finishAvailable ? available : busy)}\n" +
                         $"Завершение alt ({_settings.FinishHotkeyAltModifiers}+{_settings.FinishHotkeyKey}): {(finishAltAvailable ? available : busy)}\n" +
                         $"Плавающая панель ({_settings.FloatingHotkeyModifiers}+{_settings.FloatingHotkeyKey}): {(floatingAvailable ? available : busy)}";
            if (recordAvailable && (finishAvailable || finishAltAvailable)) Dialogs.Info(this, "Проверка горячих клавиш", report);
            else Dialogs.Warn(this, "Проверка горячих клавиш", report);
        }
        finally
        {
            RegisterHotKeys(handle);
        }
    }

    private bool IsHotkeyRegistered(int id) => _hotkeyRegistrations.Contains(id);

    private void ToggleTheme()
    {
        _settings.DarkTheme = !ThemeManager.IsDark;
        ThemeManager.Apply(_settings.DarkTheme);
        UpdateWindowChromeTheme();
        SaveSettings();
    }

    private void UpdateWindowChromeTheme()
    {
        if (SystemParameters.HighContrast) return;
        var light = !ThemeManager.IsDark;
        var caption = light ? Color.FromRgb(0xED, 0xED, 0xE8) : Color.FromRgb(0x0A, 0x0A, 0x0B);
        var text = light ? Color.FromRgb(0x15, 0x15, 0x17) : Color.FromRgb(0xED, 0xED, 0xEA);
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            SetNativeCaption(handle, caption, text);
            // DWMWA_WINDOW_CORNER_PREFERENCE: round corners on Windows 11, square when maximized/fullscreen.
            var preference = WindowState == WindowState.Maximized || _isFullScreen ? 1 : 2;
            DwmSetWindowAttribute(handle, 33, ref preference, sizeof(int));
        }
    }

    [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private static void SetNativeCaption(IntPtr window, Color caption, Color text)
    {
        const int darkModeAttribute = 20;
        const int captionColorAttribute = 35;
        const int textColorAttribute = 36;
        var dark = caption.R < 128 ? 1 : 0;
        var captionRef = unchecked((int)0xFFFFFFFE);
        var textRef = unchecked((int)0xFFFFFFFE);
        DwmSetWindowAttribute(window, darkModeAttribute, ref dark, sizeof(int));
        DwmSetWindowAttribute(window, captionColorAttribute, ref captionRef, sizeof(int));
        DwmSetWindowAttribute(window, textColorAttribute, ref textRef, sizeof(int));
    }

    private void ForegroundWindowChanged(IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint threadId, uint eventTime)
    {
        if (_isTranscribing && window == new WindowInteropHelper(this).Handle) return;
        if (IsExternalWindow(window))
        {
            _lastExternalWindow = window;
            if (_isRecording && window != _targetWindow) _targetFocusChanged = true;
        }
    }

    private bool IsExternalWindow(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        GetWindowThreadProcessId(window, out var processId);
        return processId != 0 && processId != (uint)Environment.ProcessId;
    }

    private static string FirstWords(string text, int count)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Take(count)) + (words.Length > count ? "…" : "");
    }

    private static string PreviewText(string? text, int maxLength = 170)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var flat = Regex.Replace(text, @"\s+", " ").Trim();
        return flat.Length <= maxLength ? flat : flat[..maxLength].TrimEnd() + "…";
    }

    private static string Plural(int count, string one, string few, string many)
    {
        var mod100 = Math.Abs(count) % 100;
        var mod10 = mod100 % 10;
        if (mod100 is >= 11 and <= 14) return many;
        return mod10 switch { 1 => one, 2 or 3 or 4 => few, _ => many };
    }

    private static string WordCountText(int count) => Loc.IsEnglish
        ? $"{count:N0} {(count == 1 ? "word" : "words")}"
        : $"{count:N0} {Plural(count, "слово", "слова", "слов")}";
    private static string CharacterCountText(int count) => Loc.IsEnglish
        ? $"{count:N0} {(count == 1 ? "character" : "characters")}"
        : $"{count:N0} {Plural(count, "символ", "символа", "символов")}";
    private static string ParagraphCountText(int count) => Loc.IsEnglish
        ? $"{count:N0} {(count == 1 ? "paragraph" : "paragraphs")}"
        : $"{count:N0} {Plural(count, "абзац", "абзаца", "абзацев")}";

    private static int CountWords(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
    private static string FormatDuration(int seconds) => $"{Math.Max(0, seconds) / 60:00}:{Math.Max(0, seconds) % 60:00}";
    private Brush Brush(string key) => (Brush)FindResource(key);
    private static Brush ResBrush(string key) => (Brush)Application.Current.FindResource(key);
    private static FontFamily ResFont(string key) => (FontFamily)Application.Current.FindResource(key);

    private static Border Card() => new() { Style = (Style)Application.Current.FindResource("Card") };
    private static ContentControl ContentGrid() => new() { Background = Brushes.Transparent };
    private static ScrollViewer ScrollContent(UIElement content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    private static Border EmptyState(string heading, string description) => new()
    {
        Style = (Style)Application.Current.FindResource("Card"),
        Padding = new Thickness(20, 8, 20, 8),
        Child = EmptyStatePanel(heading, description)
    };

    private static StackPanel EmptyStatePanel(string heading, string description)
    {
        var panel = new StackPanel { MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16, 20, 16, 20) };
        var badge = new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(22),
            Background = ResBrush("SoftSurface"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 12),
            Child = new Icon
            {
                Geometry = Icons.FileText,
                Width = 18,
                Height = 18,
                Foreground = ResBrush("MutedInk"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        panel.Children.Add(badge);
        panel.Children.Add(new TextBlock { Text = Loc.T(heading), FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center });
        panel.Children.Add(new TextBlock { Text = Loc.T(description), FontSize = 12.5, LineHeight = 19, Foreground = ResBrush("MutedInk"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
        return panel;
    }

    private void AddStatCard(Panel parent, string title, string value, string detail, bool last = false)
    {
        var card = Card();
        card.Margin = new Thickness(0, 0, last ? 0 : 16, 0);
        card.Padding = new Thickness(20, 16, 20, 16);
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.Medium, Foreground = ResBrush("MutedInk") });
        stack.Children.Add(new TextBlock { Text = value, FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = ResFont("MonoFont"), Margin = new Thickness(0, 8, 0, 4) });
        stack.Children.Add(new TextBlock { Text = detail, FontSize = 11, Foreground = ResBrush("MutedInk"), TextTrimming = TextTrimming.CharacterEllipsis });
        card.Child = stack;
        parent.Children.Add(card);
    }

    private Button ActionButton(string label, Action action, bool primary = false, Thickness? margin = null, bool compact = false, bool stretch = false)
    {
        var styleKey = primary ? (compact ? "SmallPrimaryButton" : "PrimaryButton") : (compact ? "CompactButton" : "BaseButton");
        var button = new Button
        {
            Content = label,
            Style = (Style)FindResource(styleKey),
            Margin = margin ?? new Thickness(0, 0, 8, 0),
            HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left
        };
        if (stretch) button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.Click += (_, _) => action();
        return button;
    }

    private static StackPanel IconLabel(Geometry geometry, string text, out TextBlock label, out Icon icon, double size = 15)
    {
        icon = new Icon { Geometry = geometry, Width = size, Height = size, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center, StrokeThickness = 1.8 };
        label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(icon);
        row.Children.Add(label);
        return row;
    }

    private Button IconActionButton(Geometry geometry, string label, Action action, bool primary = false, Thickness? margin = null, bool compact = false, bool stretch = false)
    {
        var button = ActionButton("", action, primary, margin, compact, stretch);
        button.Content = IconLabel(geometry, label, out _, out _);
        AutomationProperties.SetName(button, label);
        return button;
    }

    private void AddQuickAction(Panel panel, Geometry iconGeometry, string title, string detail, Action action)
    {
        var button = new Button
        {
            Style = (Style)FindResource("NavButton"),
            Margin = new Thickness(0, 0, 0, 2),
            Padding = new Thickness(10, 8, 10, 8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new Icon { Geometry = iconGeometry, Width = 16, Height = 16, Foreground = ResBrush("MutedInk"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        grid.Children.Add(icon);
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.Medium });
        stack.Children.Add(new TextBlock { Text = detail, FontSize = 11, Foreground = ResBrush("MutedInk"), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(stack, 1);
        grid.Children.Add(stack);
        var chevron = new Icon { Geometry = Icons.ChevronRight, Width = 14, Height = 14, Foreground = ResBrush("MutedInk"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0) };
        Grid.SetColumn(chevron, 2);
        grid.Children.Add(chevron);
        button.Content = grid;
        AutomationProperties.SetName(button, title);
        button.Click += (_, _) => action();
        panel.Children.Add(button);
    }

    private UIElement SettingRowContent(string title, string detail, FrameworkElement trailing)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold });
        var description = new TextBlock { Text = detail, FontSize = 11.5, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        description.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        text.Children.Add(description);
        grid.Children.Add(text);
        if (trailing is CheckBox) AutomationProperties.SetName(trailing, Loc.T(title));
        trailing.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(trailing, 1);
        grid.Children.Add(trailing);
        return grid;
    }

    private Border SettingRow(string title, string detail, string buttonText, Action action)
    {
        var button = ActionButton(buttonText, action, margin: new Thickness(0));
        var card = Card();
        card.Padding = new Thickness(18, 14, 18, 14);
        card.Margin = new Thickness(0, 14, 0, 0);
        card.Child = SettingRowContent(title, detail, button);
        return card;
    }

    private StackPanel SettingsGroup(string heading, params (string Title, string Detail, FrameworkElement Trailing)[] rows)
    {
        var group = new StackPanel { Margin = new Thickness(0, 0, 0, 24) };
        var title = new TextBlock { Text = heading, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 8) };
        title.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        group.Children.Add(title);
        var card = Card();
        card.Padding = new Thickness(0);
        var inner = new StackPanel();
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var cell = new Border { Padding = new Thickness(20, 16, 20, 16), Child = SettingRowContent(row.Title, row.Detail, row.Trailing) };
            if (index < rows.Length - 1)
            {
                cell.SetResourceReference(Border.BorderBrushProperty, "Border");
                cell.BorderThickness = new Thickness(0, 0, 0, 1);
            }
            inner.Children.Add(cell);
        }
        card.Child = inner;
        group.Children.Add(card);
        return group;
    }

    private static CheckBox SwitchToggle(bool isOn, Action toggled)
    {
        var toggle = new AnimatedSwitch
        {
            IsChecked = isOn,
            Style = (Style)Application.Current.FindResource("SwitchToggle"),
            VerticalAlignment = VerticalAlignment.Center
        };
        void UpdateLabel()
        {
            var enabled = toggle.IsChecked == true;
            toggle.ToolTip = Loc.T(enabled ? "Включено — нажмите, чтобы выключить" : "Выключено — нажмите, чтобы включить");
            AutomationProperties.SetName(toggle, Loc.T(enabled ? "Включено" : "Выключено"));
        }
        UpdateLabel();
        AutomationProperties.SetHelpText(toggle, "Переключатель");
        toggle.Checked += (_, _) => UpdateLabel();
        toggle.Unchecked += (_, _) => UpdateLabel();
        toggle.Click += (_, _) => toggled();
        return toggle;
    }

    private void OpenSessionInEditor(DictationSession session)
    {
        Navigate("Текстовый редактор");
        ShowEditor(session.EditedText, session);
    }

    private StackPanel SessionSummary(DictationSession session)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(session.Title) ? Loc.T("Голосовая заметка") : session.Title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
        metaRow.Children.Add(new TextBlock
        {
            Text = $"{session.CreatedAt:d MMM yyyy, HH:mm}   ·   {FormatDuration(session.DurationSeconds)}   ·   {WordCountText(CountWords(session.EditedText ?? ""))}",
            FontSize = 11,
            Foreground = ResBrush("MutedInk"),
            VerticalAlignment = VerticalAlignment.Center
        });
        var hasAudio = session.AudioPath is not null && File.Exists(session.AudioPath);
        if (session.AudioPath is not null)
        {
            metaRow.Children.Add(new Border
            {
                Background = hasAudio ? ResBrush("AccentSoft") : ResBrush("SoftSurface"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = hasAudio ? Loc.T("Аудио") : Loc.T("аудио не найдено"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = hasAudio ? ResBrush("Accent") : ResBrush("MutedInk")
                }
            });
        }
        stack.Children.Add(metaRow);
        var preview = PreviewText(session.EditedText);
        if (preview.Length > 0)
            stack.Children.Add(new TextBlock
            {
                Text = preview,
                FontSize = 12,
                LineHeight = 18,
                Foreground = ResBrush("Ink"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
                MaxHeight = 38
            });
        return stack;
    }

    private UIElement SessionRow(DictationSession session, bool includeActions, StackPanel? bulkBar = null, Button? selectAll = null, Button? selectNone = null, Button? deleteSelected = null)
    {
        var body = SessionSummary(session);

        // Styled checkbox for selection (history only)
        CheckBox? selectCheck = null;
        if (includeActions)
        {
            selectCheck = new CheckBox
            {
                IsChecked = _selectedSessionIds.Contains(session.Id),
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Style = (Style)Application.Current.FindResource("SelectionCheck"),
            };
            void ToggleSelection()
            {
                if (selectCheck.IsChecked == true) _selectedSessionIds.Add(session.Id);
                else _selectedSessionIds.Remove(session.Id);
                UpdateBulkBar(bulkBar, selectAll, selectNone, deleteSelected);
            }
            selectCheck.Click += (_, _) => ToggleSelection();
        }

        var bodyPanel = new StackPanel { Orientation = Orientation.Vertical };
        bodyPanel.Children.Add(body);
        FrameworkElement rowContent = bodyPanel;
        if (selectCheck is not null)
        {
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(bodyPanel);
            Grid.SetColumn(selectCheck, 1);
            line.Children.Add(selectCheck);
            rowContent = line;
        }

        var rowHost = new Border
        {
            Style = (Style)Application.Current.FindResource("RowCard"),
            Padding = includeActions ? new Thickness(16, 16, 16, 8) : new Thickness(12, 12, 12, 12),
            Margin = new Thickness(0, 0, 0, includeActions ? 12 : 8),
            Cursor = Cursors.Hand,
            Child = rowContent,
        };

        // Click on row opens the note or toggles selection (unless clicking a button)
        rowHost.PreviewMouseLeftButtonDown += (_, args) =>
        {
            if (IsInteractiveSource(args.OriginalSource)) return;
            if (!includeActions || selectCheck is null)
            {
                OpenSessionInEditor(session);
                args.Handled = true;
                return;
            }
            selectCheck.IsChecked = selectCheck.IsChecked != true;
            selectCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            args.Handled = true;
        };

        if (includeActions)
        {
            var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var open = ActionButton("Открыть", () => OpenSessionInEditor(session), compact: true, margin: new Thickness(0, 0, 8, 8));
            open.ToolTip = "Открыть текст сессии в редакторе";
            actions.Children.Add(open);
            if (!string.IsNullOrEmpty(session.AudioPath) && File.Exists(session.AudioPath))
            {
                actions.Children.Add(IconActionButton(Icons.Play, "Прослушать", () => PlayAudio(session), compact: true, margin: new Thickness(0, 0, 8, 8)));
                actions.Children.Add(ActionButton("Распознать заново", () => RetranscribeSession(session), compact: true, margin: new Thickness(0, 0, 8, 8)));
            }
            else if (session.AudioPath is not null)
            {
                actions.Children.Add(ActionButton("Убрать ссылку на WAV", () => RemoveSessionAudio(session), compact: true, margin: new Thickness(0, 0, 8, 8)));
            }
            actions.Children.Add(ActionButton("Копировать", () => CopyToClipboard(session.EditedText), compact: true, margin: new Thickness(0, 0, 8, 8)));
            var remove = ActionButton("Удалить", () =>
            {
                if (!Dialogs.Confirm(this, "Удаление сессии", "Переместить сессию в корзину? Аудиофайл останется доступным для восстановления.", "В корзину", "Отмена")) return;
                _sessions.Remove(session);
                _trash.Add(session);
                SaveData();
                if (_currentPage == "История диктовок") ShowHistory();
                else RefreshAfterTranscription();
            }, compact: true, margin: new Thickness(0, 0, 8, 8));
            remove.Style = (Style)FindResource("SmallDangerButton");
            actions.Children.Add(remove);
            bodyPanel.Children.Add(actions);
        }

        return rowHost;
    }

    private static Grid SearchField(string placeholder, out TextBox box)
    {
        var host = new Grid { Height = 40 };
        var field = new TextBox
        {
            Height = 40,
            Padding = new Thickness(35, 10, 12, 10),
            ToolTip = placeholder
        };
        box = field;
        AutomationProperties.SetName(field, placeholder);
        var icon = new Icon
        {
            Geometry = Icons.Search,
            Width = 15,
            Height = 15,
            Foreground = ResBrush("MutedInk"),
            Margin = new Thickness(14, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false
        };
        var hint = new TextBlock
        {
            Text = placeholder,
            FontSize = 12,
            Foreground = ResBrush("MutedInk"),
            Margin = new Thickness(35, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        field.TextChanged += (_, _) => hint.Visibility = string.IsNullOrEmpty(field.Text) ? Visibility.Visible : Visibility.Collapsed;
        host.Children.Add(field);
        host.Children.Add(icon);
        host.Children.Add(hint);
        return host;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T typed) yield return typed;
            foreach (var descendant in FindVisualChildren<T>(child)) yield return descendant;
        }
    }

    /// <summary>Walks up the visual tree from OriginalSource to check if the click hit a Button, CheckBox, or ComboBox.</summary>
    private static bool IsInteractiveSource(object? source)
    {
        var current = source as DependencyObject;
        while (current is not null)
        {
            if (current is ButtonBase or CheckBox or System.Windows.Controls.ComboBox) return true;
            current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private void ResetPageState()
    {
        _statGrid = null;
        _statCards.Clear();
        _dashCenter = null;
        _dashHero = null;
        _dashRight = null;
        _dashRecent = null;
        _dashWide = null;
        _statsGrid = null;
        _liveTranscript = null;
        _recordingState = null;
        _recordingStateIcon = null;
        _recordingClock = null;
        _levelLabel = null;
        _levelBar = null;
        _recordingWaveform = null;
        _recordButton = null;
        _stopButton = null;
        _recordButtonIcon = null;
        _recordButtonLabel = null;
        _editor = null;
        _dictionaryList = null;
    }

    private void LocalizeCurrentPage()
    {
        Loc.Apply(PageHost);
        ApplyResponsiveLayout();
    }

    private static IEnumerable<T> FindLogicalChildren<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject dependency) continue;
            if (dependency is T typed) yield return typed;
            foreach (var descendant in FindLogicalChildren<T>(dependency)) yield return descendant;
        }
    }

    private void CollectNavButtons()
    {
        _navButtons.Clear();
        foreach (var button in FindLogicalChildren<Button>(SidebarBorder).Where(candidate => candidate.Tag is string))
        {
            if (button.Content is StackPanel panel && panel.Children.Count >= 2 && panel.Children[0] is Icon icon && panel.Children[1] is TextBlock label)
                _navButtons.Add((button, icon, label));
        }
    }

    private double LayoutWindowWidth => ActualWidth > 0 ? ActualWidth : Width;

    private void ApplySidebarTier(int tier)
    {
        var rail = tier == 2;
        SidebarColumn.Width = new GridLength(tier == 0 ? 264 : tier == 1 ? 226 : 80);
        SidebarInner.Margin = tier == 0 ? new Thickness(16, 18, 16, 16) : rail ? new Thickness(10, 16, 10, 14) : new Thickness(13, 18, 13, 16);
        SidebarBrandText.Visibility = rail ? Visibility.Collapsed : Visibility.Visible;
        SidebarBrand.HorizontalAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        SidebarBrand.Margin = rail ? new Thickness(0, 0, 0, 18) : new Thickness(6, 0, 0, 22);
        SidebarLogo.Margin = rail ? new Thickness(0) : new Thickness(0, 0, 11, 0);
        SidebarVersionLabel.Visibility = tier == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (button, icon, label) in _navButtons)
        {
            label.Visibility = rail ? Visibility.Collapsed : Visibility.Visible;
            button.HorizontalContentAlignment = rail ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            button.Padding = rail ? new Thickness(0, 8, 0, 8) : new Thickness(12, 8, 12, 8);
            if (rail)
            {
                icon.Margin = new Thickness(0);
                button.ToolTip = Loc.PageTitle((string)button.Tag);
            }
            else
            {
                icon.Margin = new Thickness(0, 0, 10, 0);
                button.ToolTip = null;
            }
        }
        UpdateNavIndicator(false);
    }

    private void ApplyResponsiveLayout()
    {
        if (!_responsiveInitialized || _inResponsiveLayout) return;
        _inResponsiveLayout = true;
        try
        {
            var windowWidth = LayoutWindowWidth;
            var windowHeight = ActualHeight > 0 ? ActualHeight : Height;
            if (windowWidth <= 0 || windowHeight <= 0) return;
            var tier = windowWidth < 940 ? 2 : windowWidth < 1160 ? 1 : 0;
            if (tier != _sidebarTier)
            {
                _sidebarTier = tier;
                ApplySidebarTier(tier);
            }

            var pageMargin = tier switch
            {
                2 => new Thickness(20, 10, 20, 20),
                1 => new Thickness(28, 12, 28, 22),
                _ => new Thickness(30, 10, 34, 26)
            };
            if (PageArea.Margin != pageMargin) PageArea.Margin = pageMargin;
            var contentWidth = Math.Max(280, windowWidth - SidebarColumn.Width.Value - pageMargin.Left - pageMargin.Right);
            var contentHeight = Math.Max(200, windowHeight - TitleBarRow.Height.Value - pageMargin.Top - pageMargin.Bottom);

            var tightHeader = contentWidth < 640;
            var pillVisibility = contentWidth < 760 ? Visibility.Collapsed : Visibility.Visible;
            if (MicrophonePill.Visibility != pillVisibility) MicrophonePill.Visibility = pillVisibility;
            var maxPillWidth = contentWidth < 900 ? 170 : 260;
            if (!MicrophoneStatus.MaxWidth.Equals(maxPillWidth)) MicrophoneStatus.MaxWidth = maxPillWidth;
            var newDictation = Loc.T(tightHeader ? "Диктовка" : "Новая диктовка");
            if (!Equals(NewDictationLabel.Text, newDictation)) NewDictationLabel.Text = newDictation;
            NewDictationButton.Padding = tightHeader ? new Thickness(12, 8, 12, 8) : new Thickness(16, 8, 16, 8);
            var titleSize = contentWidth < 620 ? 23 : 28;
            if (!PageTitle.FontSize.Equals(titleSize)) PageTitle.FontSize = titleSize;
            PageHeader.Margin = new Thickness(0, 0, 0, contentWidth < 620 ? 14 : 20);

            // --- Vertical constraint: cap PageHost content height so nothing is cut off ---
            // Main page (Dashboard) must NOT scroll — everything fits in window.
            if (_currentPage != "Главная" && PageHost.Content is FrameworkElement fe)
            {
                var maxContentHeight = contentHeight - 10;
                if (!fe.MaxHeight.Equals(maxContentHeight)) fe.MaxHeight = maxContentHeight;
            }

            if (_statGrid is not null)
            {
                var columns = contentWidth >= 900 ? 4 : 2;
                if (_statGrid.Columns != columns) _statGrid.Columns = columns;
                for (var index = 0; index < _statCards.Count; index++)
                {
                    var right = index % columns == columns - 1 ? 0 : 16;
                    var margin = new Thickness(0, 0, right, columns < 4 ? 16 : 0);
                    if (_statCards[index].Margin != margin) _statCards[index].Margin = margin;
                }
                _statGrid.Margin = new Thickness(0, 0, 0, columns < 4 ? 4 : 16);
            }

            if (_dashCenter is Grid centerGrid && _dashHero is UIElement heroEl && _dashRight is UIElement rightEl && _dashRecent is UIElement recentEl)
            {
                var wide = contentWidth >= 900;
                if (_dashWide != wide)
                {
                    _dashWide = wide;
                    centerGrid.Children.Clear();
                    centerGrid.ColumnDefinitions.Clear();
                    centerGrid.RowDefinitions.Clear();
                    if (wide)
                    {
                        centerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.45, GridUnitType.Star) });
                        centerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
                        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        Grid.SetColumn(heroEl, 0); Grid.SetRow(heroEl, 0); Grid.SetRowSpan(heroEl, 1);
                        Grid.SetColumn(recentEl, 0); Grid.SetRow(recentEl, 1); Grid.SetRowSpan(recentEl, 1);
                        Grid.SetColumn(rightEl, 1); Grid.SetRow(rightEl, 0); Grid.SetRowSpan(rightEl, 2);
                    }
                    else
                    {
                        centerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        centerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        Grid.SetColumn(heroEl, 0); Grid.SetRow(heroEl, 0); Grid.SetRowSpan(heroEl, 1);
                        Grid.SetColumn(rightEl, 0); Grid.SetRow(rightEl, 1); Grid.SetRowSpan(rightEl, 1);
                        Grid.SetColumn(recentEl, 0); Grid.SetRow(recentEl, 2); Grid.SetRowSpan(recentEl, 1);
                    }
                    centerGrid.Children.Add(heroEl);
                    centerGrid.Children.Add(recentEl);
                    centerGrid.Children.Add(rightEl);
                }
                if (_dashHero is Border heroBorder)
                    heroBorder.Margin = wide ? new Thickness(0, 0, 16, 16) : new Thickness(0, 0, 0, 16);
                if (_dashRight is Border rightBorder)
                    rightBorder.Margin = wide ? new Thickness(0) : new Thickness(0, 0, 0, 16);
            }

            if (_statsGrid is not null)
            {
                var statsColumns = contentWidth >= 820 ? 3 : 1;
                if (_statsGrid.Columns != statsColumns) _statsGrid.Columns = statsColumns;
            }

            // --- Responsive handling for ALL pages ---

            // History page: adjust search field and sort widths based on available space
            if (_currentPage == "История диктовок" && PageHost.Content is StackPanel historyStack)
            {
                foreach (var child in historyStack.Children)
                {
                    if (child is not DockPanel historyBar) continue;
                    var targetSearchMin = contentWidth < 700 ? 160 : contentWidth < 900 ? 200 : 220;
                    var targetSortMin = contentWidth < 700 ? 120 : contentWidth < 900 ? 140 : 160;
                    foreach (var tb in FindVisualChildren<TextBox>(historyBar))
                    {
                        if (!tb.MinWidth.Equals(targetSearchMin)) tb.MinWidth = targetSearchMin;
                    }
                    foreach (var cb in FindVisualChildren<System.Windows.Controls.ComboBox>(historyBar))
                    {
                        if (!cb.MinWidth.Equals(targetSortMin)) cb.MinWidth = targetSortMin;
                    }
                }
            }

            // Dictionary page: ensure input stretches on narrow screens
            if (_currentPage == "Словарь" && PageHost.Content is StackPanel dictStack)
            {
                foreach (var child in dictStack.Children)
                {
                    if (child is Border card && card.Child is StackPanel cardStack)
                    {
                        foreach (var cardChild in cardStack.Children)
                        {
                            if (cardChild is Grid inputRow && inputRow.Children.Count >= 2 && inputRow.Children[0] is TextBox input && inputRow.Children[1] is Button addBtn)
                            {
                                var stacked = contentWidth < 560;
                                Grid.SetColumn(input, 0); Grid.SetRow(input, 0);
                                Grid.SetColumnSpan(input, stacked ? 2 : 1);
                                Grid.SetColumn(addBtn, stacked ? 0 : 1); Grid.SetRow(addBtn, stacked ? 1 : 0);
                                Grid.SetColumnSpan(addBtn, stacked ? 2 : 1);
                                addBtn.Margin = stacked ? new Thickness(0, 8, 0, 0) : new Thickness(8, 0, 0, 0);
                                addBtn.HorizontalAlignment = stacked ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
                            }
                        }
                    }
                }
            }

            // Settings page: ensure combo boxes stretch on narrow screens
            if (_currentPage == "Настройки" && PageHost.Content is ScrollViewer settingsScroll)
            {
                if (settingsScroll.Content is StackPanel settingsPanel)
                {
                    foreach (var combo in FindVisualChildren<System.Windows.Controls.ComboBox>(settingsPanel))
                    {
                        if (combo.MinWidth < 120 && contentWidth < 700)
                        {
                            if (!combo.MinWidth.Equals(120)) combo.MinWidth = 120;
                        }
                    }
                }
                PageHost.InvalidateMeasure();
            }

            // Studio switches between side-by-side and stacked compositions only when crossing the breakpoint.
            if (_currentPage == "Голосовая студия" && PageHost.Content is not null)
            {
                var wantStacked = contentWidth < 900;
                if (wantStacked != _studioStackedLayout)
                {
                    _studioStackedLayout = wantStacked;
                    if (IsLoaded) ShowStudio();
                }
            }

            // Keep editor and settings content stretched to the available width on resize.
            if (_currentPage == "Текстовый редактор" && PageHost.Content is Grid editorGrid && _editor is not null)
            {
                _editor.HorizontalAlignment = HorizontalAlignment.Stretch;
                // Ensure editor host grid stretches too
                if (editorGrid.RowDefinitions.Count > 1)
                {
                    editorGrid.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
            }
        }
        finally
        {
            _inResponsiveLayout = false;
        }
    }

    private void SwitchUiLanguage(string language)
    {
        language = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
        if (language == _language) return;
        _language = language;
        Loc.SetLanguage(language);
        Loc.ApplyCulture();
        SaveSettings();
        Loc.Apply(this);
        if (_sidebarTier >= 0) ApplySidebarTier(_sidebarTier);
        RefreshMicrophoneStatus();

        RebuildTrayMenu();
        _floatingWindow?.ApplyLanguage();
        UpdateStudioState();
        _sidebarTier = -1;
        ApplyResponsiveLayout();
        Navigate(_currentPage);
    }

    private string SpeechAppDescription() => Loc.F("Активная модель: {0} — {1}", _activeSpeech.EngineName, _activeSpeech.ModelDisplayName);

    private void SetTranscriptText(string text)
    {
        _currentTranscript = text;
        if (_editor is not null) _editor.Text = text;
        if (_liveTranscript is not null) _liveTranscript.Text = text;
        _floatingWindow?.SetTranscript(text);
    }
}

public sealed class DictationSession
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public int DurationSeconds { get; set; }
    public string OriginalText { get; set; } = "";
    public string EditedText { get; set; } = "";
    public string? AudioPath { get; set; }
    public string Engine { get; set; } = "";
    public int SampleRate { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<TranscriptSegment> Segments { get; set; } = [];
    public RecognitionStatus? RecognitionStatus { get; set; }
    public List<RecognitionInterval> RecognitionFailures { get; set; } = [];
}

public sealed class TranscriptSegment
{
    public double StartSeconds { get; set; }
    public double EndSeconds { get; set; }
    public string Text { get; set; } = "";
}

public sealed class StudioSettings
{
    public bool FloatingTopmost { get; set; } = true;
    public double? FloatingLeft { get; set; }
    public double? FloatingTop { get; set; }
    public bool CloseToTray { get; set; }
    public bool AutoInsert { get; set; }
    public bool DarkTheme { get; set; }
    public int MicrophoneIndex { get; set; }
    public bool AutoPlayLatest { get; set; }
    public bool NormalizePunctuation { get; set; } = true;
    public bool RemoveFillers { get; set; }
    public int SampleRate { get; set; } = 16000;
    public int Channels { get; set; } = 1;
    public string Language { get; set; } = "ru";
    public string SpeechLanguage { get; set; } = "ru";
    public string? ModelDirectory { get; set; }
    public List<string> TextTemplates { get; set; } = [];

    // Горячие клавиши (хранятся как комбинация: модификаторы + виртуальный код клавиши)
    public int RecordHotkeyModifiers { get; set; } = 6;   // Ctrl+Shift
    public int RecordHotkeyKey { get; set; } = 0x20;      // VK_SPACE
    public int HotkeyRecordModifiers { get; set; } = 6;   // Ctrl+Shift
    public int HotkeyRecordKey { get; set; } = 0x20;      // VK_SPACE
    public int FinishHotkeyModifiers { get; set; } = 6;   // Ctrl+Shift
    public int FinishHotkeyKey { get; set; } = 0x0D;      // VK_ENTER
    public int FinishHotkeyAltModifiers { get; set; } = 0x0003; // Ctrl+Alt
    public int FloatingHotkeyModifiers { get; set; } = 6; // Ctrl+Shift
    public int FloatingHotkeyKey { get; set; } = 0x78;    // VK_F9
}
