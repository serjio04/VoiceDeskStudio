using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SherpaOnnx;

namespace VoiceDeskStudio;

public sealed record SpeechRecognitionOutcome(string Text, IReadOnlyList<TranscriptSegment> Segments, int DurationSeconds);

/// <summary>
/// Fully offline speech-to-text based on bundled sherpa-onnx Zipformer transducer models
/// (Vosk Small Russian and Zipformer Small English). No network access and no Windows Speech language packs required.
/// </summary>
public sealed class SpeechRecognitionService : IDisposable
{
    private const int SampleRate = 16000;
    private static readonly string[] ModelFiles = ["encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt"];

    private readonly string _modelDirectory;
    private readonly object _loadLock = new();
    private readonly object _decodeLock = new();
    private OfflineRecognizer? _recognizer;
    private Task? _preloadTask;
    private bool _disposed;

    public SpeechRecognitionService(string? language = null, string? modelDirectory = null)
    {
        Language = NormalizeLanguage(language);
        (_modelDirectory, EngineName, ModelDisplayName) = Language == "en"
            ? (Path.Combine("Models", "zipformer-small-en"), "Zipformer Small English (sherpa-onnx, offline)", "Zipformer Small English (int8 ONNX)")
            : (Path.Combine("Models", "vosk-model-small-ru"), "Vosk Small Russian (sherpa-onnx, offline)", "Vosk Small Russian (Zipformer2, int8 ONNX)");
        if (!string.IsNullOrWhiteSpace(modelDirectory)) _modelDirectory = modelDirectory;
        else _modelDirectory = Path.Combine(AppContext.BaseDirectory, _modelDirectory);
    }

    public static string NormalizeLanguage(string? language) =>
        string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";

    public string Language { get; }
    public string EngineName { get; }
    public string ModelDisplayName { get; }
    public string ModelDirectory => _modelDirectory;
    public bool IsModelAvailable => ModelFiles.All(file => File.Exists(Path.Combine(_modelDirectory, file)));
    public string? LoadError { get; private set; }

    public bool IsLoaded
    {
        get { lock (_loadLock) return _recognizer is not null; }
    }

    public Task PreloadAsync()
    {
        lock (_loadLock)
        {
            return _preloadTask ??= Task.Run(() =>
            {
                // Warm up the model in the background; failures are recorded and reported when recognition is invoked.
                try { EnsureRecognizer(); }
                catch { }
            });
        }
    }

    private OfflineRecognizer EnsureRecognizer()
    {
        lock (_loadLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_recognizer is not null) return _recognizer;
            if (!IsModelAvailable)
                throw new FileNotFoundException($"Speech recognition model files are missing. Expected files: {string.Join(", ", ModelFiles)} in {_modelDirectory}.");

            try
            {
                var config = new OfflineRecognizerConfig();
                config.FeatConfig.SampleRate = SampleRate;
                config.FeatConfig.FeatureDim = 80;
                config.ModelConfig.Transducer.Encoder = Path.Combine(_modelDirectory, "encoder.int8.onnx");
                config.ModelConfig.Transducer.Decoder = Path.Combine(_modelDirectory, "decoder.int8.onnx");
                config.ModelConfig.Transducer.Joiner = Path.Combine(_modelDirectory, "joiner.int8.onnx");
                config.ModelConfig.Tokens = Path.Combine(_modelDirectory, "tokens.txt");
                config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
                config.ModelConfig.Provider = "cpu";
                config.ModelConfig.Debug = 0;
                config.DecodingMethod = "greedy_search";
                _recognizer = new OfflineRecognizer(config);
                LoadError = null;
                return _recognizer;
            }
            catch (Exception exception)
            {
                LoadError = exception.Message;
                throw new InvalidOperationException($"Could not load the speech recognition model: {exception.Message}", exception);
            }
        }
    }

    public SpeechRecognitionOutcome Transcribe(string wavPath)
    {
        if (!File.Exists(wavPath)) throw new FileNotFoundException("The recording audio file was not found.", wavPath);
        var samples = ReadMono16k(wavPath);
        if (samples.Length == 0)
            return new SpeechRecognitionOutcome("", [], 1);
        var duration = samples.Length / (double)SampleRate;
        string text;
        lock (_decodeLock)
        {
            var recognizer = EnsureRecognizer();
            using var stream = recognizer.CreateStream();
            if (samples.Length > 0) stream.AcceptWaveform(SampleRate, samples);
            recognizer.Decode(stream);
            text = (stream.Result.Text ?? "").Trim();
        }

        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        // The English Zipformer model emits upper-case text; normalise it so sentence casing can be applied later.
        if (Language == "en") text = text.ToLowerInvariant();
        var seconds = Math.Max(1, (int)Math.Round(duration));
        IReadOnlyList<TranscriptSegment> segments = string.IsNullOrWhiteSpace(text)
            ? []
            : [new TranscriptSegment { StartSeconds = 0, EndSeconds = duration, Text = text }];
        return new SpeechRecognitionOutcome(text, segments, seconds);
    }

    private static float[] ReadMono16k(string wavPath)
    {
        using var reader = new WaveFileReader(wavPath);
        ISampleProvider provider = reader.ToSampleProvider();
        if (provider.WaveFormat.Channels == 2)
            provider = new StereoToMonoSampleProvider(provider) { LeftVolume = 0.5f, RightVolume = 0.5f };
        if (provider.WaveFormat.SampleRate != SampleRate)
            provider = new WdlResamplingSampleProvider(provider, SampleRate);

        var samples = new List<float>(Math.Max(1024, (int)(reader.TotalTime.TotalSeconds * SampleRate)));
        var buffer = new float[SampleRate];
        int read;
        while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var index = 0; index < read; index++) samples.Add(buffer[index]);
        }
        return samples.ToArray();
    }

    public void Dispose()
    {
        // A decode may still be using the native recognizer when the window closes.
        lock (_decodeLock)
        lock (_loadLock)
        {
            if (_disposed) return;
            _disposed = true;
            _recognizer?.Dispose();
            _recognizer = null;
        }
    }
}
