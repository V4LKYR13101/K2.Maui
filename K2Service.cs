using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace K2;

/// <summary>Core app logic — mirrors Program.cs from the console version.</summary>
public sealed partial class K2Service
{
    public OrbState OrbState { get; } = new();
    public GatewayClient Client { get; } = new();
    public bool TtsEnabled { get; set; }
    public bool AutoApprove { get; set; }
    public bool ShowOutput { get; set; } = true;
    public bool IsConnected => Client.IsConnected;
    public bool VoiceMode { get; private set; }

    private TaskCompletionSource _agentDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string _lastFullResponse = "";
    private volatile bool _thinking;
    private string? _pendingCommand;
    private volatile bool _reconnecting;
    private CancellationTokenSource? _reconnectCts;

    public bool IsReconnecting => _reconnecting;

    /// <summary>Currently viewed session key — set by ChatPage so sends go to the right session.</summary>
    public string ActiveSessionKey { get; set; } = "";

    /// <summary>Get the effective session key (active or default).</summary>
    private string EffectiveSessionKey => !string.IsNullOrEmpty(ActiveSessionKey) ? ActiveSessionKey : Config.SessionKey;

#if ANDROID
    private AudioCapture? _audioCapture;
#endif

    public event Action? StateChanged;

    public void NotifyStateChanged() => StateChanged?.Invoke();

    [GeneratedRegex(@"```run\s*\n([\s\S]*?)```", RegexOptions.IgnoreCase)]
    private static partial Regex RunBlockRegex();

    [GeneratedRegex(@"https?://[^\s<>""')\]]+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRegex();

    // Allowed shell commands (first word) — safe subset for Android
    private static readonly HashSet<string> AllowedCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "ls", "cat", "head", "tail", "wc", "grep", "find", "echo", "pwd",
        "date", "whoami", "uname", "df", "du", "free", "uptime", "id",
        "which", "file", "stat", "env", "printenv", "hostname",
        "ping", "curl", "wget", "ip", "ifconfig", "nslookup",
        "ps", "top", "logcat", "getprop", "dumpsys", "pm", "am",
    };

    public K2Service()
    {
        Client.OnAgentText += (sk, _) => { };
        Client.OnAgentDone += OnAgentDone;
        Client.OnToolCall += OnToolCall;
        Client.OnLog += msg => OrbState.AddMessage("sys", msg, "dim green");
        Client.OnDisconnected += OnClientDisconnected;
    }

    private void OnClientDisconnected()
    {
        if (_reconnecting) return;
        OrbState.AddMessage("sys", "Connection lost. Reconnecting...", "yellow");
        OrbState.SetPhase(OrbState.TextIdle, "Disconnected");
        StateChanged?.Invoke();
        _ = Task.Run(() => AutoReconnectAsync());
    }

    private async Task AutoReconnectAsync()
    {
        _reconnectCts?.Cancel();
        _reconnectCts = new CancellationTokenSource();
        var ct = _reconnectCts.Token;
        _reconnecting = true;
        StateChanged?.Invoke();

        int delayMs = 2000;
        const int maxDelayMs = 30000;

        for (int attempt = 1; !ct.IsCancellationRequested; attempt++)
        {
            try
            {
                await Task.Delay(delayMs, ct);
            }
            catch (OperationCanceledException) { break; }

            OrbState.AddMessage("sys", $"Reconnect attempt {attempt}...", "dim yellow");
            StateChanged?.Invoke();

            try
            {
                await Client.DisconnectAsync();
                await Client.ConnectAsync();
                await Client.SubscribeSessionAsync(Config.SessionKey);

                _reconnecting = false;
                OrbState.AddMessage("sys", "Reconnected ✓", "green");
                OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
                StateChanged?.Invoke();
                return;
            }
            catch
            {
                delayMs = Math.Min(delayMs * 2, maxDelayMs);
            }
        }

        _reconnecting = false;
        StateChanged?.Invoke();
    }

    private void OnToolCall(string sessionKey, string toolName, string input)
    {
        // Inject a <<<TOOL:>>> marker into the session so the renderer picks it up
        var session = SessionStore.GetOrCreate(sessionKey);
        var marker = $"<<<TOOL:{toolName}>>>\n{input}\n<<</TOOL>>>";
        session.AddMessage("K2", marker, "aqua");
        SessionStore.NotifyChanged();
        StateChanged?.Invoke();
    }

    private void OnAgentDone(string sessionKey, string fullText)
    {
        _lastFullResponse = fullText;
        if (!string.IsNullOrEmpty(fullText))
        {
            OrbState.AddMessage("K2", fullText, "aqua");
            // Also add to session store
            var session = SessionStore.GetOrCreate(sessionKey);
            session.AddMessage("K2", fullText, "aqua");
            SessionStore.NotifyChanged();
        }
        OrbState.SetResponse(fullText[..Math.Min(200, fullText.Length)]);
        _agentDone.TrySetResult();

        // Check for ```run blocks
        CheckForCommand(fullText);

        // Check for URLs to offer opening
        CheckForUrls(fullText);

        // Update home screen widget with latest response
#if ANDROID
        if (Android.App.Application.Context is Android.Content.Context ctx)
        {
            K2WidgetProvider.UpdateWidgetResponse(ctx, fullText[..Math.Min(120, fullText.Length)],
                IsConnected ? "online" : "offline");

            // Fire notification if app is backgrounded
            K2BackgroundService.NotifyNewMessage(ctx, fullText);
        }
#endif

        StateChanged?.Invoke();
    }

    private void CheckForCommand(string response)
    {
        var match = RunBlockRegex().Match(response);
        if (!match.Success) return;

        string cmd = match.Groups[1].Value.Trim();
        if (string.IsNullOrEmpty(cmd)) return;

        if (AutoApprove)
        {
            _pendingCommand = null;
            _ = Task.Run(() => RunAndReportAsync(cmd));
            return;
        }

        _pendingCommand = cmd;
        OrbState.AddMessage("sys", $"⚡ K2 wants to run: {cmd}", "yellow");
        OrbState.AddMessage("sys", "Type /yes /no or /auto", "dim yellow");
        StateChanged?.Invoke();
    }

    private void CheckForUrls(string response)
    {
        var matches = UrlRegex().Matches(response);
        foreach (Match m in matches)
        {
            string url = m.Value;
            // Store for potential opening — user can tap the message or use /open
            OrbState.AddMessage("sys", $"🔗 Link: {url} — type /open to launch", "dim aqua");
        }
        if (matches.Count > 0)
        {
            _lastUrl = matches[^1].Value;
            StateChanged?.Invoke();
        }
    }

    private string? _lastUrl;

    public async Task ConnectAsync()
    {
        _reconnectCts?.Cancel();
        _reconnecting = false;
        Config.LoadSettings();
        OrbState.AddMessage("sys", "Connecting...", "dim green");
        StateChanged?.Invoke();

        try
        {
            await Client.ConnectAsync();
            await Client.SubscribeSessionAsync(Config.SessionKey);

            // Register current session in store
            var currentSession = SessionStore.GetOrCreate(Config.SessionKey, Config.AgentId);
            currentSession.IsSubscribed = true;

            // Fetch all available sessions and subscribe to them
            _ = Task.Run(async () =>
            {
                try { await FetchAndSubscribeSessionsAsync(); }
                catch (Exception ex) { OrbState.AddMessage("sys", $"Session list: {ex.Message}", "dim yellow"); StateChanged?.Invoke(); }
            });

            OrbState.AddMessage("sys", "K2 connected. Type a message below.", "green");
            OrbState.AddMessage("sys", "Commands: /voice /text /tts /speed /settings /status /auto /output /cmd", "dim green");

            // Start foreground service to keep WebSocket alive
#if ANDROID
            if (Android.App.Application.Context is Android.Content.Context ctx)
                K2BackgroundService.Start(ctx);
#endif

            // Fetch chat history for current session
            _ = Task.Run(async () =>
            {
                try
                {
                    await FetchSessionHistoryAsync(Config.SessionKey);
                }
                catch (Exception ex)
                {
                    OrbState.AddMessage("sys", $"History fetch failed: {ex.Message}", "dim yellow");
                    StateChanged?.Invoke();
                }
            });
        }
        catch (Exception e)
        {
            OrbState.AddMessage("sys", $"Connection failed: {e.Message}", "red");
        }
        StateChanged?.Invoke();
    }

    public async Task HandleInputAsync(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;

        if (line.StartsWith('/'))
        {
            await HandleCommandAsync(line);
            return;
        }

        await HandleTextAsync(line);
    }

    /// <summary>Fetch all sessions from gateway and subscribe to each.</summary>
    private async Task FetchAndSubscribeSessionsAsync()
    {
        var result = await Client.ListSessionsAsync();
        if (result == null) return;

        // Try known keys for session array
        JsonArray? sessions = null;
        foreach (var key in new[] { "sessions", "items", "data", "results" })
        {
            if (result[key] is JsonArray arr) { sessions = arr; break; }
        }
        if (sessions == null && result is JsonArray topArr)
            sessions = topArr;

        if (sessions == null || sessions.Count == 0) return;

        foreach (var s in sessions)
        {
            if (s == null) continue;
            var key = s["key"]?.GetValue<string>() ?? s["sessionKey"]?.GetValue<string>() ?? "";
            if (string.IsNullOrEmpty(key)) continue;

            var agentId = s["agentId"]?.GetValue<string>() ?? "";
            var name = s["name"]?.GetValue<string>() ?? s["displayName"]?.GetValue<string>() ?? "";

            var session = SessionStore.GetOrCreate(key, agentId, name);
            if (!session.IsSubscribed)
            {
                try
                {
                    await Client.SubscribeSessionAsync(key);
                    session.IsSubscribed = true;
                }
                catch { /* non-fatal */ }
            }
        }
        SessionStore.NotifyChanged();
        StateChanged?.Invoke();
    }

    /// <summary>Fetch history for a specific session and populate its messages.</summary>
    public async Task FetchSessionHistoryAsync(string sessionKey)
    {
        var result = await Client.FetchThreadAsync(sessionKey);
        if (result == null) return;

        JsonArray? messages = null;
        foreach (var key in new[] { "messages", "items", "transcript", "history", "data", "results", "rows" })
        {
            if (result[key] is JsonArray arr) { messages = arr; break; }
        }
        if (messages == null && result is JsonArray topArr)
            messages = topArr;

        if (messages == null || messages.Count == 0) return;

        var session = SessionStore.GetOrCreate(sessionKey);
        foreach (var msg in messages)
        {
            if (msg == null) continue;
            var role = msg["role"]?.GetValue<string>() ?? "unknown";
            var text = GatewayClient.ExtractMessageText(msg);
            if (string.IsNullOrWhiteSpace(text)) continue;

            if (role == "user")
                session.AddMessage("You", text, "dim white");
            else if (role == "assistant")
                session.AddMessage("K2", text, "dim aqua");
            else
                session.AddMessage(role, text, "dim green");
        }
        SessionStore.NotifyChanged();
        StateChanged?.Invoke();
    }

    private async Task RunServerCommandAsync(string rawCommand)
    {
        OrbState.AddMessage("sys", $"Sending: {rawCommand}", "dim yellow");
        OrbState.SetPhase(OrbState.TextThinking, "Waiting for server...");
        StateChanged?.Invoke();

        _lastFullResponse = "";
        _agentDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            await Client.SendTextAsync(rawCommand);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            cts.Token.Register(() => _agentDone.TrySetCanceled());
            await _agentDone.Task;
        }
        catch (OperationCanceledException)
        {
            OrbState.AddMessage("sys", "Server command timed out.", "red");
        }
        catch (Exception e)
        {
            OrbState.AddMessage("sys", $"Error: {e.Message}", "red");
        }
        finally
        {
            OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
            StateChanged?.Invoke();
        }
    }

    private async Task HandleTextAsync(string text)
    {
        if (_thinking) return;
        _thinking = true;
        _lastFullResponse = "";
        _agentDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        OrbState.AddMessage("You", text, "white");
        OrbState.SetPhase(OrbState.TextThinking, "Thinking...");
        StateChanged?.Invoke();

        // Add to session store using active session key
        var sessionKey = EffectiveSessionKey;
        var session = SessionStore.GetOrCreate(sessionKey, Config.AgentId);
        session.AddMessage("You", text, "white");
        SessionStore.NotifyChanged();

        try
        {
            // Only prepend system context on first message per session
            string toSend;
            if (!session.SystemContextSent)
            {
                toSend = $"{Config.SystemContext}\n\nUser: {text}";
                session.SystemContextSent = true;
            }
            else
            {
                toSend = text;
            }
            await Client.SendTextAsync(toSend, sessionKey);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            cts.Token.Register(() => _agentDone.TrySetException(new TimeoutException()));
            await _agentDone.Task;

            if (TtsEnabled && !string.IsNullOrEmpty(_lastFullResponse))
                await SpeakAsync(_lastFullResponse);
        }
        catch (TimeoutException)
        {
            OrbState.AddMessage("sys", "Timeout — no response", "red");
        }
        catch (Exception e)
        {
            OrbState.AddMessage("sys", $"Error: {e.Message}", "red");
        }
        finally
        {
            _thinking = false;
            OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
            StateChanged?.Invoke();
        }
    }

    private async Task SendFollowupAsync(string text)
    {
        _lastFullResponse = "";
        _agentDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        OrbState.SetPhase(OrbState.TextThinking, "Thinking...");
        StateChanged?.Invoke();

        try
        {
            await Client.SendTextAsync(text);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            cts.Token.Register(() => _agentDone.TrySetException(new TimeoutException()));
            await _agentDone.Task;
        }
        catch (Exception e)
        {
            OrbState.AddMessage("sys", $"Error: {e.Message}", "red");
        }
        finally
        {
            OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
            StateChanged?.Invoke();
        }
    }

    private async Task SpeakAsync(string text)
    {
        OrbState.SetPhase(OrbState.TextSpeaking, "Speaking...");
        StateChanged?.Invoke();
        try
        {
            double? speed = Config.TtsSpeed != 1.0 ? Config.TtsSpeed : null;
            var result = await Client.TalkSpeakAsync(text, speed);
            var audioB64 = result?["audioBase64"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(audioB64))
            {
                byte[] audio = Convert.FromBase64String(audioB64);
                string mime = result?["mimeType"]?.GetValue<string>() ?? "audio/mpeg";
                await PlayAudioAsync(audio, mime);
            }
        }
        catch (Exception e)
        {
            OrbState.AddMessage("sys", $"TTS error: {e.Message}", "red");
        }
        finally
        {
            OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
            StateChanged?.Invoke();
        }
    }

    private static async Task PlayAudioAsync(byte[] audioData, string mimeType)
    {
        string ext = mimeType.Contains("wav") ? ".wav" : mimeType.Contains("ogg") ? ".ogg" : ".mp3";
        string tmpPath = Path.Combine(FileSystem.CacheDirectory, $"tts_audio{ext}");
        await File.WriteAllBytesAsync(tmpPath, audioData);

#if ANDROID
        var player = new Android.Media.MediaPlayer();
        try
        {
            player.SetDataSource(tmpPath);
            player.Prepare();

            var tcs = new TaskCompletionSource();
            player.Completion += (_, _) => tcs.TrySetResult();
            player.Error += (_, _) => tcs.TrySetResult();
            player.Start();
            await tcs.Task;
        }
        finally
        {
            player.Release();
            try { File.Delete(tmpPath); } catch { }
        }
#else
        // Fallback: no playback on non-Android platforms
        await Task.CompletedTask;
#endif
    }

    // --- Voice mode ---

    public void StartVoiceMode()
    {
#if ANDROID
        if (VoiceMode) return;
        VoiceMode = true;
        TtsEnabled = true; // Voice mode implies TTS

        if (_audioCapture == null)
        {
            _audioCapture = new AudioCapture();
            _audioCapture.OnEnergy += energy => OrbState.SetEnergy(energy);
            _audioCapture.OnTranscript += transcript => _ = Task.Run(() => HandleVoiceTranscriptAsync(transcript));
            _audioCapture.OnPartial += partial => OrbState.SetTranscript(partial);
            _audioCapture.ErrorOccurred += err =>
            {
                OrbState.AddMessage("sys", err, "red");
                // If AudioCapture stopped itself (fatal/max retries), exit voice mode
                if (!_audioCapture.IsListening)
                {
                    VoiceMode = false;
                    OrbState.SetEnergy(0);
                    OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
                    OrbState.AddMessage("sys", "Voice mode stopped. Use /voice to retry.", "yellow");
                }
                StateChanged?.Invoke();
            };
        }

        OrbState.SetPhase(OrbState.Listening, "Listening...");
        OrbState.AddMessage("sys", "🎙 Voice mode ON — speak to K2", "green");
        StateChanged?.Invoke();

        var context = Android.App.Application.Context;
        MainThread.BeginInvokeOnMainThread(() => _audioCapture.Start(context));
#endif
    }

    public void StopVoiceMode()
    {
#if ANDROID
        VoiceMode = false;
        _audioCapture?.Stop();
        OrbState.SetEnergy(0);
        OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
        OrbState.AddMessage("sys", "💬 Voice mode OFF — text mode", "green");
        StateChanged?.Invoke();
#endif
    }

    private async Task HandleVoiceTranscriptAsync(string transcript)
    {
        if (_thinking || string.IsNullOrWhiteSpace(transcript)) return;
        _thinking = true;
        _lastFullResponse = "";
        _agentDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

#if ANDROID
        // Pause listening while processing
        _audioCapture?.Stop();
#endif

        OrbState.AddMessage("You", transcript, "white");
        OrbState.SetTranscript(transcript);
        OrbState.SetPhase(OrbState.Processing, "Processing...");
        StateChanged?.Invoke();

        // Add to session store using active session key
        var sessionKey = EffectiveSessionKey;
        var session = SessionStore.GetOrCreate(sessionKey, Config.AgentId);
        session.AddMessage("You", transcript, "white");
        SessionStore.NotifyChanged();

        try
        {
            // Only prepend system context on first message per session
            string toSend;
            if (!session.SystemContextSent)
            {
                toSend = $"{Config.SystemContext}\n\nUser: {transcript}";
                session.SystemContextSent = true;
            }
            else
            {
                toSend = transcript;
            }
            await Client.SendTextAsync(toSend, sessionKey);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            cts.Token.Register(() => _agentDone.TrySetException(new TimeoutException()));
            await _agentDone.Task;

            // Speak the response
            if (!string.IsNullOrEmpty(_lastFullResponse))
                await SpeakAsync(_lastFullResponse);
        }
        catch (TimeoutException)
        {
            OrbState.AddMessage("sys", "Timeout — no response", "red");
        }
        catch (Exception e)
        {
            OrbState.AddMessage("sys", $"Error: {e.Message}", "red");
        }
        finally
        {
            _thinking = false;
            if (VoiceMode)
            {
                // Resume listening
                OrbState.SetPhase(OrbState.Listening, "Listening...");
                StateChanged?.Invoke();
#if ANDROID
                var context = Android.App.Application.Context;
                MainThread.BeginInvokeOnMainThread(() => _audioCapture?.Start(context));
#endif
            }
            else
            {
                OrbState.SetPhase(OrbState.TextIdle, "Text Mode");
                StateChanged?.Invoke();
            }
        }
    }

    // --- Shell execution ---

    private string ExecuteShellCommand(string cmd)
    {
        // Validate the first word is in the allow-list
        string firstWord = cmd.Split(' ', 2)[0];
        if (!AllowedCommands.Contains(firstWord))
            return $"Blocked: '{firstWord}' is not in the allowed command list.";

        OrbState.AddMessage("sys", $"▶ Running: {cmd}", "yellow");
        StateChanged?.Invoke();

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/system/bin/sh",
                Arguments = $"-c \"{cmd.Replace("\"", "\\\"")}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var proc = Process.Start(psi);
            if (proc == null) return "Failed to start shell process.";

            proc.WaitForExit(30_000);
            string stdout = proc.StandardOutput.ReadToEnd().Trim();
            string stderr = proc.StandardError.ReadToEnd().Trim();

            if (ShowOutput)
            {
                if (!string.IsNullOrEmpty(stdout))
                    foreach (var line in stdout.Split('\n').Take(15))
                        OrbState.AddMessage("out", line, "dim white");
                if (!string.IsNullOrEmpty(stderr))
                    foreach (var line in stderr.Split('\n').Take(5))
                        OrbState.AddMessage("err", line, "red");
                if (proc.ExitCode != 0)
                    OrbState.AddMessage("sys", $"Exit code: {proc.ExitCode}", "yellow");
            }
            StateChanged?.Invoke();

            var parts = new List<string>();
            if (!string.IsNullOrEmpty(stdout)) parts.Add(stdout);
            if (!string.IsNullOrEmpty(stderr)) parts.Add($"STDERR: {stderr}");
            if (proc.ExitCode != 0) parts.Add($"Exit code: {proc.ExitCode}");
            return parts.Count > 0 ? string.Join("\n", parts) : "(no output)";
        }
        catch (Exception e)
        {
            OrbState.AddMessage("sys", $"Exec error: {e.Message}", "red");
            StateChanged?.Invoke();
            return $"Exec error: {e.Message}";
        }
    }

    private async Task RunAndReportAsync(string cmd)
    {
        OrbState.SetPhase(OrbState.Processing, "Running command...");
        StateChanged?.Invoke();

        string output = ExecuteShellCommand(cmd);

        string followup =
            $"The command `{cmd}` was executed on this Android device.\n" +
            $"Output:\n{output}\n\n" +
            "Please give a brief, friendly summary of the result to the user. " +
            "Do NOT suggest running another command unless the user asks.";

        await SendFollowupAsync(followup);
    }

    // --- URL opening ---

    private static async Task OpenUrlAsync(string url)
    {
        try
        {
            await Browser.Default.OpenAsync(new Uri(url), BrowserLaunchMode.External);
        }
        catch (Exception e)
        {
            // Fallback — some URLs may not be handled
            System.Diagnostics.Debug.WriteLine($"OpenUrl error: {e.Message}");
        }
    }

    // --- Command handling ---

    private async Task HandleCommandAsync(string cmd)
    {
        var parts = cmd.Trim().Split(' ', 2);
        string name = parts[0].ToLowerInvariant();
        string arg = parts.Length > 1 ? parts[1].Trim() : "";

        switch (name)
        {
            case "/yes":
                if (_pendingCommand != null)
                {
                    string pc = _pendingCommand;
                    _pendingCommand = null;
                    await RunAndReportAsync(pc);
                }
                else
                    OrbState.AddMessage("sys", "No pending command.", "yellow");
                break;

            case "/no":
                if (_pendingCommand != null)
                {
                    OrbState.AddMessage("sys", "Command declined.", "dim green");
                    _pendingCommand = null;
                }
                else
                    OrbState.AddMessage("sys", "No pending command.", "yellow");
                break;

            case "/auto":
                AutoApprove = !AutoApprove;
                OrbState.AddMessage("sys", $"Auto-approve {(AutoApprove ? "ON" : "OFF")}", "green");
                break;

            case "/output":
                ShowOutput = !ShowOutput;
                OrbState.AddMessage("sys", $"Show output {(ShowOutput ? "ON" : "OFF")}", "green");
                break;

            case "/open":
                string url = string.IsNullOrEmpty(arg) ? _lastUrl ?? "" : arg;
                if (!string.IsNullOrEmpty(url))
                {
                    OrbState.AddMessage("sys", $"Opening: {url}", "dim aqua");
                    await OpenUrlAsync(url);
                }
                else
                    OrbState.AddMessage("sys", "No URL to open. Use: /open <url>", "yellow");
                break;

            case "/run":
                if (!string.IsNullOrEmpty(arg))
                    await RunAndReportAsync(arg);
                else
                    OrbState.AddMessage("sys", "Usage: /run <command>", "yellow");
                break;

            case "/tts":
                TtsEnabled = !TtsEnabled;
                OrbState.AddMessage("sys", $"TTS {(TtsEnabled ? "enabled" : "disabled")}", "green");
                break;

            case "/speed":
                if (!string.IsNullOrEmpty(arg) && double.TryParse(arg, out double speed) && speed >= 0.5 && speed <= 2.0)
                {
                    Config.TtsSpeed = speed;
                    Config.SaveSettings();
                    OrbState.AddMessage("sys", $"Speed set to {speed}", "green");
                }
                else if (string.IsNullOrEmpty(arg))
                    OrbState.AddMessage("sys", $"Current speed: {Config.TtsSpeed}", "green");
                else
                    OrbState.AddMessage("sys", "Speed must be 0.5-2.0", "red");
                break;

            case "/settings":
                if (string.IsNullOrEmpty(arg))
                {
                    OrbState.AddMessage("sys", $"Gateway: {Config.GatewayUri}", "green");
                    string masked = Config.AuthToken.Length > 12
                        ? $"{Config.AuthToken[..8]}...{Config.AuthToken[^4..]}"
                        : "***";
                    OrbState.AddMessage("sys", $"Token: {masked}", "green");
                    OrbState.AddMessage("sys", $"Agent: {Config.AgentId}", "green");
                    OrbState.AddMessage("sys", "Usage: /settings <key> <value>", "dim green");
                    OrbState.AddMessage("sys", "Keys: gateway, token, agent, speed", "dim green");
                }
                else
                {
                    var sp = arg.Split(' ', 2);
                    string skey = sp[0].ToLowerInvariant();
                    string sval = sp.Length > 1 ? sp[1].Trim() : "";
                    if (string.IsNullOrEmpty(sval))
                    {
                        OrbState.AddMessage("sys", $"Usage: /settings {skey} <value>", "yellow");
                    }
                    else if (skey == "gateway")
                    {
                        Config.GatewayUri = sval;
                        Config.SaveSettings();
                        OrbState.AddMessage("sys", $"Gateway → {sval} (reconnect to apply)", "green");
                    }
                    else if (skey == "token")
                    {
                        Config.AuthToken = sval;
                        Config.SaveSettings();
                        OrbState.AddMessage("sys", "Token updated (reconnect to apply)", "green");
                    }
                    else if (skey == "agent")
                    {
                        Config.AgentId = sval;
                        Config.SessionKey = $"agent:{sval}:main";
                        Config.SaveSettings();
                        OrbState.AddMessage("sys", $"Agent → {sval} (reconnect to apply)", "green");
                    }
                    else if (skey == "speed")
                    {
                        if (double.TryParse(sval, out double sp2) && sp2 >= 0.5 && sp2 <= 2.0)
                        {
                            Config.TtsSpeed = sp2;
                            Config.SaveSettings();
                            OrbState.AddMessage("sys", $"Speed set to {sp2}", "green");
                        }
                        else
                            OrbState.AddMessage("sys", "Speed must be 0.5-2.0", "red");
                    }
                    else
                    {
                        OrbState.AddMessage("sys", $"Unknown setting: {skey}", "yellow");
                    }
                }
                break;

            case "/status":
                OrbState.AddMessage("sys", $"Connected: {IsConnected} | TTS: {TtsEnabled} | Auto: {AutoApprove}", "green");
                break;

            case "/reconnect":
                _ = Task.Run(ConnectAsync);
                break;

            case "/voice":
                StartVoiceMode();
                break;

            case "/text":
                StopVoiceMode();
                break;

            case "/cmd":
            case "/server":
                if (!string.IsNullOrEmpty(arg))
                    await RunServerCommandAsync("/" + arg);
                else
                    OrbState.AddMessage("sys", "Usage: /cmd <command>  e.g. /cmd status", "yellow");
                break;

            default:
                // Forward unknown slash commands to the server
                await RunServerCommandAsync(cmd.Trim());
                break;
        }
        StateChanged?.Invoke();
    }
}
