using System.Configuration;
using System.Data;
using System.Windows;
using System.IO;
using Application = System.Windows.Application;

namespace VoiceDeskStudio;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private System.Threading.Mutex? _instanceMutex;
    private System.Threading.EventWaitHandle? _activationEvent;
    private RegisteredWaitHandle? _activationRegistration;
    private bool _isPrimaryInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instanceMutex = new System.Threading.Mutex(initiallyOwned: true, "Local\\VoiceDeskStudio-2", out var createdNew);
        if (!createdNew)
        {
            using var activator = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\VoiceDeskStudio-Activate", out _);
            if (e.Args.Contains("--start-recording", StringComparer.OrdinalIgnoreCase))
            {
                var dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceDesk", "Studio");
                Directory.CreateDirectory(dataDirectory);
                using var requestMutex = new System.Threading.Mutex(false, "Local\\VoiceDeskStudio-TrayStart");
                requestMutex.WaitOne();
                try { File.WriteAllText(Path.Combine(dataDirectory, "tray-start.request"), DateTime.UtcNow.ToString("O")); }
                finally { requestMutex.ReleaseMutex(); }
            }
            activator.Set();
            Shutdown();
            return;
        }
        _isPrimaryInstance = true;
        ThemeManager.Apply(false);
        var window = new MainWindow();
        MainWindow = window;
        window.ApplySavedTheme();
        _activationEvent = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\VoiceDeskStudio-Activate");
        _activationRegistration = ThreadPool.RegisterWaitForSingleObject(_activationEvent, (_, _) => Dispatcher.Invoke(() =>
        {
            var request = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceDesk", "Studio", "tray-start.request");
            using var requestMutex = new System.Threading.Mutex(false, "Local\\VoiceDeskStudio-TrayStart");
            requestMutex.WaitOne();
            var startRecording = false;
            try
            {
                startRecording = File.Exists(request);
                if (startRecording) File.Delete(request);
            }
            finally { requestMutex.ReleaseMutex(); }
            if (startRecording) window.ShowAndStartRecording();
            else window.ActivateFromAnotherInstance();
        }), null, Timeout.Infinite, executeOnlyOnce: false);
        var startMinimized = e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        window.Show();
        if (startMinimized) window.Hide();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instanceMutex?.Dispose();
        _activationRegistration?.Unregister(null);
        if (_isPrimaryInstance) _activationEvent?.Set();
        _activationEvent?.Dispose();
        base.OnExit(e);
    }
}

