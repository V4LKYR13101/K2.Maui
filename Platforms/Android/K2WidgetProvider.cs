using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.OS;
using Android.Widget;

namespace K2;

[BroadcastReceiver(Label = "K2 Chat", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/k2widget_info")]
public class K2WidgetProvider : AppWidgetProvider
{
    private const string ActionOpenChat = "com.openclaw.k2.OPEN_CHAT";
    private const string ActionVoiceChat = "com.openclaw.k2.VOICE_CHAT";

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null) return;

        foreach (int widgetId in appWidgetIds)
        {
            var views = BuildRemoteViews(context, widgetId);
            appWidgetManager.UpdateAppWidget(widgetId, views);
        }
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        base.OnReceive(context, intent);

        if (context is null || intent?.Action is null) return;

        switch (intent.Action)
        {
            case ActionOpenChat:
                LaunchApp(context, voiceMode: false);
                break;
            case ActionVoiceChat:
                LaunchApp(context, voiceMode: true);
                break;
        }
    }

    private static RemoteViews BuildRemoteViews(Context context, int widgetId)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_k2chat);

        // Tap on response / input area → open chat
        var chatIntent = new Intent(context, typeof(K2WidgetProvider));
        chatIntent.SetAction(ActionOpenChat);
        var chatPending = PendingIntent.GetBroadcast(
            context, 0, chatIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        views.SetOnClickPendingIntent(Resource.Id.widget_response, chatPending);
        views.SetOnClickPendingIntent(Resource.Id.widget_input_hint, chatPending);
        views.SetOnClickPendingIntent(Resource.Id.widget_root, chatPending);

        // Tap mic → open in voice mode
        var voiceIntent = new Intent(context, typeof(K2WidgetProvider));
        voiceIntent.SetAction(ActionVoiceChat);
        var voicePending = PendingIntent.GetBroadcast(
            context, 1, voiceIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        views.SetOnClickPendingIntent(Resource.Id.widget_mic_btn, voicePending);

        // Load cached response if any
        var prefs = context.GetSharedPreferences("k2widget", FileCreationMode.Private);
        string? lastResponse = prefs?.GetString("last_response", null);
        if (!string.IsNullOrEmpty(lastResponse))
            views.SetTextViewText(Resource.Id.widget_response, lastResponse);

        string? status = prefs?.GetString("status", "online");
        views.SetTextViewText(Resource.Id.widget_status, status);

        return views;
    }

    private static void LaunchApp(Context context, bool voiceMode)
    {
        var launchIntent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? "");
        if (launchIntent is null) return;

        launchIntent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        if (voiceMode)
            launchIntent.PutExtra("voice_mode", true);

        context.StartActivity(launchIntent);
    }

    /// <summary>
    /// Call this from the app to update the widget with the latest K2 response.
    /// </summary>
    public static void UpdateWidgetResponse(Context context, string response, string status = "online")
    {
        // Save to shared prefs for persistence
        var prefs = context.GetSharedPreferences("k2widget", FileCreationMode.Private);
        var editor = prefs?.Edit();
        editor?.PutString("last_response", response);
        editor?.PutString("status", status);
        editor?.Apply();

        // Trigger widget update
        var intent = new Intent(context, typeof(K2WidgetProvider));
        intent.SetAction(AppWidgetManager.ActionAppwidgetUpdate);

        var manager = AppWidgetManager.GetInstance(context);
        var componentName = new ComponentName(context, Java.Lang.Class.FromType(typeof(K2WidgetProvider)));
        int[]? ids = manager?.GetAppWidgetIds(componentName);

        if (ids is { Length: > 0 })
        {
            intent.PutExtra(AppWidgetManager.ExtraAppwidgetIds, ids);
            context.SendBroadcast(intent);
        }
    }
}
