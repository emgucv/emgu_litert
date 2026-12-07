//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Microsoft.Maui.Controls.Shapes;

namespace Maui.Demo.Lite;

/// <summary>
/// Shared look and feel of the demo, matching the Emgu CV MAUI demo: a plain storefront (white with black type, or the
/// reverse in dark mode), grey details, pill-shaped buttons and tags, giant lowercase page titles. Pages read the colours
/// when they are built; App rebuilds them when the light / dark setting changes.
/// </summary>
internal static class Theme
{
    // ---------- Palette (the Emgu CV demo's DemoTheme) ----------
    /// <summary>True when the phone / computer is in dark mode.</summary>
    public static bool IsDark => Application.Current?.RequestedTheme == AppTheme.Dark;

    private static Color Pick(string light, string dark) => Color.FromArgb(IsDark ? dark : light);

    public static Color PageBackground => Pick("#FFFFFF", "#0D0D0D");
    // Cards are flat grey "wells" on the page, as the Emgu CV demo's panels.
    public static Color CardBackground => Pick("#F5F5F3", "#161616");
    public static Color PrimaryText => Pick("#0E0E0E", "#F4F4F2");
    public static Color SecondaryText => Pick("#6B6B6B", "#A3A3A3");
    // "Faint" text: captions, chevrons, placeholders.
    public static Color MutedText => Pick("#9A9A9A", "#6E6E6E");
    // Buttons, selections and links use the main text colour (black, or white in dark mode).
    public static Color Accent => PrimaryText;
    // Text and icons drawn on an Accent-coloured pill.
    public static Color OnAccent => PageBackground;
    public static Color RowBorder => Pick("#ECECEA", "#232323");
    // Fill for chips, tags, secondary buttons and icon tiles.
    public static Color TileBackground => Pick("#ECECE8", "#242424");
    // Backdrop behind photos, inside a card.
    public static Color ImageBackground => Pick("#FFFFFF", "#0D0D0D");
    public static Color Chevron => MutedText;
    public static Color Success => Pick("#207B36", "#2BA84A");
    public static Color Danger => Pick("#D02828", "#E36C6C");
    // Half-see-through page colour behind loading spinners.
    public static Color LoadingVeil => Pick("#B3FFFFFF", "#B30D0D0D");
    // The grab handle at the top of bottom sheets.
    public static Color SheetHandle => Pick("#D4D4D4", "#444444");
    // The one accent colour (lime): only for "live" / status marks, as in the Emgu CV demo.
    public static readonly Color Lime = Color.FromArgb("#D4FF3A");
    // "On device" dot.
    public static readonly Color StatusGreen = Color.FromArgb("#22C55E");
    // Dark glass behind controls on top of the camera picture.
    public static readonly Color PhotoBadgeBackground = Color.FromArgb("#B3111111");

    public const string BodyFont = "InterRegular";
    public const string TitleFont = "InterSemiBold";
    // Extra-bold display face for the huge lowercase hero / page titles.
    public const string HeroFont = "InterDisplayExtraBold";
    public const string IconFont = "MaterialSymbols";

    // ---------- Material Symbols glyphs (the bundled font is a subset) ----------
    public const string GlyphInfo = "";         // info
    public const string GlyphChevronLeft = "";  // chevron_left
    public const string GlyphChevronRight = ""; // chevron_right
    public const string GlyphExpandMore = "";   // expand_more
    public const string GlyphCheck = "";        // check_circle
    public const string GlyphImage = "";        // image
    public const string GlyphPlay = "";         // play_arrow
    public const string GlyphClose = "";        // close
    public const string GlyphCamera = "";       // photo_camera
    public const string GlyphPets = "";         // pets
    public const string GlyphDetect = "";       // crop_free
    public const string GlyphSparkle = "";      // auto_awesome
    public const string GlyphWidgets = "";      // widgets
    public const string GlyphText = "";         // text_fields
    public const string GlyphSettings = "";     // settings
    public const string GlyphWand = "";         // auto_fix_high
    public const string GlyphGrid = "";         // grid_on

    // Material icon outlines (Apache 2.0, 24x24 viewbox) for states the bundled icon font subset has no glyph for.
    public const string PathDevice = "M17 1.01L7 1c-1.1 0-2 .9-2 2v18c0 1.1.9 2 2 2h10c1.1 0 2-.9 2-2V3c0-1.1-.9-1.99-2-1.99zM17 19H7V5h10v14z";
    public const string PathCloudDownload = "M19.35 10.04C18.67 6.59 15.64 4 12 4 9.11 4 6.6 5.64 5.35 8.04 2.34 8.36 0 10.91 0 14c0 3.31 2.69 6 6 6h13c2.76 0 5-2.24 5-5 0-2.64-2.05-4.78-4.65-4.96zM17 13l-5 5-5-5h3V9h4v4h3z";
    public const string PathSearch = "M15.5 14h-.79l-.28-.27C15.41 12.59 16 11.11 16 9.5 16 5.91 13.09 3 9.5 3S3 5.91 3 9.5 5.91 16 9.5 16c1.61 0 3.09-.59 4.23-1.57l.27.28v.79l5 4.99L20.49 19l-4.99-5zm-6 0C7.01 14 5 11.99 5 9.5S7.01 5 9.5 5 14 7.01 14 9.5 11.99 14 9.5 14z";
    /// <summary>ClassId for an Entry drawn without the native border (see MauiProgram).</summary>
    public const string BorderlessEntry = "borderless";
    public const string PathPause = "M6 19h4V5H6v14zm8-14v14h4V5h-4z";

    public static Microsoft.Maui.Controls.Shapes.Path MakePathIcon(string pathData, Color color, double size)
    {
        var path = new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = (Microsoft.Maui.Controls.Shapes.Geometry)new Microsoft.Maui.Controls.Shapes.PathGeometryConverter().ConvertFromInvariantString(pathData),
            Fill = new SolidColorBrush(color),
            Aspect = Stretch.Uniform,
            WidthRequest = size,
            HeightRequest = size,
            VerticalOptions = LayoutOptions.Center
        };
        // The state is also in the row's text.
        SemanticProperties.SetDescription(path, null);
        AutomationProperties.SetIsInAccessibleTree(path, false);
        return path;
    }

    public static Image MakeIcon(string glyph, Color color, double size) => new Image
    {
        Source = new FontImageSource { FontFamily = IconFont, Glyph = glyph, Color = color, Size = size },
        WidthRequest = size,
        HeightRequest = size,
        VerticalOptions = LayoutOptions.Center,
        HorizontalOptions = LayoutOptions.Center
    };

    public static ImageSource MakeGlyphSource(string glyph, Color color, double size) =>
        new FontImageSource { FontFamily = IconFont, Glyph = glyph, Color = color, Size = size };

    public static void OnTap(this View view, Action action)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (s, e) => action();
        view.GestureRecognizers.Add(tap);
    }

    // An async tap (the overload async lambdas pick): taps while it runs are ignored (a double tap pushed a page twice),
    // and a failure is shown instead of ending the app (an async void handler's exception does).
    public static void OnTap(this View view, Func<Task> action)
    {
        bool busy = false;
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (s, e) =>
        {
            if (busy)
                return;
            busy = true;
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                UiStallWatchdog.Mark("Tap failed: " + ex.Message);
                Page page = view.Window?.Page;
                if (page != null)
                    await page.DisplayAlertAsync("Something went wrong", ex.Message, "OK");
            }
            finally
            {
                busy = false;
            }
        };
        view.GestureRecognizers.Add(tap);
    }

    /// <summary>Desktop hover: dim slightly while the pointer is over the view (as the Emgu CV demo).</summary>
    public static void AddHover(View view)
    {
        var hover = new PointerGestureRecognizer();
        hover.PointerEntered += (s, e) => view.Opacity = 0.82;
        hover.PointerExited += (s, e) => view.Opacity = 1;
        view.GestureRecognizers.Add(hover);
    }

    /// <summary>Flat grey panel with no border (the Emgu CV demo's "well").</summary>
    public static Border Card(View content, double padding = 16) => new Border
    {
        BackgroundColor = CardBackground,
        Stroke = Colors.Transparent,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22) },
        Padding = new Thickness(padding),
        Content = content
    };

    /// <summary>
    /// A <see cref="Label.CharacterSpacing"/> of <paramref name="em"/> em (a fraction of the font size; negative tightens) for a label of
    /// <paramref name="fontSize"/>. Android's handler turns the spacing into em by dividing it by 12 whatever the font size, so a spacing
    /// computed from the size (-size * 0.05) made the big titles run into each other there ("emgulitert"). Windows' handler does the
    /// same with 16 (WinUI's CharacterSpacing is in thousandths of an em: MAUI's ToEm multiplies by 0.0624 * 1000), so the hero
    /// titles overlapped there too ("emgu" drawn as "eg"); iOS and Mac Catalyst take the spacing in points.
    /// </summary>
    public static double Tracking(double fontSize, double em)
    {
#if ANDROID
        return em * 12;
#elif WINDOWS
        return em * 16;
#else
        return em * fontSize;
#endif
    }

    /// <summary>Small uppercase, letter-spaced grey heading, e.g. "INPUT IMAGE".</summary>
    public static Label SectionTitle(string text) => new Label
    {
        Text = text.ToUpperInvariant(),
        FontFamily = BodyFont,
        FontSize = 12,
        CharacterSpacing = 2,
        TextColor = SecondaryText,
        VerticalOptions = LayoutOptions.Center
    };

    /// <summary>Small pill tag such as "LiteRT" or "GPU".</summary>
    public static Border Tag(string text) => new Border
    {
        BackgroundColor = TileBackground,
        Stroke = Colors.Transparent,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
        Padding = new Thickness(9, 4),
        VerticalOptions = LayoutOptions.Center,
        Content = new Label { Text = text, FontFamily = TitleFont, FontSize = 11, CharacterSpacing = 0.6, TextColor = PrimaryText }
    };

    public static Border IconTile(string glyph, double tileSize, double iconSize, double radius) => new Border
    {
        WidthRequest = tileSize,
        HeightRequest = tileSize,
        BackgroundColor = TileBackground,
        Stroke = Colors.Transparent,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(radius) },
        VerticalOptions = LayoutOptions.Center,
        Content = MakeIcon(glyph, PrimaryText, iconSize)
    };

    /// <summary>Round, grey-filled icon button (info, settings...).</summary>
    public static Border CircleButton(string glyph, Action onTap, double size = 40)
    {
        var cb = new Border
        {
            WidthRequest = size,
            HeightRequest = size,
            BackgroundColor = TileBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(size / 2) },
            VerticalOptions = LayoutOptions.Center,
            Content = MakeIcon(glyph, PrimaryText, size * 0.5)
        };
        cb.OnTap(onTap);
        AddHover(cb);
        return cb;
    }

    /// <summary>Bare tappable icon (no circle or outline), for the back / info buttons of a page header.</summary>
    public static View IconButton(string glyph, Action onTap, string description)
    {
        var holder = new Grid { WidthRequest = 44, HeightRequest = 44, Children = { MakeIcon(glyph, PrimaryText, 24) } };
        SemanticProperties.SetDescription(holder, description);
        holder.OnTap(onTap);
        AddHover(holder);
        return holder;
    }

    /// <summary>Tappable grey pill with spaced uppercase text, e.g. "CHANGE PHOTO".</summary>
    public static Border PillButton(string glyph, string text, Action onTap)
    {
        var pill = new Border
        {
            BackgroundColor = TileBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
            Padding = new Thickness(16, 9),
            VerticalOptions = LayoutOptions.Center,
            Content = new HorizontalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    MakeIcon(glyph, PrimaryText, 16),
                    new Label { Text = text.ToUpperInvariant(), FontFamily = TitleFont, FontSize = 12, CharacterSpacing = 1.3, TextColor = PrimaryText, VerticalOptions = LayoutOptions.Center }
                }
            }
        };
        SemanticProperties.SetDescription(pill, text);
        pill.OnTap(onTap);
        AddHover(pill);
        return pill;
    }

    /// <summary>Full-width pill filled with the text colour, spaced uppercase text.</summary>
    public static Button PrimaryButton(string text, string glyph)
    {
        return new Button
        {
            Text = text,
            TextTransform = TextTransform.Uppercase,
            CharacterSpacing = 2,
            FontFamily = TitleFont,
            FontSize = 15,
            BackgroundColor = Accent,
            TextColor = OnAccent,
            BorderWidth = 0,
            CornerRadius = 28,
            HeightRequest = 56,
            ImageSource = glyph == null ? null : MakeGlyphSource(glyph, OnAccent, 20),
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 10)
        };
    }

    /// <summary>Full-width grey pill for the secondary action.</summary>
    public static Button SecondaryButton(string text, string glyph)
    {
        return new Button
        {
            Text = text,
            TextTransform = TextTransform.Uppercase,
            CharacterSpacing = 2,
            FontFamily = TitleFont,
            FontSize = 15,
            BackgroundColor = TileBackground,
            TextColor = PrimaryText,
            BorderWidth = 0,
            CornerRadius = 28,
            HeightRequest = 56,
            ImageSource = glyph == null ? null : MakeGlyphSource(glyph, PrimaryText, 18),
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 10)
        };
    }

    /// <summary>
    /// Standard page header, as the Emgu CV demo's: a round back button with the page's trail ("Demos / Detection /
    /// hand gestures") and an about button, a giant lowercase title sized to its length, the model's tag and category,
    /// and the page's one-line description.
    /// </summary>
    public static View PageHeader(ContentPage page, string glyph, string title, string subtitle, bool showBack = true, bool showInfo = true, string tag = null, string category = null)
    {
        var topRow = new Grid { ColumnSpacing = 14, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        if (showBack)
        {
            var back = CircleButton(GlyphChevronLeft, async () => await page.Navigation.PopAsync(), 44);
            SemanticProperties.SetDescription(back, "Back");
            topRow.Add(back, 0, 0);
            var trail = new FormattedString();
            trail.Spans.Add(new Span { Text = "Demos", TextColor = SecondaryText });
            if (!string.IsNullOrEmpty(category))
                trail.Spans.Add(new Span { Text = "  /  " + category, TextColor = SecondaryText });
            trail.Spans.Add(new Span { Text = "  /  " + title.ToLowerInvariant(), TextColor = PrimaryText, FontFamily = TitleFont });
            topRow.Add(new Label { FormattedText = trail, FontFamily = BodyFont, FontSize = 15, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center }, 1, 0);
        }
        if (showInfo)
        {
            var info = CircleButton(GlyphInfo, async () => await page.Navigation.PushAsync(new AboutPage()), 44);
            SemanticProperties.SetDescription(info, "About");
            topRow.Add(info, 2, 0);
        }

        // Short names get the biggest type; longer ones step down so they still fit a phone.
        double titleSize = title.Length <= 6 ? 72 : title.Length <= 12 ? 56 : title.Length <= 20 ? 44 : 34;
        var titleLabel = new Label
        {
            Text = title.ToLowerInvariant(),
            FontFamily = HeroFont,
            FontSize = titleSize,
            CharacterSpacing = Tracking(titleSize, -0.05),
            LineHeight = 0.95,
            TextColor = PrimaryText,
            // The giant title keeps its size: the largest text sizes would break it in the middle of a word.
            FontAutoScalingEnabled = false,
            Padding = new Thickness(0, 0, titleSize * 0.1, 0),
            Margin = new Thickness(-2, 18, 0, 8)
        };
        SemanticProperties.SetHeadingLevel(titleLabel, SemanticHeadingLevel.Level1);
        var header = new VerticalStackLayout { Spacing = 8, Children = { topRow, titleLabel } };

        var meta = new HorizontalStackLayout { Spacing = 10 };
        if (!string.IsNullOrEmpty(tag))
            meta.Children.Add(Tag(tag));
        else if (!string.IsNullOrEmpty(glyph))
            meta.Children.Add(MakeIcon(glyph, PrimaryText, 22));
        if (!string.IsNullOrEmpty(category))
            meta.Children.Add(new Label { Text = category, FontFamily = BodyFont, FontSize = 15, TextColor = SecondaryText, VerticalOptions = LayoutOptions.Center });
        if (meta.Children.Count > 0 && (!string.IsNullOrEmpty(tag) || !string.IsNullOrEmpty(category)))
            header.Children.Add(meta);
        if (!string.IsNullOrEmpty(subtitle))
            header.Children.Add(new Label { Text = subtitle, FontFamily = BodyFont, FontSize = 17, LineHeight = 1.25, TextColor = SecondaryText });
        return header;
    }

    /// <summary>Collapsible "About this module" card.</summary>
    public static View AboutCard(string about)
    {
        var chevron = MakeIcon(GlyphChevronRight, SecondaryText, 22);
        var headerRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        headerRow.Add(new Label { Text = "About this demo", FontFamily = TitleFont, FontSize = 17, TextColor = PrimaryText, VerticalOptions = LayoutOptions.Center }, 0, 0);
        headerRow.Add(chevron, 1, 0);

        var details = new VerticalStackLayout { IsVisible = false, Margin = new Thickness(0, 12, 0, 2) };
        details.Children.Add(new Label { Text = about, FontFamily = BodyFont, FontSize = 15, TextColor = SecondaryText });

        bool expanded = false;
        headerRow.OnTap(async () =>
        {
            expanded = !expanded;
            details.IsVisible = expanded;
            await chevron.RotateToAsync(expanded ? 90 : 0, 180, Easing.CubicOut);
        });

        return Card(new VerticalStackLayout { Children = { headerRow, details } });
    }

    public static View Divider(double leftMargin = 0) =>
        new BoxView { HeightRequest = 1, Color = RowBorder, Margin = new Thickness(leftMargin, 0, 0, 0) };

    public static ScrollView CenteredScroll(VerticalStackLayout content)
    {
        content.HorizontalOptions = LayoutOptions.Center;
        var scroll = new ScrollView { Content = content };
        scroll.SizeChanged += (s, e) => content.WidthRequest = Math.Min(760, scroll.Width);
        return scroll;
    }
}

/// <summary>Full-page translucent overlay with a spinner and a message.</summary>
internal sealed class LoadingOverlay : Grid
{
    private readonly ActivityIndicator _indicator;
    private readonly Label _label;

    public LoadingOverlay()
    {
        IsVisible = false;
        BackgroundColor = Theme.LoadingVeil;

        _indicator = new ActivityIndicator { IsRunning = false, Color = Theme.PrimaryText, WidthRequest = 44, HeightRequest = 44, HorizontalOptions = LayoutOptions.Center };
        _label = new Label
        {
            Text = "Working...",
            FontFamily = Theme.BodyFont,
            FontSize = 15,
            TextColor = Theme.PrimaryText,
            HorizontalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center
        };
        Children.Add(new Border
        {
            BackgroundColor = Theme.PageBackground,
            Stroke = Theme.RowBorder,
            StrokeThickness = 1,
            Padding = new Thickness(28, 22),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(20) },
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Content = new VerticalStackLayout { Spacing = 14, WidthRequest = 260, Children = { _indicator, _label } }
        });
    }

    public void Show(string message)
    {
        _label.Text = message;
        IsVisible = true;
        _indicator.IsRunning = true;
    }

    public void Hide()
    {
        IsVisible = false;
        _indicator.IsRunning = false;
    }

    public void SetMessage(string message) => _label.Text = message;
}

// The toggle chips ("Think" above the chat's message box) are Emgu.LiteRT.LM.Maui's ToggleChip since 2026-10-26.

/// <summary>
/// In-page bottom sheet with a dimmed scrim, listing tappable rows (with section headings and glyphs) or showing a
/// view. The title and the closing button stay put; what's between them scrolls when it is taller than the screen
/// allows. (Emgu.LiteRT.LM.Maui's BottomSheet shows a view only; this one keeps the demo's row menus.)
/// </summary>
internal sealed class MenuSheet : Grid
{
    // Room the sheet leaves above itself, and what its title and closing button take.
    private const double TopGap = 40;
    private const double HeaderAndFooterHeight = 170;
    private readonly BoxView _scrim;
    private readonly Border _card;
    private readonly VerticalStackLayout _header = new VerticalStackLayout();
    private readonly VerticalStackLayout _list = new VerticalStackLayout();
    private readonly ScrollView _scroll;
    private readonly VerticalStackLayout _footer = new VerticalStackLayout();
    private TaskCompletionSource<string> _tcs;
    private bool _animating;

    public MenuSheet()
    {
        IsVisible = false;
        _card = new Border
        {
            BackgroundColor = Theme.PageBackground,
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(28, 28, 0, 0) },
            Padding = new Thickness(20, 8, 20, 24),
            VerticalOptions = LayoutOptions.End,
            HorizontalOptions = LayoutOptions.Center,
            MaximumWidthRequest = 560,
        };
        _scroll = new ScrollView { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Default };
        _card.Content = new VerticalStackLayout { Children = { _header, _scroll, _footer } };
        _scrim = new BoxView { Color = Color.FromArgb("#66000000"), Opacity = 0 };
        _scrim.OnTap(() => Close(null));
        SizeChanged += (s, e) =>
        {
            if (Width > 0)
                _card.WidthRequest = Math.Min(560, Width);
            if (Height > 0)
                _scroll.MaximumHeightRequest = Math.Max(120, Height - TopGap - HeaderAndFooterHeight);
        };
        Children.Add(_scrim);
        Children.Add(_card);
    }

    /// <summary>Rows: (section heading or null, glyph, text, value). A row with a heading starts a new section.</summary>
    public Task<string> ShowAsync(string title, IReadOnlyList<(string Section, string Glyph, string Text, string Value)> rows)
    {
        BeginShow(title);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.Section != null)
            {
                _list.Children.Add(new Label
                {
                    Text = r.Section.ToUpperInvariant(),
                    FontFamily = Theme.TitleFont,
                    FontSize = 12,
                    TextColor = Theme.SecondaryText,
                    CharacterSpacing = 1.6,
                    Margin = new Thickness(2, 16, 0, 2)
                });
            }
            bool divider = i < rows.Count - 1 && rows[i + 1].Section == null;
            _list.Children.Add(Row(r.Glyph, r.Text, r.Value, divider));
        }
        return EndShow("Cancel");
    }

    /// <summary>
    /// Show custom content (e.g. settings) under a title, with a closing button. The content can close the sheet
    /// with a value by calling Dismiss.
    /// </summary>
    public Task<string> ShowViewAsync(string title, View content, string closeText = "Done")
    {
        BeginShow(title);
        _list.Children.Add(content);
        return EndShow(closeText);
    }

    /// <summary>Close the sheet; ShowAsync / ShowViewAsync complete with the value.</summary>
    public void Dismiss(string value) => Close(value);

    private void BeginShow(string title)
    {
        _list.Children.Clear();
        _header.Children.Clear();
        _footer.Children.Clear();
        _header.Children.Add(new BoxView { WidthRequest = 40, HeightRequest = 5, CornerRadius = 3, Color = Theme.SheetHandle, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 10, 0, 6) });
        _header.Children.Add(new Label { Text = title, FontFamily = Theme.TitleFont, FontSize = 20, TextColor = Theme.PrimaryText, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 0, 6) });
    }

    private Task<string> EndShow(string closeText)
    {
        var cancel = new Border
        {
            BackgroundColor = Theme.TileBackground,
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(26) },
            HeightRequest = 52,
            Margin = new Thickness(0, 14, 0, 0),
            Content = new Label { Text = closeText.ToUpperInvariant(), FontFamily = Theme.TitleFont, FontSize = 14, CharacterSpacing = 2, TextColor = Theme.PrimaryText, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
        };
        cancel.OnTap(() => Close(null));
        _footer.Children.Add(cancel);
        _ = _scroll.ScrollToAsync(0, 0, false);

        _tcs = new TaskCompletionSource<string>();
        IsVisible = true;
        _scrim.Opacity = 0;
        _card.TranslationY = 700;
        _ = Task.WhenAll(
            _scrim.FadeToAsync(1, 220, Easing.CubicOut),
            _card.TranslateToAsync(0, 0, 260, Easing.CubicOut));
        return _tcs.Task;
    }

    private View Row(string glyph, string text, string value, bool divider)
    {
        var grid = new Grid
        {
            Padding = new Thickness(2, 14),
            ColumnSpacing = 16,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }
        };
        grid.Add(Theme.MakeIcon(glyph, Theme.PrimaryText, 26), 0, 0);
        grid.Add(new Label { Text = text, FontFamily = Theme.BodyFont, FontSize = 17, TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center }, 1, 0);
        grid.OnTap(() => Close(value));

        var stack = new VerticalStackLayout();
        stack.Children.Add(grid);
        if (divider)
            stack.Children.Add(Theme.Divider(42));
        return stack;
    }

    private async void Close(string value)
    {
        if (_animating)
            return;
        _animating = true;
        await Task.WhenAll(
            _scrim.FadeToAsync(0, 180, Easing.CubicIn),
            _card.TranslateToAsync(0, 700, 220, Easing.CubicIn));
        IsVisible = false;
        // Release custom content (notably enlarged private images), not just its visibility.
        _list.Children.Clear();
        _header.Children.Clear();
        _footer.Children.Clear();
        _animating = false;
        _tcs?.TrySetResult(value);
    }
}
