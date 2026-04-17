using System.Text.Json;

namespace K2;

/// <summary>Configuration for the K2 OpenClaw client.</summary>
public static class Config
{
    private static string SettingsFile => Path.Combine(FileSystem.AppDataDirectory, "k2_settings.json");

    // Gateway connection
    public static string GatewayUri { get; set; } = "ws://your_host:18789";
    public static string AuthToken { get; set; } = "your_token";

    // Known gateway hosts (hardcoded defaults + user-editable)
    public static List<string> GatewayHosts { get; set; } = new()
    {
        "ws://your_host:18789",
        "ws://your_host_2:18789",
        "ws://your_host_3:18789",
    };

    // Agent / session
    public static string AgentId { get; set; } = "wabot";
    public static string SessionKey { get; set; } = "agent:wabot:solace";

    // User identity
    public static string UserDisplayName { get; set; } = "";

    // Client identity
    public const string ClientId = "cli";
    public const string ClientVersion = "2026.4.15";
    public const string ClientPlatform = "android";

    // Audio capture
    public const int SampleRate = 16000;
    public const int Channels = 1;
    public const int BlockDurationMs = 30;
    public const double SilenceTimeoutS = 1.5;
    public const double EnergyThreshold = 500;

    // Audio playback
    public const int PlaybackSampleRate = 24000;

    // TTS
    public static double TtsSpeed { get; set; } = 0.5;
    public static bool TtsEnabled { get; set; }
    public static bool DefaultVoiceMode { get; set; }

    // Chat display
    public static bool ShowSystemMessages { get; set; } = true;
    public static double FontSize { get; set; } = 14.5;

    // Device identity
    public static string DeviceKeyPath => Path.Combine(FileSystem.AppDataDirectory, "device_key.bin");
    public static string DeviceTokenPath => Path.Combine(FileSystem.AppDataDirectory, "device_token.json");

    // System prompt
    // public const string SystemContext =
    //     "[System] You are K2, a personal assistant running on the user's Android device. " +
    //     "You can execute Linux shell commands by wrapping them in ```run code blocks. " +
    //     "Available commands include: ls, cat, head, tail, grep, find, echo, pwd, date, whoami, uname, " +
    //     "df, du, ping, curl, ps, getprop, dumpsys, pm, am. " +
    //     "The user will be asked to approve commands unless auto-approve is on. " +
    //     "You can also suggest URLs which the user can open with /open. " +
    //     "Be helpful, concise, and friendly.";

    public const string SystemContext = "";

    /// <summary>Check whether the first-run name setup has been completed.</summary>
    public static bool IsNameSetupComplete =>
        Preferences.ContainsKey("user_display_name") &&
        !string.IsNullOrWhiteSpace(Preferences.Get("user_display_name", ""));

    /// <summary>Apply the display name: store in Preferences, set SessionKey, save.</summary>
    public static void SetDisplayName(string name)
    {
        UserDisplayName = name.Trim();
        Preferences.Set("user_display_name", UserDisplayName);
        var sanitized = UserDisplayName.ToLowerInvariant().Replace(" ", "");
        SessionKey = $"agent:{AgentId}:{sanitized}";
        SaveSettings();
    }

    /// <summary>Load the user display name from Preferences (call early).</summary>
    public static void LoadDisplayName()
    {
        var stored = Preferences.Get("user_display_name", "");
        if (!string.IsNullOrWhiteSpace(stored))
        {
            UserDisplayName = stored;
            var sanitized = stored.ToLowerInvariant().Replace(" ", "");
            SessionKey = $"agent:{AgentId}:{sanitized}";
        }
    }

    /// <summary>Get initials from the display name for avatar rendering.</summary>
    public static string GetInitials()
    {
        if (string.IsNullOrWhiteSpace(UserDisplayName)) return "?";
        var parts = UserDisplayName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
            return $"{char.ToUpper(parts[0][0])}{char.ToUpper(parts[1][0])}";
        return char.ToUpper(parts[0][0]).ToString();
    }

    public static void LoadSettings()
    {
        LoadDisplayName();
        if (!File.Exists(SettingsFile)) return;
        try
        {
            var json = File.ReadAllText(SettingsFile);
            var data = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
            if (data == null) return;
            if (data.TryGetValue("gateway_uri", out var gu)) GatewayUri = gu.GetString() ?? GatewayUri;
            if (data.TryGetValue("auth_token", out var at)) AuthToken = at.GetString() ?? AuthToken;
            if (data.TryGetValue("agent_id", out var ai)) AgentId = ai.GetString() ?? AgentId;
            if (data.TryGetValue("session_key", out var sk)) SessionKey = sk.GetString() ?? SessionKey;
            if (data.TryGetValue("tts_speed", out var ts)) TtsSpeed = ts.GetDouble();
            if (data.TryGetValue("tts_enabled", out var te)) TtsEnabled = te.GetBoolean();
            if (data.TryGetValue("default_voice_mode", out var dv)) DefaultVoiceMode = dv.GetBoolean();
            if (data.TryGetValue("show_system_messages", out var ssm)) ShowSystemMessages = ssm.GetBoolean();
            if (data.TryGetValue("font_size", out var fs)) FontSize = fs.GetDouble();
            if (data.TryGetValue("gateway_hosts", out var gh) && gh.ValueKind == JsonValueKind.Array)
            {
                var hosts = new List<string>();
                foreach (var h in gh.EnumerateArray())
                {
                    var host = h.GetString();
                    if (!string.IsNullOrEmpty(host)) hosts.Add(host);
                }
                if (hosts.Count > 0) GatewayHosts = hosts;
            }
        }
        catch { }

        // Re-apply display name to ensure session key is correct
        LoadDisplayName();
    }

    public static void SaveSettings()
    {
        try
        {
            var data = new Dictionary<string, object>
            {
                ["gateway_uri"] = GatewayUri,
                ["auth_token"] = AuthToken,
                ["agent_id"] = AgentId,
                ["session_key"] = SessionKey,
                ["tts_speed"] = TtsSpeed,
                ["tts_enabled"] = TtsEnabled,
                ["default_voice_mode"] = DefaultVoiceMode,
                ["show_system_messages"] = ShowSystemMessages,
                ["font_size"] = FontSize,
                ["gateway_hosts"] = GatewayHosts,
            };
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
