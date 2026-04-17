using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace K2;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Set by widget when it requests voice mode launch.</summary>
    public static bool PendingVoiceMode { get; set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        CheckVoiceIntent(Intent);

        // Set status bar and navigation bar to pure black to match app header
        if (Window != null)
        {
            Window.SetStatusBarColor(Android.Graphics.Color.Black);
            Window.SetNavigationBarColor(Android.Graphics.Color.Black);

            // Light icons on dark status bar
            if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
            {
                Window.InsetsController?.SetSystemBarsAppearance(0,
                    (int)WindowInsetsControllerAppearance.LightStatusBars);
            }
#pragma warning disable CA1422
            else if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            {
                Window.DecorView.SystemUiVisibility = (StatusBarVisibility)
                    ((int)Window.DecorView.SystemUiVisibility & ~(int)SystemUiFlags.LightStatusBar);
            }
#pragma warning restore CA1422
        }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        CheckVoiceIntent(intent);
    }

    private static void CheckVoiceIntent(Intent? intent)
    {
        if (intent?.GetBooleanExtra("voice_mode", false) == true)
            PendingVoiceMode = true;
    }
}
