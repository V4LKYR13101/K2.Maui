namespace K2;

/// <summary>TTS and voice mode settings.</summary>
public class AudioSettingsPage : ContentPage
{
    private readonly K2Service _svc;
    private readonly Switch _ttsSwitch;
    private readonly Slider _speedSlider;
    private readonly Label _speedLabel;
    private readonly Switch _voiceDefaultSwitch;

    public AudioSettingsPage(K2Service svc)
    {
        _svc = svc;
        BackgroundColor = Theme.BgDark;
        Shell.SetNavBarIsVisible(this, false);

        var header = SettingsHelper.CreateHeader("Audio & Voice");

        // TTS toggle
        _ttsSwitch = new Switch
        {
            IsToggled = _svc.TtsEnabled,
            OnColor = Theme.Primary,
            ThumbColor = Colors.White,
        };
        _ttsSwitch.Toggled += (_, e) =>
        {
            _svc.TtsEnabled = e.Value;
            Config.TtsEnabled = e.Value;
            Config.SaveSettings();
        };

        var ttsRow = CreateSwitchRow("Text-to-Speech",
            "Read K2's responses aloud", _ttsSwitch);

        // TTS Speed slider
        _speedLabel = new Label
        {
            Text = $"Speed: {Config.TtsSpeed:F1}x",
            TextColor = Colors.White,
            FontSize = 15,
        };

        _speedSlider = new Slider
        {
            Minimum = 0.5,
            Maximum = 2.0,
            Value = Config.TtsSpeed,
            MinimumTrackColor = Theme.Primary,
            MaximumTrackColor = Theme.BgElevated,
            ThumbColor = Theme.Primary,
            Margin = new Thickness(16, 0),
        };
        _speedSlider.ValueChanged += (_, e) =>
        {
            var rounded = Math.Round(e.NewValue, 1);
            _speedLabel.Text = $"Speed: {rounded:F1}x";
            Config.TtsSpeed = rounded;
            Config.SaveSettings();
        };

        var speedSection = new VerticalStackLayout
        {
            Padding = new Thickness(16, 16),
            Children =
            {
                _speedLabel,
                new Label { Text = "Playback speed for TTS audio", TextColor = Theme.TextMuted, FontSize = 12 },
                _speedSlider,
            },
        };

        // Default voice mode toggle
        _voiceDefaultSwitch = new Switch
        {
            IsToggled = Config.DefaultVoiceMode,
            OnColor = Theme.Primary,
            ThumbColor = Colors.White,
        };
        _voiceDefaultSwitch.Toggled += (_, e) =>
        {
            Config.DefaultVoiceMode = e.Value;
            Config.SaveSettings();
        };

        var voiceRow = CreateSwitchRow("Default Voice Mode",
            "Start in voice mode when opening chat", _voiceDefaultSwitch);

        var sep1 = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };
        var sep2 = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };

        var content = new VerticalStackLayout
        {
            Children = { ttsRow, sep1, speedSection, sep2, voiceRow },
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
