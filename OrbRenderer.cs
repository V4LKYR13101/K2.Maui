using SkiaSharp;

namespace K2;

/// <summary>Thread-safe shared state for the orb display.</summary>
public sealed class OrbState
{
    public const string Listening = "listening";
    public const string SpeakingIn = "speaking_in";
    public const string Processing = "processing";
    public const string SpeakingOut = "speaking_out";
    public const string TextIdle = "text_idle";
    public const string TextThinking = "text_thinking";
    public const string TextSpeaking = "text_speaking";

    private readonly object _lock = new();
    private string _phase = TextIdle;
    private double _energy;
    private double _smoothEnergy;
    private string _statusText = "";
    private string _transcript = "";
    private string _response = "";
    private readonly DateTime _startTime = DateTime.UtcNow;
    private readonly List<(string Role, string Text, string Style)> _messages = new();
    private long _messageVersion;

    public void SetPhase(string phase, string status = "")
    {
        lock (_lock) { _phase = phase; if (!string.IsNullOrEmpty(status)) _statusText = status; }
    }

    public void SetEnergy(double energy)
    {
        lock (_lock)
        {
            _energy = Math.Clamp(energy, 0, 1);
            // Smooth energy for fluid animation (attack fast, decay slow)
            double target = _energy;
            if (target > _smoothEnergy)
                _smoothEnergy += (target - _smoothEnergy) * 0.3; // fast attack
            else
                _smoothEnergy += (target - _smoothEnergy) * 0.08; // slow decay
        }
    }

    public void SetTranscript(string text) { lock (_lock) { _transcript = text; } }
    public void SetResponse(string text) { lock (_lock) { _response = text.Length > 200 ? text[..200] + "..." : text; } }

    public void AddMessage(string role, string text, string style = "white")
    {
        lock (_lock)
        {
            _messages.Add((role, text, style));
            _messageVersion++;
            if (_messages.Count > 100) _messages.RemoveAt(0);
        }
    }

    public void ClearMessages()
    {
        lock (_lock)
        {
            _messages.Clear();
            _messageVersion++;
        }
    }

    public OrbSnapshot Snapshot()
    {
        lock (_lock)
        {
            return new OrbSnapshot
            {
                Phase = _phase,
                Energy = _energy,
                SmoothEnergy = _smoothEnergy,
                StatusText = _statusText,
                Transcript = _transcript,
                Response = _response,
                Elapsed = (DateTime.UtcNow - _startTime).TotalSeconds,
                Messages = _messages.ToList(),
                MessageVersion = _messageVersion,
            };
        }
    }
}

public sealed class OrbSnapshot
{
    public string Phase { get; init; } = OrbState.TextIdle;
    public double Energy { get; init; }
    public double SmoothEnergy { get; init; }
    public string StatusText { get; init; } = "";
    public string Transcript { get; init; } = "";
    public string Response { get; init; } = "";
    public double Elapsed { get; init; }
    public List<(string Role, string Text, string Style)> Messages { get; init; } = new();
    public long MessageVersion { get; init; }
}

/// <summary>Renders the animated orb on an SKCanvas with audio-reactive pulsation.</summary>
public static class OrbRenderer
{
    // Purple-themed color palette
    private static SKColor Clr(string name) => name switch
    {
        "lime" => new SKColor(0x7C, 0x4D, 0xFF),      // primary purple
        "green" => new SKColor(0x4A, 0x14, 0x8C),      // deep purple
        "aqua" => new SKColor(0xCE, 0x93, 0xD8),       // lavender
        "teal" => new SKColor(0x7B, 0x6B, 0x8A),       // muted purple
        "blue" => new SKColor(0x31, 0x1B, 0x92),        // indigo purple
        "yellow" => new SKColor(0xFF, 0xD7, 0x40),      // amber (warning)
        "olive" => new SKColor(0x80, 0x60, 0x00),       // dark amber
        "red" => new SKColor(0xFF, 0x52, 0x52),         // error red
        "white" => new SKColor(0xFF, 0xFF, 0xFF),
        _ => new SKColor(0xB3, 0x88, 0xFF),             // light purple
    };

    public static void DrawOrb(SKCanvas canvas, float width, float height, OrbSnapshot snap)
    {
        string phase = snap.Phase;
        double energy = snap.SmoothEnergy;
        double rawEnergy = snap.Energy;
        double elapsed = snap.Elapsed;

        double pulse = (Math.Sin(elapsed * 2.5) + 1.0) / 2.0;
        double fastPulse = (Math.Sin(elapsed * 5.0) + 1.0) / 2.0;
        float maxR = Math.Max(20f, Math.Min(width, height) / 2.3f);

        double radius, pmod;
        int glowLayers;

        if (phase == OrbState.SpeakingIn)
        {
            // Incoming audio — orb reacts to user's voice energy
            radius = maxR * (0.4 + 0.55 * energy);
            pmod = 0.15 + energy * 0.3;
            glowLayers = 3;
        }
        else if (phase == OrbState.SpeakingOut)
        {
            // Speaking — rhythmic pulsation
            radius = maxR * (0.55 + 0.35 * pulse + 0.1 * energy);
            pmod = 0.25 + energy * 0.15;
            glowLayers = 3;
        }
        else if (phase is OrbState.Processing or OrbState.TextThinking)
        {
            // Thinking — gentle breathing with spinning feel
            double think = (Math.Sin(elapsed * 3.5) + 1.0) / 2.0;
            radius = maxR * (0.3 + 0.15 * think);
            pmod = 0.12;
            glowLayers = 2;
        }
        else if (phase == OrbState.TextSpeaking)
        {
            radius = maxR * (0.5 + 0.25 * pulse + 0.1 * energy);
            pmod = 0.2 + energy * 0.15;
            glowLayers = 3;
        }
        else if (phase == OrbState.Listening)
        {
            // Listening mode — reacts to audio energy from mic
            radius = maxR * (0.45 + 0.45 * energy + 0.1 * pulse);
            pmod = 0.2 + energy * 0.25;
            glowLayers = energy > 0.3 ? 4 : 2;
        }
        else // TextIdle
        {
            double slow = (Math.Sin(elapsed * 1.0) + 1.0) / 2.0;
            radius = maxR * (0.4 + 0.12 * slow);
            pmod = 0.08;
            glowLayers = 2;
        }

        // Phase colours
        SKColor cc, mc, ec, gc;
        if (phase == OrbState.SpeakingOut || phase == OrbState.TextSpeaking)
            (cc, mc, ec, gc) = (Clr("aqua"), Clr("teal"), Clr("teal"), Clr("blue"));
        else if (phase is OrbState.Processing or OrbState.TextThinking)
            (cc, mc, ec, gc) = (Clr("yellow"), Clr("yellow"), Clr("olive"), Clr("yellow"));
        else if (phase == OrbState.Listening || phase == OrbState.SpeakingIn)
            (cc, mc, ec, gc) = (Clr("lime"), Clr("green"), Clr("green"), Clr("blue"));
        else
            (cc, mc, ec, gc) = (Clr("lime"), Clr("green"), Clr("green"), Clr("green"));

        float cx = width / 2f;
        float cy = height / 2f;

        // Draw multiple glow layers — more layers for higher energy
        byte outerAlpha = (byte)Math.Clamp(15 + energy * 25, 10, 50);
        for (int i = glowLayers; i >= 1; i--)
        {
            float layerR = (float)(radius * (1.0 + i * 0.15));
            byte alpha = (byte)Math.Max(5, outerAlpha - i * 8);
            DrawGlowLayer(canvas, cx, cy, layerR, gc.WithAlpha(alpha), elapsed, pmod);
        }

        // Draw main orb with radial gradient
        using var paint = new SKPaint { IsAntialias = true };
        var shader = SKShader.CreateRadialGradient(
            new SKPoint(cx, cy),
            (float)radius,
            new[] { cc, mc, ec, gc.WithAlpha(60), SKColors.Transparent },
            new float[] { 0f, 0.35f, 0.6f, 0.82f, 1f },
            SKShaderTileMode.Clamp);
        paint.Shader = shader;
        canvas.DrawCircle(cx, cy, (float)radius, paint);

        // Inner bright core — glows brighter with energy
        byte coreAlpha = (byte)Math.Clamp(40 + energy * 80, 30, 120);
        using var corePaint = new SKPaint
        {
            IsAntialias = true,
            Color = cc.WithAlpha(coreAlpha),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)(radius * 0.25)),
        };
        canvas.DrawCircle(cx, cy, (float)(radius * 0.35), corePaint);

        // Animated ring ripple — energy makes it thicker and more visible
        double rippleR = radius * (0.9 + 0.15 * Math.Sin(elapsed * 3.0));
        double rippleW = Math.Sin(elapsed * 2.0 - 0.5) * pmod * radius * 0.3;
        byte ringAlpha = (byte)Math.Clamp(50 + energy * 80, 40, 140);
        using var ringPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1.5f, (float)(2.5 + rippleW + energy * 3)),
            Color = mc.WithAlpha(ringAlpha),
        };
        canvas.DrawCircle(cx, cy, (float)rippleR, ringPaint);

        // Second ripple ring for active states (audio visualization)
        if (energy > 0.15 && phase is OrbState.Listening or OrbState.SpeakingIn or OrbState.SpeakingOut)
        {
            double outerRipple = radius * (1.05 + 0.2 * Math.Sin(elapsed * 4.0 + 1.5));
            byte outerRingAlpha = (byte)Math.Clamp(energy * 60, 10, 80);
            using var outerRing = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, (float)(1.5 + energy * 2)),
                Color = ec.WithAlpha(outerRingAlpha),
            };
            canvas.DrawCircle(cx, cy, (float)outerRipple, outerRing);
        }
    }

    private static void DrawGlowLayer(SKCanvas canvas, float cx, float cy, float r, SKColor color, double elapsed, double pmod)
    {
        float wobble = (float)(Math.Sin(elapsed * 1.8) * pmod * r * 0.15);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, r * 0.35f),
            Color = color,
        };
        canvas.DrawCircle(cx, cy, r + wobble, paint);
    }
}
