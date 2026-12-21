using System.IO;
using VoiceDeskStudio;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

Check(SpeechRecognitionService.NormalizeLanguage("EN") == "en", "English is case insensitive.");
Check(SpeechRecognitionService.NormalizeLanguage("ru") == "ru", "Russian is supported.");
Check(SpeechRecognitionService.NormalizeLanguage(null) == "ru", "Missing language defaults to Russian.");
Check(SpeechRecognitionService.NormalizeLanguage("unknown") == "ru", "Unknown language defaults to Russian.");

var missingDirectory = Path.Combine(Path.GetTempPath(), "VoiceDeskTests-" + Guid.NewGuid().ToString("N"));
using (var speech = new SpeechRecognitionService("en", missingDirectory))
{
    Check(speech.Language == "en", "Requested language is preserved.");
    Check(speech.ModelDirectory == missingDirectory, "Custom model directory is preserved.");
    Check(!speech.IsModelAvailable, "Missing model files are reported.");
    await speech.PreloadAsync();
    Check(speech.IsLoaded ? speech.IsModelAvailable : speech.LoadError is not null,
        "Preloading should load a bundled fallback or report an error.");
}

Console.WriteLine("Speech service checks passed.");

Check(TranscriptProcessor.Apply("привет, мир", ["привет => здравствуйте"], false, true) == "Здравствуйте, мир", "Russian phrase replacement.");
Check(TranscriptProcessor.Apply("foobar foo foo_bar", ["foo => $1"], false, true) == "Foobar $1 foo_bar", "Literal replacements respect word boundaries.");
Check(TranscriptProcessor.Apply("hello мир!", ["hello мир => mixed"], false, true) == "Mixed!", "Mixed alphabet phrases.");
Check(TranscriptProcessor.Apply("один два", ["один => три", "три два => итог"], false, true) == "Итог", "Dictionary order.");
Check(TranscriptProcessor.Apply("ну привет", [], true, true) == "Привет", "Optional filler removal.");
Check(TranscriptProcessor.Apply("ну привет", [], false, true) == "Ну привет", "Filler removal can be disabled.");
using (var speech = new SpeechRecognitionService("ru"))
{
    var missing = speech.Transcribe(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav"));
    Check(missing.Status == RecognitionStatus.Error, "Missing audio is an error.");
    var wav = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
    try
    {
        using (var writer = new NAudio.Wave.WaveFileWriter(wav, new NAudio.Wave.WaveFormat(16000, 16, 1)))
            writer.Write(new byte[32000], 0, 32000);
        var cancelled = speech.Transcribe(wav, new CancellationToken(true));
        Check(cancelled.Status == RecognitionStatus.Cancelled, "Cancellation is reported.");
    }
    finally { if (File.Exists(wav)) File.Delete(wav); }
}

Console.WriteLine("Transcript and recognition outcome checks passed.");

var silencePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
try
{
    using (var writer = new NAudio.Wave.WaveFileWriter(silencePath, new NAudio.Wave.WaveFormat(16000, 16, 1)))
        writer.Write(new byte[32000], 0, 32000);
    using var speech = new SpeechRecognitionService("ru");
    var silence = speech.Transcribe(silencePath);
    Console.WriteLine($"Silence status: {silence.Status}; error: {silence.Error}; text: {silence.Text}");
    Check(silence.Status == RecognitionStatus.NoSpeech, "Silence is distinct from an engine error.");
    Check(silence.DurationSeconds == 1, "Duration is preserved.");
    Check(speech.IsLoaded && speech.FallbackReason is not null, "Bundled fallback is reported.");
}
finally { if (File.Exists(silencePath)) File.Delete(silencePath); }

var savedStatus = new DictationSession
{
    RecognitionStatus = RecognitionStatus.Partial,
    RecognitionFailures = [new RecognitionInterval(30, 60, "test")]
};
var json = System.Text.Json.JsonSerializer.Serialize(savedStatus);
var restored = System.Text.Json.JsonSerializer.Deserialize<DictationSession>(json)!;
Check(restored.RecognitionStatus == RecognitionStatus.Partial && restored.RecognitionFailures[0].StartSeconds == 30,
    "Recognition metadata survives serialization.");
Console.WriteLine("Silence and metadata checks passed.");
