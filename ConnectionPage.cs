namespace K2;

/// <summary>Connection status, device identity, and reconnect controls.</summary>
public class ConnectionPage : ContentPage
{
    private readonly K2Service _svc;
    private readonly Label _statusLabel;
    private readonly Label _deviceIdLabel;
    private readonly Label _sessionKeyLabel;
    private readonly BoxView _statusDot;

    public ConnectionPage(K2Service svc)
    {
        _svc = svc;
        BackgroundColor = Theme.BgDark;
        Shell.SetNavBarIsVisible(this, false);

        var header = SettingsHelper.CreateHeader("Connection");

        // Connection status
        _statusDot = new BoxView
        {
            WidthRequest = 12,
            HeightRequest = 12,
            CornerRadius = 6,
            Color = _svc.IsConnected ? Theme.Online : Theme.Offline,
            VerticalOptions = LayoutOptions.Center,
        };

        _statusLabel = new Label
        {
            Text = _svc.IsConnected ? "Connected" : "Disconnected",
            TextColor = _svc.IsConnected ? Theme.AccentPurple : Theme.Error,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
        };

        var statusRow = new HorizontalStackLayout
        {
            Spacing = 10,
            Padding = new Thickness(16, 20),
            Children = { _statusDot, _statusLabel },
        };

        // Gateway URI (read-only display)
        var gatewayInfo = CreateInfoRow("Gateway", Config.GatewayUri);

        // Gateway Hosts list (editable)
        var hostsTitle = new Label
        {
            Text = "Gateway Hosts",
            TextColor = Theme.TextMuted,
            FontSize = 12,
        };
        var hostsStack = new VerticalStackLayout { Spacing = 4 };
        foreach (var host in Config.GatewayHosts)
        {
            var hostRow = new HorizontalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label
                    {
                        Text = host == Config.GatewayUri ? Icons.Check : Icons.CircleMedium,
                        FontFamily = Icons.FontFamily,
                        FontSize = 14,
                        TextColor = host == Config.GatewayUri ? Theme.AccentPurple : Theme.TextMuted,
                        VerticalTextAlignment = TextAlignment.Center,
                    },
                    new Label
                    {
                        Text = host,
                        TextColor = host == Config.GatewayUri ? Colors.White : Theme.TextSecondary,
                        FontSize = 14,
                        VerticalTextAlignment = TextAlignment.Center,
                    },
                },
            };
            hostsStack.Children.Add(hostRow);
        }

        var addHostEntry = new Entry
        {
            Placeholder = "ws://host:port",
            PlaceholderColor = Theme.TextHint,
            TextColor = Colors.White,
            BackgroundColor = Theme.BgElevated,
            FontSize = 14,
        };
        var addHostButton = new Button
        {
            Text = "Add Host",
            BackgroundColor = Theme.PrimaryDark,
            TextColor = Theme.PrimaryLight,
            FontSize = 13,
            CornerRadius = 16,
            HeightRequest = 36,
            Margin = new Thickness(0, 4, 0, 0),
        };
        addHostButton.Clicked += (_, _) =>
        {
            var newHost = addHostEntry.Text?.Trim();
            if (!string.IsNullOrEmpty(newHost) && !Config.GatewayHosts.Contains(newHost))
            {
                Config.GatewayHosts.Add(newHost);
                Config.SaveSettings();
                // Refresh the page
                Navigation.PopAsync();
            }
        };

        var hostsSection = new VerticalStackLayout
        {
            Padding = new Thickness(16, 10),
            Spacing = 6,
            Children = { hostsTitle, hostsStack, addHostEntry, addHostButton },
        };

        // Session Key
        _sessionKeyLabel = new Label
        {
            Text = Config.SessionKey,
            TextColor = Theme.AccentLavender,
            FontSize = 14,
        };
        var sessionInfo = CreateInfoRow("Session Key", Config.SessionKey);

        // Device ID
        string deviceId;
        try { deviceId = DeviceIdentity.GetDeviceId(); }
        catch { deviceId = "(not generated yet)"; }

        _deviceIdLabel = new Label
        {
            Text = deviceId,
            TextColor = Theme.TextSecondary,
            FontSize = 12,
        };
        var deviceInfo = CreateInfoRowWithLabel("Device ID", _deviceIdLabel);

        // Client info
        var clientInfo = CreateInfoRow("Client Version", Config.ClientVersion);
        var platformInfo = CreateInfoRow("Platform", Config.ClientPlatform);

        // Reconnect button
        var reconnectButton = new Button
        {
            Text = "Reconnect",
            BackgroundColor = Theme.Primary,
            TextColor = Colors.White,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 24,
            HeightRequest = 48,
            Margin = new Thickness(16, 24, 16, 0),
        };
        reconnectButton.Clicked += (_, _) =>
        {
            _ = Task.Run(_svc.ConnectAsync);
            _statusLabel.Text = "Reconnecting...";
            _statusLabel.TextColor = Theme.Warning;
            _statusDot.Color = Theme.Warning;
        };

        // Disconnect button
        var disconnectButton = new Button
        {
            Text = "Disconnect",
            BackgroundColor = Colors.Transparent,
            TextColor = Theme.Error,
            FontSize = 15,
            Margin = new Thickness(16, 8, 16, 0),
        };
        disconnectButton.Clicked += async (_, _) =>
        {
            await _svc.Client.DisconnectAsync();
            _statusLabel.Text = "Disconnected";
            _statusLabel.TextColor = Theme.Error;
            _statusDot.Color = Theme.Offline;
        };

        var sep1 = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };

        var content = new VerticalStackLayout
        {
            Children =
            {
                statusRow, sep1,
                gatewayInfo, hostsSection, sessionInfo, deviceInfo, clientInfo, platformInfo,
                reconnectButton, disconnectButton,
            },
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

        _svc.StateChanged += () => MainThread.BeginInvokeOnMainThread(UpdateStatus);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        bool connected = _svc.IsConnected;
        _statusDot.Color = connected ? Theme.Online : (_svc.IsReconnecting ? Theme.Warning : Theme.Offline);
        _statusLabel.Text = connected ? "Connected" : (_svc.IsReconnecting ? "Reconnecting..." : "Disconnected");
        _statusLabel.TextColor = connected ? Theme.AccentPurple : (_svc.IsReconnecting ? Theme.Warning : Theme.Error);
    }

    private static View CreateInfoRow(string label, string value)
    {
        var titleLabel = new Label
        {
            Text = label,
            TextColor = Theme.TextMuted,
            FontSize = 12,
        };

        var valueLabel = new Label
        {
            Text = value,
            TextColor = Colors.White,
            FontSize = 15,
        };

        return new VerticalStackLayout
        {
            Padding = new Thickness(16, 10),
            Children = { titleLabel, valueLabel },
        };
    }

    private static View CreateInfoRowWithLabel(string label, Label valueLabel)
    {
        var titleLabel = new Label
        {
            Text = label,
            TextColor = Theme.TextMuted,
            FontSize = 12,
        };

        return new VerticalStackLayout
        {
            Padding = new Thickness(16, 10),
            Children = { titleLabel, valueLabel },
        };
    }
}
