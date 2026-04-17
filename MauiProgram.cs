using SkiaSharp.Views.Maui.Controls.Hosting;

namespace K2;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseSkiaSharp()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("materialdesignicons-webfont.ttf", Icons.FontFamily);
            })
            .ConfigureMauiHandlers(handlers =>
            {
#if ANDROID
                handlers.AddHandler<Entry, Microsoft.Maui.Handlers.EntryHandler>();
                Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoBorder", (handler, view) =>
                {
                    handler.PlatformView.BackgroundTintList =
                        Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
                    handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.Transparent);
                });
#endif
            });

        builder.Services.AddSingleton<K2Service>();

        // Pages — transient so each navigation creates a fresh instance
        builder.Services.AddSingleton<ChatPage>();
        builder.Services.AddTransient<ChatListPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<ProfilePage>();
        builder.Services.AddTransient<AccountSettingsPage>();
        builder.Services.AddTransient<AudioSettingsPage>();
        builder.Services.AddTransient<ChatSettingsPage>();
        builder.Services.AddTransient<ConnectionPage>();
        builder.Services.AddTransient<NameSetupPage>();

        return builder.Build();
    }
}
