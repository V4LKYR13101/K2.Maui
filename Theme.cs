namespace K2;

/// <summary>Centralized color palette — purple WhatsApp-style theme.</summary>
public static class Theme
{
    // Primary purple accents
    public static readonly Color Primary = Color.FromArgb("#7C4DFF");
    public static readonly Color PrimaryLight = Color.FromArgb("#B388FF");
    public static readonly Color PrimaryDark = Color.FromArgb("#311B92");
    public static readonly Color PrimaryDeep = Color.FromArgb("#4A148C");

    // Backgrounds — pure black to match status bar + WhatsApp dark theme
    public static readonly Color BgDark = Color.FromArgb("#000000");
    public static readonly Color BgSurface = Color.FromArgb("#111118");
    public static readonly Color BgElevated = Color.FromArgb("#1A1520");
    public static readonly Color BgInput = Color.FromArgb("#1A1520");
    public static readonly Color BgHeader = Color.FromArgb("#000000");
    public static readonly Color BgTabBar = Color.FromArgb("#000000");

    // Chat bubbles
    public static readonly Color BubbleUser = Color.FromArgb("#3D2066");
    public static readonly Color BubbleK2 = Color.FromArgb("#1E1E2E");
    public static readonly Color BubbleSystem = Color.FromArgb("#2A2530");

    // Text colors
    public static readonly Color TextPrimary = Colors.White;
    public static readonly Color TextSecondary = Color.FromArgb("#B0B0B0");
    public static readonly Color TextMuted = Color.FromArgb("#666666");
    public static readonly Color TextHint = Color.FromArgb("#555555");

    // Status / accent
    public static readonly Color AccentPurple = Color.FromArgb("#7C4DFF");
    public static readonly Color AccentLavender = Color.FromArgb("#CE93D8");
    public static readonly Color AccentLight = Color.FromArgb("#B388FF");
    public static readonly Color Warning = Color.FromArgb("#FFD740");
    public static readonly Color Error = Color.FromArgb("#FF5252");
    public static readonly Color Online = Color.FromArgb("#7C4DFF");
    public static readonly Color Offline = Color.FromArgb("#FF5252");

    // Borders & separators
    public static readonly Color Border = Color.FromArgb("#2A2530");
    public static readonly Color Separator = Color.FromArgb("#2A2530");
    public static readonly Color DividerLight = Color.FromArgb("#3D3447");

    // Ticks & read receipts
    public static readonly Color TickDefault = Color.FromArgb("#666666");
    public static readonly Color TickRead = Color.FromArgb("#7C4DFF");

    // Settings
    public static readonly Color SettingsIcon = Color.FromArgb("#B388FF");
    public static readonly Color SettingsItemBg = Color.FromArgb("#1F1B24");

    // Quick reply chips
    public static readonly Color ChipBg = Color.FromArgb("#1F1B2E");
    public static readonly Color ChipBorder = Color.FromArgb("#3D2066");
    public static readonly Color ChipText = Color.FromArgb("#B388FF");

    /// <summary>Map style names used in OrbState messages to theme colors.</summary>
    public static Color StyleColor(string style) => style switch
    {
        "green" or "lime" => Primary,
        "dim green" => PrimaryDark,
        "aqua" => AccentLavender,
        "dim aqua" => Color.FromArgb("#7B6B8A"),
        "white" => TextPrimary,
        "dim white" => TextSecondary,
        "yellow" => Warning,
        "dim yellow" => Color.FromArgb("#998000"),
        "red" => Error,
        _ => TextSecondary,
    };
}
