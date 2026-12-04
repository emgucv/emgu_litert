//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Util;
using Microsoft.Maui.Controls.Shapes;
using Emgu.LiteRT.Models.CV.Maui;
using Emgu.LiteRT.LM.Maui;

namespace Maui.Demo.Lite;

/// <summary>One line of a results list. A negative <see cref="Fraction"/> hides the bar.</summary>
public sealed class ResultRow
{
    public string Label;
    public string Value;
    public double Fraction = -1;

    public ResultRow(string label, string value, double fraction = -1)
    {
        Label = label;
        Value = value;
        Fraction = fraction;
    }
}

public sealed class DemoResult
{
    /// <summary>Image to show instead of the input (disposed by the page), or null to keep the input.</summary>
    public Mat Annotated;
    public List<ResultRow> Rows = new List<ResultRow>();
    public string Summary;
}

internal static class ImageUtil
{
    public static async Task<byte[]> ReadAppFileAsync(string fileName)
    {
        using Stream stream = await FileSystem.OpenAppPackageFileAsync(fileName);
        using MemoryStream ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return ms.ToArray();
    }

    public static Mat Decode(byte[] bytes)
    {
        Mat m = new Mat();
        CvInvoke.Imdecode(bytes, ImreadModes.ColorBgr, m);
        if (m.IsEmpty)
        {
            m.Dispose();
            return null;
        }
        return m;
    }

    public static Mat Downscale(Mat src, int maxDim)
    {
        int longest = Math.Max(src.Width, src.Height);
        if (longest <= maxDim)
            return src;
        double scale = (double)maxDim / longest;
        Mat dst = new Mat();
        CvInvoke.Resize(src, dst, new System.Drawing.Size((int)(src.Width * scale), (int)(src.Height * scale)));
        src.Dispose();
        return dst;
    }

    public static byte[] Encode(Mat m)
    {
        using VectorOfByte buf = new VectorOfByte();
        CvInvoke.Imencode(".png", m, buf);
        return buf.ToArray();
    }

    public static ImageSource ToImageSource(byte[] png) => ImageSource.FromStream(() => new MemoryStream(png));

    // A classifier's top labels at the top of a live frame, outlined so they can be read over any picture.
    public static void DrawLabels(Mat render, IEnumerable<(string Label, double Probability)> top)
    {
        int y = 28;
        foreach (var (label, probability) in top)
        {
            string text = $"{label} {probability * 100:0}%";
            var at = new System.Drawing.Point(10, y);
            CvInvoke.PutText(render, text, at, HersheyFonts.Duplex, 0.7, new Emgu.CV.Structure.MCvScalar(0, 0, 0), 4);
            CvInvoke.PutText(render, text, at, HersheyFonts.Duplex, 0.7, new Emgu.CV.Structure.MCvScalar(255, 255, 255), 1);
            y += 28;
        }
    }
}

/// <summary>
/// Card-style page shared by the image demos: header, input image with a "Change Photo" sheet,
/// a run button, a results list and a collapsible about card.
/// </summary>
public abstract class DemoPage : ContentPage
{
    public sealed class Sample
    {
        public string File;
        public string Name;
        public string Glyph;
        public Sample(string file, string name, string glyph = null)
        {
            File = file;
            Name = name;
            Glyph = glyph ?? Theme.GlyphImage;
        }
    }

    private readonly Sample[] _samples;
    private readonly int _defaultSample;
    private readonly string _resultsTitle;
    private readonly string _idleText;

    private readonly Image _previewImage;
    private readonly VerticalStackLayout _resultsRows;
    private readonly VerticalStackLayout _emptyState;
    private readonly Label _emptyTitle;
    private readonly Label _emptySubtitle;
    private readonly Label _resultsCountLabel;
    private readonly Image _resultsCheck;
    private readonly Label _resultsTimeLabel;
    private readonly Button _runButton;
    private Button _liveButton;
    private Action<string> _progressTarget;
    private readonly LoadingOverlay _loading;
    private readonly MenuSheet _sheet;

    private readonly VerticalStackLayout _content;
    private readonly Border _controlsPanel;
    private readonly Border _photoPanel;
    private readonly Border _photoBadge;
    private readonly Label _photoBadgeLabel;
    private Mat _currentImage;
    private bool _running;
    // The page was popped while a run was using the image and the model: they are let go of when it ends.
    private bool _releaseAfterRun;
    private bool _defaultLoaded;

    protected DemoPage(
        string title,
        string subtitle,
        string glyph,
        string about,
        Sample[] samples,
        int defaultSample,
        string runText,
        string resultsTitle = "Results",
        string idleText = "Tap the button above to analyze the image.")
    {
        Title = title;
        BackgroundColor = Theme.PageBackground;
        Shell.SetNavBarIsVisible(this, false);

        _samples = samples;
        _defaultSample = defaultSample;
        _resultsTitle = resultsTitle;
        _idleText = idleText;

        // ---------- Photo panel (the Emgu CV demo's: a grey well with the result's badge and a change-photo pill) ----------
        _previewImage = new Image { Aspect = Aspect.AspectFit, Margin = new Thickness(0, 52, 0, 0) };
        _photoBadgeLabel = new Label { FontFamily = Theme.TitleFont, FontSize = 13, TextColor = Colors.White, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, MaximumWidthRequest = 300 };
        _photoBadge = new Border
        {
            BackgroundColor = Theme.PhotoBadgeBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(100) },
            Padding = new Thickness(12, 7),
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Start,
            IsVisible = false,
            Content = new HorizontalStackLayout
            {
                Spacing = 8,
                Children = { new BoxView { WidthRequest = 8, HeightRequest = 8, CornerRadius = 4, Color = Theme.StatusGreen, VerticalOptions = LayoutOptions.Center }, _photoBadgeLabel }
            }
        };
        var changePhoto = Theme.PillButton(Theme.GlyphImage, "Change photo", OnChangePhoto);
        changePhoto.HorizontalOptions = LayoutOptions.End;
        changePhoto.VerticalOptions = LayoutOptions.Start;
        _photoPanel = new Border
        {
            BackgroundColor = Theme.CardBackground,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(28) },
            Padding = new Thickness(16),
            Content = new Grid { Children = { _previewImage, _photoBadge, changePhoto } }
        };

        // ---------- Buttons ----------
        _runButton = Theme.PrimaryButton(runText, Theme.GlyphPlay);
        _runButton.Clicked += OnRunClicked;

        // ---------- Results ----------
        _resultsCountLabel = new Label { Text = "", FontFamily = Theme.BodyFont, FontSize = 14, TextColor = Theme.SecondaryText, VerticalOptions = LayoutOptions.Center };
        _resultsCheck = Theme.MakeIcon(Theme.GlyphCheck, Theme.Success, 18);
        _resultsCheck.IsVisible = false;
        _resultsTimeLabel = new Label { Text = "", FontFamily = Theme.BodyFont, FontSize = 12, TextColor = Theme.SecondaryText, IsVisible = false, HorizontalTextAlignment = TextAlignment.End };
        var countRow = new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.End, Children = { _resultsCountLabel, _resultsCheck } };
        var statusStack = new VerticalStackLayout { HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center, Children = { countRow, _resultsTimeLabel } };

        var resultsHeader = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        resultsHeader.Add(Theme.SectionTitle(_resultsTitle), 0, 0);
        resultsHeader.Add(statusStack, 1, 0);

        _emptyTitle = new Label { Text = "Nothing yet", FontFamily = Theme.TitleFont, FontSize = 15, TextColor = Theme.PrimaryText, HorizontalTextAlignment = TextAlignment.Center };
        _emptySubtitle = new Label { Text = _idleText, FontFamily = Theme.BodyFont, FontSize = 13, TextColor = Theme.SecondaryText, HorizontalTextAlignment = TextAlignment.Center };
        _emptyState = new VerticalStackLayout
        {
            Spacing = 6,
            Padding = new Thickness(0, 18, 0, 8),
            HorizontalOptions = LayoutOptions.Center,
            Children = { Theme.MakeIcon(Theme.GlyphImage, Theme.Chevron, 40), _emptyTitle, _emptySubtitle }
        };
        _resultsRows = new VerticalStackLayout { Spacing = 0 };
        var results = new VerticalStackLayout { Spacing = 12, Children = { Theme.Divider(), resultsHeader, _emptyState, _resultsRows } };

        // ---------- Controls: options, the run and live camera buttons, results, about ----------
        _content = new VerticalStackLayout { Spacing = 16 };
        _content.Children.Add(_runButton);
        _content.Children.Add(results);
        _content.Children.Add(Theme.AboutCard(about));
        // Wide windows: one panel beside the photo, as the Emgu CV demo's; phones: under the photo, no panel.
        _controlsPanel = new Border
        {
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(28) },
            Content = _content
        };

        // ---------- Page ----------
        var (tag, category) = MainPage.Describe(title);
        var header = Theme.PageHeader(this, glyph, title, subtitle, tag: tag, category: category);
        var body = new Grid { ColumnSpacing = 24, RowSpacing = 20 };
        var page = new VerticalStackLayout { Spacing = 24, Children = { header, body } };

        _loading = new LoadingOverlay();
        _sheet = new MenuSheet();

        bool? wideNow = null;
        void Layout(double width)
        {
            bool wide = width >= 900;
            page.Padding = new Thickness(wide ? 40 : 16, 16, wide ? 40 : 16, 32);
            if (wideNow == wide)
                return;
            wideNow = wide;
            body.Children.Clear();
            body.ColumnDefinitions.Clear();
            body.RowDefinitions.Clear();
            if (wide)
            {
                body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(400)));
                body.Add(_photoPanel, 0, 0);
                body.Add(_controlsPanel, 1, 0);
                _previewImage.HeightRequest = 560;
                _controlsPanel.BackgroundColor = Theme.CardBackground;
                _controlsPanel.Padding = new Thickness(24);
                _controlsPanel.VerticalOptions = LayoutOptions.Start;
            }
            else
            {
                body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                body.Add(_photoPanel, 0, 0);
                body.Add(_controlsPanel, 0, 1);
                _previewImage.HeightRequest = 340;
                _controlsPanel.BackgroundColor = Colors.Transparent;
                _controlsPanel.Padding = new Thickness(0);
            }
        }

        // Cap the width and centre it on very wide windows.
        page.HorizontalOptions = LayoutOptions.Center;
        var scroll = new Microsoft.Maui.Controls.ScrollView { Content = page };
        scroll.SizeChanged += (s, e) =>
        {
            if (scroll.Width <= 0)
                return;
            page.WidthRequest = Math.Min(1400, scroll.Width);
            Layout(scroll.Width);
        };
        Layout(400);
        Content = new Grid { Children = { scroll, _loading, _sheet } };
    }

    /// <summary>Adds an extra card between the input image and the run button (e.g. a backend picker).</summary>
    protected void AddOptionsCard(View card)
    {
        _content.Children.Insert(_content.Children.IndexOf(_runButton), card);
    }

    /// <summary>
    /// A picker of the model's backend: the CPU, and <paramref name="gpuText"/> where LiteRT's GPU can be tried
    /// (<see cref="Emgu.LiteRT.Models.CocoDetector.CanTryGpu"/> and <paramref name="gpu"/>). Choosing another releases the
    /// model. Add it with <see cref="AddOptionsCard"/>; <see cref="UsesGpu"/> reads it.
    /// </summary>
    protected Picker BackendPicker(string title = "Backend", string gpuText = "GPU (CPU fallback)", bool gpu = true, bool gpuByDefault = false)
    {
        var picker = new Picker { Title = title, FontFamily = Theme.BodyFont, FontSize = 16, TextColor = Theme.PrimaryText, TitleColor = Theme.SecondaryText };
        picker.Items.Add("CPU");
        bool canTryGpu = gpu && Emgu.LiteRT.Models.CocoDetector.CanTryGpu;
        if (canTryGpu)
            picker.Items.Add(gpuText);
        picker.SelectedIndex = canTryGpu && gpuByDefault ? 1 : 0;
        picker.SelectedIndexChanged += (_, _) => ReleaseModel();
        return picker;
    }

    /// <summary>True when a <see cref="BackendPicker"/> has the GPU chosen.</summary>
    protected static bool UsesGpu(Picker backend) => backend.SelectedIndex == 1;

    private int _cpuReloadVersion = CpuThreadSettings.ReloadVersion;

    /// <summary>
    /// Run the model on the image. Called on the UI thread; push heavy work to a background thread. By default:
    /// <see cref="PrepareAsync"/>, then <see cref="Analyze"/> on a background thread.
    /// </summary>
    protected virtual async Task<DemoResult> RunAsync(Mat input)
    {
        await PrepareAsync();
        ShowProgress(AnalyzingText);
        return await Task.Run(() =>
        {
            Mat render = input.Clone();
            DemoResult result = Analyze(input, render);
            if (DrawsOnPhoto)
                result.Annotated = render;
            else
                render.Dispose();
            return result;
        });
    }

    /// <summary>Load the model (on the first run, or after <see cref="ReleaseModel"/>). Called on the UI thread.</summary>
    protected virtual Task PrepareAsync() => Task.CompletedTask;

    /// <summary>
    /// Run the prepared model on an image and draw what it found into <paramref name="render"/>, a copy of the image:
    /// the rows, and a summary such as the time it took. Called on a background thread - for each frame of the live
    /// camera too, so keep it quick.
    /// </summary>
    protected virtual DemoResult Analyze(Mat input, Mat render) => throw new NotSupportedException();

    /// <summary>True if the page implements <see cref="PrepareAsync"/> and <see cref="Analyze"/>, which gives it a live camera.</summary>
    protected virtual bool SupportsLiveCamera => false;

    /// <summary>True (the default) to show what <see cref="Analyze"/> drew on a photo; false for a list only (a classifier).</summary>
    protected virtual bool DrawsOnPhoto => true;

    /// <summary>The progress text while a photo is analyzed.</summary>
    protected virtual string AnalyzingText => "Analyzing...";

    /// <summary>Enable or disable the page's options (e.g. a backend picker) while its model is in use.</summary>
    protected virtual void SetOptionsEnabled(bool enabled)
    {
    }

    // For LiveDemoPage: the same model, prepared and run frame by frame, with the progress shown there.
    internal async Task PrepareForLiveAsync(Action<string> progress)
    {
        _progressTarget = progress;
        try
        {
            if (_cpuReloadVersion != CpuThreadSettings.ReloadVersion)
            {
                ReleaseModel();
                _cpuReloadVersion = CpuThreadSettings.ReloadVersion;
            }
            await PrepareAsync();
        }
        finally { _progressTarget = null; }
    }

    internal DemoResult AnalyzeLive(Mat input, Mat render) => AnalyzeFrame(input, render);

    /// <summary>Run the prepared model on a frame of the live camera: <see cref="Analyze"/> unless the page tracks from one frame to the next.</summary>
    protected virtual DemoResult AnalyzeFrame(Mat input, Mat render) => Analyze(input, render);

    internal void SetOptionsEnabledForLive(bool enabled) => SetOptionsEnabled(enabled);

    /// <summary>Free native model objects: when the page is popped, and when an option (e.g. the backend) changes.</summary>
    protected virtual void ReleaseModel()
    {
    }

    /// <summary>Allow a subclass to clear state when the picked image changes.</summary>
    protected virtual void OnImageChanged()
    {
    }

    protected void ShowProgress(string message)
    {
        Action<string> target = _progressTarget;
        if (target != null)
            target(message);
        else
            MainThread.BeginInvokeOnMainThread(() => _loading.SetMessage(message));
    }

    protected void OnDownloadProgress(long? totalBytesToReceive, long bytesReceived, double? progressPercentage)
    {
        string msg = totalBytesToReceive.HasValue && totalBytesToReceive.Value > 0
            ? $"Downloading AI model...\n{bytesReceived / (1024 * 1024)} of {totalBytesToReceive.Value / (1024 * 1024)} MB ({(int)(progressPercentage ?? 0)}%)"
            : $"Downloading AI model...\n{bytesReceived / (1024 * 1024)} MB";
        ShowProgress(msg);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // The live camera: where LiveCamera runs, for pages that analyze frame by frame.
        if (_liveButton == null && SupportsLiveCamera && LiveCamera.Supported)
        {
            _liveButton = Theme.SecondaryButton("Live Camera", Theme.GlyphCamera);
            _liveButton.Clicked += OnLiveClicked;
            _content.Children.Insert(_content.Children.IndexOf(_runButton) + 1, _liveButton);
        }
        if (!_defaultLoaded)
        {
            _defaultLoaded = true;
            Mat m = await LoadSampleAsync(_defaultSample);
            if (m != null)
                SetCurrentImage(m);
        }
    }

    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        if (!Navigation.NavigationStack.Contains(this) && !Navigation.ModalStack.Contains(this))
        {
            // A run still reads the image and the model on a background thread: OnRunClicked lets go of them when it ends.
            if (_running)
                _releaseAfterRun = true;
            else
                ReleaseImageAndModel();
        }
    }

    private void ReleaseImageAndModel()
    {
        _currentImage?.Dispose();
        _currentImage = null;
        ReleaseModel();
    }

    // ---------- Image sources ----------

    private async void OnChangePhoto()
    {
        UiStallWatchdog.Mark("Change photo: " + Title);
        // Not while a run analyzes the current photo: replacing it disposes the image the background thread reads.
        if (_running)
            return;
        var rows = new List<(string Section, string Glyph, string Text, string Value)>();
        for (int i = 0; i < _samples.Length; i++)
            rows.Add((i == 0 ? "SAMPLE IMAGES" : null, _samples[i].Glyph, _samples[i].Name, "sample:" + i));
        rows.Add(("YOUR PHOTOS", Theme.GlyphImage, "Photo Library", "library"));
        if (MediaPicker.Default.IsCaptureSupported)
            rows.Add((null, Theme.GlyphCamera, "Take Photo", "camera"));

        try
        {
            string action = await _sheet.ShowAsync("Change Photo", rows);
            if (string.IsNullOrEmpty(action) || _running)
                return;

            if (action.StartsWith("sample:", StringComparison.Ordinal))
            {
                Mat sm = await LoadSampleAsync(int.Parse(action.Substring("sample:".Length)));
                if (sm != null)
                    SetCurrentImage(sm);
                return;
            }

            FileResult file = action == "camera"
                ? await MediaPicker.Default.CapturePhotoAsync()
                : (await MediaPicker.Default.PickPhotosAsync())?.FirstOrDefault();
            if (file == null)
                return;

            _loading.Show("Loading photo...");
            using Stream stream = await file.OpenReadAsync();
            using MemoryStream ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            Mat m = ImageUtil.Decode(ms.ToArray());
            _loading.Hide();
            if (m == null)
            {
                await DisplayAlertAsync("Photo", "That file could not be read as an image.", "OK");
                return;
            }
            SetCurrentImage(ImageUtil.Downscale(m, 1024));
        }
        catch (Exception ex)
        {
            _loading.Hide();
            await DisplayAlertAsync("Could not load photo", ex.Message, "OK");
        }
    }

    private async Task<Mat> LoadSampleAsync(int idx)
    {
        try
        {
            Mat m = ImageUtil.Decode(await ImageUtil.ReadAppFileAsync(_samples[idx].File));
            if (m == null)
                await DisplayAlertAsync("Photo", _samples[idx].Name + " could not be read as an image.", "OK");
            return m;
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not load " + _samples[idx].Name, ex.Message, "OK");
            return null;
        }
    }

    private void SetCurrentImage(Mat image)
    {
        _currentImage?.Dispose();
        _currentImage = image;
        _previewImage.Source = ImageUtil.ToImageSource(ImageUtil.Encode(image));
        ResetResults();
        OnImageChanged();
    }

    private void ResetResults()
    {
        _resultsRows.Children.Clear();
        _emptyState.IsVisible = true;
        _emptyTitle.Text = "Nothing yet";
        _emptySubtitle.Text = _idleText;
        _resultsCountLabel.Text = "";
        _resultsCheck.IsVisible = false;
        _resultsTimeLabel.IsVisible = false;
        _photoBadge.IsVisible = false;
    }

    // ---------- Running ----------

    private async void OnLiveClicked(object sender, EventArgs e)
    {
        UiStallWatchdog.Mark("Live camera: " + Title);
        if (_running)
            return;
        await Navigation.PushAsync(new LiveDemoPage(this, Title), false);
    }

    private async void OnRunClicked(object sender, EventArgs e)
    {
        UiStallWatchdog.Mark("Run: " + Title);
        if (_running || _currentImage == null)
            return;

        _running = true;
        _runButton.IsEnabled = false;
        SetOptionsEnabled(false);
        _loading.Show("Preparing...");
        try
        {
            if (_cpuReloadVersion != CpuThreadSettings.ReloadVersion)
            {
                ReleaseModel();
                _cpuReloadVersion = CpuThreadSettings.ReloadVersion;
            }
            DemoResult result = await RunAsync(_currentImage);
            if (_releaseAfterRun)
            {
                result.Annotated?.Dispose();
                return;
            }

            if (result.Annotated != null)
            {
                using (result.Annotated)
                    _previewImage.Source = ImageUtil.ToImageSource(ImageUtil.Encode(result.Annotated));
            }

            _resultsRows.Children.Clear();
            _emptyState.IsVisible = false;
            for (int i = 0; i < result.Rows.Count; i++)
                _resultsRows.Children.Add(BuildRow(result.Rows[i], i == result.Rows.Count - 1));

            _resultsCountLabel.Text = result.Rows.Count == 1 ? "1 result" : $"{result.Rows.Count} results";
            _resultsCountLabel.TextColor = Theme.PrimaryText;
            _resultsCheck.IsVisible = result.Rows.Count > 0;
            _resultsTimeLabel.Text = result.Summary ?? "";
            _resultsTimeLabel.IsVisible = !string.IsNullOrEmpty(result.Summary);
            // On the photo: "3 results · 18 ms", as the Emgu CV demo's badge.
            _photoBadgeLabel.Text = _resultsCountLabel.Text + (string.IsNullOrEmpty(result.Summary) ? "" : " · " + result.Summary);
            _photoBadge.IsVisible = true;

            if (result.Rows.Count == 0)
            {
                _emptyState.IsVisible = true;
                _emptyTitle.Text = "Nothing found";
                _emptySubtitle.Text = "Try a different photo.";
            }
        }
        catch (Exception ex)
        {
            _resultsRows.Children.Clear();
            _emptyState.IsVisible = true;
            _emptyTitle.Text = "Something went wrong";
            _emptySubtitle.Text = ex.Message;
        }
        finally
        {
            _running = false;
            _runButton.IsEnabled = true;
            SetOptionsEnabled(true);
            _loading.Hide();
            if (_releaseAfterRun)
            {
                _releaseAfterRun = false;
                ReleaseImageAndModel();
            }
        }
    }

    private static View BuildRow(ResultRow row, bool isLast)
    {
        var grid = new Grid
        {
            Padding = new Thickness(2, 12),
            ColumnSpacing = 12,
            RowSpacing = 8,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) }
        };
        grid.Add(new Label { Text = row.Label, FontFamily = Theme.BodyFont, FontSize = 16, TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center }, 0, 0);
        grid.Add(new Label { Text = row.Value, FontFamily = Theme.TitleFont, FontSize = 15, TextColor = Theme.PrimaryText, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center }, 1, 0);

        if (row.Fraction >= 0)
        {
            var track = new Grid { HeightRequest = 6, BackgroundColor = Theme.TileBackground };
            var fill = new BoxView { Color = Theme.Accent, HorizontalOptions = LayoutOptions.Start, CornerRadius = 3 };
            track.Children.Add(fill);
            track.SizeChanged += (s, e) => fill.WidthRequest = Math.Max(4, track.Width * Math.Clamp(row.Fraction, 0, 1));
            var trackBorder = new Border { Stroke = Colors.Transparent, StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(3) }, Content = track };
            grid.Add(trackBorder, 0, 1);
            Grid.SetColumnSpan(trackBorder, 2);
        }

        var stack = new VerticalStackLayout();
        stack.Children.Add(grid);
        if (!isLast)
            stack.Children.Add(Theme.Divider());
        return stack;
    }
}
