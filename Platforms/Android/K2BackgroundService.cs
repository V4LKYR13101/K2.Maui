using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.App;

namespace K2;

/// <summary>
/// Android foreground service that keeps the WebSocket alive and fires notifications
/// when K2 sends a new message while the app is in the background.
/// </summary>
[Service(
    Name = "com.openclaw.k2.K2BackgroundService",
    ForegroundServiceType = Android.Content.PM.ForegroundService.TypeDataSync,
    Exported = false)]
public class K2BackgroundService : Android.App.Service
{
    public const string ChannelId = "k2_messages";
    public const string PersistentChannelId = "k2_persistent";
    public const int PersistentNotificationId = 9000;
    private static int _notificationId = 9001;

    private static K2BackgroundService? _instance;
    public static bool IsRunning => _instance is not null;

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnCreate()
    {
        base.OnCreate();
        _instance = this;
        CreateNotificationChannels();
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var notification = BuildPersistentNotification("K2 is connected");
        StartForeground(PersistentNotificationId, notification,
            Android.Content.PM.ForegroundService.TypeDataSync);

        return StartCommandResult.Sticky;
    }

    public override void OnDestroy()
    {
        _instance = null;
        base.OnDestroy();
    }

    private void CreateNotificationChannels()
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;

        var manager = (NotificationManager?)GetSystemService(NotificationService);
        if (manager is null) return;

        // Persistent "connected" notification (low importance, silent)
        var persistent = new NotificationChannel(PersistentChannelId, "K2 Connection", NotificationImportance.Low)
        {
            Description = "Shows when K2 is connected in the background",
        };
        persistent.SetShowBadge(false);
        manager.CreateNotificationChannel(persistent);

        // Message notifications (high importance, sound + vibrate)
        var messages = new NotificationChannel(ChannelId, "K2 Messages", NotificationImportance.High)
        {
            Description = "New message notifications from K2",
        };
        messages.EnableVibration(true);
        messages.EnableLights(true);
        messages.LightColor = Android.Graphics.Color.ParseColor("#BB86FC").ToArgb();
        manager.CreateNotificationChannel(messages);
    }

    private Notification BuildPersistentNotification(string text)
    {
        var launchIntent = PackageManager?.GetLaunchIntentForPackage(PackageName ?? "");
        var pendingIntent = launchIntent is not null
            ? PendingIntent.GetActivity(this, 0, launchIntent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
            : null;

        return new NotificationCompat.Builder(this, PersistentChannelId)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogInfo)
            .SetContentTitle("K2")
            .SetContentText(text)
            .SetOngoing(true)
            .SetSilent(true)
            .SetContentIntent(pendingIntent)
            .Build();
    }

    /// <summary>Update the persistent notification text (e.g. "online" / "reconnecting...").</summary>
    public void UpdateStatus(string statusText)
    {
        var manager = (NotificationManager?)GetSystemService(NotificationService);
        manager?.Notify(PersistentNotificationId, BuildPersistentNotification(statusText));
    }

    /// <summary>Fire a heads-up notification for a new K2 message.</summary>
    public static void NotifyNewMessage(Context context, string message)
    {
        // Don't notify if app is in the foreground
        if (IsAppInForeground(context)) return;

        var launchIntent = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? "");
        launchIntent?.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        var pendingIntent = launchIntent is not null
            ? PendingIntent.GetActivity(context, 1, launchIntent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
            : null;

        string preview = message.Length > 200 ? message[..200] + "..." : message;
        int id = System.Threading.Interlocked.Increment(ref _notificationId);

        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(Android.Resource.Drawable.IcDialogEmail)
            .SetContentTitle("K2")
            .SetContentText(preview)
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(preview))
            .SetAutoCancel(true)
            .SetContentIntent(pendingIntent)
            .SetPriority(NotificationCompat.PriorityHigh)
            .SetDefaults(NotificationCompat.DefaultAll)
            .Build();

        var manager = NotificationManagerCompat.From(context);
        manager.Notify(id, notification);
    }

    private static bool IsAppInForeground(Context context)
    {
        var activityManager = (ActivityManager?)context.GetSystemService(ActivityService);
        if (activityManager is null) return false;

        var appProcesses = activityManager.RunningAppProcesses;
        if (appProcesses is null) return false;

        foreach (var process in appProcesses)
        {
            if (process.ProcessName == context.PackageName &&
                process.Importance == Importance.Foreground)
                return true;
        }
        return false;
    }

    /// <summary>Start the foreground service from any context.</summary>
    public static void Start(Context context)
    {
        if (IsRunning) return;
        var intent = new Intent(context, typeof(K2BackgroundService));
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            context.StartForegroundService(intent);
        else
            context.StartService(intent);
    }

    /// <summary>Stop the foreground service.</summary>
    public static void Stop(Context context)
    {
        if (!IsRunning) return;
        context.StopService(new Intent(context, typeof(K2BackgroundService)));
    }
}
