namespace K2;

/// <summary>Settings page for gateway, auth token, and agent ID.</summary>
public class AccountSettingsPage : ContentPage
{
    private readonly K2Service _svc;
    private readonly Entry _gatewayEntry;
    private readonly Entry _tokenEntry;
    private readonly Entry _agentEntry;

    public AccountSettingsPage(K2Service svc)
    {
        _svc = svc;
        BackgroundColor = Theme.BgDark;
        Shell.SetNavBarIsVisible(this, false);

        var header = SettingsHelper.CreateHeader("Account");

        _gatewayEntry = CreateField("Gateway URI", Config.GatewayUri);
        _tokenEntry = CreateField("Auth Token", Config.AuthToken, true);
        _agentEntry = CreateField("Agent ID", Config.AgentId);

        var gatewaySection = CreateSection("Gateway URI", "WebSocket server address",
            _gatewayEntry);
        var tokenSection = CreateSection("Auth Token", "Authentication credential",
            _tokenEntry);
        var agentSection = CreateSection("Agent ID", "Agent to connect to",
            _agentEntry);

        var saveButton = new Button
        {
            Text = "Save & Reconnect",
            BackgroundColor = Theme.Primary,
            TextColor = Colors.White,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 24,
            HeightRequest = 48,
            Margin = new Thickness(16, 32, 16, 0),
        };
        saveButton.Clicked += OnSave;

        var content = new VerticalStackLayout
        {
            Children = { gatewaySection, tokenSection, agentSection, saveButton },
            Padding = new Thickness(0, 8),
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
        mainGrid.Add(header, 0, 0);
        mainGrid.Add(new ScrollView { Content = content }, 0, 1);
        Content = mainGrid;
    }

    private async void OnSave(object? sender, EventArgs e)
    {
        Config.GatewayUri = _gatewayEntry.Text?.Trim() ?? Config.GatewayUri;
        Config.AuthToken = _tokenEntry.Text?.Trim() ?? Config.AuthToken;

        var newAgent = _agentEntry.Text?.Trim() ?? Config.AgentId;
        if (newAgent != Config.AgentId)
        {
            Config.AgentId = newAgent;
            // Re-derive session key with new agent
            var sanitized = Config.UserDisplayName.ToLowerInvariant().Replace(" ", "");
            Config.SessionKey = $"agent:{newAgent}:{sanitized}";
        }

        Config.SaveSettings();

        // Reconnect
        _ = Task.Run(_svc.ConnectAsync);
        await Shell.Current.GoToAsync("..");
    }

    private static Entry CreateField(string placeholder, string value, bool isPassword = false)
    {
        return new Entry
        {
            Text = value,
            Placeholder = placeholder,
            PlaceholderColor = Theme.TextHint,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            FontSize = 15,
            IsPassword = isPassword,
        };
    }

    private static View CreateSection(string title, string hint, Entry entry)
    {
        var titleLabel = new Label
        {
            Text = title,
            TextColor = Theme.AccentPurple,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            Margin = new Thickness(16, 16, 16, 4),
        };

        var frame = new Frame
        {
            BackgroundColor = Theme.BgElevated,
            CornerRadius = 10,
            Padding = new Thickness(14, 8),
            HasShadow = false,
            BorderColor = Theme.Border,
            Margin = new Thickness(16, 0),
            Content = entry,
        };

        var hintLabel = new Label
        {
            Text = hint,
            TextColor = Theme.TextMuted,
            FontSize = 12,
            Margin = new Thickness(16, 4, 16, 0),
        };

        return new VerticalStackLayout { Children = { titleLabel, frame, hintLabel } };
    }
}

/// <summary>Shared helper for settings page headers.</summary>
public static class SettingsHelper
{
    public static Grid CreateHeader(string title)
    {
        var backButton = new Button
        {
            Text = Icons.ArrowLeft,
            FontFamily = Icons.FontFamily,
            FontSize = 24,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(0),
            WidthRequest = 40,
        };
        backButton.Clicked += async (_, _) => await Shell.Current.GoToAsync("..");

        var titleLabel = new Label
        {
            Text = title,
            TextColor = Colors.White,
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            },
            ColumnSpacing = 8,
            Padding = new Thickness(4, 10, 16, 10),
            BackgroundColor = Theme.BgHeader,
        };
        grid.Add(backButton, 0, 0);
        grid.Add(titleLabel, 1, 0);
        return grid;
    }
}
