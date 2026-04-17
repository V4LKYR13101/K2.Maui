namespace K2;

/// <summary>Chat display settings — font size, system messages, clear history.</summary>
public class ChatSettingsPage : ContentPage
{
    private readonly K2Service _svc;
    private readonly Switch _sysMessagesSwitch;
    private readonly Slider _fontSlider;
    private readonly Label _fontLabel;
    private readonly Label _previewLabel;

    public ChatSettingsPage(K2Service svc)
    {
        _svc = svc;
        BackgroundColor = Theme.BgDark;
        Shell.SetNavBarIsVisible(this, false);

        var header = SettingsHelper.CreateHeader("Chats");

        // Show system messages toggle
        _sysMessagesSwitch = new Switch
        {
            IsToggled = Config.ShowSystemMessages,
            OnColor = Theme.Primary,
            ThumbColor = Colors.White,
        };
        _sysMessagesSwitch.Toggled += (_, e) =>
        {
            Config.ShowSystemMessages = e.Value;
            Config.SaveSettings();
        };

        var sysRow = CreateSwitchRow("Show System Messages",
            "Display connection, command, and status messages", _sysMessagesSwitch);

        // Font size slider
        _fontLabel = new Label
        {
            Text = $"Font Size: {Config.FontSize:F0}",
            TextColor = Colors.White,
            FontSize = 15,
        };

        _previewLabel = new Label
        {
            Text = "Preview message text",
            TextColor = Theme.TextSecondary,
            FontSize = Config.FontSize,
            Margin = new Thickness(0, 8, 0, 0),
        };

        _fontSlider = new Slider
        {
            Minimum = 12,
            Maximum = 22,
            Value = Config.FontSize,
            MinimumTrackColor = Theme.Primary,
            MaximumTrackColor = Theme.BgElevated,
            ThumbColor = Theme.Primary,
            Margin = new Thickness(16, 0),
        };
        _fontSlider.ValueChanged += (_, e) =>
        {
            var rounded = Math.Round(e.NewValue);
            _fontLabel.Text = $"Font Size: {rounded:F0}";
            _previewLabel.FontSize = rounded;
            Config.FontSize = rounded;
            Config.SaveSettings();
        };

        var fontSection = new VerticalStackLayout
        {
            Padding = new Thickness(16, 16),
            Children =
            {
                _fontLabel,
                _fontSlider,
                _previewLabel,
            },
        };

        // Auto-approve toggle
        var autoApproveSwitch = new Switch
        {
            IsToggled = _svc.AutoApprove,
            OnColor = Theme.Primary,
            ThumbColor = Colors.White,
        };
        autoApproveSwitch.Toggled += (_, e) => _svc.AutoApprove = e.Value;

        var autoRow = CreateSwitchRow("Auto-Approve Commands",
            "Automatically execute shell commands from K2", autoApproveSwitch);

        // Show output toggle
        var showOutputSwitch = new Switch
        {
            IsToggled = _svc.ShowOutput,
            OnColor = Theme.Primary,
            ThumbColor = Colors.White,
        };
        showOutputSwitch.Toggled += (_, e) => _svc.ShowOutput = e.Value;

        var outputRow = CreateSwitchRow("Show Command Output",
            "Display shell command results in chat", showOutputSwitch);

        // Clear history button
        var clearButton = new Button
        {
            Text = "Clear Chat History",
            BackgroundColor = Colors.Transparent,
            TextColor = Theme.Error,
            FontSize = 15,
            HorizontalOptions = LayoutOptions.Start,
            Margin = new Thickness(16, 24, 16, 0),
        };
        clearButton.Clicked += (_, _) =>
        {
            // This will be reflected in the OrbState message buffer
            _svc.OrbState.ClearMessages();
            _svc.NotifyStateChanged();
        };

        var sep1 = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };
        var sep2 = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };
        var sep3 = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };

        var content = new VerticalStackLayout
        {
            Children = { sysRow, sep1, fontSection, sep2, autoRow, sep3, outputRow, clearButton },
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

    private static View CreateSwitchRow(string title, string subtitle, Switch toggle)
    {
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
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            Padding = new Thickness(16, 14),
        };
        grid.Add(textStack, 0, 0);
        grid.Add(toggle, 1, 0);
        return grid;
    }
}
