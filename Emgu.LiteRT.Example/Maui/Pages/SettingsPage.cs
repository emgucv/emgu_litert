//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Microsoft.Maui.Controls.Shapes;

namespace Maui.Demo.Lite;

/// <summary>
/// The settings screen, as the Emgu CV demo's: light / dark appearance, the models the demos downloaded (with their
/// sizes and a Delete button), and links to the system info and open source license pages.
/// </summary>
public class SettingsPage : ContentPage
{
    private const string AppearanceKey = "appearance";

    /// <summary>Set while the app rebuilds itself after an appearance change, so it comes straight back to this page.</summary>
    internal static bool ReopenAfterThemeChange;

    /// <summary>The saved appearance choice, applied when the app starts ("system" leaves it to the device).</summary>
    internal static AppTheme SavedAppearance
    {
        get
        {
            try
            {
                switch (Preferences.Default.Get(AppearanceKey, "system"))
                {
                    case "light": return AppTheme.Light;
                    case "dark": return AppTheme.Dark;
                }
            }
            catch (Exception)
            {
            }
            return AppTheme.Unspecified;
        }
    }

    private readonly ContentView _appearance = new ContentView();
    private readonly VerticalStackLayout _models = new VerticalStackLayout { Spacing = 0 };

    public SettingsPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        NavigationPage.SetHasNavigationBar(this, false);
        BackgroundColor = Theme.PageBackground;
        _appearance.Content = AppearancePills();

        var body = new VerticalStackLayout
        {
            Padding = new Thickness(20, 16, 20, 28),
            Spacing = 20,
            Children =
            {
                Theme.PageHeader(this, Theme.GlyphSettings, "settings", null, showInfo: false),
                Theme.Divider(),
                Theme.SectionTitle("Appearance"),
                _appearance,
                Note("System follows your device's light or dark mode."),
                Theme.Divider(),
                Theme.SectionTitle("Models"),
                Note("Models the demos downloaded. Delete one to free up space; its demo downloads it again the next time you run it."),
                _models,
                Theme.Divider(),
                Theme.SectionTitle("About"),
                Row("System info", () => Navigation.PushAsync(new AboutPage())),
                Row("Open source licenses", () => Navigation.PushAsync(new LicensesPage())),
                new Label
                {
                    Text = "version " + AppInfo.Current.VersionString,
                    FontFamily = Theme.BodyFont,
                    FontSize = 13,
                    TextColor = Theme.MutedText,
                    Margin = new Thickness(0, 8, 0, 0)
                }
            }
        };
        Content = Theme.CenteredScroll(body);
        _models.Children.Add(new Label { Text = "Measuring...", FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.MutedText });
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = RefreshModelsAsync();
    }

    private static Label Note(string text) => new Label { Text = text, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText };

    // ---------- Appearance ----------

    private View AppearancePills()
    {
        string current = "system";
        try { current = Preferences.Default.Get(AppearanceKey, "system"); } catch (Exception) { }
        var row = new HorizontalStackLayout { Spacing = 10 };
        foreach (string option in new[] { "system", "light", "dark" })
        {
            bool selected = option == current;
            var pill = new Border
            {
                BackgroundColor = selected ? Theme.Accent : Theme.TileBackground,
                Stroke = Colors.Transparent,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(20) },
                Padding = new Thickness(20, 10),
                Content = new Label
                {
                    Text = option.ToUpperInvariant(),
                    FontFamily = Theme.TitleFont,
                    FontSize = 13,
                    CharacterSpacing = 1.5,
                    TextColor = selected ? Theme.OnAccent : Theme.PrimaryText
                }
            };
            SemanticProperties.SetDescription(pill, option + (selected ? ", selected" : ""));
            string choice = option;
            pill.OnTap(() => SetAppearance(choice));
            Theme.AddHover(pill);
            row.Children.Add(pill);
        }
        return row;
    }

    private void SetAppearance(string choice)
    {
        try
        {
            if (choice == Preferences.Default.Get(AppearanceKey, "system"))
                return;
            Preferences.Default.Set(AppearanceKey, choice);
        }
        catch (Exception)
        {
        }
        var app = Application.Current;
        if (app == null)
            return;
        AppTheme before = app.RequestedTheme;
        // The pages are built again in the new colours (App.xaml.cs), and this page opened again on top.
        ReopenAfterThemeChange = true;
        app.UserAppTheme = SavedAppearance;
        // The colours didn't change (e.g. "system" while the device is already dark): no rebuild, just the pills.
        if (app.RequestedTheme == before)
        {
            ReopenAfterThemeChange = false;
            _appearance.Content = AppearancePills();
        }
    }

    // ---------- Models: what the demos downloaded, with sizes, and delete ----------

    // Exactly what each demo downloads, by name, and nothing else: on Mac Catalyst the "cache" folder is the user's
    // whole ~/Library/Caches and the download folder (DownloadableFile.DataFolder) ~/Library/Application Support, both
    // shared with everything else on the Mac. The detectors write into FileSystem.CacheDirectory (DetectorFactory,
    // SoundEventsPage); the older TF Lite models (COCO SSD, MobileNet, Inception) into a folder of DataFolder.
    private static readonly (string Name, string[] Cache, string[] AppData)[] KnownModels =
    {
        ("coco ssd mobilenet", new string[0], new[] { "CocoSsdMobilenetV3" }),
        ("yolox nano", new[] { "yolox_nano_float32.tflite" }, new string[0]),
        ("picodet s", new[] { "picodet_s_416_coco_float32.tflite" }, new string[0]),
        ("d-fine nano", new[] { "dfine_n_coco_640_float32.tflite" }, new string[0]),
        ("hand gestures", new[] { "gesture_recognizer.task", "mediapipe-hands" }, new string[0]),
        ("body pose", new[] { "pose_landmarker_lite.task", "pose_landmarker_full.task", "pose_landmarker_heavy.task",
            "mediapipe-pose-lite", "mediapipe-pose-full", "mediapipe-pose-heavy" }, new string[0]),
        ("face", new[] { "face_landmarker.task", "mediapipe-face" }, new string[0]),
        ("holistic", new[] { "holistic_landmarker.task", "mediapipe-holistic" }, new string[0]),
        ("mobilenet", new string[0], new[] { "Mobilenet" }),
        ("inception", new string[0], new[] { "Inception" }),
        ("sound events", new[] { "yamnet.tflite" }, new string[0]),
    };

    // Where DownloadableFile puts its downloads: LocalApplicationData, except ~/Library/Application Support on Mac Catalyst.
    private static string AppDataFolder => Emgu.LiteRT.Util.DownloadableFile.DataFolder;

    // The chat's models (LiteRT-LM's folder); deleted from the chat's own storage page, which also stops the model first.
    private static string ChatModelFolder => System.IO.Path.Combine(AppDataFolder, Emgu.LiteRT.LM.Models.LanguageModel.DefaultLocalSubfolder);

    private sealed class ModelEntry
    {
        public string Name;
        public List<string> Paths = new List<string>();
        public long Bytes;
        public int Files;
    }

    private static string Size(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB"
        : bytes >= 1 << 20 ? $"{bytes / (double)(1 << 20):0.0} MB"
        : $"{Math.Max(1, bytes / 1024)} KB";

    private static List<ModelEntry> ScanModels()
    {
        var list = new List<ModelEntry>();
        string cache = FileSystem.CacheDirectory;
        string appData = AppDataFolder;
        foreach (var (name, cacheNames, appDataNames) in KnownModels)
        {
            var entry = new ModelEntry { Name = name };
            foreach (string path in cacheNames.Select(n => System.IO.Path.Combine(cache, n))
                .Concat(appDataNames.Select(n => System.IO.Path.Combine(appData, n))))
            {
                try
                {
                    if (System.IO.File.Exists(path))
                    {
                        entry.Paths.Add(path);
                        entry.Bytes += new System.IO.FileInfo(path).Length;
                        entry.Files++;
                    }
                    else if (System.IO.Directory.Exists(path))
                    {
                        var files = new System.IO.DirectoryInfo(path).GetFiles("*", System.IO.SearchOption.AllDirectories);
                        entry.Paths.Add(path);
                        entry.Bytes += files.Sum(f => f.Length);
                        entry.Files += files.Length;
                    }
                }
                catch (Exception)
                {
                }
            }
            if (entry.Bytes > 0)
                list.Add(entry);
        }
        return list.OrderByDescending(e => e.Bytes).ToList();
    }

    private static long FolderSize(string path)
    {
        try
        {
            return System.IO.Directory.Exists(path)
                ? new System.IO.DirectoryInfo(path).EnumerateFiles("*", System.IO.SearchOption.AllDirectories).Sum(f => f.Length)
                : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private async Task RefreshModelsAsync()
    {
        // Sizes are measured off the UI thread (the chat's models are several GB of files).
        List<ModelEntry> models;
        long chatBytes;
        try
        {
            (models, chatBytes) = await Task.Run(() => (ScanModels(), FolderSize(ChatModelFolder)));
        }
        catch (Exception ex)
        {
            _models.Children.Clear();
            _models.Children.Add(new Label { Text = "Could not read the models: " + ex.Message, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.MutedText });
            return;
        }
        _models.Children.Clear();
        if (models.Count == 0)
            _models.Children.Add(new Label { Text = "No demo models downloaded yet. Each demo downloads its model the first time you run it.", FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.MutedText, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var m in models)
            _models.Children.Add(ModelRow(m));
        if (models.Count > 0)
            _models.Children.Add(new Label { Text = $"{Size(models.Sum(m => m.Bytes))} in total · close a demo before deleting its model", FontFamily = Theme.BodyFont, FontSize = 12, TextColor = Theme.MutedText, Margin = new Thickness(0, 6, 0, 8) });
        if (chatBytes > 0)
        {
            var chat = new Grid { Padding = new Thickness(0, 8), ColumnSpacing = 12, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            chat.Add(new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = "chat models", FontFamily = Theme.TitleFont, FontSize = 16, TextColor = Theme.PrimaryText },
                    new Label { Text = "Delete them in the chat, under Settings, Storage.", FontFamily = Theme.BodyFont, FontSize = 12, TextColor = Theme.MutedText }
                }
            }, 0, 0);
            chat.Add(new Label { Text = Size(chatBytes), FontFamily = Theme.BodyFont, FontSize = 14, TextColor = Theme.SecondaryText, VerticalOptions = LayoutOptions.Center }, 1, 0);
            _models.Children.Add(chat);
        }
    }

    private View ModelRow(ModelEntry m)
    {
        var row = new Grid
        {
            Padding = new Thickness(0, 8),
            ColumnSpacing = 12,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }
        };
        row.Add(new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = m.Name, FontFamily = Theme.TitleFont, FontSize = 16, TextColor = Theme.PrimaryText, LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = m.Files == 1 ? "1 file" : $"{m.Files} files", FontFamily = Theme.BodyFont, FontSize = 12, TextColor = Theme.MutedText }
            }
        }, 0, 0);
        row.Add(new Label { Text = Size(m.Bytes), FontFamily = Theme.BodyFont, FontSize = 14, TextColor = Theme.SecondaryText, VerticalOptions = LayoutOptions.Center }, 1, 0);
        // A labelled red "Delete" pill: clearly a button, clearly destructive.
        var delete = new Border
        {
            BackgroundColor = Theme.TileBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
            Padding = new Thickness(14, 7),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = "DELETE", FontFamily = Theme.TitleFont, FontSize = 11, CharacterSpacing = 1.2, TextColor = Theme.Danger, VerticalOptions = LayoutOptions.Center }
        };
        SemanticProperties.SetDescription(delete, "Delete " + m.Name);
        delete.OnTap(async () =>
        {
            bool ok = await DisplayAlertAsync("Delete model?",
                $"Delete \"{m.Name}\" ({Size(m.Bytes)})? The demo downloads it again the next time you run it.", "Delete", "Cancel");
            if (!ok)
                return;
            try
            {
                foreach (string path in m.Paths)
                {
                    if (System.IO.Directory.Exists(path))
                        System.IO.Directory.Delete(path, true);
                    else if (System.IO.File.Exists(path))
                        System.IO.File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Could not delete", ex.Message, "OK");
            }
            await RefreshModelsAsync();
        });
        Theme.AddHover(delete);
        row.Add(delete, 2, 0);
        return row;
    }

    // ---------- About ----------

    private View Row(string text, Func<Task> onTap)
    {
        var grid = new Grid
        {
            Padding = new Thickness(0, 10),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        grid.Add(new Label { Text = text, FontFamily = Theme.TitleFont, FontSize = 17, TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center }, 0, 0);
        grid.Add(Theme.MakeIcon(Theme.GlyphChevronRight, Theme.MutedText, 22), 1, 0);
        grid.OnTap(async () => await onTap());
        Theme.AddHover(grid);
        return grid;
    }
}
