using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SherpaOnnx;
using System.Text.RegularExpressions;

namespace VoiceDeskStudio;

public enum RecognitionStatus { Success, NoSpeech, Partial, Error, Cancelled }
public sealed record RecognitionInterval(double StartSeconds, double EndSeconds, string Error);
public sealed record SpeechRecognitionOutcome(string Text, IReadOnlyList<TranscriptSegment> Segments, int DurationSeconds)
{
    public RecognitionStatus Status { get; init; }
    public IReadOnlyList<RecognitionInterval> Failures { get; init; } = [];
    public string? Error { get; init; }
}

/// <summary>
/// Fully offline speech-to-text based on bundled sherpa-onnx Zipformer transducer models
/// (Vosk Russian and Zipformer English). No network access and no Windows Speech language packs required.
/// </summary>
public sealed class SpeechRecognitionService : IDisposable
{
    private const int SampleRate = 16000;
    private const int ChunkSeconds = 30;
    private const int ChunkSamples = SampleRate * ChunkSeconds;
    private const int BoundarySearchSamples = 5 * SampleRate;
    private const int QuietWindowSamples = SampleRate / 5;
    private const int BoundaryStepSamples = SampleRate / 20;
    private const float QuietPeak = 0.008f;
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
    public string? FallbackReason { get; private set; }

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
            if (_recognizer is null && _preloadTask is { IsCompleted: true }) _preloadTask = null;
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

            var preferredDirectory = ModelDirectory;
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
                    FallbackReason = candidate != preferredDirectory ? (lastException?.Message ?? "Preferred model files were unavailable.") : null;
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
    /// Transcribes a WAV file in bounded chunks, preferring a pause before each split.
    /// Segment timestamps refer to the audio ranges passed to the recognizer.
    /// </summary>
    public SpeechRecognitionOutcome Transcribe(string wavPath, CancellationToken cancellationToken = default,
        IProgress<double>? progress = null)
    {
        if (!File.Exists(wavPath))
            return new("", [], 0) { Status = RecognitionStatus.Error, Error = "Audio file not found: " + wavPath };
        var segments = new List<TranscriptSegment>();
        var failures = new List<RecognitionInterval>();
        var duration = 0d;
        try
        {
            using var reader = new WaveFileReader(wavPath);
            duration = reader.TotalTime.TotalSeconds;
            ISampleProvider provider = reader.ToSampleProvider();
            if (provider.WaveFormat.Channels == 2)
                provider = new StereoToMonoSampleProvider(provider) { LeftVolume = 0.5f, RightVolume = 0.5f };
            if (provider.WaveFormat.Channels != 1)
                throw new InvalidDataException("Only mono and stereo audio are supported.");
            if (provider.WaveFormat.SampleRate != SampleRate)
                provider = new WdlResamplingSampleProvider(provider, SampleRate);

            lock (_decodeLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var recognizer = EnsureRecognizer();
                // One sample of lookahead distinguishes a full final chunk from an internal boundary.
                var buffer = new float[ChunkSamples + 1];
                var offset = 0L;
                var buffered = 0;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    while (buffered < buffer.Length)
                    {
                        var read = provider.Read(buffer, buffered, buffer.Length - buffered);
                        if (read == 0) break;
                        buffered += read;
                    }
                    if (buffered == 0) break;
                    var length = buffered == buffer.Length ? FindChunkBoundary(buffer) : buffered;
                    var start = offset / (double)SampleRate;
                    var end = (offset + length) / (double)SampleRate;
                    try
                    {
                        if (buffer.Take(length).Any(sample => Math.Abs(sample) > 0.00001f))
                        {
                            using var stream = recognizer.CreateStream();
                            stream.AcceptWaveform(SampleRate, buffer.AsSpan(0, length).ToArray());
                            recognizer.Decode(stream);
                            var chunkText = (stream.Result.Text ?? "").Trim();
                            if (Language == "en") chunkText = chunkText.ToLowerInvariant();
                            if (chunkText.Length > 0)
                                segments.Add(new TranscriptSegment { StartSeconds = start, EndSeconds = end, Text = chunkText });
                        }
                    }
                    catch (Exception exception)
                    {
                        failures.Add(new(start, end, exception.Message));
                    }
                    offset += length;
                    buffered -= length;
                    if (buffered > 0) Array.Copy(buffer, length, buffer, 0, buffered);
                    progress?.Report(end);
                }
            }
            var text = Regex.Replace(string.Join(" ", segments.Select(segment => segment.Text)), @"\s+", " ").Trim();
            var status = failures.Count > 0
                ? (segments.Count > 0 ? RecognitionStatus.Partial : RecognitionStatus.Error)
                : (text.Length > 0 ? RecognitionStatus.Success : RecognitionStatus.NoSpeech);
            return new(text, segments, Math.Max(1, (int)Math.Round(duration)))
            {
                Status = status, Failures = failures,
                Error = status == RecognitionStatus.Error ? string.Join("; ", failures.Select(f => f.Error)) : null
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(string.Join(" ", segments.Select(s => s.Text)), segments, (int)Math.Round(duration))
                { Status = RecognitionStatus.Cancelled, Failures = failures };
        }
        catch (Exception exception)
        {
            return new("", [], (int)Math.Round(duration))
                { Status = RecognitionStatus.Error, Error = exception.Message + " [" + ModelDirectory + "]" };
        }
    }

    private static int FindChunkBoundary(float[] buffer)
    {
        var halfWindow = QuietWindowSamples / 2;
        for (var split = ChunkSamples - halfWindow; split >= ChunkSamples - BoundarySearchSamples; split -= BoundaryStepSamples)
        {
            var quiet = true;
            for (var index = split - halfWindow; index < split + halfWindow; index++)
            {
                if (Math.Abs(buffer[index]) <= QuietPeak) continue;
                quiet = false;
                break;
            }
            if (quiet) return split;
        }
        return ChunkSamples;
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
