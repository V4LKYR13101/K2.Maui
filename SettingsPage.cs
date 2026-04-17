namespace K2;

/// <summary>WhatsApp-style settings hub page.</summary>
public class SettingsPage : ContentPage
{
    private readonly K2Service _svc;
    private readonly Label _profileName;
    private readonly Label _profileSession;
    private readonly BoxView _avatarCircle;
    private readonly Label _avatarInitials;

    public SettingsPage(K2Service svc)
    {
        _svc = svc;
        BackgroundColor = Theme.BgDark;
        Shell.SetNavBarIsVisible(this, false);

        // ──── HEADER ────
        var backButton = new Label
        {
            Text = Icons.ArrowLeft,
            FontFamily = Icons.FontFamily,
            FontSize = 24,
            TextColor = Colors.White,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            WidthRequest = 40,
        };
        var backTap = new TapGestureRecognizer();
        backTap.Tapped += async (_, _) => await Shell.Current.GoToAsync("..");
        backButton.GestureRecognizers.Add(backTap);

        var headerTitle = new Label
        {
            Text = "Settings",
            TextColor = Colors.White,
            FontSize = 22,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
        };

        var searchButton = new Label
        {
            Text = Icons.Magnify,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            TextColor = Colors.White,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            WidthRequest = 40,
        };

        var headerGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            Padding = new Thickness(8, 12, 8, 8),
            BackgroundColor = Theme.BgHeader,
        };
        headerGrid.Add(backButton, 0, 0);
        headerGrid.Add(headerTitle, 1, 0);
        headerGrid.Add(searchButton, 2, 0);

        // ──── PROFILE SECTION ────
        _avatarCircle = new BoxView
        {
            Color = Theme.Primary,
            WidthRequest = 64,
            HeightRequest = 64,
            CornerRadius = 32,
        };

        _avatarInitials = new Label
        {
            Text = Config.GetInitials(),
            TextColor = Colors.White,
            FontSize = 26,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        };

        var avatarGrid = new Grid { WidthRequest = 64, HeightRequest = 64 };
        avatarGrid.Children.Add(_avatarCircle);
        avatarGrid.Children.Add(_avatarInitials);

        _profileName = new Label
        {
            Text = Config.UserDisplayName,
            TextColor = Colors.White,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
        };

        _profileSession = new Label
        {
            Text = Config.SessionKey,
            TextColor = Theme.TextSecondary,
            FontSize = 13,
        };

        var profileInfoStack = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Spacing = 2,
            Children = { _profileName, _profileSession },
        };

        var profileTap = new TapGestureRecognizer();
        profileTap.Tapped += async (_, _) => await Shell.Current.GoToAsync(nameof(ProfilePage));

        var profileGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            },
            ColumnSpacing = 16,
            Padding = new Thickness(16, 16),
        };
        profileGrid.Add(avatarGrid, 0, 0);
        profileGrid.Add(profileInfoStack, 1, 0);
        profileGrid.GestureRecognizers.Add(profileTap);

        var profileSep = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };

        // ──── SETTINGS ITEMS ────
        var items = new VerticalStackLayout
        {
            Spacing = 0,
            Children =
            {
                CreateSettingsItem(Icons.KeyVariant, "Account", "Gateway, authentication, agent", nameof(AccountSettingsPage)),
                CreateSettingsItem(Icons.VolumeHigh, "Audio & Voice", "TTS, speed, voice mode", nameof(AudioSettingsPage)),
                CreateSettingsItem(Icons.Forum, "Chats", "Display, font size, system messages", nameof(ChatSettingsPage)),
                CreateSettingsItem(Icons.Web, "Connection", "Status, device ID, reconnect", nameof(ConnectionPage)),
                CreateSettingsItem(Icons.InformationOutline, "About", $"K2 v{Config.ClientVersion}", null),
            },
        };

        // ──── LAYOUT ────
        var content = new VerticalStackLayout
        {
            Children = { profileGrid, profileSep, items },
        };

        var mainGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
            },
            RowSpacing = 0,
        };
        mainGrid.Add(headerGrid, 0, 0);
        mainGrid.Add(new ScrollView { Content = content }, 0, 1);

        Content = mainGrid;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _profileName.Text = Config.UserDisplayName;
        _profileSession.Text = Config.SessionKey;
        _avatarInitials.Text = Config.GetInitials();
    }

    private static View CreateSettingsItem(string icon, string title, string subtitle, string? route)
    {
        var iconLabel = new Label
        {
            Text = icon,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            TextColor = Theme.SettingsIcon,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            WidthRequest = 40,
        };

        var titleLabel = new Label
        {
            Text = title,
            TextColor = Colors.White,
            FontSize = 16,
        };

        var subtitleLabel = new Label
        {
            Text = subtitle,
            TextColor = Theme.TextSecondary,
            FontSize = 13,
        };

        var textStack = new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children = { titleLabel, subtitleLabel },
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            },
            ColumnSpacing = 16,
            Padding = new Thickness(16, 14),
        };
        grid.Add(iconLabel, 0, 0);
        grid.Add(textStack, 1, 0);

        if (route != null)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await Shell.Current.GoToAsync(route);
            grid.GestureRecognizers.Add(tap);
        }

        var sep = new BoxView
        {
            Color = Theme.Separator,
            HeightRequest = 0.5,
            Margin = new Thickness(72, 0, 0, 0),
        };

        var wrapper = new VerticalStackLayout
        {
            Children = { grid, sep },
        };

        return wrapper;
    }
}
