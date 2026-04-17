namespace K2;

/// <summary>WhatsApp-style chat list home screen with dynamic sessions grouped by agent.</summary>
public class ChatListPage : ContentPage
{
    private readonly K2Service _svc;
    private readonly VerticalStackLayout _chatListStack;
    private readonly Label _filterActive;
    private readonly Label _filterHidden;
    private readonly Grid _overflowMenu;
    private readonly Grid _overflowScrim;
    private long _lastStoreVersion;
    private readonly Label _connectionDot;
    private string _activeFilter = "Active";
    private readonly Entry _searchEntry;
    private string _searchText = "";

    public ChatListPage(K2Service svc)
    {
        _svc = svc;
        BackgroundColor = Theme.BgDark;
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);

        // ──── HEADER (title left, overflow right — no camera) ────
        var headerTitle = new Label
        {
            Text = "K2",
            TextColor = Colors.White,
            FontSize = 24,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
        };

        var connectionStatus = new Label
        {
            Text = Icons.CircleMedium,
            FontFamily = Icons.FontFamily,
            FontSize = 10,
            TextColor = Theme.Offline,
            VerticalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        _connectionDot = connectionStatus;

        var overflowButton = new Label
        {
            Text = Icons.DotsVertical,
            FontFamily = Icons.FontFamily,
            FontSize = 24,
            TextColor = Colors.White,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalTextAlignment = TextAlignment.Center,
            WidthRequest = 40,
        };
        var overflowTap = new TapGestureRecognizer();
        overflowTap.Tapped += OnOverflowTapped;
        overflowButton.GestureRecognizers.Add(overflowTap);

        var headerGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            Padding = new Thickness(16, 14, 8, 10),
            BackgroundColor = Theme.BgHeader,
        };
        var headerLeft = new HorizontalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Children = { headerTitle, connectionStatus },
        };
        headerGrid.Add(headerLeft, 0, 0);
        headerGrid.Add(overflowButton, 1, 0);

        // ──── SEARCH BAR (orb icon + "Ask K2 or Search") ────
        var searchOrbIcon = new Label
        {
            Text = Icons.CircleMedium,
            FontFamily = Icons.FontFamily,
            FontSize = 18,
            TextColor = Theme.Primary,
            VerticalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0),
        };
        _searchEntry = new Entry
        {
            Placeholder = "Ask K2 or Search",
            PlaceholderColor = Theme.TextHint,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            FontSize = 14,
            HorizontalOptions = LayoutOptions.Fill,
        };
        _searchEntry.TextChanged += (_, e) => { _searchText = e.NewTextValue ?? ""; RebuildChatList(); };
        var searchRow = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            },
            VerticalOptions = LayoutOptions.Center,
        };
        searchRow.Add(searchOrbIcon, 0, 0);
        searchRow.Add(_searchEntry, 1, 0);
        var searchBorder = new Border
        {
            BackgroundColor = Theme.BgElevated,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 },
            Stroke = Colors.Transparent,
            Padding = new Thickness(12, 2),
            Margin = new Thickness(12, 4, 12, 8),
            Content = searchRow,
        };

        // ──── FILTER CHIPS (Active | Hidden) ────
        _filterActive = CreateFilterChip("Active", true);
        _filterHidden = CreateFilterChip("Hidden", false);

        var filterActiveTap = new TapGestureRecognizer();
        filterActiveTap.Tapped += (_, _) => { _activeFilter = "Active"; SetActiveFilter(_filterActive); RebuildChatList(); };
        _filterActive.GestureRecognizers.Add(filterActiveTap);

        var filterHiddenTap = new TapGestureRecognizer();
        filterHiddenTap.Tapped += (_, _) => { _activeFilter = "Hidden"; SetActiveFilter(_filterHidden); RebuildChatList(); };
        _filterHidden.GestureRecognizers.Add(filterHiddenTap);

        var filterRow = new HorizontalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(14, 0, 14, 10),
            Children = { _filterActive, _filterHidden },
        };

        // ──── E2E ENCRYPTION BANNER ────
        var lockIcon = new Label
        {
            Text = Icons.Lock,
            FontFamily = Icons.FontFamily,
            TextColor = Theme.TextMuted,
            FontSize = 12,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var encText = new Label
        {
            Text = " Your messages are end-to-end encrypted",
            TextColor = Theme.TextMuted,
            FontSize = 12,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var encBanner = new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 0, 0, 8),
            Children = { lockIcon, encText },
        };

        // ──── DYNAMIC CHAT LIST ────
        _chatListStack = new VerticalStackLayout();
        RebuildChatList();

        // ──── FAB ────
        var fabButton = new Button
        {
            Text = Icons.MessagePlus,
            FontFamily = Icons.FontFamily,
            FontSize = 24,
            BackgroundColor = Theme.Primary,
            TextColor = Colors.White,
            WidthRequest = 56,
            HeightRequest = 56,
            CornerRadius = 16,
            Padding = new Thickness(0),
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.End,
            Margin = new Thickness(0, 0, 16, 16),
        };
        fabButton.Clicked += OnNewThreadClicked;

        var chatList = new VerticalStackLayout
        {
            Children = { searchBorder, filterRow, encBanner, _chatListStack },
        };

        // ──── CUSTOM OVERFLOW MENU (dark themed popup) ────
        _overflowScrim = new Grid
        {
            BackgroundColor = Colors.Transparent,
            IsVisible = false,
            VerticalOptions = LayoutOptions.Fill,
            HorizontalOptions = LayoutOptions.Fill,
            ZIndex = 90,
        };
        var scrimTap = new TapGestureRecognizer();
        scrimTap.Tapped += (_, _) => DismissOverflow();
        _overflowScrim.GestureRecognizers.Add(scrimTap);

        _overflowMenu = new Grid
        {
            BackgroundColor = Theme.BgElevated,
            WidthRequest = 220,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
            Margin = new Thickness(0, 4, 8, 0),
            IsVisible = false,
            ZIndex = 100,
        };
        var menuShadow = new Shadow { Brush = new SolidColorBrush(Colors.Black), Offset = new Point(2, 4), Radius = 12, Opacity = 0.6f };
        _overflowMenu.Shadow = menuShadow;

        var menuStack = new VerticalStackLayout { Spacing = 0 };
        menuStack.Children.Add(CreateMenuItem(Icons.Cog, "Settings"));
        _overflowMenu.Children.Add(menuStack);

        // ──── ASSEMBLY ────
        var rootGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),        // header
                new RowDefinition(GridLength.Star),         // content
            },
            RowSpacing = 0,
        };
        rootGrid.Add(headerGrid, 0, 0);

        var scrollContent = new ScrollView { Content = chatList };
        rootGrid.Add(scrollContent, 0, 1);
        rootGrid.Add(fabButton, 0, 1);

        // Scrim + menu overlay the entire page
        rootGrid.Add(_overflowScrim, 0, 0);
        Grid.SetRowSpan(_overflowScrim, 2);
        rootGrid.Add(_overflowMenu, 0, 0);
        Grid.SetRowSpan(_overflowMenu, 2);

        Content = rootGrid;

        _svc.StateChanged += () => MainThread.BeginInvokeOnMainThread(OnStoreChanged);
        SessionStore.Changed += () => MainThread.BeginInvokeOnMainThread(OnStoreChanged);
    }

    // ──── Overflow menu helpers ────

    private View CreateMenuItem(string icon, string label)
    {
        var iconLabel = new Label
        {
            Text = icon,
            FontFamily = Icons.FontFamily,
            FontSize = 20,
            TextColor = Theme.TextSecondary,
            VerticalTextAlignment = TextAlignment.Center,
            WidthRequest = 36,
            HorizontalTextAlignment = TextAlignment.Center,
        };
        var textLabel = new Label
        {
            Text = label,
            TextColor = Colors.White,
            FontSize = 15,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var row = new HorizontalStackLayout
        {
            Spacing = 12,
            Padding = new Thickness(16, 14),
            Children = { iconLabel, textLabel },
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            DismissOverflow();
            switch (label)
            {
                case "Settings":
                    await Shell.Current.GoToAsync(nameof(SettingsPage));
                    break;
            }
        };
        row.GestureRecognizers.Add(tap);
        return row;
    }

    private void OnOverflowTapped(object? sender, TappedEventArgs e)
    {
        bool show = !_overflowMenu.IsVisible;
        _overflowMenu.IsVisible = show;
        _overflowScrim.IsVisible = show;
    }

    private void DismissOverflow()
    {
        _overflowMenu.IsVisible = false;
        _overflowScrim.IsVisible = false;
    }

    private static Label CreateFilterChip(string text, bool active)
    {
        return new Label
        {
            Text = text,
            TextColor = active ? Theme.BgDark : Theme.TextSecondary,
            BackgroundColor = active ? Theme.Primary : Theme.BgElevated,
            FontSize = 13,
            Padding = new Thickness(14, 6),
            HorizontalTextAlignment = TextAlignment.Center,
        };
    }

    private void SetActiveFilter(Label active)
    {
        foreach (var chip in new[] { _filterActive, _filterHidden })
        {
            bool isActive = chip == active;
            chip.TextColor = isActive ? Theme.BgDark : Theme.TextSecondary;
            chip.BackgroundColor = isActive ? Theme.Primary : Theme.BgElevated;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        RebuildChatList();

        // Auto-connect and fetch sessions on startup if not already connected
        if (!_svc.IsConnected && !_svc.IsReconnecting)
        {
            try
            {
                await _svc.ConnectAsync();
            }
            catch { /* connection errors handled by K2Service */ }
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
    }

    private void RebuildChatList()
    {
        var allSessions = SessionStore.GetAll();
        _lastStoreVersion = SessionStore.Version;

        // Always ensure the current session exists
        if (allSessions.Count == 0)
        {
            SessionStore.GetOrCreate(Config.SessionKey, Config.AgentId);
            allSessions = SessionStore.GetAll();
        }

        // Apply filter: Active shows non-hidden, Hidden shows hidden only
        var sessions = _activeFilter == "Hidden"
            ? allSessions.Where(s => s.IsHidden).ToList()
            : allSessions.Where(s => !s.IsHidden).ToList();

        // Apply search filter
        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var q = _searchText.Trim();
            sessions = sessions.Where(s =>
                s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.AgentId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (s.LastMessagePreview?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            ).ToList();
        }

        _chatListStack.Children.Clear();

        if (sessions.Count == 0)
        {
            var emptyLabel = new Label
            {
                Text = _activeFilter == "Hidden" ? "No hidden chats" : "No active chats",
                TextColor = Theme.TextMuted,
                FontSize = 14,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 40, 0, 0),
            };
            _chatListStack.Children.Add(emptyLabel);
            return;
        }

        // Group sessions by agent
        var grouped = sessions.GroupBy(s => s.AgentId).OrderBy(g => g.Key);

        foreach (var group in grouped)
        {
            // Agent group header
            if (sessions.Count > 1)
            {
                var groupHeader = new Label
                {
                    Text = group.Key.ToUpperInvariant(),
                    TextColor = Theme.TextMuted,
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold,
                    Padding = new Thickness(16, 12, 16, 4),
                    CharacterSpacing = 1.2,
                };
                _chatListStack.Children.Add(groupHeader);
            }

            foreach (var session in group)
            {
                _chatListStack.Children.Add(CreateSessionItem(session));

                var separator = new BoxView
                {
                    Color = Theme.Separator,
                    HeightRequest = 0.5,
                    Margin = new Thickness(80, 0, 0, 0),
                };
                _chatListStack.Children.Add(separator);
            }
        }
    }

    private View CreateSessionItem(ChatSession session)
    {
        // Avatar circle with initials — color based on agent
        var initials = session.DisplayName.Length >= 2
            ? session.DisplayName[..2].ToUpper()
            : session.DisplayName.ToUpper();

        // Generate a deterministic accent color from agent ID
        var avatarColor = GetAgentColor(session.AgentId);

        var avatarFrame = new Frame
        {
            WidthRequest = 52,
            HeightRequest = 52,
            CornerRadius = 26,
            BackgroundColor = avatarColor,
            Padding = 0,
            HasShadow = false,
            BorderColor = Colors.Transparent,
            Content = new Label
            {
                Text = initials,
                TextColor = Colors.White,
                FontSize = 18,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
            },
        };

        var statusDot = new Label
        {
            Text = Icons.CircleMedium,
            FontFamily = Icons.FontFamily,
            TextColor = _svc.IsConnected ? Theme.Online : Theme.Offline,
            FontSize = 10,
            VerticalTextAlignment = TextAlignment.End,
            HorizontalTextAlignment = TextAlignment.End,
        };

        var avatarContainer = new Grid { WidthRequest = 52, HeightRequest = 52 };
        avatarContainer.Children.Add(avatarFrame);
        avatarContainer.Children.Add(statusDot);

        var chatName = new Label
        {
            Text = session.DisplayName,
            TextColor = Colors.White,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            LineBreakMode = LineBreakMode.TailTruncation,
        };

        var agentLabel = new Label
        {
            Text = session.AgentId,
            TextColor = Theme.AccentLavender,
            FontSize = 11,
            Margin = new Thickness(4, 0, 0, 0),
            VerticalTextAlignment = TextAlignment.Center,
        };

        var nameRow = new HorizontalStackLayout
        {
            Spacing = 0,
            Children = { chatName, agentLabel },
        };

        // Pin & mute indicators in name row
        if (session.IsPinned)
        {
            nameRow.Children.Add(new Label
            {
                Text = Icons.Pin,
                FontFamily = Icons.FontFamily,
                FontSize = 12,
                TextColor = Theme.TextMuted,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalTextAlignment = TextAlignment.Center,
            });
        }
        if (session.IsMuted)
        {
            nameRow.Children.Add(new Label
            {
                Text = Icons.BellOff,
                FontFamily = Icons.FontFamily,
                FontSize = 12,
                TextColor = Theme.TextMuted,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalTextAlignment = TextAlignment.Center,
            });
        }

        var lastMsgLabel = new Label
        {
            Text = string.IsNullOrEmpty(session.LastMessagePreview) ? "Tap to start chatting" : session.LastMessagePreview,
            TextColor = Theme.TextSecondary,
            FontSize = 14,
            LineBreakMode = LineBreakMode.TailTruncation,
            MaxLines = 1,
        };

        var timeLabel = new Label
        {
            Text = session.LastActivity.ToString("h:mm tt"),
            TextColor = Theme.TextMuted,
            FontSize = 12,
            HorizontalTextAlignment = TextAlignment.End,
            VerticalTextAlignment = TextAlignment.Start,
        };

        var chatItemGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
            },
            Padding = new Thickness(14, 12),
            ColumnSpacing = 14,
            RowSpacing = 4,
        };
        chatItemGrid.Add(avatarContainer, 0, 0);
        Grid.SetRowSpan(avatarContainer, 2);
        chatItemGrid.Add(nameRow, 1, 0);
        chatItemGrid.Add(lastMsgLabel, 1, 1);
        chatItemGrid.Add(timeLabel, 2, 0);

        var sessionKey = session.SessionKey;

        // Unified tap + long-press: on Android use native Touch to avoid gesture conflicts
        AddTapAndLongPress(chatItemGrid,
            onTap: async () => await Shell.Current.GoToAsync($"{nameof(ChatPage)}?sessionKey={Uri.EscapeDataString(sessionKey)}"),
            onLongPress: () => ShowSessionContextMenu(session));

        return chatItemGrid;
    }

    private static Color GetAgentColor(string agentId)
    {
        // Deterministic color from agent ID hash
        int hash = agentId.GetHashCode();
        var colors = new[]
        {
            Color.FromArgb("#311B92"), // deep purple
            Color.FromArgb("#1A237E"), // indigo
            Color.FromArgb("#004D40"), // teal dark
            Color.FromArgb("#BF360C"), // deep orange
            Color.FromArgb("#880E4F"), // pink dark
            Color.FromArgb("#1B5E20"), // green dark
            Color.FromArgb("#E65100"), // orange
            Color.FromArgb("#4A148C"), // purple
        };
        return colors[Math.Abs(hash) % colors.Length];
    }

    private void OnStoreChanged()
    {
        if (SessionStore.Version != _lastStoreVersion)
            MainThread.BeginInvokeOnMainThread(RebuildChatList);

        // Update connection indicator
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _connectionDot.TextColor = _svc.IsConnected ? Theme.Online
                : _svc.IsReconnecting ? Theme.Warning
                : Theme.Offline;
        });
    }

    // ──── Long-press support via touch hold detection ────

    private static void AddTapAndLongPress(View view, Action onTap, Action onLongPress)
    {
#if ANDROID
        view.HandlerChanged += (s, e) =>
        {
            if (view.Handler?.PlatformView is Android.Views.View nativeView)
            {
                var listener = new AndroidGestureListener(onTap, onLongPress);
                var detector = new Android.Views.GestureDetector(nativeView.Context, listener);
                detector.IsLongpressEnabled = true;
                nativeView.Clickable = true;
                nativeView.LongClickable = true;
                nativeView.Touch += (sender, args) =>
                {
                    if (args.Event != null)
                        detector.OnTouchEvent(args.Event);
                    args.Handled = true; // prevent MAUI gesture system from also handling
                };
            }
        };
#else
        var tapGesture = new TapGestureRecognizer();
        tapGesture.Tapped += (_, _) => onTap();
        view.GestureRecognizers.Add(tapGesture);

        System.Timers.Timer? holdTimer = null;

        var pointerDown = new PointerGestureRecognizer();
        pointerDown.PointerPressed += (_, _) =>
        {
            holdTimer?.Stop();
            holdTimer = new System.Timers.Timer(500) { AutoReset = false };
            holdTimer.Elapsed += (_, _) => MainThread.BeginInvokeOnMainThread(onLongPress);
            holdTimer.Start();
        };
        pointerDown.PointerReleased += (_, _) => { holdTimer?.Stop(); holdTimer?.Dispose(); holdTimer = null; };
        pointerDown.PointerExited += (_, _) => { holdTimer?.Stop(); holdTimer?.Dispose(); holdTimer = null; };
        view.GestureRecognizers.Add(pointerDown);
#endif
    }

#if ANDROID
    private sealed class AndroidGestureListener : Android.Views.GestureDetector.SimpleOnGestureListener
    {
        private readonly Action _onTap;
        private readonly Action _onLongPress;

        public AndroidGestureListener(Action onTap, Action onLongPress)
        {
            _onTap = onTap;
            _onLongPress = onLongPress;
        }

        public override bool OnDown(Android.Views.MotionEvent? e) => true; // required for other gestures to fire

        public override bool OnSingleTapUp(Android.Views.MotionEvent? e)
        {
            MainThread.BeginInvokeOnMainThread(_onTap);
            return true;
        }

        public override void OnLongPress(Android.Views.MotionEvent? e)
        {
            MainThread.BeginInvokeOnMainThread(_onLongPress);
        }
    }
#endif

    // ──── Themed context menu for session long-press ────

    private void ShowSessionContextMenu(ChatSession session)
    {
        var scrim = new Grid
        {
            BackgroundColor = Color.FromRgba(0, 0, 0, 0.6),
            VerticalOptions = LayoutOptions.Fill,
            HorizontalOptions = LayoutOptions.Fill,
            ZIndex = 200,
            InputTransparent = false,
        };

        var menuCard = new Border
        {
            BackgroundColor = Theme.BgElevated,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Stroke = Theme.Border,
            StrokeThickness = 1,
            Padding = new Thickness(0),
            MaximumWidthRequest = 280,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Shadow = new Shadow { Brush = new SolidColorBrush(Colors.Black), Offset = new Point(0, 8), Radius = 24, Opacity = 0.5f },
            ZIndex = 201,
            InputTransparent = false,
        };

        // Session header inside menu
        var headerLabel = new Label
        {
            Text = session.DisplayName,
            TextColor = Colors.White,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(20, 16, 20, 4),
        };
        var subLabel = new Label
        {
            Text = session.AgentId,
            TextColor = Theme.AccentLavender,
            FontSize = 12,
            Padding = new Thickness(20, 0, 20, 12),
        };
        var divider = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };

        string pinText = session.IsPinned ? "Unpin chat" : "Pin chat";
        string pinIcon = session.IsPinned ? Icons.PinOff : Icons.Pin;
        string muteText = session.IsMuted ? "Unmute notifications" : "Mute notifications";
        string muteIcon = session.IsMuted ? Icons.BellOutline : Icons.BellOff;

        var menuStack = new VerticalStackLayout { Spacing = 0 };
        menuStack.Children.Add(headerLabel);
        menuStack.Children.Add(subLabel);
        menuStack.Children.Add(divider);
        menuStack.Children.Add(CreateContextMenuItem(pinIcon, pinText, () =>
        {
            SessionStore.TogglePin(session.SessionKey);
            DismissOverlay(scrim, menuCard);
        }));
        menuStack.Children.Add(new BoxView { Color = Theme.Separator, HeightRequest = 0.5, Margin = new Thickness(20, 0) });
        menuStack.Children.Add(CreateContextMenuItem(muteIcon, muteText, () =>
        {
            SessionStore.ToggleMute(session.SessionKey);
            DismissOverlay(scrim, menuCard);
        }));
        menuStack.Children.Add(new BoxView { Color = Theme.Separator, HeightRequest = 0.5, Margin = new Thickness(20, 0) });

        string hideText = session.IsHidden ? "Unhide chat" : "Hide chat";
        string hideIcon = session.IsHidden ? Icons.Eye : Icons.EyeOff;
        menuStack.Children.Add(CreateContextMenuItem(hideIcon, hideText, () =>
        {
            SessionStore.ToggleHide(session.SessionKey);
            DismissOverlay(scrim, menuCard);
        }));

        menuCard.Content = menuStack;

        var scrimTap = new TapGestureRecognizer();
        scrimTap.Tapped += (_, _) => DismissOverlay(scrim, menuCard);
        scrim.GestureRecognizers.Add(scrimTap);

        // Add overlay to root
        if (Content is Grid rootGrid)
        {
            rootGrid.Add(scrim, 0, 0);
            Grid.SetRowSpan(scrim, 2);
            rootGrid.Add(menuCard, 0, 0);
            Grid.SetRowSpan(menuCard, 2);
        }
    }

    private static View CreateContextMenuItem(string icon, string text, Action onTap)
    {
        var iconLabel = new Label
        {
            Text = icon,
            FontFamily = Icons.FontFamily,
            FontSize = 20,
            TextColor = Theme.AccentLight,
            VerticalTextAlignment = TextAlignment.Center,
            WidthRequest = 32,
            HorizontalTextAlignment = TextAlignment.Center,
        };
        var textLabel = new Label
        {
            Text = text,
            TextColor = Colors.White,
            FontSize = 15,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var row = new HorizontalStackLayout
        {
            Spacing = 14,
            Padding = new Thickness(20, 14),
            Children = { iconLabel, textLabel },
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => onTap();
        row.GestureRecognizers.Add(tap);
        return row;
    }

    private void DismissOverlay(params View[] views)
    {
        if (Content is Grid rootGrid)
        {
            foreach (var v in views)
                rootGrid.Children.Remove(v);
        }
    }

    // ──── Themed "New Thread" popups ────

    private async void OnNewThreadClicked(object? sender, EventArgs e)
    {
        // Build agent list from existing sessions + default
        var agents = SessionStore.GetDistinctAgentIds();
        if (!agents.Contains(Config.AgentId))
            agents.Insert(0, Config.AgentId);

        // Pick agent — skip picker if only one
        string? selectedAgent;
        if (agents.Count == 1)
        {
            selectedAgent = agents[0];
        }
        else
        {
            selectedAgent = await ShowThemedPicker("Select Agent", agents);
            if (selectedAgent == null) return;
        }

        // Prompt for thread name
        string? threadName = await ShowThemedInput("New Thread", "Enter a name for this conversation", "e.g. My Project, Research...");
        if (string.IsNullOrWhiteSpace(threadName)) return;

        // Sanitize name for session key
        var sanitized = threadName.Trim().ToLowerInvariant().Replace(" ", "");
        var sessionKey = $"agent:{selectedAgent}:{sanitized}";

        // Create session in store and navigate
        SessionStore.GetOrCreate(sessionKey, selectedAgent, threadName.Trim());
        SessionStore.NotifyChanged();

        await Shell.Current.GoToAsync($"{nameof(ChatPage)}?sessionKey={Uri.EscapeDataString(sessionKey)}");
    }

    /// <summary>Themed agent picker — dark card with selectable rows.</summary>
    private Task<string?> ShowThemedPicker(string title, List<string> options)
    {
        var tcs = new TaskCompletionSource<string?>();

        var scrim = new Grid
        {
            BackgroundColor = Color.FromRgba(0, 0, 0, 0.6),
            VerticalOptions = LayoutOptions.Fill,
            HorizontalOptions = LayoutOptions.Fill,
            ZIndex = 200,
            InputTransparent = false,
        };

        var card = new Border
        {
            BackgroundColor = Theme.BgElevated,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Stroke = Theme.Border,
            StrokeThickness = 1,
            Padding = new Thickness(0),
            MaximumWidthRequest = 320,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Shadow = new Shadow { Brush = new SolidColorBrush(Colors.Black), Offset = new Point(0, 8), Radius = 24, Opacity = 0.5f },
            ZIndex = 201,
            InputTransparent = false,
        };

        var titleLabel = new Label
        {
            Text = title,
            TextColor = Colors.White,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(20, 18, 20, 12),
        };

        var divider = new BoxView { Color = Theme.Separator, HeightRequest = 0.5 };
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Children.Add(titleLabel);
        stack.Children.Add(divider);

        foreach (var option in options)
        {
            var agentColor = GetAgentColor(option);
            var dot = new Frame
            {
                WidthRequest = 32,
                HeightRequest = 32,
                CornerRadius = 16,
                BackgroundColor = agentColor,
                HasShadow = false,
                BorderColor = Colors.Transparent,
                Padding = 0,
                Content = new Label
                {
                    Text = option.Length >= 2 ? option[..2].ToUpper() : option.ToUpper(),
                    TextColor = Colors.White,
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                },
            };
            var optLabel = new Label
            {
                Text = option,
                TextColor = Colors.White,
                FontSize = 15,
                VerticalTextAlignment = TextAlignment.Center,
            };
            var row = new HorizontalStackLayout
            {
                Spacing = 14,
                Padding = new Thickness(20, 12),
                Children = { dot, optLabel },
            };
            var opt = option;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                DismissOverlay(scrim, card);
                tcs.TrySetResult(opt);
            };
            row.GestureRecognizers.Add(tap);
            stack.Children.Add(row);
        }

        // Cancel button
        stack.Children.Add(new BoxView { Color = Theme.Separator, HeightRequest = 0.5 });
        var cancelLabel = new Label
        {
            Text = "Cancel",
            TextColor = Theme.TextMuted,
            FontSize = 15,
            HorizontalTextAlignment = TextAlignment.Center,
            Padding = new Thickness(20, 14),
        };
        var cancelTap = new TapGestureRecognizer();
        cancelTap.Tapped += (_, _) =>
        {
            DismissOverlay(scrim, card);
            tcs.TrySetResult(null);
        };
        cancelLabel.GestureRecognizers.Add(cancelTap);
        stack.Children.Add(cancelLabel);

        card.Content = stack;

        var scrimTap = new TapGestureRecognizer();
        scrimTap.Tapped += (_, _) =>
        {
            DismissOverlay(scrim, card);
            tcs.TrySetResult(null);
        };
        scrim.GestureRecognizers.Add(scrimTap);

        if (Content is Grid rootGrid)
        {
            rootGrid.Add(scrim, 0, 0);
            Grid.SetRowSpan(scrim, 2);
            rootGrid.Add(card, 0, 0);
            Grid.SetRowSpan(card, 2);
        }

        return tcs.Task;
    }

    /// <summary>Themed text input dialog — dark card with Entry field.</summary>
    private Task<string?> ShowThemedInput(string title, string subtitle, string placeholder)
    {
        var tcs = new TaskCompletionSource<string?>();

        var scrim = new Grid
        {
            BackgroundColor = Color.FromRgba(0, 0, 0, 0.6),
            VerticalOptions = LayoutOptions.Fill,
            HorizontalOptions = LayoutOptions.Fill,
            ZIndex = 200,
            InputTransparent = false,
        };

        var card = new Border
        {
            BackgroundColor = Theme.BgElevated,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Stroke = Theme.Border,
            StrokeThickness = 1,
            Padding = new Thickness(0),
            MaximumWidthRequest = 340,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Shadow = new Shadow { Brush = new SolidColorBrush(Colors.Black), Offset = new Point(0, 8), Radius = 24, Opacity = 0.5f },
            ZIndex = 201,
            InputTransparent = false,
        };

        var titleLabel = new Label
        {
            Text = title,
            TextColor = Colors.White,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(20, 18, 20, 4),
        };
        var subLabel = new Label
        {
            Text = subtitle,
            TextColor = Theme.TextSecondary,
            FontSize = 13,
            Padding = new Thickness(20, 0, 20, 14),
        };

        var entry = new Entry
        {
            Placeholder = placeholder,
            PlaceholderColor = Theme.TextHint,
            TextColor = Colors.White,
            BackgroundColor = Theme.BgInput,
            FontSize = 15,
            Margin = new Thickness(20, 0),
            MaxLength = 40,
        };
        var entryBorder = new Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Stroke = Theme.Border,
            StrokeThickness = 1,
            BackgroundColor = Theme.BgInput,
            Padding = new Thickness(4, 0),
            Margin = new Thickness(20, 0, 20, 16),
            Content = entry,
        };

        var btnRow = new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.End,
            Spacing = 8,
            Padding = new Thickness(20, 0, 20, 16),
        };

        var cancelBtn = new Label
        {
            Text = "Cancel",
            TextColor = Theme.TextMuted,
            FontSize = 14,
            Padding = new Thickness(16, 8),
        };
        var createBtn = new Label
        {
            Text = "Create",
            TextColor = Theme.Primary,
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(16, 8),
        };

        var cancelTap = new TapGestureRecognizer();
        cancelTap.Tapped += (_, _) =>
        {
            DismissOverlay(scrim, card);
            tcs.TrySetResult(null);
        };
        cancelBtn.GestureRecognizers.Add(cancelTap);

        var createTap = new TapGestureRecognizer();
        createTap.Tapped += (_, _) =>
        {
            var text = entry.Text;
            DismissOverlay(scrim, card);
            tcs.TrySetResult(string.IsNullOrWhiteSpace(text) ? null : text);
        };
        createBtn.GestureRecognizers.Add(createTap);

        btnRow.Children.Add(cancelBtn);
        btnRow.Children.Add(createBtn);

        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Children.Add(titleLabel);
        stack.Children.Add(subLabel);
        stack.Children.Add(entryBorder);
        stack.Children.Add(btnRow);

        card.Content = stack;

        var scrimTap = new TapGestureRecognizer();
        scrimTap.Tapped += (_, _) =>
        {
            DismissOverlay(scrim, card);
            tcs.TrySetResult(null);
        };
        scrim.GestureRecognizers.Add(scrimTap);

        if (Content is Grid rootGrid)
        {
            rootGrid.Add(scrim, 0, 0);
            Grid.SetRowSpan(scrim, 2);
            rootGrid.Add(card, 0, 0);
            Grid.SetRowSpan(card, 2);
        }

        // Auto-focus the entry
        entry.Focus();

        return tcs.Task;
    }
}
