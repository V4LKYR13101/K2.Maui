namespace K2;

/// <summary>Represents a single chat session with message history.</summary>
public sealed class ChatSession
{
    public string SessionKey { get; set; } = "";
    public string AgentId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public bool IsPinned { get; set; }
    public bool IsMuted { get; set; }
    public bool IsHidden { get; set; }
    public List<(string Role, string Text, string Style)> Messages { get; } = new();
    public long MessageVersion { get; set; }
    public DateTime LastActivity { get; set; } = DateTime.Now;
    public string LastMessagePreview { get; set; } = "";
    public bool SystemContextSent { get; set; }
    public bool IsSubscribed { get; set; }

    private readonly object _lock = new();

    public void AddMessage(string role, string text, string style = "white")
    {
        lock (_lock)
        {
            Messages.Add((role, text, style));
            MessageVersion++;
            LastActivity = DateTime.Now;
            string prefix = role == "You" ? "You: " : "";
            LastMessagePreview = prefix + (text.Length > 60 ? text[..60] + "\u2026" : text);
            if (Messages.Count > 200) Messages.RemoveAt(0);
        }
    }

    public List<(string Role, string Text, string Style)> GetMessages()
    {
        lock (_lock) { return new List<(string, string, string)>(Messages); }
    }
}

/// <summary>Global store of all known chat sessions.</summary>
public static class SessionStore
{
    private static readonly object _lock = new();
    private static readonly Dictionary<string, ChatSession> _sessions = new();
    private static long _version;

    public static long Version { get { lock (_lock) return _version; } }

    public static event Action? Changed;

    public static ChatSession GetOrCreate(string sessionKey, string agentId = "", string displayName = "")
    {
        lock (_lock)
        {
            if (!_sessions.TryGetValue(sessionKey, out var session))
            {
                session = new ChatSession
                {
                    SessionKey = sessionKey,
                    AgentId = string.IsNullOrEmpty(agentId) ? ExtractAgentId(sessionKey) : agentId,
                    DisplayName = string.IsNullOrEmpty(displayName) ? ExtractDisplayName(sessionKey) : displayName,
                };
                // Restore persisted pin/mute/hidden state
                session.IsPinned = Preferences.Get($"pinned_{sessionKey}", false);
                session.IsMuted = Preferences.Get($"muted_{sessionKey}", false);
                session.IsHidden = Preferences.Get($"hidden_{sessionKey}", false);
                _sessions[sessionKey] = session;
                _version++;
            }
            return session;
        }
    }

    public static List<ChatSession> GetAll()
    {
        lock (_lock)
        {
            return _sessions.Values
                .OrderByDescending(s => s.IsPinned)
                .ThenByDescending(s => s.LastActivity)
                .ToList();
        }
    }

    public static Dictionary<string, List<ChatSession>> GetGroupedByAgent()
    {
        lock (_lock)
        {
            return _sessions.Values
                .GroupBy(s => s.AgentId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.LastActivity).ToList());
        }
    }

    public static void NotifyChanged()
    {
        _version++;
        Changed?.Invoke();
    }

    public static void TogglePin(string sessionKey)
    {
        lock (_lock)
        {
            if (_sessions.TryGetValue(sessionKey, out var s))
            {
                s.IsPinned = !s.IsPinned;
                Preferences.Set($"pinned_{sessionKey}", s.IsPinned);
                _version++;
            }
        }
        Changed?.Invoke();
    }

    public static void ToggleMute(string sessionKey)
    {
        lock (_lock)
        {
            if (_sessions.TryGetValue(sessionKey, out var s))
            {
                s.IsMuted = !s.IsMuted;
                Preferences.Set($"muted_{sessionKey}", s.IsMuted);
                _version++;
            }
        }
        Changed?.Invoke();
    }

    public static void ToggleHide(string sessionKey)
    {
        lock (_lock)
        {
            if (_sessions.TryGetValue(sessionKey, out var s))
            {
                s.IsHidden = !s.IsHidden;
                Preferences.Set($"hidden_{sessionKey}", s.IsHidden);
                // Hiding auto-mutes; unhiding does NOT auto-unmute
                if (s.IsHidden && !s.IsMuted)
                {
                    s.IsMuted = true;
                    Preferences.Set($"muted_{sessionKey}", true);
                }
                _version++;
            }
        }
        Changed?.Invoke();
    }

    /// <summary>Extract agent ID from session key format "agent:AGENTID:username".</summary>
    private static string ExtractAgentId(string sessionKey)
    {
        var parts = sessionKey.Split(':');
        return parts.Length >= 2 ? parts[1] : "unknown";
    }

    /// <summary>Generate a display name from the session key format "agent:AGENTID:username".</summary>
    private static string ExtractDisplayName(string sessionKey)
    {
        var parts = sessionKey.Split(':');
        if (parts.Length >= 3 && !string.IsNullOrEmpty(parts[2]))
        {
            // parts[2] is the username — capitalize first letter
            var name = parts[2];
            return char.ToUpper(name[0]) + name[1..];
        }
        if (parts.Length >= 2)
        {
            var agent = parts[1];
            return char.ToUpper(agent[0]) + agent[1..];
        }
        return sessionKey;
    }

    /// <summary>Get all unique agent IDs from the session store.</summary>
    public static List<string> GetDistinctAgentIds()
    {
        lock (_lock)
        {
            return _sessions.Values
                .Select(s => s.AgentId)
                .Where(a => !string.IsNullOrEmpty(a))
                .Distinct()
                .OrderBy(a => a)
                .ToList();
        }
    }
}
