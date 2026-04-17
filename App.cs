using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace K2;

public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly K2Service _svc;

    public App(K2Service svc)
    {
        _svc = svc;

        // Fix soft keyboard pushing header off screen on Android
        Current?.On<Microsoft.Maui.Controls.PlatformConfiguration.Android>().UseWindowSoftInputModeAdjust(WindowSoftInputModeAdjust.Resize);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        Config.LoadSettings();

        if (Config.IsNameSetupComplete)
        {
            // Show animated splash, then transition to main app
            return new Window(new SplashPage());
        }
        else
        {
            return new Window(new NameSetupPage());
        }
    }

    /// <summary>Called by SplashPage when animation completes — switch to main app shell.</summary>
    public void FinishSplash()
    {
        if (Windows.Count > 0)
        {
            Windows[0].Page = new AppShell(_svc);
        }
    }

    /// <summary>Called after name setup completes — switch to main app shell.</summary>
    public void GoToMainApp()
    {
        if (Windows.Count > 0)
        {
            Windows[0].Page = new AppShell(_svc);
        }
    }
}
