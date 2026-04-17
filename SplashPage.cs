using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace K2;

/// <summary>Animated SkiaSharp splash screen with expanding orb + app title.</summary>
public class SplashPage : ContentPage
{
    private readonly SKCanvasView _canvas;
    private IDispatcherTimer? _timer;
    private readonly DateTime _startTime = DateTime.UtcNow;
    private const double SplashDurationSecs = 2.5;
    private bool _navigated;

    public SplashPage()
    {
        BackgroundColor = Theme.BgDark;
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);

        _canvas = new SKCanvasView
        {
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
        };
        _canvas.PaintSurface += OnPaint;

        Content = _canvas;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(16); // ~60fps
        _timer.Tick += OnTick;
        _timer.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _timer?.Stop();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _canvas.InvalidateSurface();

        double elapsed = (DateTime.UtcNow - _startTime).TotalSeconds;
        if (elapsed >= SplashDurationSecs && !_navigated)
        {
            _navigated = true;
            _timer?.Stop();
            MainThread.BeginInvokeOnMainThread(NavigateToApp);
        }
    }

    private void NavigateToApp()
    {
        if (Application.Current is App app)
        {
            app.FinishSplash();
        }
    }

    private void OnPaint(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        var info = e.Info;
        canvas.Clear(new SKColor(0x00, 0x00, 0x00)); // pure black bg

        float w = info.Width;
        float h = info.Height;
        float cx = w / 2f;
        float cy = h / 2f;
        double elapsed = (DateTime.UtcNow - _startTime).TotalSeconds;
        double progress = Math.Clamp(elapsed / SplashDurationSecs, 0, 1);

        // Phase 1 (0–0.4): Orb materializes from center with expanding glow
        // Phase 2 (0.4–0.8): Orb pulses with energy, particles orbit
        // Phase 3 (0.8–1.0): Title fades in, orb settles

        float maxR = Math.Min(w, h) * 0.18f;

        // Orb scale-in with elastic ease
        double scaleProgress = Math.Clamp(elapsed / 0.8, 0, 1);
        double elasticT = scaleProgress < 1.0
            ? 1.0 - Math.Pow(2, -10 * scaleProgress) * Math.Cos(scaleProgress * Math.PI * 3.5)
            : 1.0;
        float orbR = maxR * (float)Math.Clamp(elasticT, 0, 1.15);

        // Background subtle radial glow
        float glowR = orbR * 4f * (float)Math.Clamp(progress * 1.5, 0, 1);
        using (var glowPaint = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateRadialGradient(
                new SKPoint(cx, cy), glowR,
                new[] { new SKColor(0x7C, 0x4D, 0xFF, 0x30), new SKColor(0x31, 0x1B, 0x92, 0x10), SKColors.Transparent },
                new float[] { 0f, 0.5f, 1f },
                SKShaderTileMode.Clamp),
        })
        {
            canvas.DrawCircle(cx, cy, glowR, glowPaint);
        }

        // Orbiting particles
        if (progress > 0.2)
        {
            int particleCount = 6;
            float particleAlpha = (float)Math.Clamp((progress - 0.2) / 0.3, 0, 1);
            for (int i = 0; i < particleCount; i++)
            {
                double angle = elapsed * (1.5 + i * 0.3) + i * (Math.PI * 2 / particleCount);
                float dist = orbR * (1.4f + 0.3f * (float)Math.Sin(elapsed * 2 + i));
                float px = cx + dist * (float)Math.Cos(angle);
                float py = cy + dist * (float)Math.Sin(angle);
                float pr = 2f + 2f * (float)Math.Sin(elapsed * 3 + i * 0.7);

                using var particlePaint = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill,
                    Color = new SKColor(0xB3, 0x88, 0xFF, (byte)(particleAlpha * 180)),
                };
                canvas.DrawCircle(px, py, pr, particlePaint);
            }
        }

        // Outer glow rings
        double pulse = (Math.Sin(elapsed * 3.0) + 1.0) / 2.0;
        for (int ring = 3; ring >= 1; ring--)
        {
            float ringR = orbR * (1.0f + ring * 0.12f + (float)pulse * 0.05f);
            byte alpha = (byte)(25 - ring * 6);
            using var ringPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2f,
                Color = new SKColor(0x7C, 0x4D, 0xFF, alpha),
            };
            canvas.DrawCircle(cx, cy, ringR, ringPaint);
        }

        // Main orb gradient fill
        if (orbR > 0)
        {
            using var orbPaint = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(
                    new SKPoint(cx - orbR * 0.2f, cy - orbR * 0.2f), orbR * 1.8f,
                    new[] {
                        new SKColor(0xB3, 0x88, 0xFF),  // light purple center
                        new SKColor(0x7C, 0x4D, 0xFF),  // primary purple
                        new SKColor(0x4A, 0x14, 0x8C),  // deep purple edge
                    },
                    new float[] { 0f, 0.5f, 1f },
                    SKShaderTileMode.Clamp),
            };
            canvas.DrawCircle(cx, cy, orbR, orbPaint);

            // Subtle highlight/reflection
            float hlR = orbR * 0.35f;
            using var hlPaint = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateRadialGradient(
                    new SKPoint(cx - orbR * 0.25f, cy - orbR * 0.3f), hlR,
                    new[] { new SKColor(0xFF, 0xFF, 0xFF, 0x30), SKColors.Transparent },
                    null,
                    SKShaderTileMode.Clamp),
            };
            canvas.DrawCircle(cx - orbR * 0.25f, cy - orbR * 0.3f, hlR, hlPaint);

            // Inner energy pulse
            double energyPulse = (Math.Sin(elapsed * 4.0) + 1.0) / 2.0;
            float innerR = orbR * (0.3f + 0.15f * (float)energyPulse);
            using var innerPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Color = new SKColor(0xCE, 0x93, 0xD8, (byte)(60 + energyPulse * 40)),
            };
            canvas.DrawCircle(cx, cy, innerR, innerPaint);
        }

        // "K2" text — fades in during phase 3
        if (progress > 0.5)
        {
            float textAlpha = (float)Math.Clamp((progress - 0.5) / 0.3, 0, 1);
            float textY = cy + maxR + 60f;

            using var titlePaint = new SKPaint
            {
                IsAntialias = true,
                TextSize = 52,
                Color = new SKColor(0xFF, 0xFF, 0xFF, (byte)(textAlpha * 255)),
                Typeface = SKTypeface.FromFamilyName("", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright),
                TextAlign = SKTextAlign.Center,
            };
            canvas.DrawText("K2", cx, textY, titlePaint);

            // Subtitle
            using var subtitlePaint = new SKPaint
            {
                IsAntialias = true,
                TextSize = 16,
                Color = new SKColor(0xB3, 0x88, 0xFF, (byte)(textAlpha * 200)),
                Typeface = SKTypeface.FromFamilyName(""),
                TextAlign = SKTextAlign.Center,
            };
            canvas.DrawText("Your AI Assistant", cx, textY + 32, subtitlePaint);
        }

        // Bottom branding — fades in late
        if (progress > 0.7)
        {
            float brandAlpha = (float)Math.Clamp((progress - 0.7) / 0.3, 0, 1);
            using var brandPaint = new SKPaint
            {
                IsAntialias = true,
                TextSize = 12,
                Color = new SKColor(0x66, 0x66, 0x66, (byte)(brandAlpha * 200)),
                TextAlign = SKTextAlign.Center,
            };
            canvas.DrawText("powered by OpenClaw", cx, h - 48, brandPaint);
        }
    }
}
