namespace K2;

/// <summary>App shell — single Chats page with settings accessed via overflow menu (WhatsApp-style).</summary>
public class AppShell : Shell
{
    public AppShell(K2Service svc)
    {
        BackgroundColor = Theme.BgDark;
        FlyoutBehavior = FlyoutBehavior.Disabled;

        // Hide bottom tab bar — WhatsApp uses top navigation, not bottom tabs for settings
        Shell.SetTabBarIsVisible(this, false);

        // Single content: Chat list
        var chatsContent = new ShellContent
        {
            ContentTemplate = new DataTemplate(() => new ChatListPage(svc)),
            Route = "chats",
        };

        var tabBar = new TabBar();
        tabBar.Items.Add(chatsContent);
        Items.Add(tabBar);

        // Register navigation routes for all pages
        Routing.RegisterRoute(nameof(ChatPage), typeof(ChatPage));
        Routing.RegisterRoute(nameof(SettingsPage), typeof(SettingsPage));
        Routing.RegisterRoute(nameof(ProfilePage), typeof(ProfilePage));
        Routing.RegisterRoute(nameof(AccountSettingsPage), typeof(AccountSettingsPage));
        Routing.RegisterRoute(nameof(AudioSettingsPage), typeof(AudioSettingsPage));
        Routing.RegisterRoute(nameof(ChatSettingsPage), typeof(ChatSettingsPage));
        Routing.RegisterRoute(nameof(ConnectionPage), typeof(ConnectionPage));
    }
}
