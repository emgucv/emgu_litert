//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.Models.CV.Maui;
using Microsoft.Maui.Controls.Shapes;

namespace Maui.Demo.Lite;

/// <summary>
/// The home screen, laid out as the Emgu CV demo's: a slim top bar (name, search, about), the giant "emgu litert"
/// wordmark with the pitch and platform tags, category chips with a grid / list switch, a featured chat card, and one
/// card per demo with a picture of what it works on. Wide windows put the pitch beside the wordmark and show three or
/// four cards a row; phones stack it all in one column with two cards a row.
/// </summary>
public partial class MainPage : ContentPage
{
    private const string CategoryPreference = "main_page_category";
    private const string ViewPreference = "main_page_view";
    private const double WideBreakpoint = 700;

    // Filter chips. Group 0 is "All".
    private static readonly string[] CategoryNames = { "All", "Chat", "Detection", "Recognition", "Sound", "Tools" };

    private sealed class DemoCard
    {
        public string Name;          // "hand gestures"
        public string Description;   // one line, for the list view and search
        public string Tag;           // "MediaPipe"
        public int Group;            // index into CategoryNames
        public string Glyph;
        public string Preview;       // a sample photo in Resources/Raw, or null for a drawn preview
        public bool Live;            // a live camera demo: the photo is dimmed under a LIVE badge
        public Func<Page> Create;
        public string Category => CategoryNames[Group];
    }

    public MainPage()
    {
        InitializeComponent();

        Shell.SetNavBarIsVisible(this, false);
        NavigationPage.SetHasNavigationBar(this, false);
        BackgroundColor = Theme.PageBackground;
        BuildHome(Cards());
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // Back from a page that was open when the light / dark setting changed: rebuild in the new colours.
        if (App.ThemeChangePending)
            Dispatcher.Dispatch(App.RebuildPages);
    }

    /// <summary>The home card's tag and category for a demo page's title ("Hand gestures" - "MediaPipe", "Detection"), for its header.</summary>
    internal static (string Tag, string Category) Describe(string title)
    {
        var card = Cards().FirstOrDefault(c => c.Name == (title ?? "").ToLowerInvariant());
        return card == null ? (null, null) : (card.Tag, card.Category);
    }

    private static List<DemoCard> Cards()
    {
        var cards = new List<DemoCard>();
        void Add(string name, string description, string tag, int group, string glyph, string preview, Func<Page> create, bool live = false) =>
            cards.Add(new DemoCard { Name = name, Description = description, Tag = tag, Group = group, Glyph = glyph, Preview = preview, Create = create, Live = live });

        // A build without LiteRT-LM (iOS from an Intel Mac) offers only the remote models.
        Add("chat", Emgu.LiteRT.LM.LiteRtLmInvoke.IsAvailable
                ? "Chat with Gemma 4 or Qwen on this device - images, voice and web search too"
                : "Chat with Claude or your own server - images, voice and web search too",
            "LLM", 1, Theme.GlyphText, null, () => new LiteRtLmChatPage());
        // Gemma 4 describing the live camera and microphone (Android, iOS and Mac Catalyst: no Windows microphone stream yet).
        if (Emgu.LiteRT.LM.Maui.CV.WatchAndListenPage.IsSupported)
            Add("watch and listen", "Gemma describes what the camera sees and the microphone hears, every few seconds", "VLM", 1, Theme.GlyphCamera, "surfers.jpg",
                () => new Emgu.LiteRT.LM.Maui.CV.WatchAndListenPage(new ChatSettingsAdapter(), settings =>
                {
                    settings.EnableBenchmark();
                    settings.AudioNumThreads = Emgu.LiteRT.LM.Maui.CpuThreadSettings.Count;
                }), live: true);
        Add("coco ssd mobilenet", "Detect and label objects in a photo", "SSD", 2, Theme.GlyphDetect, "dog416.png", () => new CocoSsdMobilenetPage());
        Add("yolox nano", "Try the YOLOX COCO detector on a photo", "YOLOX", 2, Theme.GlyphDetect, "surfers.jpg", () => new CocoSsdMobilenetPage(useYoloX: true));
        Add("picodet s", "A more accurate small COCO detector, on the GPU where it works", "PicoDet", 2, Theme.GlyphDetect, "space_shuttle.jpg", () => new CocoSsdMobilenetPage(usePicoDet: true));
#if MACCATALYST
        Add("d-fine nano", "A slower, more accurate COCO detector (CPU) for single photos", "D-FINE", 2, Theme.GlyphDetect, "dog416.png", () => new CocoSsdMobilenetPage(useDFine: true));
#endif
        Add("hand gestures", "Find hands and name the gesture, with MediaPipe's models", "MediaPipe", 2, Theme.GlyphDetect, "hand_victory.jpg", () => new HandGesturePage());
        Add("body pose", "Find a person and draw their skeleton, with MediaPipe's models", "MediaPipe", 2, Theme.GlyphDetect, "pose_standing.jpg", () => new PosePage());
        Add("face", "Find faces and read their expressions, with MediaPipe's models", "MediaPipe", 2, Theme.GlyphDetect, "face_portrait.png", () => new FacePage());
        Add("holistic", "Find a person's body, hands and face at once, with MediaPipe's models", "MediaPipe", 2, Theme.GlyphDetect, "holistic_person.png", () => new HolisticPage());
        Add("mobilenet", "Recognize what is in an image", "MobileNet", 3, Theme.GlyphImage, "space_shuttle.jpg", () => new MobilenetPage());
        Add("inception", "Recognize flower species", "Inception", 3, Theme.GlyphSparkle, "tulips.jpg", () => new InceptionPage());
        Add("sound events", "Name the sounds the microphone hears, with YAMNet", "YAMNet", 4, Theme.GlyphSparkle, null, () => new SoundEventsPage());
        Add("model checker", "Inspect any .tflite model file", "TF Lite", 5, Theme.GlyphSettings, null, () => new ModelCheckerPage());
        return cards;
    }

    private void BuildHome(List<DemoCard> cards)
    {
        int currentGroup = 0;
        bool listMode = false;
        bool wide = true;
        double lastWidth = -1;
        try
        {
            currentGroup = Math.Max(0, Array.IndexOf(CategoryNames, Preferences.Default.Get(CategoryPreference, "All")));
            listMode = Preferences.Default.Get(ViewPreference, "grid") == "list";
        }
        catch (Exception)
        {
        }
        var featuredDemo = cards.FirstOrDefault(c => c.Name == "chat");

        // ---------- Search field (one Entry, moved into whichever field is on screen) ----------
        var searchEntry = new Entry
        {
            Placeholder = $"Search {cards.Count} demos",
            FontFamily = Theme.BodyFont,
            FontSize = 15,
            TextColor = Theme.PrimaryText,
            PlaceholderColor = Theme.MutedText,
            BackgroundColor = Colors.Transparent,
            VerticalOptions = LayoutOptions.Center,
            ClassId = Theme.BorderlessEntry
        };
        SemanticProperties.SetDescription(searchEntry, "Search demos");
        Border SearchField() => new Border
        {
            BackgroundColor = Theme.TileBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
            Padding = new Thickness(16, 0, 12, 0),
            HeightRequest = 46,
            Content = new Grid
            {
                ColumnSpacing = 8,
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
                Children = { Theme.MakePathIcon(Theme.PathSearch, Theme.MutedText, 20) }
            }
        };
        var wideSearch = SearchField();
        var phoneSearch = SearchField();
        void PlaceSearch()
        {
            var target = (Grid)(wide ? wideSearch : phoneSearch).Content;
            if (searchEntry.Parent is Grid g && g != target)
                g.Children.Remove(searchEntry);
            if (searchEntry.Parent == null)
                target.Add(searchEntry, 1, 0);
        }

        // ---------- Top bar ----------
        // A line of plain text separated by dots ("On device · Windows · macOS..."), after a green dot: pills read as buttons.
        View DotLine(params string[] items)
        {
            var text = new Label
            {
                Text = string.Join("  ·  ", items),
                FontFamily = Theme.BodyFont,
                FontSize = 13,
                TextColor = Theme.SecondaryText,
                LineBreakMode = LineBreakMode.WordWrap,
                VerticalOptions = LayoutOptions.Center
            };
            var line = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            line.Add(new BoxView { WidthRequest = 7, HeightRequest = 7, CornerRadius = 3.5, Color = Theme.StatusGreen, VerticalOptions = LayoutOptions.Center }, 0, 0);
            line.Add(text, 1, 0);
            return line;
        }
        View SettingsButton(double size)
        {
            var gear = Theme.CircleButton(Theme.GlyphSettings, async () => await Navigation.PushAsync(new SettingsPage()), size);
            SemanticProperties.SetDescription(gear, "Settings");
            return gear;
        }
        var logo = new Border
        {
            WidthRequest = 26,
            HeightRequest = 26,
            BackgroundColor = Color.FromArgb("#0E0E0E"),
            Stroke = Theme.IsDark ? Theme.RowBorder : Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(7) },
            VerticalOptions = LayoutOptions.Center,
            Content = new BoxView { WidthRequest = 9, HeightRequest = 9, CornerRadius = 4.5, Color = Theme.Lime, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
        };
        var wideTop = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(360)), new ColumnDefinition(GridLength.Auto) } };
        wideTop.Add(new HorizontalStackLayout
        {
            Spacing = 10,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                logo,
                new Label { Text = "emgu litert", FontFamily = Theme.TitleFont, FontSize = 17, TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center },
                Theme.Tag("LiteRT")
            }
        }, 0, 0);
        wideTop.Add(wideSearch, 1, 0);
        wideTop.Add(SettingsButton(44), 2, 0);
        var phoneTop = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        phoneTop.Add(new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center, Children = { DotLine("LiteRT", "On device") } }, 0, 0);
        phoneTop.Add(SettingsButton(40), 1, 0);

        // ---------- Hero ----------
        Label Wordmark() => new Label
        {
            Text = "emgu litert",
            FontFamily = Theme.HeroFont,
            FontSize = 80,
            LineHeight = 0.9,
            TextColor = Theme.PrimaryText,
            LineBreakMode = LineBreakMode.NoWrap,
            // Sized to the width: the largest text sizes would run it off the screen.
            FontAutoScalingEnabled = false,
            VerticalOptions = LayoutOptions.Center
        };
        var wideWordmark = Wordmark();
        var phoneWordmark = Wordmark();
        foreach (var w in new[] { wideWordmark, phoneWordmark })
        {
            SemanticProperties.SetHeadingLevel(w, SemanticHeadingLevel.Level1);
            SemanticProperties.SetDescription(w, "Emgu LiteRT");
        }
        Label Pitch(double size, string rest) => new Label
        {
            FontSize = size,
            LineHeight = 1.3,
            FormattedText = new FormattedString
            {
                Spans =
                {
                    new Span { Text = "LiteRT for .NET. ", FontFamily = Theme.TitleFont, TextColor = Theme.PrimaryText },
                    new Span { Text = rest, FontFamily = Theme.BodyFont, TextColor = Theme.SecondaryText }
                }
            }
        };
        var platformTags = DotLine("On device", "Windows", "macOS", "Linux", "iOS", "Android");
        var widePitch = new VerticalStackLayout
        {
            Spacing = 18,
            VerticalOptions = LayoutOptions.Center,
            Children = { Pitch(17, "On-device language, vision and sound models: every demo below runs locally, nothing leaves this machine."), platformTags }
        };
        var wideHero = new Grid { ColumnSpacing = 40, ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        wideHero.Add(wideWordmark, 0, 0);
        wideHero.Add(widePitch, 1, 0);
        var phoneHero = new VerticalStackLayout
        {
            Spacing = 10,
            Children = { phoneWordmark, Pitch(15, $"{cards.Count} language, vision & sound demos that run entirely on your phone.") }
        };

        // ---------- Filter chips + grid / list switch ----------
        var sectionTitle = new Label { FontFamily = Theme.HeroFont, FontSize = 26, CharacterSpacing = Theme.Tracking(26, -0.6 / 26), TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetHeadingLevel(sectionTitle, SemanticHeadingLevel.Level2);
        var sectionNote = new Label { FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.MutedText, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End };
        var chips = new List<(Border Chip, Label Label, int Group)>();
        var chipRow = new HorizontalStackLayout { Spacing = 8 };
        Action layoutCards = null;
        void RefreshChips()
        {
            bool searching = (searchEntry.Text ?? "").Trim().Length > 0;
            foreach (var (chip, label, group) in chips)
            {
                bool on = !searching && group == currentGroup;
                chip.BackgroundColor = on ? Theme.Accent : Theme.TileBackground;
                label.TextColor = on ? Theme.OnAccent : Theme.PrimaryText;
                SemanticProperties.SetDescription(chip, CategoryNames[group] + (on ? ", selected" : ""));
            }
        }
        for (int i = 0; i < CategoryNames.Length; i++)
        {
            int count = i == 0 ? cards.Count : cards.Count(c => c.Group == i);
            if (count == 0)
                continue;
            int group = i;
            var label = new Label
            {
                FontFamily = Theme.TitleFont,
                FontSize = 12,
                CharacterSpacing = 1.3,
                VerticalOptions = LayoutOptions.Center,
                FormattedText = new FormattedString
                {
                    Spans =
                    {
                        new Span { Text = CategoryNames[i].ToUpperInvariant() },
                        new Span { Text = "  " + count, FontSize = 10, FontFamily = Theme.BodyFont }
                    }
                }
            };
            var chip = new Border
            {
                Stroke = Colors.Transparent,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
                Padding = new Thickness(16, 10),
                Content = label
            };
            chip.OnTap(() =>
            {
                currentGroup = group;
                searchEntry.Text = "";
                try { Preferences.Default.Set(CategoryPreference, CategoryNames[group]); } catch (Exception) { }
                RefreshChips();
                layoutCards();
            });
            Theme.AddHover(chip);
            chips.Add((chip, label, i));
            chipRow.Children.Add(chip);
        }

        // Grid / List: a grey pill holding two, the chosen one in the page colour.
        var switchLabels = new List<(Border Pill, Label Label)>();
        void RefreshSwitch()
        {
            for (int i = 0; i < switchLabels.Count; i++)
            {
                bool on = (i == 1) == listMode;
                switchLabels[i].Pill.BackgroundColor = on ? Theme.PageBackground : Colors.Transparent;
                switchLabels[i].Label.TextColor = on ? Theme.PrimaryText : Theme.SecondaryText;
                SemanticProperties.SetDescription(switchLabels[i].Pill, (i == 0 ? "Grid" : "List") + (on ? ", selected" : ""));
            }
        }
        var viewSwitch = new Border
        {
            BackgroundColor = Theme.TileBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
            Padding = new Thickness(4),
            VerticalOptions = LayoutOptions.Center,
            Content = new HorizontalStackLayout()
        };
        foreach (var name in new[] { "Grid", "List" })
        {
            bool list = name == "List";
            var l = new Label { Text = name, FontFamily = Theme.TitleFont, FontSize = 13, VerticalOptions = LayoutOptions.Center };
            var pill = new Border { Stroke = Colors.Transparent, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) }, Padding = new Thickness(14, 6), Content = l };
            pill.OnTap(() =>
            {
                listMode = list;
                try { Preferences.Default.Set(ViewPreference, list ? "list" : "grid"); } catch (Exception) { }
                RefreshSwitch();
                layoutCards();
            });
            switchLabels.Add((pill, l));
            ((HorizontalStackLayout)viewSwitch.Content).Children.Add(pill);
        }
        RefreshSwitch();
        var chipScroll = new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = chipRow };
        var filterRow = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        filterRow.Add(chipScroll, 0, 0);
        filterRow.Add(viewSwitch, 1, 0);

        // ---------- Featured card (chat) ----------
        View wideFeatured = featuredDemo == null ? null : FeaturedCard(featuredDemo, cards, wide: true);
        View phoneFeatured = featuredDemo == null ? null : FeaturedCard(featuredDemo, cards, wide: false);

        // ---------- Demo cards ----------
        var grid = new Grid { ColumnSpacing = 24, RowSpacing = 30 };
        var cardViews = cards.ToDictionary(c => c, c => (Grid: GridCard(c), List: ListRow(c)));
        var emptyLabel = new Label { Text = "no matching demos", FontFamily = Theme.HeroFont, FontSize = 28, TextColor = Theme.MutedText, IsVisible = false };

        layoutCards = () =>
        {
            double width = Width > 0 ? Width : 400;
            double pad = wide ? 40 : 16;
            string q = (searchEntry.Text ?? "").Trim().ToLowerInvariant();
            // While browsing everything, the featured demo is the big card above, not a grid card too.
            bool browsingAll = q.Length == 0 && currentGroup == 0;
            var shown = cards.Where(c => q.Length > 0
                ? c.Name.Contains(q) || c.Category.ToLowerInvariant().Contains(q) || c.Tag.ToLowerInvariant().Contains(q) || c.Description.ToLowerInvariant().Contains(q)
                : (currentGroup == 0 && !(c == featuredDemo && featuredDemo != null)) || c.Group == currentGroup).ToList();

            sectionTitle.Text = q.Length > 0 ? $"results for “{q}”" : currentGroup == 0 ? "All demos" : CategoryNames[currentGroup];
            sectionNote.Text = q.Length > 0 || currentGroup != 0 ? $"{shown.Count} demo{(shown.Count == 1 ? "" : "s")}" : "Sorted by category";
            emptyLabel.IsVisible = shown.Count == 0;
            // The featured card is for browsing; hidden while filtering or searching so the matches are right there.
            if (wideFeatured != null) wideFeatured.IsVisible = browsingAll;
            if (phoneFeatured != null) phoneFeatured.IsVisible = browsingAll;

            grid.Children.Clear();
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            // Phones always show the grid (two small cards a row), as the Emgu CV demo.
            if (listMode && wide)
            {
                grid.RowSpacing = 0;
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                for (int i = 0; i < shown.Count; i++)
                {
                    grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                    grid.Add(cardViews[shown[i]].List, 0, i);
                }
                return;
            }
            int columns = !wide ? 2 : width >= 1150 ? 4 : width >= 860 ? 3 : 2;
            grid.ColumnSpacing = wide ? 24 : 14;
            double cardWidth = (width - 2 * pad - (columns - 1) * grid.ColumnSpacing) / columns;
            grid.RowSpacing = wide ? 34 : 24;
            for (int c = 0; c < columns; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            for (int r = 0; r < (shown.Count + columns - 1) / columns; r++)
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int i = 0; i < shown.Count; i++)
            {
                var view = cardViews[shown[i]].Grid;
                ((View)((VerticalStackLayout)view).Children[0]).HeightRequest = cardWidth * 0.75;
                grid.Add(view, i % columns, i / columns);
            }
        };
        searchEntry.TextChanged += (s, e) => { RefreshChips(); layoutCards(); };

        // ---------- Phone tab bar: Demos, Camera, Settings ----------
        var tabBar = new Grid
        {
            BackgroundColor = Theme.PageBackground,
            Padding = new Thickness(8, 8, 8, 4),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        View Tab(string glyph, string label, bool active, Action onTap)
        {
            var c = active ? Theme.PrimaryText : Theme.MutedText;
            var v = new VerticalStackLayout
            {
                Spacing = 3,
                HorizontalOptions = LayoutOptions.Center,
                Children =
                {
                    Theme.MakeIcon(glyph, c, 22),
                    new Label { Text = label, FontFamily = active ? Theme.TitleFont : Theme.BodyFont, FontSize = 11, TextColor = c, HorizontalOptions = LayoutOptions.Center }
                }
            };
            SemanticProperties.SetDescription(v, label + (active ? ", selected" : ""));
            if (onTap != null)
                v.OnTap(onTap);
            return v;
        }
        var cameraChoices = CameraChoices(cards);
        int tabColumn = 0;
        tabBar.Add(Tab(Theme.GlyphGrid, "Demos", true, null), tabColumn++, 0);
        if (cameraChoices.Count > 0)
            tabBar.Add(Tab(Theme.GlyphCamera, "Camera", false, () => ShowCameraSheet(cameraChoices)), tabColumn++, 0);
        tabBar.Add(Tab(Theme.GlyphSettings, "Settings", false, async () => await Navigation.PushAsync(new SettingsPage())), tabColumn++, 0);
        while (tabBar.ColumnDefinitions.Count > tabColumn)
            tabBar.ColumnDefinitions.RemoveAt(tabBar.ColumnDefinitions.Count - 1);
        var tabHost = new VerticalStackLayout { Children = { new BoxView { HeightRequest = 1, Color = Theme.RowBorder }, tabBar } };

        // ---------- Arrange for the current width ----------
        var scroll = new ScrollView();
        _homeRoot = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        _homeRoot.Add(scroll, 0, 0);
        _homeRoot.Add(tabHost, 0, 1);
        void SizeWordmark(double width)
        {
            double pad = wide ? 40 : 16;
            // The wordmark fills the width (about 5.9 em for its 11 letters); wide windows keep 460 for the pitch beside it.
            var wordmark = wide ? wideWordmark : phoneWordmark;
            double size = wide ? Math.Clamp((width - 2 * pad - 460) / 6.0, 64, 190) : Math.Clamp((width - 2 * pad) / 6.0, 48, 110);
            wordmark.FontSize = size;
            wordmark.CharacterSpacing = Theme.Tracking(size, -0.05);
            wordmark.Padding = new Thickness(0, 0, size * 0.1, 0);
            if (!wide)
                wordmark.Margin = new Thickness(-size * 0.03, 18, 0, 0);
        }
        void Arrange()
        {
            double width = Width > 0 ? Width : 400;
            wide = width >= WideBreakpoint;
            foreach (var v in new View[] { wideTop, phoneTop, wideHero, phoneHero, phoneSearch, filterRow, wideFeatured, phoneFeatured, grid, emptyLabel, sectionTitle, sectionNote })
                if (v?.Parent is Layout l)
                    l.Children.Remove(v);
            PlaceSearch();
            SizeWordmark(width);

            double pad = wide ? 40 : 16;
            var header = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            header.Add(sectionTitle, 0, 0);
            header.Add(sectionNote, 1, 0);

            var page = new VerticalStackLayout { Padding = new Thickness(pad, wide ? 26 : 12, pad, 36), Spacing = wide ? 26 : 16 };
            viewSwitch.IsVisible = wide;
            if (wide)
            {
                widePitch.MaximumWidthRequest = 440;
                page.Children.Add(wideTop);
                page.Children.Add(new ContentView { Margin = new Thickness(0, 14, 0, 0), Content = wideHero });
                page.Children.Add(filterRow);
                if (wideFeatured != null)
                    page.Children.Add(wideFeatured);
            }
            else
            {
                page.Children.Add(phoneTop);
                page.Children.Add(phoneHero);
                page.Children.Add(phoneSearch);
                page.Children.Add(filterRow);
                if (phoneFeatured != null)
                    page.Children.Add(phoneFeatured);
            }
            page.Children.Add(new ContentView { Margin = new Thickness(0, wide ? 14 : 6, 0, 0), Content = header });
            page.Children.Add(grid);
            page.Children.Add(emptyLabel);
            scroll.Content = page;
            tabHost.IsVisible = !wide;
            layoutCards();
            // A new layout starts at the top (the scroll view would keep the old one's position).
            Dispatcher.Dispatch(() => _ = scroll.ScrollToAsync(0, 0, false));
        }

        SizeChanged += (s, e) =>
        {
            if (Width <= 0 || Math.Abs(Width - lastWidth) < 1)
                return;
            lastWidth = Width;
            // Rebuilt only when the window crosses between the phone and the wide layout; else resized in place.
            if (scroll.Content == null || (Width >= WideBreakpoint) != wide)
                Arrange();
            else
            {
                SizeWordmark(Width);
                layoutCards();
            }
        };

        RefreshChips();
        Content = _homeRoot;
    }

    // ---------- Camera tab: which live demo to run ----------

    private const string LastCameraKey = "main_page_last_camera";
    private Grid _homeRoot;

    private sealed class CameraChoice
    {
        public string Key, Title, Subtitle, Glyph;
        public bool Fast;
        public Func<Task> Open;
    }

    // Every demo here with a live camera mode, if this device has a camera the demos can use.
    private List<CameraChoice> CameraChoices(List<DemoCard> cards)
    {
        var options = new List<CameraChoice>();
        void Add(string card, string title, string subtitle, bool fast, bool photoDemo = true)
        {
            var c = cards.FirstOrDefault(x => x.Name == card);
            if (c == null || (photoDemo && !LiveCamera.Supported))
                return;
            Func<Task> open = photoDemo
                // The demo page goes under the live camera (it holds the model); Exit takes both away.
                ? async () =>
                {
                    var demo = (DemoPage)c.Create();
                    await Navigation.PushAsync(demo, false);
                    await Navigation.PushAsync(new LiveDemoPage(demo, demo.Title, fromHome: true), false);
                }
                : async () => await Navigation.PushAsync(c.Create());
            options.Add(new CameraChoice { Key = card, Title = title, Subtitle = subtitle, Glyph = c.Glyph, Fast = fast, Open = open });
        }
        Add("coco ssd mobilenet", "objects", "80 everyday things · SSD MobileNet", true);
        Add("hand gestures", "hands & gestures", "Thumbs up, victory, open palm · MediaPipe", true);
        Add("face", "faces", "Faces and their expressions · MediaPipe", true);
        Add("body pose", "body pose", "A person's skeleton · MediaPipe", true);
        Add("holistic", "body, hands & face", "All of them at once · MediaPipe", false);
        Add("mobilenet", "what's in view", "Names the main thing · MobileNet", true);
        Add("inception", "flowers", "Names the flower species · Inception", true);
        Add("watch and listen", "describe the scene", "Gemma describes what it sees and hears", false, photoDemo: false);
        return options;
    }

    /// <summary>
    /// A themed bottom sheet over the home page (as the Emgu CV demo's): one row per live demo, with an icon, a one-line
    /// description and a fast / slower hint. The last one used is highlighted.
    /// </summary>
    private void ShowCameraSheet(List<CameraChoice> options)
    {
        if (_homeRoot == null || _homeRoot.Children.OfType<View>().Any(v => v.ClassId == "camera-sheet"))
            return;
        bool dark = Theme.IsDark;
        string last = "coco ssd mobilenet";
        try { last = Preferences.Default.Get(LastCameraKey, last); } catch (Exception) { }
        var lastLabel = Color.FromArgb(dark ? "#D4FF3A" : "#5E7D00");
        var orange = Color.FromArgb("#F59E0B");

        var overlay = new Grid { ClassId = "camera-sheet" };
        Grid.SetRowSpan(overlay, 2);
        var scrim = new BoxView { Color = Color.FromArgb("#99000000"), Opacity = 0 };
        overlay.Add(scrim);

        var list = new VerticalStackLayout { Spacing = 2 };
        var sheet = new Border
        {
            BackgroundColor = Color.FromArgb(dark ? "#161616" : "#FFFFFF"),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(30, 30, 0, 0) },
            Padding = new Thickness(14, 10, 14, 20),
            Margin = new Thickness(8, 0, 8, 0),
            VerticalOptions = LayoutOptions.End,
            MaximumWidthRequest = 520,
        };
        overlay.Add(sheet);

        bool closing = false;
        async Task Close()
        {
            if (closing) return;
            closing = true;
            await Task.WhenAll(scrim.FadeToAsync(0, 160), sheet.TranslateToAsync(0, sheet.Height + 120, 200, Easing.CubicIn));
            _homeRoot.Children.Remove(overlay);
        }
        scrim.OnTap(async () => await Close());

        var closeBtn = Theme.CircleButton(Theme.GlyphClose, async () => await Close(), 36);
        closeBtn.VerticalOptions = LayoutOptions.Start;
        SemanticProperties.SetDescription(closeBtn, "Close");

        var header = new Grid
        {
            Padding = new Thickness(6, 4, 0, 10),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        header.Add(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label { Text = "LIVE CAMERA", FontFamily = Theme.TitleFont, FontSize = 12, CharacterSpacing = 1.6, TextColor = Theme.SecondaryText },
                new Label { Text = "what should it detect?", FontFamily = Theme.HeroFont, FontSize = 30, CharacterSpacing = Theme.Tracking(30, -0.04), LineHeight = 0.95, TextColor = Theme.PrimaryText },
            }
        }, 0, 0);
        header.Add(closeBtn, 1, 0);

        foreach (var o in options)
        {
            bool isLast = o.Key == last;
            var icon = new Border
            {
                WidthRequest = 46,
                HeightRequest = 46,
                BackgroundColor = isLast ? Theme.Lime : Theme.TileBackground,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                VerticalOptions = LayoutOptions.Center,
                Content = Theme.MakeIcon(o.Glyph, isLast ? Colors.Black : Theme.PrimaryText, 24),
            };
            // The name gets the row's width (shortened with "..." if it must be); "LAST USED" is a caption above it, not beside
            // it, where a long name ("describe the scene") squeezed it against the speed.
            var title = new Label { Text = o.Title, FontFamily = Theme.TitleFont, FontSize = 17, TextColor = Theme.PrimaryText, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
            var speed = new HorizontalStackLayout
            {
                Spacing = 6,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Ellipse { WidthRequest = 7, HeightRequest = 7, Fill = o.Fast ? Theme.StatusGreen : orange, VerticalOptions = LayoutOptions.Center },
                    new Label { Text = o.Fast ? "Fast" : "Slower", FontFamily = Theme.TitleFont, FontSize = 12, TextColor = Theme.SecondaryText, VerticalOptions = LayoutOptions.Center },
                }
            };
            var row = new Grid
            {
                ColumnSpacing = 14,
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
            };
            row.Add(icon, 0, 0);
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = "LAST USED", FontFamily = Theme.TitleFont, FontSize = 10, CharacterSpacing = 1, TextColor = lastLabel, IsVisible = isLast },
                    title,
                    new Label { Text = o.Subtitle, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText, LineBreakMode = LineBreakMode.TailTruncation }
                }
            }, 1, 0);
            row.Add(speed, 2, 0);
            var cell = new Border
            {
                Padding = new Thickness(8, 8, 12, 8),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 18 },
                BackgroundColor = isLast ? Theme.TileBackground : Colors.Transparent,
                Content = row,
            };
            SemanticProperties.SetDescription(cell, $"{o.Title}, {o.Subtitle}, {(o.Fast ? "fast" : "slower")}");
            var choice = o;
            cell.OnTap(async () =>
            {
                if (closing) return;
                try { Preferences.Default.Set(LastCameraKey, choice.Key); } catch (Exception) { }
                await Close();
                await choice.Open();
            });
            Theme.AddHover(cell);
            list.Children.Add(cell);
        }

        sheet.Content = new VerticalStackLayout
        {
            Children =
            {
                new BoxView { WidthRequest = 40, HeightRequest = 5, CornerRadius = 3, Color = Theme.SheetHandle, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 0, 10) },
                header,
                new ScrollView { Content = list, MaximumHeightRequest = Math.Max(240, (Height > 0 ? Height : 800) - 220) },
            }
        };

        _homeRoot.Add(overlay);
        sheet.TranslationY = 1200;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(30), async () =>
        {
            try
            {
                sheet.TranslationY = sheet.Height > 0 ? sheet.Height + 120 : 1200;
                await Task.WhenAll(scrim.FadeToAsync(1, 180), sheet.TranslateToAsync(0, 0, 260, Easing.CubicOut));
            }
            catch (Exception)
            {
                sheet.TranslationY = 0;
                scrim.Opacity = 1;
            }
        });
    }

    // ---------- Cards ----------

    private View GridCard(DemoCard c)
    {
        var preview = Preview(c, 18);
        // Long names wrap to a second line rather than being cut off on phones.
        var title = new Label { Text = c.Name, FontFamily = Theme.TitleFont, FontSize = 17, LineHeight = 1.05, TextColor = Theme.PrimaryText, LineBreakMode = LineBreakMode.WordWrap, MaxLines = 2, VerticalOptions = LayoutOptions.Center };
        var titleRow = new Grid { ColumnSpacing = 8, Margin = new Thickness(0, 12, 0, 0), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        titleRow.Add(title, 0, 0);
        titleRow.Add(ArrowCircle(), 1, 0);
        var meta = new HorizontalStackLayout
        {
            Spacing = 8,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { Theme.Tag(c.Tag), new Label { Text = c.Category, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText, VerticalOptions = LayoutOptions.Center } }
        };
        var card = new VerticalStackLayout { Children = { preview, titleRow, meta } };
        Tappable(card, c);
        return card;
    }

    private View ListRow(DemoCard c)
    {
        var thumb = Preview(c, 10, small: true);
        thumb.WidthRequest = 72;
        thumb.HeightRequest = 54;
        var row = new Grid
        {
            ColumnSpacing = 16,
            Padding = new Thickness(0, 12),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        row.Add(thumb, 0, 0);
        row.Add(new VerticalStackLayout
        {
            Spacing = 4,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = c.Name, FontFamily = Theme.TitleFont, FontSize = 17, TextColor = Theme.PrimaryText },
                new HorizontalStackLayout { Spacing = 8, Children = { Theme.Tag(c.Tag), new Label { Text = c.Description, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation } } }
            }
        }, 1, 0);
        row.Add(ArrowCircle(), 2, 0);
        var stack = new VerticalStackLayout { Children = { row, Theme.Divider() } };
        Tappable(stack, c);
        return stack;
    }

    private void Tappable(View view, DemoCard c)
    {
        SemanticProperties.SetDescription(view, c.Name + ". " + c.Description);
        view.OnTap(async () => await Navigation.PushAsync(c.Create()));
        Theme.AddHover(view);
    }

    private static View ArrowCircle() => new Border
    {
        WidthRequest = 30,
        HeightRequest = 30,
        BackgroundColor = Colors.Transparent,
        Stroke = Theme.RowBorder,
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(15) },
        VerticalOptions = LayoutOptions.Center,
        Content = Theme.MakeIcon(Theme.GlyphChevronRight, Theme.PrimaryText, 18)
    };

    private static Image Photo(string file) => new Image { Aspect = Aspect.AspectFill, Source = ImageSource.FromStream(ct => FileSystem.OpenAppPackageFileAsync(file)) };

    /// <summary>Dark-glass badge with a coloured dot, for the corner of a picture ("LIVE", "Sample photo").</summary>
    private static Border Badge(string text, Color dot) => new Border
    {
        BackgroundColor = Theme.PhotoBadgeBackground,
        Stroke = Colors.Transparent,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
        Padding = new Thickness(11, 6),
        Margin = new Thickness(10),
        HorizontalOptions = LayoutOptions.Start,
        VerticalOptions = LayoutOptions.Start,
        Content = new HorizontalStackLayout
        {
            Spacing = 7,
            Children =
            {
                new BoxView { WidthRequest = 7, HeightRequest = 7, CornerRadius = 3.5, Color = dot, VerticalOptions = LayoutOptions.Center },
                new Label { Text = text, FontFamily = Theme.TitleFont, FontSize = 12, TextColor = Colors.White, VerticalOptions = LayoutOptions.Center }
            }
        }
    };

    /// <summary>A tiny conversation on dark, the chat demo's picture.</summary>
    private static View ChatPreview(double fontSize, double padding)
    {
        View Bubble(string text, bool user) => new Border
        {
            BackgroundColor = user ? Color.FromArgb("#2A2A2A") : Color.FromArgb("#F4F4F2"),
            Stroke = Colors.Transparent,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Padding = new Thickness(11, 7),
            HorizontalOptions = user ? LayoutOptions.End : LayoutOptions.Start,
            MaximumWidthRequest = fontSize * 20,
            Content = new Label { Text = text, FontFamily = Theme.BodyFont, FontSize = fontSize, TextColor = user ? Colors.White : Color.FromArgb("#0E0E0E") }
        };
        return new VerticalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(padding),
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                Bubble("What can you run offline?", true),
                Bubble("Everything here: Gemma 4 runs on this device, no internet needed.", false),
                Bubble("• • •", false)
            }
        };
    }

    // The demo's sample photo, or a drawn picture for the demos without one (chat, sound, the model checker).
    private static Border Preview(DemoCard c, double radius, bool small = false)
    {
        var dark = Color.FromArgb("#111111");
        Color bg = Theme.CardBackground;
        View content;
        if (c.Preview != null && c.Live && !small)
        {
            bg = dark;
            var photo = Photo(c.Preview);
            photo.Opacity = 0.55;
            content = new Grid { Children = { photo, Badge("LIVE", Theme.Lime) } };
        }
        else if (c.Preview != null)
        {
            content = Photo(c.Preview);
        }
        else if (small)
        {
            bg = dark;
            content = Theme.MakeIcon(c.Glyph, Color.FromArgb("#F4F4F2"), 22);
        }
        else if (c.Group == 1)
        {
            bg = dark;
            content = ChatPreview(11, 14);
        }
        else if (c.Group == 4)
        {
            // Sound: a level meter, lime for the loudest bars.
            bg = dark;
            var bars = new HorizontalStackLayout { Spacing = 5, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
            double[] levels = { 0.25, 0.45, 0.7, 0.95, 0.6, 0.85, 0.4, 0.3, 0.55, 0.75, 0.35, 0.2 };
            foreach (double level in levels)
                bars.Children.Add(new BoxView { WidthRequest = 8, HeightRequest = 90 * level, CornerRadius = 4, Color = level >= 0.7 ? Theme.Lime : Color.FromArgb("#F4F4F2"), VerticalOptions = LayoutOptions.Center });
            var label = Badge("dog bark · 0.92", Theme.Lime);
            label.VerticalOptions = LayoutOptions.End;
            content = new Grid { Children = { bars, label } };
        }
        else
        {
            // The model checker: a model file's name over its inputs and outputs.
            bg = dark;
            content = new VerticalStackLayout
            {
                Spacing = 6,
                Padding = new Thickness(16),
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = "model.tflite", FontFamily = Theme.TitleFont, FontSize = 15, TextColor = Color.FromArgb("#F4F4F2") },
                    new Label { Text = "input   float32 [1, 224, 224, 3]", FontFamily = Theme.BodyFont, FontSize = 11, TextColor = Color.FromArgb("#A3A3A3") },
                    new Label { Text = "output  float32 [1, 1001]", FontFamily = Theme.BodyFont, FontSize = 11, TextColor = Theme.Lime }
                }
            };
        }
        return new Border
        {
            BackgroundColor = bg,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(radius) },
            HeightRequest = 150,
            Content = content
        };
    }

    // ---------- Featured card ----------

    private View FeaturedCard(DemoCard chat, List<DemoCard> cards, bool wide)
    {
        var dark = Color.FromArgb("#0E0E0E");
        var white = Color.FromArgb("#F4F4F2");
        var grey = Color.FromArgb("#A3A3A3");
        var kicker = new Label
        {
            FontSize = 11,
            CharacterSpacing = 1.8,
            FormattedText = new FormattedString
            {
                Spans =
                {
                    new Span { Text = "FEATURED", FontFamily = Theme.TitleFont, TextColor = Theme.Lime },
                    new Span { Text = "  ·  CHAT", FontFamily = Theme.BodyFont, TextColor = grey }
                }
            }
        };
        bool onDevice = Emgu.LiteRT.LM.LiteRtLmInvoke.IsAvailable;

        if (!wide)
        {
            var arrow = new Border
            {
                WidthRequest = 42,
                HeightRequest = 42,
                BackgroundColor = white,
                Stroke = Colors.Transparent,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(21) },
                VerticalOptions = LayoutOptions.Center,
                Content = Theme.MakeIcon(Theme.GlyphChevronRight, dark, 24)
            };
            var info = new Grid { Padding = new Thickness(16, 14), ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            info.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    kicker,
                    new Label { Text = "chat", FontFamily = Theme.HeroFont, FontSize = 40, CharacterSpacing = Theme.Tracking(40, -0.05), LineHeight = 0.95, TextColor = white, FontAutoScalingEnabled = false },
                    new Label { Text = onDevice ? "Gemma 4 · Qwen · on device" : "Claude · your own server", FontFamily = Theme.BodyFont, FontSize = 13, TextColor = grey }
                }
            }, 0, 0);
            info.Add(arrow, 1, 0);
            var phoneCard = new Border
            {
                BackgroundColor = dark,
                Stroke = Theme.IsDark ? Theme.RowBorder : Colors.Transparent,
                StrokeThickness = Theme.IsDark ? 1 : 0,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22) },
                Content = new VerticalStackLayout
                {
                    Children =
                    {
                        new Grid { HeightRequest = 190, BackgroundColor = Color.FromArgb("#161616"), Children = { ChatPreview(13, 18) } },
                        info
                    }
                }
            };
            Tappable(phoneCard, chat);
            return phoneCard;
        }

        Button Pill(string text, bool primary, Func<Page> open)
        {
            var b = new Button
            {
                Text = text,
                TextTransform = TextTransform.Uppercase,
                CharacterSpacing = 1.6,
                FontFamily = Theme.TitleFont,
                FontSize = 14,
                BackgroundColor = primary ? white : Color.FromArgb("#222222"),
                TextColor = primary ? dark : white,
                BorderWidth = 0,
                CornerRadius = 25,
                HeightRequest = 50,
                Padding = new Thickness(26, 0)
            };
            b.Clicked += async (s, e) => await Navigation.PushAsync(open());
            return b;
        }
        var buttons = new HorizontalStackLayout { Spacing = 12, Children = { Pill("Open demo", true, chat.Create) } };
        var watch = cards.FirstOrDefault(c => c.Name == "watch and listen");
        if (watch != null)
            buttons.Children.Add(Pill("Watch and listen", false, watch.Create));

        View Fact(string value, string caption) => new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = value, FontFamily = Theme.TitleFont, FontSize = 24, TextColor = white },
                new Label { Text = caption, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = grey }
            }
        };
        var facts = new HorizontalStackLayout { Spacing = 34 };
        if (onDevice)
        {
            facts.Children.Add(Fact("Gemma 4", "or Qwen"));
            facts.Children.Add(Fact("Offline", "on device"));
        }
        else
            facts.Children.Add(Fact("Claude", "or your server"));
        facts.Children.Add(Fact("Voice", "images · web"));

        var text = new VerticalStackLayout
        {
            Spacing = 18,
            Padding = new Thickness(48, 40),
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                kicker,
                new Label { Text = "chat", FontFamily = Theme.HeroFont, FontSize = 104, CharacterSpacing = Theme.Tracking(104, -5.0 / 104), LineHeight = 0.9, TextColor = white, FontAutoScalingEnabled = false },
                new Label { Text = chat.Description + ".", FontFamily = Theme.BodyFont, FontSize = 19, LineHeight = 1.3, TextColor = grey, MaximumWidthRequest = 480, HorizontalOptions = LayoutOptions.Start },
                buttons,
                new BoxView { HeightRequest = 1, Color = Color.FromArgb("#2A2A2A"), Margin = new Thickness(0, 6, 0, 0) },
                facts
            }
        };
        var card = new Grid { ColumnDefinitions = { new ColumnDefinition(new GridLength(0.42, GridUnitType.Star)), new ColumnDefinition(new GridLength(0.58, GridUnitType.Star)) } };
        card.Add(new Grid { BackgroundColor = Color.FromArgb("#161616"), Children = { ChatPreview(15, 32), Badge("On device", Theme.StatusGreen) } }, 0, 0);
        card.Add(text, 1, 0);
        return new Border
        {
            BackgroundColor = dark,
            // A hairline in dark mode, where the card's black would run into the page's.
            Stroke = Theme.IsDark ? Theme.RowBorder : Colors.Transparent,
            StrokeThickness = Theme.IsDark ? 1 : 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(28) },
            Content = card
        };
    }
}
