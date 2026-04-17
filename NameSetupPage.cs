namespace K2;

/// <summary>First-run onboarding page — user enters their display name before the app initializes.</summary>
public class NameSetupPage : ContentPage
{
    private readonly Entry _nameEntry;
    private readonly Label _errorLabel;
    private readonly BoxView _avatarCircle;
    private readonly Label _avatarInitials;

    public NameSetupPage()
    {
        BackgroundColor = Theme.BgDark;
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);

        // Purple avatar circle placeholder
        _avatarCircle = new BoxView
        {
            Color = Theme.PrimaryDark,
            WidthRequest = 120,
            HeightRequest = 120,
            CornerRadius = 60,
            HorizontalOptions = LayoutOptions.Center,
        };

        _avatarInitials = new Label
        {
            Text = "?",
            TextColor = Colors.White,
            FontSize = 48,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };

        var avatarGrid = new Grid
        {
            WidthRequest = 120,
            HeightRequest = 120,
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 0, 0, 32),
        };
        avatarGrid.Children.Add(_avatarCircle);
        avatarGrid.Children.Add(_avatarInitials);

        // Title
        var title = new Label
        {
            Text = "Welcome to K2",
            TextColor = Colors.White,
            FontSize = 28,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8),
        };

        var subtitle = new Label
        {
            Text = "Enter your name to get started",
            TextColor = Theme.TextSecondary,
            FontSize = 15,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 40),
        };

        // Name entry field
        var entryFrame = new Frame
        {
            BackgroundColor = Theme.BgElevated,
            CornerRadius = 12,
            Padding = new Thickness(16, 4),
            HasShadow = false,
            BorderColor = Theme.Border,
            HorizontalOptions = LayoutOptions.Fill,
            Margin = new Thickness(32, 0),
        };

        _nameEntry = new Entry
        {
            Placeholder = "Your name",
            PlaceholderColor = Theme.TextHint,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            FontSize = 18,
            HorizontalTextAlignment = TextAlignment.Center,
            MaxLength = 30,
            Keyboard = Keyboard.Text,
        };
        _nameEntry.TextChanged += OnNameTextChanged;
        _nameEntry.Completed += OnContinueClicked;

        entryFrame.Content = _nameEntry;

        // Error label
        _errorLabel = new Label
        {
            Text = "",
            TextColor = Theme.Error,
            FontSize = 13,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        };

        // Continue button
        var continueButton = new Button
        {
            Text = "Continue",
            BackgroundColor = Theme.Primary,
            TextColor = Colors.White,
            FontSize = 17,
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 24,
            HeightRequest = 50,
            HorizontalOptions = LayoutOptions.Fill,
            Margin = new Thickness(32, 24, 32, 0),
        };
        continueButton.Clicked += OnContinueClicked;

        // Footer note
        var footer = new Label
        {
            Text = "Your name is used as your session identity.\nIt cannot be changed easily later.",
            TextColor = Theme.TextMuted,
            FontSize = 12,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(32, 16, 32, 0),
        };

        var layout = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                avatarGrid,
                title,
                subtitle,
                entryFrame,
                _errorLabel,
                continueButton,
                footer,
            },
        };

        Content = new ScrollView { Content = layout };
    }

    private void OnNameTextChanged(object? sender, TextChangedEventArgs e)
    {
        var name = e.NewTextValue?.Trim() ?? "";
        _errorLabel.Text = "";

        if (name.Length >= 1)
        {
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                _avatarInitials.Text = $"{char.ToUpper(parts[0][0])}{char.ToUpper(parts[1][0])}";
            else
                _avatarInitials.Text = char.ToUpper(parts[0][0]).ToString();

            _avatarCircle.Color = Theme.Primary;
        }
        else
        {
            _avatarInitials.Text = "?";
            _avatarCircle.Color = Theme.PrimaryDark;
        }
    }

    private async void OnContinueClicked(object? sender, EventArgs e)
    {
        var name = _nameEntry.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name) || name.Length < 2)
        {
            _errorLabel.Text = "Please enter at least 2 characters";
            return;
        }

        // Store name and configure session key
        Config.SetDisplayName(name);

        // Navigate to the main app
        if (Application.Current is App app)
        {
            app.GoToMainApp();
        }
    }
}
