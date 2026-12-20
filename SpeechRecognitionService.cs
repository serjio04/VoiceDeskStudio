using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SherpaOnnx;
using System.Text.RegularExpressions;

namespace VoiceDeskStudio;

public sealed record SpeechRecognitionOutcome(string Text, IReadOnlyList<TranscriptSegment> Segments, int DurationSeconds);

/// <summary>
/// Fully offline speech-to-text based on bundled sherpa-onnx Zipformer transducer models
/// (Vosk Russian and Zipformer English). No network access and no Windows Speech language packs required.
/// </summary>
public sealed class SpeechRecognitionService : IDisposable
{
    private const int SampleRate = 16000;
    // Process audio in 30-second chunks to handle long recordings without memory issues
    private const int ChunkSeconds = 30;
    private const int ChunkSamples = SampleRate * ChunkSeconds;
    // Required files for sherpa-onnx transducer models (Vosk-style)
    private static readonly string[] ModelFiles = ["encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt"];

    private readonly object _loadLock = new();
    private readonly object _decodeLock = new();
    private OfflineRecognizer? _recognizer;
    private Task? _preloadTask;
    private bool _disposed;

    // Known model bundles ordered by accuracy (best first). Newer/larger models give higher accuracy.
    private static readonly (string Folder, string Engine, string DisplayName)[] RussianModels =
    [
        ("vosk-model-ru", "Vosk Russian (sherpa-onnx, offline)", "Vosk Russian (full ZIPformer, int8 ONNX)"),
        ("vosk-model-small-ru", "Vosk Small Russian (sherpa-onnx, offline)", "Vosk Small Russian (Zipformer2, int8 ONNX)"),
    ];

    private static readonly (string Folder, string Engine, string DisplayName)[] EnglishModels =
    [
        ("zipformer-large-en", "Zipformer Large English (sherpa-onnx, offline)", "Zipformer Large English (int8 ONNX)"),
        ("zipformer-medium-en", "Zipformer Medium English (sherpa-onnx, offline)", "Zipformer Medium English (int8 ONNX)"),
        ("zipformer-small-en", "Zipformer Small English (sherpa-onnx, offline)", "Zipformer Small English (int8 ONNX)"),
    ];

    public SpeechRecognitionService(string? language = null, string? modelDirectory = null)
    {
        Language = NormalizeLanguage(language);
        if (!string.IsNullOrWhiteSpace(modelDirectory))
        {
            ModelDirectory = modelDirectory;
            EngineName = Language == "en" ? "Custom English Model (sherpa-onnx, offline)" : "Custom Russian Model (sherpa-onnx, offline)";
            ModelDisplayName = EngineName;
        }
        else
        {
            var models = Language == "en" ? EnglishModels : RussianModels;
            var (folder, engine, display) = models[0];
            ModelDirectory = Path.Combine(AppContext.BaseDirectory, "Models", folder);
            EngineName = engine;
            ModelDisplayName = display;
        }
    }

    public static string NormalizeLanguage(string? language) =>
        string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";

    public string Language { get; private set; }
    public string EngineName { get; private set; }
    public string ModelDisplayName { get; private set; }
    public string ModelDirectory { get; private set; }
    public bool IsModelAvailable => ModelFiles.All(file => File.Exists(Path.Combine(ModelDirectory, file)));
    public string? LoadError { get; private set; }

    public bool IsLoaded
    {
        get { lock (_loadLock) return _recognizer is not null; }
    }

    public Task PreloadAsync()
    {
        lock (_loadLock)
        {
            // If the previous preload task faulted, discard it so we can retry.
            if (_preloadTask is { IsFaulted: true } or { IsCanceled: true })
                _preloadTask = null;

            // Only preload if not already loaded - use lazy loading
            if (_recognizer is null && _preloadTask is null)
            {
                _preloadTask = Task.Run(() =>
                {
                    try { EnsureRecognizer(); }
                    catch { }
                });
            }
            return _preloadTask ?? Task.CompletedTask;
        }
    }

    /// <summary>
    /// Switches the recognition language and reloads the appropriate model.
    /// Returns true if the language was changed and the new model loaded successfully.
    /// </summary>
    public bool SwitchLanguage(string language)
    {
        var target = NormalizeLanguage(language);
        if (target == Language && IsLoaded) return true;

        lock (_loadLock)
        {
            // Dispose current recognizer
            _recognizer?.Dispose();
            _recognizer = null;
            _preloadTask = null;

            Language = target;
            var models = Language == "en" ? EnglishModels : RussianModels;
            var (folder, engine, display) = models[0];
            ModelDirectory = Path.Combine(AppContext.BaseDirectory, "Models", folder);
            EngineName = engine;
            ModelDisplayName = display;
            LoadError = null;

            try
            {
                EnsureRecognizer();
                return true;
            }
            catch (Exception exception)
            {
                LoadError = exception.Message;
                return false;
            }
        }
    }

    /// <summary>
    /// Attempts to load a recognition model, falling back to older/smaller bundles if the preferred one is missing.
    /// Uses greedy_search decoding (beam_search not available in sherpa-onnx 2.0.4).
    /// </summary>
    private OfflineRecognizer EnsureRecognizer()
    {
        lock (_loadLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_recognizer is not null) return _recognizer;

            // Determine candidate model folders (preferred first, then fallbacks)
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(ModelDirectory) && Directory.Exists(ModelDirectory))
                candidates.Add(ModelDirectory);

            var baseDir = AppContext.BaseDirectory;
            var models = Language == "en" ? EnglishModels : RussianModels;
            foreach (var (folder, _, _) in models)
            {
                var path = Path.Combine(baseDir, "Models", folder);
                if (!candidates.Contains(path)) candidates.Add(path);
            }

            Exception? lastException = null;
            foreach (var candidate in candidates)
            {
                if (!ModelFiles.All(file => File.Exists(Path.Combine(candidate, file)))) continue;

                try
                {
                    ModelDirectory = candidate;
                    var config = new OfflineRecognizerConfig();
                    config.FeatConfig.SampleRate = SampleRate;
                    config.FeatConfig.FeatureDim = 80;
                    config.ModelConfig.Transducer.Encoder = Path.Combine(candidate, "encoder.int8.onnx");
                    config.ModelConfig.Transducer.Decoder = Path.Combine(candidate, "decoder.int8.onnx");
                    config.ModelConfig.Transducer.Joiner = Path.Combine(candidate, "joiner.int8.onnx");
                    config.ModelConfig.Tokens = Path.Combine(candidate, "tokens.txt");
                    config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount, 2, 8);
                    config.ModelConfig.Provider = "cpu";
                    config.ModelConfig.Debug = 0;
                    config.DecodingMethod = "greedy_search";
                    _recognizer = new OfflineRecognizer(config);
                    LoadError = null;
                    EngineName = Language == "en"
                        ? $"Zipformer English (sherpa-onnx, offline) [{Path.GetFileName(candidate)}]"
                        : $"Vosk Russian (sherpa-onnx, offline) [{Path.GetFileName(candidate)}]";
                    ModelDisplayName = EngineName;
                    return _recognizer;
                }
                catch (Exception exception)
                {
                    lastException = exception;
                }
            }

            LoadError = lastException?.Message ?? "No model files found.";
            throw new InvalidOperationException($"Could not load the speech recognition model: {LoadError}", lastException);
        }
    }

    /// <summary>
    /// Transcribes a WAV file. For long recordings, audio is processed in 30-second chunks
    /// to avoid memory issues and sherpa-onnx length limits. Each chunk produces its own segment
    /// with accurate start/end timestamps.
    /// </summary>
    public SpeechRecognitionOutcome Transcribe(string wavPath)
    {
        if (!File.Exists(wavPath)) throw new FileNotFoundException("The recording audio file was not found.", wavPath);
        try
        {
            var samples = ReadMono16k(wavPath);
            if (samples.Length == 0)
                return new SpeechRecognitionOutcome("", [], 1);
            var duration = samples.Length / (double)SampleRate;
            string text;
            var segments = new List<TranscriptSegment>();
            lock (_decodeLock)
            {
                var recognizer = EnsureRecognizer();
                // Process in chunks for long recordings
                var totalSamples = samples.Length;
                var chunkCount = (int)Math.Ceiling((double)totalSamples / ChunkSamples);
                var allText = new List<string>();
                for (var chunkIndex = 0; chunkIndex < chunkCount; chunkIndex++)
                {
                    var offset = chunkIndex * ChunkSamples;
                    var length = Math.Min(ChunkSamples, totalSamples - offset);
                    if (length <= 0) continue;
                    using var stream = recognizer.CreateStream();
                    var chunkSamples = new float[length];
                    Array.Copy(samples, offset, chunkSamples, 0, length);
                    stream.AcceptWaveform(SampleRate, chunkSamples);
                    try
                    {
                        recognizer.Decode(stream);
                        var chunkText = (stream.Result.Text ?? "").Trim();
                        if (!string.IsNullOrWhiteSpace(chunkText))
                        {
                            allText.Add(chunkText);
                            var startSeconds = offset / (double)SampleRate;
                            var endSeconds = (offset + length) / (double)SampleRate;
                            segments.Add(new TranscriptSegment
                            {
                                StartSeconds = startSeconds,
                                EndSeconds = endSeconds,
                                Text = chunkText
                            });
                        }
                    }
                    catch (Exception decodeException)
                    {
                        // One chunk failed to decode; skip it and continue with the rest.
                        // sherpa-onnx may throw on silence, noise, or unsupported audio segments.
                        System.Diagnostics.Debug.WriteLine($"Speech recognition chunk {chunkIndex} failed: {decodeException.Message}");
                    }
                }
                text = string.Join(" ", allText);
            }

            text = Regex.Replace(text, @"\s+", " ").Trim();
            // The English Zipformer model emits upper-case text; normalise it so sentence casing can be applied later.
            if (Language == "en") text = text.ToLowerInvariant();
            var seconds = Math.Max(1, (int)Math.Round(duration));
            return new SpeechRecognitionOutcome(text, segments, seconds);
        }
        catch (Exception ex)
        {
            // Any failure (model load, audio read, etc.) returns empty result instead of crashing.
            System.Diagnostics.Debug.WriteLine($"Speech recognition failed: {ex.Message}");
            return new SpeechRecognitionOutcome("", [], 1);
        }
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
