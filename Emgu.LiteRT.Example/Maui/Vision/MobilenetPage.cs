//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.       
//----------------------------------------------------------------------------

using System.Diagnostics;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.TF.Lite;
using Emgu.TF.Lite.Models;
using Emgu.LiteRT.LM.Maui;

namespace Maui.Demo.Lite;

public class MobilenetPage : DemoPage
{
    private Mobilenet _mobilenet;
    private bool _delegateApplied;
    private readonly Picker _picker;

    public MobilenetPage()
        : base(
            "Mobilenet",
            "Recognize what is in a photo.",
            Theme.GlyphImage,
            "Classifies the whole image with MobileNet v2 running on the TensorFlow Lite interpreter, and lists the most likely labels with their probabilities. CPU is always available; NNAPI and GPU appear when the device supports them.",
            new[]
            {
                new Sample("space_shuttle.jpg", "Space shuttle"),
                new Sample("dog416.png", "Dog & bike", Theme.GlyphPets),
                new Sample("surfers.jpg", "Surfers"),
                new Sample("tulips.jpg", "Tulips")
            },
            0,
            "Classify Image",
            "Top predictions")
    {
        _picker = new Picker { Title = "TF Lite backend", FontFamily = Theme.BodyFont, FontSize = 16, TextColor = Theme.PrimaryText, TitleColor = Theme.SecondaryText };
        _picker.Items.Add("CPU");
#if __ANDROID__
        if (TfLiteInvoke.DefaultNnApiDelegate != null)
            _picker.Items.Add("NNAPI");
#endif
        if (TfLiteInvoke.DefaultGpuDelegateV2 != null)
            _picker.Items.Add("GPU");
        _picker.SelectedIndex = 0;
        _picker.SelectedIndexChanged += (s, e) => ReleaseModel();
        if (_picker.Items.Count > 1)
        {
            var row = new Grid
            {
                ColumnSpacing = 14,
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }
            };
            row.Add(Theme.IconTile(Theme.GlyphSettings, 42, 22, 11), 0, 0);
            row.Add(_picker, 1, 0);
            AddOptionsCard(Theme.Card(row, 14));
        }
    }

    protected override void ReleaseModel()
    {
        _mobilenet?.Dispose();
        _mobilenet = null;
        _delegateApplied = false;
    }

    protected override bool SupportsLiveCamera => true;

    // A classifier: the list is the result; live frames get the top labels drawn on them.
    protected override bool DrawsOnPhoto => false;

    protected override string AnalyzingText => "Classifying...";

    protected override void SetOptionsEnabled(bool enabled) => _picker.IsEnabled = enabled;

    protected override async Task PrepareAsync()
    {
        if (_mobilenet == null)
        {
            _mobilenet = new Mobilenet { NumThreads = CpuThreadSettings.Count };
            _mobilenet.OnDownloadProgressChanged += OnDownloadProgress;
        }
        ShowProgress("Preparing the Mobilenet model...\n(the first run downloads it)");
        await _mobilenet.Init();

        if (!_mobilenet.Imported)
            throw new Exception("Failed to initialize the Mobilenet model.");

        if (_picker.SelectedIndex > 0 && !_delegateApplied)
        {
            string backend = _picker.SelectedItem.ToString();
            Mobilenet mobilenet = _mobilenet;
            ShowProgress("Preparing " + backend + "...");
            // On a background thread (a GPU delegate compiles its programs here), and on the same thread as the status
            // check: LastErrorMessage is the calling thread's.
            string error = await Task.Run(() =>
            {
                IDelegate tfDelegate = backend == "NNAPI" ? TfLiteInvoke.DefaultNnApiDelegate : TfLiteInvoke.DefaultGpuDelegateV2;
                return mobilenet.Interpreter.ModifyGraphWithDelegate(tfDelegate) == Status.Ok ? null : TfLiteInvoke.LastErrorMessage;
            });
            if (error != null)
            {
                // A failed delegate can leave the graph half modified: start again from a fresh model on the next run.
                ReleaseModel();
                throw new Exception(backend + " could not be used: " + (string.IsNullOrEmpty(error) ? "the delegate failed." : error));
            }
            _delegateApplied = true;
        }
    }

    protected override DemoResult Analyze(Mat input, Mat render)
    {
        _mobilenet.WriteInput(input);
        Stopwatch watch = Stopwatch.StartNew();
        Mobilenet.RecognitionResult[] result = _mobilenet.Invoke();
        watch.Stop();

        DemoResult demo = new DemoResult { Summary = $"Recognized in {watch.ElapsedMilliseconds} ms" };
        foreach (var r in result.Take(5))
            demo.Rows.Add(new ResultRow(r.Label, $"{r.Probability * 100:0.#}%", r.Probability));
        ImageUtil.DrawLabels(render, result.Take(3).Select(r => (r.Label, (double)r.Probability)));
        return demo;
    }
}
