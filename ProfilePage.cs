namespace K2;

/// <summary>Edit display name and avatar.</summary>
public class ProfilePage : ContentPage
{
    private readonly Entry _nameEntry;
    private readonly BoxView _avatarCircle;
    private readonly Label _avatarInitials;
    private readonly Label _sessionPreview;

    public ProfilePage()
    {
        BackgroundColor = Theme.BgDark;
        Shell.SetNavBarIsVisible(this, false);

        var header = CreateHeader("Profile");

        _avatarCircle = new BoxView
        {
            Color = Theme.Primary,
            WidthRequest = 100,
            HeightRequest = 100,
            CornerRadius = 50,
            HorizontalOptions = LayoutOptions.Center,
        };

        _avatarInitials = new Label
        {
            Text = Config.GetInitials(),
            TextColor = Colors.White,
            FontSize = 42,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };

        var avatarGrid = new Grid
        {
            WidthRequest = 100,
            HeightRequest = 100,
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 24, 0, 24),
        };
        avatarGrid.Children.Add(_avatarCircle);
        avatarGrid.Children.Add(_avatarInitials);

        var cameraOverlay = new Label
        {
            Text = Icons.Camera,
            FontFamily = Icons.FontFamily,
            FontSize = 20,
            TextColor = Colors.White,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.End,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End,
        };
        avatarGrid.Children.Add(cameraOverlay);

        var nameLabel = new Label
        {
            Text = "Name",
            TextColor = Theme.TextSecondary,
            FontSize = 13,
            Margin = new Thickness(16, 0, 16, 4),
        };

        _nameEntry = new Entry
        {
            Text = Config.UserDisplayName,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            FontSize = 16,
            MaxLength = 30,
        };
        _nameEntry.TextChanged += OnNameChanged;

        var nameFrame = new Frame
        {
            BackgroundColor = Theme.BgElevated,
            CornerRadius = 10,
            Padding = new Thickness(14, 8),
            HasShadow = false,
            BorderColor = Theme.Border,
            Margin = new Thickness(16, 0),
            Content = _nameEntry,
        };

        var nameHint = new Label
        {
            Text = "This is not your username. This name will be used as your session identity.",
            TextColor = Theme.TextMuted,
            FontSize = 12,
            Margin = new Thickness(16, 6, 16, 0),
        };

        var sessionLabel = new Label
        {
            Text = "Session Key",
            TextColor = Theme.TextSecondary,
            FontSize = 13,
            Margin = new Thickness(16, 20, 16, 4),
        };

        _sessionPreview = new Label
        {
            Text = Config.SessionKey,
            TextColor = Theme.AccentLavender,
            FontSize = 14,
            Margin = new Thickness(16, 0),
        };

        var saveButton = new Button
        {
            Text = "Save",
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
            Children = { avatarGrid, nameLabel, nameFrame, nameHint, sessionLabel, _sessionPreview, saveButton },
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

    private void OnNameChanged(object? sender, TextChangedEventArgs e)
    {
        var name = e.NewTextValue?.Trim() ?? "";
        if (name.Length >= 1)
        {
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            _avatarInitials.Text = parts.Length >= 2
                ? $"{char.ToUpper(parts[0][0])}{char.ToUpper(parts[1][0])}"
                : char.ToUpper(parts[0][0]).ToString();

            var sanitized = name.ToLowerInvariant().Replace(" ", "");
            _sessionPreview.Text = $"agent:{Config.AgentId}:{sanitized}";
        }
    }

    private async void OnSave(object? sender, EventArgs e)
    {
        var name = _nameEntry.Text?.Trim() ?? "";
        if (name.Length < 2) return;

        Config.SetDisplayName(name);
        await Shell.Current.GoToAsync("..");
    }

    private static Grid CreateHeader(string title)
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
