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
    Check(!speech.IsLoaded, "A missing model must not be marked loaded.");
}

Console.WriteLine("Speech service checks passed.");
