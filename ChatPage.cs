using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace K2;

/// <summary>Enhanced chat message model with WhatsApp-style properties.</summary>
public class ChatMsg
{
    public string Text { get; set; } = "";
    public string Role { get; set; } = "";       // "You", "K2", "sys", "out", "err"
    public Color TextColor { get; set; } = Colors.White;
    public Color BubbleColor { get; set; } = Colors.Transparent;
    public LayoutOptions HAlign { get; set; } = LayoutOptions.Start;
    public Thickness BubbleMargin { get; set; } = new(8, 2);
    public TextAlignment TextAlign { get; set; } = TextAlignment.Start;
    public double FontSize { get; set; } = 14;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string TimeText => Timestamp.ToString("HH:mm");
    public bool IsRead { get; set; }
    public bool IsUser => Role == "You";
    public bool IsSystem => Role is "sys" or "out" or "err";
    public string Ticks => IsUser ? (IsRead ? Icons.CheckAll : Icons.Check) : "";
    public string TickFontFamily => Icons.FontFamily;
    public Color TickColor => IsRead ? Theme.TickRead : Theme.TickDefault;
    public string SenderName { get; set; } = "";
    public bool IsVisible { get; set; } = true;
}

/// <summary>WhatsApp-style chat page with K2 agent.</summary>
public class ChatPage : ContentPage, IQueryAttributable
{
    private readonly K2Service _svc;
    private readonly SKCanvasView _orbCanvas;
    private readonly CollectionView _chatList;
    private readonly ObservableCollection<ChatMsg> _chatMessages = new();
    private readonly Entry _inputEntry;
    private readonly Button _sendButton;
    private readonly Button _micButton;
    private readonly Button _attachButton;
    private readonly Label _headerName;
    private readonly Label _headerStatus;
    private readonly Label _transcriptLabel;
    private readonly Label _responseLabel;
    private readonly Grid _mainGrid;
    private readonly Grid _voiceOverlay;
    private readonly Grid _inputBar;
    private readonly SKCanvasView _voiceOrbCanvas;
    private readonly Border _typingBubble;
    private readonly BoxView _typingDot1, _typingDot2, _typingDot3;
    private int _typingFrame;
    private readonly HorizontalStackLayout _quickReplies;
    private IDispatcherTimer? _animTimer;
    private bool _voiceLayout;
    private string _sessionKey = "";   // set via query parameter
    private readonly Grid _commandPopup;
    private long _lastSessionMsgVersion;  // tracks SessionStore message version

    public ChatPage(K2Service svc)
    {
        _svc = svc;
        BackgroundColor = Theme.BgDark;
        NavigationPage.SetHasNavigationBar(this, false);
        Shell.SetNavBarIsVisible(this, false);

        // ──── HEADER BAR ────
        var backButton = new Button
        {
            Text = Icons.ArrowLeft,
            FontFamily = Icons.FontFamily,
            FontSize = 24,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(0),
            WidthRequest = 36,
            HeightRequest = 40,
        };
        backButton.Clicked += async (_, _) => await Shell.Current.GoToAsync("..");

        _orbCanvas = new SKCanvasView
        {
            WidthRequest = 40,
            HeightRequest = 40,
        };
        _orbCanvas.PaintSurface += OnPaintConnectionOrb;

        _headerName = new Label
        {
            Text = "K2",
            TextColor = Colors.White,
            FontSize = 17,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
        };

        _headerStatus = new Label
        {
            Text = "connecting...",
            TextColor = Theme.TextSecondary,
            FontSize = 12,
            VerticalTextAlignment = TextAlignment.Center,
        };

        var headerNameStack = new VerticalStackLayout
        {
            Spacing = 0,
            VerticalOptions = LayoutOptions.Center,
            Children = { _headerName, _headerStatus },
        };

        var voiceCallButton = new Button
        {
            Text = Icons.Phone,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(0),
            WidthRequest = 40,
            HeightRequest = 40,
        };
        voiceCallButton.Clicked += OnMicToggle;

        var overflowButton = new Button
        {
            Text = Icons.DotsVertical,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(0),
            WidthRequest = 36,
            HeightRequest = 40,
        };

        var headerGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
            },
            BackgroundColor = Theme.BgHeader,
            Padding = new Thickness(4, 8, 4, 8),
            ColumnSpacing = 6,
        };
        headerGrid.Add(backButton, 0, 0);
        headerGrid.Add(_orbCanvas, 1, 0);
        headerGrid.Add(headerNameStack, 2, 0);
        headerGrid.Add(voiceCallButton, 3, 0);
        headerGrid.Add(overflowButton, 4, 0);

        // ──── TYPING BUBBLE (WhatsApp-style animated dots at bottom of chat) ────
        _typingDot1 = new BoxView { Color = Theme.TextMuted, WidthRequest = 7, HeightRequest = 7, CornerRadius = 4 };
        _typingDot2 = new BoxView { Color = Theme.TextMuted, WidthRequest = 7, HeightRequest = 7, CornerRadius = 4 };
        _typingDot3 = new BoxView { Color = Theme.TextMuted, WidthRequest = 7, HeightRequest = 7, CornerRadius = 4 };

        var dotsRow = new HorizontalStackLayout
        {
            Spacing = 5,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Children = { _typingDot1, _typingDot2, _typingDot3 },
        };

        _typingBubble = new Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            BackgroundColor = Theme.BubbleK2,
            Stroke = Colors.Transparent,
            Padding = new Thickness(16, 12),
            HorizontalOptions = LayoutOptions.Start,
            Margin = new Thickness(8, 4, 56, 4),
            IsVisible = false,
            Content = dotsRow,
        };

        // ──── CHAT LIST ────
        _chatList = new CollectionView
        {
            ItemsSource = _chatMessages,
            BackgroundColor = Colors.Transparent,
            ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepLastItemInView,
            ItemTemplate = new DataTemplate(CreateBubbleTemplate),
            ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
            VerticalOptions = LayoutOptions.Fill,
        };

        // ──── VOICE OVERLAY (full immersive experience) ────
        _transcriptLabel = new Label
        {
            Text = "",
            TextColor = Theme.TextSecondary,
            FontSize = 16,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(24, 8),
            LineBreakMode = LineBreakMode.WordWrap,
            MaxLines = 3,
        };
        _responseLabel = new Label
        {
            Text = "",
            TextColor = Theme.AccentLavender,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(24, 8),
            LineBreakMode = LineBreakMode.WordWrap,
            MaxLines = 4,
        };

        // Large animated orb for voice mode
        _voiceOrbCanvas = new SKCanvasView
        {
            WidthRequest = 220,
            HeightRequest = 220,
            HorizontalOptions = LayoutOptions.Center,
        };
        _voiceOrbCanvas.PaintSurface += OnPaintOrb;

        var voiceStatusLabel = new Label
        {
            Text = "Tap to speak",
            TextColor = Theme.TextMuted,
            FontSize = 13,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        };

        var stopVoiceButton = new Button
        {
            Text = Icons.Phone,
            FontFamily = Icons.FontFamily,
            FontSize = 28,
            BackgroundColor = Theme.Error,
            TextColor = Colors.White,
            WidthRequest = 64,
            HeightRequest = 64,
            CornerRadius = 32,
            Padding = new Thickness(0),
            HorizontalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 24, 0, 0),
        };
        stopVoiceButton.Clicked += (_, _) => _svc.StopVoiceMode();

        // Mute button
        var muteButton = new Button
        {
            Text = Icons.Microphone,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            BackgroundColor = Theme.BgElevated,
            TextColor = Colors.White,
            WidthRequest = 52,
            HeightRequest = 52,
            CornerRadius = 26,
            Padding = new Thickness(0),
            HorizontalOptions = LayoutOptions.Center,
        };

        var voiceButtonRow = new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 32,
            Children = { muteButton, stopVoiceButton },
        };

        _voiceOverlay = new Grid
        {
            BackgroundColor = Theme.BgDark,
            IsVisible = false,
            VerticalOptions = LayoutOptions.Fill,
            HorizontalOptions = LayoutOptions.Fill,
        };
        var voiceStack = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 8,
            Children = { _voiceOrbCanvas, voiceStatusLabel, _transcriptLabel, _responseLabel, voiceButtonRow },
        };
        _voiceOverlay.Children.Add(voiceStack);

        // ──── INPUT BAR ────
        _attachButton = new Button
        {
            Text = Icons.Attachment,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            BackgroundColor = Colors.Transparent,
            TextColor = Theme.TextSecondary,
            WidthRequest = 40,
            HeightRequest = 40,
            Padding = new Thickness(0),
        };

        _inputEntry = new Entry
        {
            Placeholder = "Message",
            PlaceholderColor = Theme.TextHint,
            TextColor = Colors.White,
            BackgroundColor = Colors.Transparent,
            FontSize = 15,
            Margin = new Thickness(0),
            ReturnType = ReturnType.Send,
            HorizontalOptions = LayoutOptions.Fill,
        };
        _inputEntry.Completed += OnSendMessage;
        _inputEntry.TextChanged += OnInputTextChanged;

        var commandButton = new Button
        {
            Text = "/",
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Colors.Transparent,
            TextColor = Theme.TextSecondary,
            WidthRequest = 40,
            HeightRequest = 40,
            Padding = new Thickness(0),
        };
        commandButton.Clicked += OnCommandButtonClicked;

        var inputInnerGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),     // command
                new ColumnDefinition(GridLength.Star),     // entry
                new ColumnDefinition(GridLength.Auto),     // attach
            },
            VerticalOptions = LayoutOptions.Center,
        };
        inputInnerGrid.Add(commandButton, 0, 0);
        inputInnerGrid.Add(_inputEntry, 1, 0);
        inputInnerGrid.Add(_attachButton, 2, 0);

        var inputFrame = new Frame
        {
            BackgroundColor = Theme.BgInput,
            CornerRadius = 24,
            Padding = new Thickness(4, 0),
            HasShadow = false,
            BorderColor = Theme.Border,
            HorizontalOptions = LayoutOptions.Fill,
            Content = inputInnerGrid,
        };

        _sendButton = new Button
        {
            Text = Icons.Send,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            BackgroundColor = Theme.Primary,
            TextColor = Colors.White,
            WidthRequest = 48,
            HeightRequest = 48,
            CornerRadius = 24,
            Padding = new Thickness(0),
            IsVisible = false,
        };
        _sendButton.Clicked += OnSendMessage;

        _micButton = new Button
        {
            Text = Icons.Microphone,
            FontFamily = Icons.FontFamily,
            FontSize = 22,
            BackgroundColor = Theme.Primary,
            TextColor = Colors.White,
            WidthRequest = 48,
            HeightRequest = 48,
            CornerRadius = 24,
            Padding = new Thickness(0),
        };
        _micButton.Clicked += OnMicToggle;

        _inputBar = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 6,
            Padding = new Thickness(6, 6, 6, 8),
            BackgroundColor = Theme.BgDark,
        };
        _inputBar.Add(inputFrame, 0, 0);

        var actionStack = new Grid { WidthRequest = 48, HeightRequest = 48 };
        actionStack.Children.Add(_micButton);
        actionStack.Children.Add(_sendButton);
        _inputBar.Add(actionStack, 1, 0);

        // ──── QUICK REPLY SUGGESTIONS ────
        _quickReplies = new HorizontalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(8, 6, 8, 2),
            IsVisible = false,
        };
        var quickScroll = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Content = _quickReplies,
        };

        // ──── COMMAND POPUP (WhatsApp-style bottom panel) ────
        _commandPopup = new Grid
        {
            BackgroundColor = Theme.BgElevated,
            IsVisible = false,
            Padding = new Thickness(0, 8, 0, 0),
        };
        var commandList = new VerticalStackLayout { Spacing = 0 };
        foreach (var (cmd, desc) in new[]
        {
            ("/voice", "Toggle voice mode"),
            ("/tts", "Toggle text-to-speech"),
            ("/speed", "Set TTS speed (0.5-2.0)"),
            ("/auto", "Toggle auto-approve commands"),
            ("/output", "Toggle command output display"),
            ("/run", "Execute a shell command"),
            ("/open", "Open a URL in browser"),
            ("/status", "Show connection status"),
            ("/settings", "Open settings"),
        })
        {
            var row = CreateCommandRow(cmd, desc);
            commandList.Children.Add(row);
        }
        _commandPopup.Children.Add(new ScrollView
        {
            Content = commandList,
            MaximumHeightRequest = 300,
        });

        // ──── MAIN LAYOUT ────
        _mainGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),            // header
                new RowDefinition(GridLength.Star),            // chat
                new RowDefinition(GridLength.Auto),            // typing bubble
                new RowDefinition(GridLength.Auto),            // quick replies
                new RowDefinition(GridLength.Auto),            // command popup
                new RowDefinition(GridLength.Auto),            // input bar
            },
            BackgroundColor = Theme.BgDark,
            RowSpacing = 0,
        };

        _mainGrid.Add(headerGrid, 0, 0);
        _mainGrid.Add(_chatList, 0, 1);
        _mainGrid.Add(_typingBubble, 0, 2);
        _mainGrid.Add(quickScroll, 0, 3);
        _mainGrid.Add(_commandPopup, 0, 4);
        _mainGrid.Add(_inputBar, 0, 5);

        // Voice overlay replaces chat + input
        _mainGrid.Add(_voiceOverlay, 0, 1);
        Grid.SetRowSpan(_voiceOverlay, 5);

        Content = _mainGrid;

        _svc.StateChanged += OnStateChanged;
        SessionStore.Changed += OnSessionStoreChanged;
    }

    private void OnSessionStoreChanged()
    {
        MainThread.BeginInvokeOnMainThread(RefreshUI);
    }

    private View CreateBubbleTemplate()
    {
        // System messages = centered pill
        // User messages = right-aligned purple bubble
        // K2 messages = left-aligned dark bubble

        var bubble = new Frame
        {
            CornerRadius = 16,
            Padding = new Thickness(10, 8, 10, 4),
            HasShadow = false,
            BorderColor = Colors.Transparent,
            HorizontalOptions = LayoutOptions.Fill,
        };
        bubble.SetBinding(VisualElement.BackgroundColorProperty, nameof(ChatMsg.BubbleColor));
        bubble.SetBinding(VisualElement.IsVisibleProperty, nameof(ChatMsg.IsVisible));

        var textLabel = new Label
        {
            LineBreakMode = LineBreakMode.WordWrap,
        };
        // We'll set FormattedText in a converter triggered by Text binding
        textLabel.SetBinding(Label.TextProperty, nameof(ChatMsg.Text));
        textLabel.SetBinding(Label.TextColorProperty, nameof(ChatMsg.TextColor));
        textLabel.SetBinding(Label.FontSizeProperty, nameof(ChatMsg.FontSize));

        // Use a VerticalStackLayout so we can swap in rich markdown content
        var markdownContainer = new VerticalStackLayout { Spacing = 4 };
        markdownContainer.SetBinding(BindableObject.BindingContextProperty, new Binding("."));

        // We use PropertyChanged to render markdown when Text changes
        markdownContainer.BindingContextChanged += (s, _) =>
        {
            if (s is VerticalStackLayout stack && stack.BindingContext is ChatMsg msg)
                RenderMarkdownIntoContainer(stack, msg);
        };

        // Timestamp + ticks row
        var timeLabel = new Label
        {
            FontSize = 10,
            TextColor = Theme.TextMuted,
            HorizontalOptions = LayoutOptions.End,
        };
        timeLabel.SetBinding(Label.TextProperty, nameof(ChatMsg.TimeText));

        var tickLabel = new Label
        {
            FontSize = 12,
            FontFamily = Icons.FontFamily,
            HorizontalOptions = LayoutOptions.End,
        };
        tickLabel.SetBinding(Label.TextProperty, nameof(ChatMsg.Ticks));
        tickLabel.SetBinding(Label.TextColorProperty, nameof(ChatMsg.TickColor));

        var timeRow = new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.End,
            Spacing = 2,
            Children = { timeLabel, tickLabel },
        };

        var bubbleContent = new VerticalStackLayout
        {
            Spacing = 2,
            Children = { markdownContainer, timeRow },
        };

        bubble.Content = bubbleContent;

        var container = new Grid { HorizontalOptions = LayoutOptions.Fill };
        bubble.SetBinding(View.HorizontalOptionsProperty, nameof(ChatMsg.HAlign));
        bubble.SetBinding(View.MarginProperty, nameof(ChatMsg.BubbleMargin));
        bubble.MaximumWidthRequest = 320;
        container.Children.Add(bubble);

        return container;
    }

    // ──── Markdown Renderer ────

    private static readonly Regex _boldItalicRegex = new(@"\*\*\*(.+?)\*\*\*", RegexOptions.Compiled);
    private static readonly Regex _boldRegex = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);
    private static readonly Regex _italicRegex = new(@"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)", RegexOptions.Compiled);
    private static readonly Regex _codeInlineRegex = new(@"`([^`]+)`", RegexOptions.Compiled);
    private static readonly Regex _strikeRegex = new(@"~~(.+?)~~", RegexOptions.Compiled);
    private static readonly Regex _linkRegex = new(@"\[([^\]]+)\]\(([^\)]+)\)", RegexOptions.Compiled);
    // Ultra-permissive: matches [TOOL CALL name], **Tool Call: name**, TOOL CALL name, etc.
    private static readonly Regex _toolCallLineRegex = new(@"tool[\s_\-]*call[\s:_\-]*(\S.*)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex _markdownStripRegex = new(@"[\*~`\[\]\(\)]", RegexOptions.Compiled);

    private static void RenderMarkdownIntoContainer(VerticalStackLayout container, ChatMsg msg)
    {
        container.Children.Clear();
        if (string.IsNullOrEmpty(msg.Text))
            return;

        System.Diagnostics.Debug.WriteLine($"[K2-RENDER] Full text ({msg.Text.Length} chars): {msg.Text[..Math.Min(300, msg.Text.Length)]}");

        var lines = msg.Text.Split('\n');
        int i = 0;
        while (i < lines.Length)
        {
            var line = lines[i];

            // ── Tool call marker (from API tool_use content blocks) ───
            if (line.TrimStart().StartsWith("<<<TOOL:") && line.TrimEnd().EndsWith(">>>"))
            {
                var toolName = line.TrimStart()["<<<TOOL:".Length..].TrimEnd('>');
                var bodyLines = new List<string>();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith("<<</TOOL>>>"))
                {
                    bodyLines.Add(lines[i]);
                    i++;
                }
                if (i < lines.Length) i++; // skip closing marker
                var bodyText = string.Join("\n", bodyLines).Trim();
                container.Children.Add(CreateToolCallBlock(toolName, bodyText));
                continue;
            }

            // ── [Tool Call: name] or [TOOL CALL name] inline text ───
            var strippedLine = _markdownStripRegex.Replace(line, "");
            var toolTextMatch = _toolCallLineRegex.Match(strippedLine);
            // Also try matching unstripped line as fallback
            if (!toolTextMatch.Success)
                toolTextMatch = _toolCallLineRegex.Match(line);
            if (strippedLine.Contains("tool", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("tool", StringComparison.OrdinalIgnoreCase))
            {
                System.Diagnostics.Debug.WriteLine($"[K2-TOOL] Line contains 'tool': raw='{line}' stripped='{strippedLine}' regexMatch={toolTextMatch.Success}");
            }
            if (toolTextMatch.Success)
            {
                var toolName = _markdownStripRegex.Replace(toolTextMatch.Groups[1].Value, "").Trim();
                // Collect ALL following lines as body until next tool call, double blank, or end
                var detailLines = new List<string>();
                int peek = i + 1;
                int consecutiveBlanks = 0;
                while (peek < lines.Length)
                {
                    var nextLine = lines[peek];
                    // Stop at another tool call line
                    var nextStripped = _markdownStripRegex.Replace(nextLine, "");
                    if (_toolCallLineRegex.IsMatch(nextStripped) || _toolCallLineRegex.IsMatch(nextLine)) break;
                    // Stop at <<<TOOL: markers
                    if (nextLine.TrimStart().StartsWith("<<<TOOL:")) break;
                    // Track consecutive blank lines — two blanks = stop
                    if (string.IsNullOrWhiteSpace(nextLine))
                    {
                        consecutiveBlanks++;
                        if (consecutiveBlanks >= 2) break;
                        detailLines.Add(nextLine);
                        peek++;
                        continue;
                    }
                    consecutiveBlanks = 0;
                    detailLines.Add(nextLine);
                    peek++;
                }
                i = peek;
                var bodyText = string.Join("\n", detailLines).Trim();
                container.Children.Add(CreateToolCallBlock(toolName, bodyText));
                continue;
            }

            // ── Fenced code block ───
            if (line.TrimStart().StartsWith("```"))
            {
                var lang = line.TrimStart().Length > 3 ? line.TrimStart()[3..].Trim() : "";
                var codeLines = new List<string>();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith("```"))
                {
                    codeLines.Add(lines[i]);
                    i++;
                }
                if (i < lines.Length) i++; // skip closing ```

                var codeText = string.Join("\n", codeLines);

                // Render ```run blocks as collapsible tool call cards
                if (lang.Equals("run", StringComparison.OrdinalIgnoreCase))
                {
                    container.Children.Add(CreateToolCallBlock("run", codeText));
                    continue;
                }

                // Language badge
                var codeHeader = new Grid
                {
                    BackgroundColor = Color.FromArgb("#1A1A2E"),
                    Padding = new Thickness(10, 4),
                    ColumnDefinitions =
                    {
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto),
                    },
                };

                if (!string.IsNullOrEmpty(lang))
                {
                    codeHeader.Add(new Label
                    {
                        Text = lang,
                        TextColor = Theme.AccentLavender,
                        FontSize = 10,
                        FontAttributes = FontAttributes.Bold,
                        VerticalTextAlignment = TextAlignment.Center,
                    }, 0, 0);
                }

                // Copy button
                var copyLabel = new Label
                {
                    Text = Icons.ContentCopy,
                    FontFamily = Icons.FontFamily,
                    FontSize = 14,
                    TextColor = Theme.TextMuted,
                    VerticalTextAlignment = TextAlignment.Center,
                };
                var copyTap = new TapGestureRecognizer();
                var capturedCode = codeText;
                copyTap.Tapped += async (_, _) =>
                {
                    await Clipboard.Default.SetTextAsync(capturedCode);
                    copyLabel.Text = Icons.Check;
                    await Task.Delay(1500);
                    copyLabel.Text = Icons.ContentCopy;
                };
                copyLabel.GestureRecognizers.Add(copyTap);
                codeHeader.Add(copyLabel, 1, 0);

                var codeLabel = new Label
                {
                    Text = codeText,
                    TextColor = Color.FromArgb("#E0E0E0"),
                    BackgroundColor = Color.FromArgb("#0D0D1A"),
                    FontFamily = "monospace",
                    FontSize = 12,
                    LineBreakMode = LineBreakMode.WordWrap,
                    Padding = new Thickness(10, 8),
                };

                var codeBlock = new Border
                {
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                    Stroke = Color.FromArgb("#2A2A3E"),
                    StrokeThickness = 1,
                    BackgroundColor = Color.FromArgb("#0D0D1A"),
                    Padding = 0,
                    Margin = new Thickness(0, 4),
                    Content = new VerticalStackLayout
                    {
                        Spacing = 0,
                        Children = { codeHeader, codeLabel },
                    },
                };
                container.Children.Add(codeBlock);
                continue;
            }

            // ── Heading ───
            if (line.StartsWith("### "))
            {
                container.Children.Add(new Label
                {
                    Text = line[4..],
                    TextColor = Colors.White,
                    FontSize = msg.FontSize + 2,
                    FontAttributes = FontAttributes.Bold,
                    Margin = new Thickness(0, 6, 0, 2),
                    LineBreakMode = LineBreakMode.WordWrap,
                });
                i++;
                continue;
            }
            if (line.StartsWith("## "))
            {
                container.Children.Add(new Label
                {
                    Text = line[3..],
                    TextColor = Colors.White,
                    FontSize = msg.FontSize + 4,
                    FontAttributes = FontAttributes.Bold,
                    Margin = new Thickness(0, 8, 0, 2),
                    LineBreakMode = LineBreakMode.WordWrap,
                });
                i++;
                continue;
            }
            if (line.StartsWith("# "))
            {
                container.Children.Add(new Label
                {
                    Text = line[2..],
                    TextColor = Colors.White,
                    FontSize = msg.FontSize + 6,
                    FontAttributes = FontAttributes.Bold,
                    Margin = new Thickness(0, 8, 0, 4),
                    LineBreakMode = LineBreakMode.WordWrap,
                });
                i++;
                continue;
            }

            // ── Horizontal rule ───
            if (line.Trim() is "---" or "***" or "___")
            {
                container.Children.Add(new BoxView
                {
                    Color = Theme.Separator,
                    HeightRequest = 1,
                    Margin = new Thickness(0, 6),
                });
                i++;
                continue;
            }

            // ── Blockquote ───
            if (line.TrimStart().StartsWith("> "))
            {
                var quoteLines = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith("> "))
                {
                    quoteLines.Add(lines[i].TrimStart()[2..]);
                    i++;
                }
                var quoteLabel = CreateFormattedLabel(string.Join("\n", quoteLines), msg.FontSize, Color.FromArgb("#B0B0C0"));
                var quoteBlock = new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition(new GridLength(3)),
                        new ColumnDefinition(GridLength.Star),
                    },
                    Margin = new Thickness(0, 4),
                };
                quoteBlock.Add(new BoxView
                {
                    Color = Theme.AccentLavender,
                    WidthRequest = 3,
                    VerticalOptions = LayoutOptions.Fill,
                }, 0, 0);
                quoteBlock.Add(new Frame
                {
                    Content = quoteLabel,
                    BackgroundColor = Color.FromArgb("#1A1A2E"),
                    Padding = new Thickness(10, 6),
                    CornerRadius = 0,
                    HasShadow = false,
                    BorderColor = Colors.Transparent,
                }, 1, 0);
                container.Children.Add(quoteBlock);
                continue;
            }

            // ── Unordered list (- or *) ───
            if (Regex.IsMatch(line.TrimStart(), @"^[\-\*] "))
            {
                while (i < lines.Length && Regex.IsMatch(lines[i].TrimStart(), @"^[\-\*] "))
                {
                    var itemText = Regex.Replace(lines[i].TrimStart(), @"^[\-\*] ", "");
                    var bullet = new HorizontalStackLayout
                    {
                        Spacing = 6,
                        Margin = new Thickness(4, 1),
                        Children =
                        {
                            new Label { Text = "•", TextColor = Theme.AccentLavender, FontSize = msg.FontSize, VerticalTextAlignment = TextAlignment.Start, WidthRequest = 14 },
                            CreateFormattedLabel(itemText, msg.FontSize, msg.TextColor),
                        },
                    };
                    container.Children.Add(bullet);
                    i++;
                }
                continue;
            }

            // ── Ordered list (1. 2. etc) ───
            if (Regex.IsMatch(line.TrimStart(), @"^\d+\. "))
            {
                while (i < lines.Length && Regex.IsMatch(lines[i].TrimStart(), @"^\d+\. "))
                {
                    var match = Regex.Match(lines[i].TrimStart(), @"^(\d+)\. (.*)");
                    if (match.Success)
                    {
                        var num = match.Groups[1].Value;
                        var itemText = match.Groups[2].Value;
                        var row = new HorizontalStackLayout
                        {
                            Spacing = 6,
                            Margin = new Thickness(4, 1),
                            Children =
                            {
                                new Label { Text = $"{num}.", TextColor = Theme.AccentLavender, FontSize = msg.FontSize, VerticalTextAlignment = TextAlignment.Start, WidthRequest = 20, HorizontalTextAlignment = TextAlignment.End },
                                CreateFormattedLabel(itemText, msg.FontSize, msg.TextColor),
                            },
                        };
                        container.Children.Add(row);
                    }
                    i++;
                }
                continue;
            }

            // ── Empty line = spacer ───
            if (string.IsNullOrWhiteSpace(line))
            {
                container.Children.Add(new BoxView { HeightRequest = 4, Color = Colors.Transparent });
                i++;
                continue;
            }

            // ── Regular paragraph with inline formatting ───
            container.Children.Add(CreateFormattedLabel(line, msg.FontSize, msg.TextColor));
            i++;
        }

        // Fallback: if nothing rendered, show plain text
        if (container.Children.Count == 0)
        {
            container.Children.Add(new Label
            {
                Text = msg.Text,
                TextColor = msg.TextColor,
                FontSize = msg.FontSize,
                LineBreakMode = LineBreakMode.WordWrap,
            });
        }
    }

    /// <summary>Creates a Label with FormattedString supporting bold, italic, code, strikethrough, and links.</summary>
    private static Label CreateFormattedLabel(string text, double fontSize, Color defaultColor)
    {
        var label = new Label
        {
            LineBreakMode = LineBreakMode.WordWrap,
            FormattedText = ParseInlineFormatting(text, fontSize, defaultColor),
        };
        return label;
    }

    private static FormattedString ParseInlineFormatting(string text, double fontSize, Color defaultColor)
    {
        var fs = new FormattedString();

        // Process text into segments with formatting markers
        // Order matters: bold+italic first, then bold, then italic, then code, then strikethrough, then links
        var segments = new List<(string Text, bool Bold, bool Italic, bool Code, bool Strike, string? Url)>();
        ParseSegments(text, segments);

        foreach (var seg in segments)
        {
            var span = new Span
            {
                Text = seg.Text,
                FontSize = seg.Code ? fontSize - 1 : fontSize,
                TextColor = seg.Code ? Color.FromArgb("#CE9178") : seg.Url != null ? Theme.AccentLavender : defaultColor,
                FontAttributes = (seg.Bold ? FontAttributes.Bold : FontAttributes.None) | (seg.Italic ? FontAttributes.Italic : FontAttributes.None),
                TextDecorations = seg.Strike ? TextDecorations.Strikethrough : TextDecorations.None,
                BackgroundColor = seg.Code ? Color.FromArgb("#1E1E2E") : Colors.Transparent,
            };

            if (seg.Url != null)
            {
                var tap = new TapGestureRecognizer();
                var url = seg.Url;
                tap.Tapped += async (_, _) =>
                {
                    try { await Launcher.Default.OpenAsync(new Uri(url)); } catch { }
                };
                span.GestureRecognizers.Add(tap);
            }

            fs.Spans.Add(span);
        }

        if (fs.Spans.Count == 0)
            fs.Spans.Add(new Span { Text = text, FontSize = fontSize, TextColor = defaultColor });

        return fs;
    }

    private static void ParseSegments(string text, List<(string Text, bool Bold, bool Italic, bool Code, bool Strike, string? Url)> segments)
    {
        // Replace markers with sentinel chars for splitting
        // Process in priority order to handle nested formatting
        var parts = new List<(int Start, int End, string Content, bool Bold, bool Italic, bool Code, bool Strike, string? Url)>();

        // Find all inline patterns and their positions
        var allMatches = new List<(int Start, int End, string Content, bool Bold, bool Italic, bool Code, bool Strike, string? Url)>();

        foreach (Match m in _linkRegex.Matches(text))
            allMatches.Add((m.Index, m.Index + m.Length, m.Groups[1].Value, false, false, false, false, m.Groups[2].Value));
        foreach (Match m in _boldItalicRegex.Matches(text))
            if (!IsOverlapping(allMatches, m.Index, m.Index + m.Length))
                allMatches.Add((m.Index, m.Index + m.Length, m.Groups[1].Value, true, true, false, false, null));
        foreach (Match m in _boldRegex.Matches(text))
            if (!IsOverlapping(allMatches, m.Index, m.Index + m.Length))
                allMatches.Add((m.Index, m.Index + m.Length, m.Groups[1].Value, true, false, false, false, null));
        foreach (Match m in _italicRegex.Matches(text))
            if (!IsOverlapping(allMatches, m.Index, m.Index + m.Length))
                allMatches.Add((m.Index, m.Index + m.Length, m.Groups[1].Value, false, true, false, false, null));
        foreach (Match m in _codeInlineRegex.Matches(text))
            if (!IsOverlapping(allMatches, m.Index, m.Index + m.Length))
                allMatches.Add((m.Index, m.Index + m.Length, m.Groups[1].Value, false, false, true, false, null));
        foreach (Match m in _strikeRegex.Matches(text))
            if (!IsOverlapping(allMatches, m.Index, m.Index + m.Length))
                allMatches.Add((m.Index, m.Index + m.Length, m.Groups[1].Value, false, false, false, true, null));

        allMatches.Sort((a, b) => a.Start.CompareTo(b.Start));

        int pos = 0;
        foreach (var match in allMatches)
        {
            if (match.Start > pos)
                segments.Add((text[pos..match.Start], false, false, false, false, null));
            segments.Add((match.Content, match.Bold, match.Italic, match.Code, match.Strike, match.Url));
            pos = match.End;
        }
        if (pos < text.Length)
            segments.Add((text[pos..], false, false, false, false, null));
    }

    private static bool IsOverlapping(List<(int Start, int End, string Content, bool Bold, bool Italic, bool Code, bool Strike, string? Url)> existing, int start, int end)
    {
        foreach (var e in existing)
        {
            if (start < e.End && end > e.Start) return true;
        }
        return false;
    }

    /// <summary>Creates a collapsible tool call card with wrench icon, tool name, and expandable body.</summary>
    private static View CreateToolCallBlock(string toolName, string bodyText)
    {
        bool isExpanded = false;

        var iconLabel = new Label
        {
            Text = Icons.Wrench,
            FontFamily = Icons.FontFamily,
            FontSize = 14,
            TextColor = Theme.AccentLavender,
            VerticalTextAlignment = TextAlignment.Center,
        };

        var nameLabel = new Label
        {
            Text = toolName,
            TextColor = Theme.AccentLavender,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.TailTruncation,
        };

        bool hasBody = !string.IsNullOrWhiteSpace(bodyText);

        var chevronLabel = new Label
        {
            Text = Icons.ChevronDown,
            FontFamily = Icons.FontFamily,
            FontSize = 18,
            TextColor = Theme.TextMuted,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.End,
            IsVisible = hasBody,
        };

        var headerRow = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),   // icon
                new ColumnDefinition(GridLength.Star),   // name
                new ColumnDefinition(GridLength.Auto),   // chevron
            },
            ColumnSpacing = 8,
            Padding = new Thickness(10, 8),
            BackgroundColor = Color.FromArgb("#161625"),
        };
        headerRow.Add(iconLabel, 0, 0);
        headerRow.Add(nameLabel, 1, 0);
        headerRow.Add(chevronLabel, 2, 0);

        var bodyLabel = new Label
        {
            Text = bodyText,
            TextColor = Color.FromArgb("#C0C0D0"),
            FontFamily = "monospace",
            FontSize = 11,
            LineBreakMode = LineBreakMode.WordWrap,
            Padding = new Thickness(10, 8),
        };

        var bodyContainer = new VerticalStackLayout
        {
            IsVisible = false,
            BackgroundColor = Color.FromArgb("#0D0D1A"),
            Children =
            {
                new BoxView { Color = Color.FromArgb("#2A2A3E"), HeightRequest = 1 },
                bodyLabel,
            },
        };

        if (hasBody)
        {
            var tapGesture = new TapGestureRecognizer();
            tapGesture.Tapped += (_, _) =>
            {
                isExpanded = !isExpanded;
                bodyContainer.IsVisible = isExpanded;
                chevronLabel.Text = isExpanded ? Icons.ChevronUp : Icons.ChevronDown;
            };
            headerRow.GestureRecognizers.Add(tapGesture);
        }

        return new Border
        {
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
            Stroke = Color.FromArgb("#2A2A3E"),
            StrokeThickness = 1,
            BackgroundColor = Color.FromArgb("#161625"),
            Padding = 0,
            Margin = new Thickness(0, 4),
            Content = new VerticalStackLayout
            {
                Spacing = 0,
                Children = { headerRow, bodyContainer },
            },
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (_animTimer is null)
        {
            _animTimer = Dispatcher.CreateTimer();
            _animTimer.Interval = TimeSpan.FromMilliseconds(33);
            _animTimer.Tick += (_, _) =>
            {
                _orbCanvas.InvalidateSurface();
                if (_voiceLayout) _voiceOrbCanvas.InvalidateSurface();
                if (_typingBubble.IsVisible)
                {
                    _typingFrame++;
                    int f = _typingFrame % 40;
                    _typingDot1.TranslationY = (f >= 0 && f < 10) ? Math.Sin(f / 10.0 * Math.PI) * -5 : 0;
                    _typingDot2.TranslationY = (f >= 5 && f < 15) ? Math.Sin((f - 5) / 10.0 * Math.PI) * -5 : 0;
                    _typingDot3.TranslationY = (f >= 10 && f < 20) ? Math.Sin((f - 10) / 10.0 * Math.PI) * -5 : 0;
                }
            };
        }
        _animTimer.Start();

        // Rebuild chat bubbles from session-specific store
        RebuildFromSession();

        // Always scroll to bottom when entering chat
        if (_chatMessages.Count > 0)
            _chatList.ScrollTo(_chatMessages.Count - 1, position: ScrollToPosition.End, animate: false);

        // Set K2Service active session so sends go to the right one
        _svc.ActiveSessionKey = !string.IsNullOrEmpty(_sessionKey) ? _sessionKey : Config.SessionKey;

        await RequestAllPermissionsAsync();

        if (!_svc.IsConnected && !_svc.IsReconnecting)
            await _svc.ConnectAsync();

        // Ensure this session is subscribed and has history
        var activeKey = _svc.ActiveSessionKey;
        var activeSession = SessionStore.GetOrCreate(activeKey);
        if (!activeSession.IsSubscribed && _svc.IsConnected)
        {
            try
            {
                await _svc.Client.SubscribeSessionAsync(activeKey);
                activeSession.IsSubscribed = true;
            }
            catch { }
        }
        // Fetch history for this session if it has no messages
        if (activeSession.GetMessages().Count == 0 && _svc.IsConnected)
        {
            _ = Task.Run(async () =>
            {
                try { await _svc.FetchSessionHistoryAsync(activeKey); }
                catch { }
            });
        }

        // Auto-start voice mode when launched from widget
#if ANDROID
        if (K2.MainActivity.PendingVoiceMode)
        {
            K2.MainActivity.PendingVoiceMode = false;
            if (!_svc.VoiceMode)
                _svc.StartVoiceMode();
        }
#endif
    }

    private static async Task RequestAllPermissionsAsync()
    {
        await RequestPermissionAsync<Permissions.Microphone>();
        await RequestPermissionAsync<Permissions.Camera>();
#if ANDROID
        if (Android.OS.Build.VERSION.SdkInt >= Android.OS.BuildVersionCodes.Tiramisu)
            await RequestPermissionAsync<Permissions.PostNotifications>();
#endif
    }

    private static async Task RequestPermissionAsync<T>() where T : Permissions.BasePermission, new()
    {
        var status = await Permissions.CheckStatusAsync<T>();
        if (status != PermissionStatus.Granted)
            await Permissions.RequestAsync<T>();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _animTimer?.Stop();
    }

    private void OnPaintOrb(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        var snap = _svc.OrbState.Snapshot();
        OrbRenderer.DrawOrb(canvas, e.Info.Width, e.Info.Height, snap);
    }

    private void OnStateChanged()
    {
        MainThread.BeginInvokeOnMainThread(RefreshUI);
    }

    private long _lastMessageVersion;

    private static ChatMsg CreateBubble(string role, string text, string style)
    {
        bool showSys = Config.ShowSystemMessages;

        return role switch
        {
            "You" => new ChatMsg
            {
                Text = text,
                Role = role,
                TextColor = Colors.White,
                BubbleColor = Theme.BubbleUser,
                HAlign = LayoutOptions.End,
                BubbleMargin = new Thickness(56, 2, 8, 2),
                FontSize = Config.FontSize,
                IsRead = true,
                SenderName = Config.UserDisplayName,
            },
            "K2" => new ChatMsg
            {
                Text = text,
                Role = role,
                TextColor = Colors.White,
                BubbleColor = Theme.BubbleK2,
                HAlign = LayoutOptions.Start,
                BubbleMargin = new Thickness(8, 2, 56, 2),
                FontSize = Config.FontSize,
                SenderName = "K2",
            },
            _ => new ChatMsg  // sys, out, err
            {
                Text = text,
                Role = role,
                TextColor = Theme.StyleColor(style),
                BubbleColor = role == "err" ? Color.FromArgb("#2A1525") : Theme.BubbleSystem,
                HAlign = LayoutOptions.Center,
                BubbleMargin = new Thickness(40, 3, 40, 3),
                FontSize = 12,
                TextAlign = TextAlignment.Center,
                IsVisible = showSys,
            },
        };
    }

    private void RefreshUI()
    {
        var snap = _svc.OrbState.Snapshot();

        // Header status text
        bool connected = _svc.IsConnected;
        string statusText = snap.Phase switch
        {
            OrbState.TextThinking => "typing...",
            OrbState.TextSpeaking => "speaking...",
            OrbState.Processing => "processing...",
            OrbState.Listening => "listening...",
            OrbState.SpeakingIn => "hearing you...",
            OrbState.SpeakingOut => "speaking...",
            _ when _svc.IsReconnecting => "reconnecting...",
            _ when !connected => "offline",
            _ => "online",
        };
        _headerStatus.Text = statusText;
        _headerStatus.TextColor = statusText == "online" ? Theme.AccentPurple
            : statusText == "offline" ? Theme.Error
            : statusText == "reconnecting..." ? Theme.Warning
            : Theme.AccentLavender;

        // Voice overlay — hides input bar when active
        bool wantVoice = _svc.VoiceMode;
        if (wantVoice != _voiceLayout)
        {
            _voiceLayout = wantVoice;
            _voiceOverlay.IsVisible = wantVoice;
            _inputBar.IsVisible = !wantVoice;
        }

        // Typing bubble
        bool isThinking = snap.Phase is OrbState.TextThinking or OrbState.Processing;
        _typingBubble.IsVisible = isThinking && !_voiceLayout;

        if (_voiceLayout)
        {
            _transcriptLabel.Text = !string.IsNullOrEmpty(snap.Transcript)
                ? $"\"{snap.Transcript}\"" : "Listening...";
            _responseLabel.Text = !string.IsNullOrEmpty(snap.Response)
                ? snap.Response : "";
        }

        // Chat messages — detect any change via session version counter
        var activeKey = !string.IsNullOrEmpty(_sessionKey) ? _sessionKey : Config.SessionKey;
        var session = SessionStore.GetOrCreate(activeKey);
        if (session.MessageVersion != _lastSessionMsgVersion)
        {
            _lastSessionMsgVersion = session.MessageVersion;

            _chatMessages.Clear();
            foreach (var (role, text, style) in session.GetMessages())
                _chatMessages.Add(CreateBubble(role, text, style));

            // Also add any system messages from OrbState that aren't session-specific
            if (snap.MessageVersion != _lastMessageVersion)
            {
                _lastMessageVersion = snap.MessageVersion;
                foreach (var (role, text, style) in snap.Messages)
                {
                    if (role is "sys" or "out" or "err")
                        _chatMessages.Add(CreateBubble(role, text, style));
                }
            }

            // Auto-scroll to bottom
            if (_chatMessages.Count > 0)
                _chatList.ScrollTo(_chatMessages.Count - 1, position: ScrollToPosition.End, animate: false);

            // Show quick reply chips after K2 message
            var sessionMsgs = session.GetMessages();
            if (sessionMsgs.Count > 0)
            {
                var last = sessionMsgs[^1];
                if (last.Role == "K2" && !_voiceLayout)
                    ShowQuickReplies();
            }
        }
    }

    private void ShowQuickReplies()
    {
        _quickReplies.Children.Clear();
        foreach (var text in new[] { "Tell me more", "Thanks!", "Explain further", "What else?" })
            _quickReplies.Children.Add(CreateQuickChip(text));
        _quickReplies.IsVisible = true;
    }

    private Border CreateQuickChip(string text)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 13,
            TextColor = Theme.ChipText,
            VerticalTextAlignment = TextAlignment.Center,
            Padding = new Thickness(14, 6),
        };
        var border = new Border
        {
            Content = label,
            BackgroundColor = Theme.ChipBg,
            Stroke = Theme.ChipBorder,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            Padding = 0,
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (s, e) =>
        {
            _quickReplies.IsVisible = false;
            _inputEntry.Text = "";
            await _svc.HandleInputAsync(text);
        };
        border.GestureRecognizers.Add(tap);
        return border;
    }

    private void OnInputTextChanged(object? sender, TextChangedEventArgs e)
    {
        bool hasText = !string.IsNullOrWhiteSpace(e.NewTextValue);
        _sendButton.IsVisible = hasText;
        _micButton.IsVisible = !hasText;
        if (hasText) _quickReplies.IsVisible = false;
    }

    private async void OnSendMessage(object? sender, EventArgs e)
    {
        string text = _inputEntry.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text)) return;
        _inputEntry.Text = "";
        _inputEntry.Focus();
        _quickReplies.IsVisible = false;
        await _svc.HandleInputAsync(text);
    }

    private async void OnMicToggle(object? sender, EventArgs e)
    {
        if (_svc.VoiceMode)
        {
            _svc.StopVoiceMode();
        }
        else
        {
            var status = await Permissions.CheckStatusAsync<Permissions.Microphone>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.Microphone>();

            if (status == PermissionStatus.Granted)
                _svc.StartVoiceMode();
            else
                _svc.OrbState.AddMessage("sys", "Microphone permission denied", "red");
        }
    }

    // ──── IQueryAttributable — receive sessionKey from navigation ────

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("sessionKey", out var sk) && sk is string key && !string.IsNullOrEmpty(key))
        {
            _sessionKey = Uri.UnescapeDataString(key);
            var session = SessionStore.GetOrCreate(_sessionKey);
            _headerName.Text = session.DisplayName;
            _svc.ActiveSessionKey = _sessionKey;
        }
        else
        {
            _sessionKey = Config.SessionKey;
            _svc.ActiveSessionKey = Config.SessionKey;
        }
        // Rebuild messages for the new session
        RebuildFromSession();
    }

    private void RebuildFromSession()
    {
        var activeKey = !string.IsNullOrEmpty(_sessionKey) ? _sessionKey : Config.SessionKey;
        var session = SessionStore.GetOrCreate(activeKey);
        _lastSessionMsgVersion = session.MessageVersion;

        _chatMessages.Clear();
        foreach (var (role, text, style) in session.GetMessages())
            _chatMessages.Add(CreateBubble(role, text, style));

        if (_chatMessages.Count > 0)
            _chatList.ScrollTo(_chatMessages.Count - 1, position: ScrollToPosition.End, animate: false);
    }

    // ──── Connection status orb ────

    private void OnPaintConnectionOrb(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        float w = e.Info.Width;
        float h = e.Info.Height;
        float cx = w / 2f;
        float cy = h / 2f;
        float r = Math.Min(w, h) / 2f - 2;

        bool connected = _svc.IsConnected;
        bool reconnecting = _svc.IsReconnecting;

        // Outer ring
        using var ringPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.5f,
            Color = connected ? new SKColor(0x7C, 0x4D, 0xFF)     // purple = connected
                    : reconnecting ? new SKColor(0xFF, 0xD7, 0x40) // yellow = reconnecting
                    : new SKColor(0xFF, 0x52, 0x52),               // red = disconnected
        };
        canvas.DrawCircle(cx, cy, r, ringPaint);

        // Inner filled circle
        using var fillPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = connected ? new SKColor(0x7C, 0x4D, 0xFF, 0x60)
                    : reconnecting ? new SKColor(0xFF, 0xD7, 0x40, 0x40)
                    : new SKColor(0xFF, 0x52, 0x52, 0x40),
        };
        canvas.DrawCircle(cx, cy, r * 0.6f, fillPaint);

        // Center dot
        using var dotPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = connected ? new SKColor(0x7C, 0x4D, 0xFF)
                    : reconnecting ? new SKColor(0xFF, 0xD7, 0x40)
                    : new SKColor(0xFF, 0x52, 0x52),
        };
        canvas.DrawCircle(cx, cy, r * 0.25f, dotPaint);
    }

    // ──── Command popup ────

    private void OnCommandButtonClicked(object? sender, EventArgs e)
    {
        _commandPopup.IsVisible = !_commandPopup.IsVisible;
        if (_commandPopup.IsVisible)
            _quickReplies.IsVisible = false;
    }

    private View CreateCommandRow(string command, string description)
    {
        var cmdLabel = new Label
        {
            Text = command,
            TextColor = Theme.AccentLavender,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center,
            WidthRequest = 90,
        };
        var descLabel = new Label
        {
            Text = description,
            TextColor = Theme.TextSecondary,
            FontSize = 13,
            VerticalTextAlignment = TextAlignment.Center,
        };
        var row = new HorizontalStackLayout
        {
            Spacing = 12,
            Padding = new Thickness(16, 12),
            Children = { cmdLabel, descLabel },
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            _commandPopup.IsVisible = false;
            if (command == "/settings")
            {
                await Shell.Current.GoToAsync(nameof(SettingsPage));
                return;
            }
            _inputEntry.Text = command + " ";
            _inputEntry.Focus();
            _inputEntry.CursorPosition = _inputEntry.Text.Length;
        };
        row.GestureRecognizers.Add(tap);
        return row;
    }
}
