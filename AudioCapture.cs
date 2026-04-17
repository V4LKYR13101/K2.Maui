#if ANDROID
using Android.Content;
using Android.OS;
using Android.Speech;

namespace K2;

/// <summary>
/// Voice capture using Android SpeechRecognizer.
/// Provides STT transcription and RMS energy levels for orb visualization.
/// </summary>
public sealed class AudioCapture : Java.Lang.Object, IRecognitionListener
{
    private SpeechRecognizer? _recognizer;
    private bool _listening;
    private bool _continuous; // keep restarting after each result
    private int _consecutiveErrors;
    private const int MaxConsecutiveErrors = 3;

    public event Action<double>? OnEnergy;       // RMS energy for orb
    public event Action<string>? OnTranscript;   // Final transcription result
    public event Action<string>? OnPartial;      // Partial result text
    public event Action<string>? ErrorOccurred;  // Error message

    public bool IsListening => _listening;

    public void Start(Context context)
    {
        if (_listening) return;
        _continuous = true;
        _consecutiveErrors = 0;
        StartRecognizer(context);
    }

    public void Stop()
    {
        _continuous = false;
        _listening = false;
        try { _recognizer?.StopListening(); }
        catch { }
        try { _recognizer?.Destroy(); }
        catch { }
        _recognizer = null;
    }

    private void StartRecognizer(Context context)
    {
        if (!_continuous) return;

        _recognizer?.Destroy();
        _recognizer = SpeechRecognizer.CreateSpeechRecognizer(context);
        _recognizer!.SetRecognitionListener(this);

        var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
        intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
        intent.PutExtra(RecognizerIntent.ExtraLanguage, "en-US");
        intent.PutExtra(RecognizerIntent.ExtraPartialResults, true);
        intent.PutExtra(RecognizerIntent.ExtraMaxResults, 1);
        // Shorter silence detection for responsive feel
        intent.PutExtra(RecognizerIntent.ExtraSpeechInputCompleteSilenceLengthMillis, 1500L);
        intent.PutExtra(RecognizerIntent.ExtraSpeechInputPossiblyCompleteSilenceLengthMillis, 1000L);

        _listening = true;
        _recognizer.StartListening(intent);
    }

    private void ScheduleRestart()
    {
        if (!_continuous) return;
        var context = Android.App.Application.Context;
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_continuous) StartRecognizer(context);
        });
    }

    // --- IRecognitionListener ---

    public void OnReadyForSpeech(Bundle? @params)
    {
        _listening = true;
        _consecutiveErrors = 0; // Reset on successful start
    }

    public void OnBeginningOfSpeech()
    {
        // User started speaking
    }

    public void OnRmsChanged(float rmsdB)
    {
        // Android SpeechRecognizer provides RMS in dB (-2 to 10 typical range)
        // Normalize to 0.0-1.0 range for the orb
        double energy = Math.Clamp((rmsdB + 2) / 12.0, 0, 1);
        OnEnergy?.Invoke(energy);
    }

    public void OnBufferReceived(byte[]? buffer) { }

    public void OnEndOfSpeech()
    {
        OnEnergy?.Invoke(0);
    }

    public void OnResults(Bundle? results)
    {
        _listening = false;
        _consecutiveErrors = 0;
        var matches = results?.GetStringArrayList(SpeechRecognizer.ResultsRecognition);
        if (matches != null && matches.Count > 0)
        {
            string text = matches[0] ?? "";
            if (!string.IsNullOrWhiteSpace(text))
                OnTranscript?.Invoke(text);
        }

        ScheduleRestart();
    }

    public void OnPartialResults(Bundle? partialResults)
    {
        var matches = partialResults?.GetStringArrayList(SpeechRecognizer.ResultsRecognition);
        if (matches != null && matches.Count > 0)
        {
            string text = matches[0] ?? "";
            if (!string.IsNullOrWhiteSpace(text))
                OnPartial?.Invoke(text);
        }
    }

    public void OnEvent(int eventType, Bundle? @params) { }

    public void OnError(SpeechRecognizerError error)
    {
        _listening = false;
        OnEnergy?.Invoke(0);

        // Silently-recoverable errors — just restart without reporting or counting
        bool silent = error is SpeechRecognizerError.NoMatch
                             or SpeechRecognizerError.SpeechTimeout;

        // Immediately-fatal errors — stop and report, no retries
        bool fatal = error is SpeechRecognizerError.InsufficientPermissions
                           or SpeechRecognizerError.Client
                           or SpeechRecognizerError.ServerDisconnected
                           or (SpeechRecognizerError)9; // LanguageUnavailable (API 31+)

        // Only count non-silent errors toward the retry limit
        if (!silent) _consecutiveErrors++;

        if (fatal || _consecutiveErrors >= MaxConsecutiveErrors)
        {
            string msg = error switch
            {
                SpeechRecognizerError.Audio => "Audio recording error",
                SpeechRecognizerError.Client => "Client-side error",
                SpeechRecognizerError.InsufficientPermissions => "Mic permission denied",
                SpeechRecognizerError.RecognizerBusy => "Recognizer busy",
                SpeechRecognizerError.Server => "Speech recognition server error",
                SpeechRecognizerError.ServerDisconnected => "Speech recognition unavailable on this device",
                SpeechRecognizerError.NetworkTimeout => "Network timeout",
                SpeechRecognizerError.Network => "Network error — check connection",
                _ => $"Speech error: {error}"
            };
            ErrorOccurred?.Invoke(msg);
            _continuous = false;
            _listening = false;
            return;
        }

        if (!silent)
        {
            string msg = error switch
            {
                SpeechRecognizerError.Server => "Speech server error, retrying...",
                SpeechRecognizerError.ServerDisconnected => "Speech service reconnecting...",
                SpeechRecognizerError.Network => "Network issue, retrying...",
                SpeechRecognizerError.RecognizerBusy => "Recognizer busy, retrying...",
                _ => $"Speech error: {error}, retrying..."
            };
            ErrorOccurred?.Invoke(msg);
        }

        ScheduleRestart();
    }
}
#endif
