//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System.Globalization;
using Emgu.LiteRT.LM.Agents;
using Emgu.LiteRT.LM.Models;
using Emgu.LiteRT.LM.Server;
using Emgu.LiteRT.Models;

namespace Emgu.LiteRT.LM.Maui.Images;

/// <summary>A picture an <see cref="IImageModel"/> drew.</summary>
/// <param name="Rgb">Interleaved RGB888 pixels, row by row</param>
/// <param name="Width">The width in pixels</param>
/// <param name="Height">The height in pixels</param>
/// <param name="Elapsed">How long it took</param>
/// <param name="Png">The picture already PNG-encoded (a server's), or null (the feature encodes <paramref name="Rgb"/>)</param>
public sealed record ImageModelPicture(byte[] Rgb, int Width, int Height, TimeSpan Elapsed, byte[] Png = null);

/// <summary>
/// An image model <see cref="ImageFeature"/> draws with: downloads its files, loads, and draws a picture for a prompt.
/// <see cref="ZImageTurboImageModel"/> and <see cref="OmniImageModel"/> (LiteRT-LM's Bonsai Image and FLUX.2-klein)
/// are the ones this package has.
/// </summary>
public interface IImageModel : IDisposable
{
    /// <summary>The name to show, e.g. "Bonsai Image 4B".</summary>
    string Name { get; }

    /// <summary>The picture size to show, e.g. "512 x 512".</summary>
    string SizeLabel { get; }

    /// <summary>The denoising steps a picture takes.</summary>
    int Steps { get; }

    /// <summary>The backend it runs on, "cpu" or "gpu".</summary>
    string Backend { get; }

    /// <summary>The download's size in bytes.</summary>
    long DownloadSize { get; }

    /// <summary>About how many bytes the first picture prepares beside the download (caches).</summary>
    long CacheSize { get; }

    /// <summary>The bytes downloaded so far, partial files included.</summary>
    long DownloadedBytes { get; }

    /// <summary>Whether everything is downloaded (cheap: it doesn't read the files).</summary>
    bool IsDownloaded { get; }

    /// <summary>The folder its files are in, kept out of iCloud backups on iOS.</summary>
    string Folder { get; }

    /// <summary>Whether a picture reports its steps through <see cref="GenerateAsync"/>'s stage callback (else only its start).</summary>
    bool ReportsSteps { get; }

    /// <summary>Download what is missing, reporting (bytes done, total bytes).</summary>
    /// <param name="progress">Called with (bytes done, total bytes)</param>
    /// <param name="cancel">Stops the download</param>
    /// <returns>A task that completes when nothing is missing</returns>
    Task DownloadAsync(Action<long, long> progress, CancellationToken cancel);

    /// <summary>Load the model with this many CPU threads.</summary>
    /// <param name="threads">The number of CPU threads</param>
    /// <returns>A task that completes when the model is loaded</returns>
    Task InitAsync(int threads);

    /// <summary>
    /// About how long the first load takes on this device, in words ("up to about 10 minutes"), or null when it isn't
    /// long: LiteRT-LM compiles the model's graphs for the backend on the first load and keeps them in the caches, so
    /// later loads take seconds (a Windows PC's GPU: about 10 minutes for Bonsai Image 4B on an RTX 3070).
    /// </summary>
    string FirstLoadEstimate { get; }

    /// <summary>Whether the caches the first load makes exist (they are gone when the model's files are deleted).</summary>
    bool CachesExist { get; }

    /// <summary>
    /// Null, or why a model asked to run on the GPU runs, all or in part, on the CPU (the GPU couldn't load it, or its video
    /// memory is short): the picture is drawn, more slowly.
    /// </summary>
    string GpuFailure { get; }

    /// <summary>Why a prompt is too long for the model (a sentence for the chat model), or null when it fits.</summary>
    /// <param name="prompt">The description of the picture</param>
    /// <returns>A sentence telling the chat model the prompt is too long; null when it fits</returns>
    string CheckPrompt(string prompt);

    /// <summary>
    /// The words generate_image asks the chat model's description to have at most (<c>AgentTools.GenerateImage</c>):
    /// 20 unless the model takes only short prompts.
    /// </summary>
    int MaxPromptWords => AgentTools.DefaultImagePromptWords;

    /// <summary>Draw a picture, telling stage the step it is at (e.g. "Step 2 of 8"), on a worker thread.</summary>
    /// <param name="prompt">What to draw</param>
    /// <param name="seed">The random seed</param>
    /// <param name="stage">Called with the step the drawing is at</param>
    /// <param name="cancel">Stops the drawing</param>
    /// <returns>The picture, with the time it took</returns>
    Task<ImageModelPicture> GenerateAsync(string prompt, long seed, Action<string> stage, CancellationToken cancel);

    /// <summary>Forget cached prompt encodings (a private chat began or ended).</summary>
    void ClearPromptCache();
}

/// <summary>
/// Z-Image-Turbo (Emgu.LiteRT.Models' <see cref="ZImageTurbo"/>): 256 x 256, 8 steps, on the CPU, or on the GPU (the graphs
/// that fit its video memory go there: all of them need about 5.5 GB, and a picture then takes seconds instead of minutes).
/// </summary>
public sealed class ZImageTurboImageModel : IImageModel
{
    private const int StepCount = 8;
    private readonly ZImageTurbo _model;
    private readonly string _backend;

    /// <summary>Create it over the model in its default folder.</summary>
    /// <param name="backend">"cpu" or "gpu"</param>
    public ZImageTurboImageModel(string backend = "cpu")
    {
        _backend = string.Equals(backend, "gpu", StringComparison.OrdinalIgnoreCase) ? "gpu" : "cpu";
        _model = new ZImageTurbo { Backend = _backend };
    }

    /// <inheritdoc/>
    public string Name => "Z-Image-Turbo";
    /// <inheritdoc/>
    public string SizeLabel => string.Format(CultureInfo.InvariantCulture, "{0} x {0}", ZImageTurbo.ImageSize);
    /// <inheritdoc/>
    public int Steps => StepCount;
    /// <inheritdoc/>
    public string Backend => _backend;
    /// <inheritdoc/>
    public long DownloadSize => ZImageTurbo.DownloadSize;
    /// <inheritdoc/>
    // 9 GB of CPU weight caches (the graphs that stay on the CPU need them too), and the GPU's 5.6 GB of compiled programs.
    public long CacheSize => _backend == "gpu" ? 14_700_000_000L : 9_000_000_000L;
    /// <inheritdoc/>
    public long DownloadedBytes => _model.DownloadedBytes;
    /// <inheritdoc/>
    public bool IsDownloaded => _model.IsDownloaded;
    /// <inheritdoc/>
    public string Folder => _model.Folder;
    /// <inheritdoc/>
    public bool ReportsSteps => true;

    /// <inheritdoc/>
    /// <param name="progress">Called with (bytes done, total bytes)</param>
    /// <param name="cancel">Stops the download</param>
    /// <returns>A task that completes when the model's files are downloaded</returns>
    public Task DownloadAsync(Action<long, long> progress, CancellationToken cancel) =>
        _model.Download(new InlineProgress<ZImageDownloadProgress>(p => progress(p.BytesDone, p.TotalBytes)), cancel);

    /// <inheritdoc/>
    /// <param name="threads">The number of CPU threads</param>
    /// <returns>A task that completes when the model is loaded</returns>
    public Task InitAsync(int threads)
    {
        _model.NumThreads = threads;
        return _model.Init();
    }

    /// <inheritdoc/>
    // The GPU compiled about a dozen graphs for 132 s the first time (an RTX 3070); on the CPU a graph loads when it runs.
    public string FirstLoadEstimate => _backend == "gpu" ? "about 2 minutes" : null;

    /// <inheritdoc/>
    public bool CachesExist => _backend != "gpu"
        || (System.IO.Directory.Exists(_model.GpuCacheFolder) && System.Linq.Enumerable.Any(System.IO.Directory.EnumerateFileSystemEntries(_model.GpuCacheFolder)));

    /// <inheritdoc/>
    public string GpuFailure => _model.GpuFailure;

    /// <summary>
    /// 15: the model takes about 23 words (<see cref="ZImageTurbo.MaxPromptTokens"/> tokens), and asked for at most about 20
    /// the Gemma 4 E2B of 2026-12-14 wrote 22 ("a photorealistic portrait of a fluffy, orange tabby cat with bright green
    /// eyes, ..."; the earlier file wrote 13).
    /// </summary>
    public int MaxPromptWords => 15;

    /// <inheritdoc/>
    /// <param name="prompt">The description of the picture</param>
    /// <returns>A sentence asking the chat model for a shorter description when the prompt has more tokens than the model takes; null when it fits</returns>
    public string CheckPrompt(string prompt)
    {
        int tokens = _model.CountPromptTokens(prompt);
        return tokens <= ZImageTurbo.MaxPromptTokens ? null : string.Format(CultureInfo.InvariantCulture,
            "The description is too long for the image model ({0} tokens, at most {1} fit). Call generate_image again with a shorter English description of about 15 words, keeping the subject and the style.",
            tokens, ZImageTurbo.MaxPromptTokens);
    }

    /// <inheritdoc/>
    /// <param name="prompt">What to draw</param>
    /// <param name="seed">The random seed</param>
    /// <param name="stage">Called with each stage but the last ("Done")</param>
    /// <param name="cancel">Stops the drawing</param>
    /// <returns>The picture as RGB pixels, with its size and the time it took</returns>
    public async Task<ImageModelPicture> GenerateAsync(string prompt, long seed, Action<string> stage, CancellationToken cancel)
    {
        ZImageResult result = await _model.Generate(prompt, seed, StepCount,
            new InlineProgress<ZImageProgress>(p => { if (p.Stage != "Done") stage(p.Stage); }), cancel);
        return new ImageModelPicture(result.Rgb, result.Width, result.Height, result.Elapsed);
    }

    /// <inheritdoc/>
    public void ClearPromptCache() => _model.ClearPromptCache();

    /// <inheritdoc/>
    public void Dispose() => _model.Dispose();
}

/// <summary>
/// A text-to-image model on LiteRT-LM's OmniEngine (Emgu.LiteRT.LM.Models' <see cref="TextToImageModel"/>: Bonsai
/// Image 4B, FLUX.2-klein 4B). A picture is drawn in one call: no steps to report, and stopping it lets it finish in
/// the background.
/// </summary>
public sealed class OmniImageModel : IImageModel
{
    private readonly TextToImageModel _model;
    private readonly string _backend;
    private readonly long _cacheSize;

    /// <summary>Create it over a model.</summary>
    /// <param name="model">The model (owned: disposed with this)</param>
    /// <param name="backend">"cpu" or "gpu"</param>
    /// <param name="cacheSize">About how many bytes its compiled-model caches take, for asking before the download</param>
    public OmniImageModel(TextToImageModel model, string backend = "cpu", long cacheSize = 0)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _backend = backend ?? "cpu";
        _cacheSize = cacheSize;
    }

    /// <summary>The model.</summary>
    public TextToImageModel Model => _model;

    /// <inheritdoc/>
    public string Name => _model.DisplayName;
    /// <inheritdoc/>
    public string SizeLabel => string.Format(CultureInfo.InvariantCulture, "{0} x {0}", _model.ImageSize);
    /// <inheritdoc/>
    public int Steps => _model.DefaultSteps;
    /// <inheritdoc/>
    public string Backend => _model.Backend ?? _backend;
    /// <inheritdoc/>
    public long DownloadSize => _model.DownloadSize;
    /// <inheritdoc/>
    public long CacheSize => _cacheSize;
    /// <inheritdoc/>
    public long DownloadedBytes => _model.ModelFile.IsLocalFileVerified ? _model.DownloadSize : _model.ModelFile.PartialDownloadBytes;
    /// <inheritdoc/>
    public bool IsDownloaded => _model.ModelFile.IsLocalFileVerified;
    /// <inheritdoc/>
    public string Folder => _model.ModelFile.LocalFolder;
    /// <inheritdoc/>
    public bool ReportsSteps => false;

    /// <inheritdoc/>
    /// <param name="progress">Called with (bytes received, total bytes); the model's download size when the total isn't known</param>
    /// <param name="cancel">Stops the download</param>
    /// <returns>A task that completes when the model is downloaded</returns>
    public async Task DownloadAsync(Action<long, long> progress, CancellationToken cancel)
    {
        long total = _model.DownloadSize;
        Emgu.LiteRT.Util.FileDownloadManager.DownloadProgressChangedEventHandler handler =
            (t, received, percent) => progress(received, t > 0 ? t.Value : total);
        _model.OnDownloadProgressChanged += handler;
        try
        {
            await _model.Download(cancel);
        }
        finally
        {
            _model.OnDownloadProgressChanged -= handler;
        }
    }

    /// <inheritdoc/>
    public string FirstLoadEstimate
    {
        get
        {
            if (!string.Equals(_backend, "gpu", StringComparison.OrdinalIgnoreCase))
                return "a few minutes";
            // Measured: Bonsai Image 4B on an RTX 3070 (WebGPU) 9-10 minutes; a Mac's Metal about 30 s, a phone's OpenCL about a minute.
            return Microsoft.Maui.Devices.DeviceInfo.Current.Platform == Microsoft.Maui.Devices.DevicePlatform.WinUI
                ? "up to about 10 minutes" : "about a minute";
        }
    }

    /// <inheritdoc/>
    public bool CachesExist
    {
        get
        {
            string folder = _model.CacheFolder;
            return System.IO.Directory.Exists(folder) && System.Linq.Enumerable.Any(System.IO.Directory.EnumerateFileSystemEntries(folder));
        }
    }

    /// <summary>Why the GPU couldn't load the model, when it fell back to the CPU; null otherwise.</summary>
    public string GpuFailure { get; private set; }

    // A GPU load that fails (e.g. an 8 GB phone's GPU runs out of memory for the FP32 graphs: a Galaxy S10's Adreno 640
    // did) falls back to the CPU, which draws the same pictures, slower.
    /// <inheritdoc/>
    /// <param name="threads">The number of CPU threads</param>
    /// <returns>A task that completes when the model is loaded</returns>
    public async Task InitAsync(int threads)
    {
        if (!string.Equals(_backend, "gpu", StringComparison.OrdinalIgnoreCase))
        {
            await _model.Init(_backend, threads);
            return;
        }
        try
        {
            await _model.Init("gpu", threads);
        }
        catch (LiteRtLmException ex)
        {
            GpuFailure = ex.ErrorMessage ?? ex.Message;
            await _model.Init("cpu", threads);
        }
    }

    // Both models encode the prompt with Qwen3 over 256-512 tokens: a chat model's description always fits.
    /// <inheritdoc/>
    /// <param name="prompt">The description of the picture (not looked at)</param>
    /// <returns>Always null: no prompt is refused here</returns>
    public string CheckPrompt(string prompt) => null;

    /// <inheritdoc/>
    /// <param name="prompt">What to draw</param>
    /// <param name="seed">The random seed; a value below 1 becomes 1</param>
    /// <param name="stage">Not used: this model reports no stages</param>
    /// <param name="cancel">Stops the drawing</param>
    /// <returns>The picture as RGB pixels, with its size and the time it took</returns>
    public async Task<ImageModelPicture> GenerateAsync(string prompt, long seed, Action<string> stage, CancellationToken cancel)
    {
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        TextToImageResult result = await _model.GenerateAsync(prompt, (ulong)Math.Max(1, seed), 0, cancel);
        return new ImageModelPicture(result.Rgb, result.Width, result.Height, watch.Elapsed);
    }

    /// <inheritdoc/>
    public void ClearPromptCache()
    {
    }

    /// <inheritdoc/>
    public void Dispose() => _model.Dispose();
}

// IProgress without Progress<T>'s capture of the current SynchronizationContext (none on a worker thread): the handler
// runs where Report is called.
internal sealed class InlineProgress<T> : IProgress<T>
{
    private readonly Action<T> _handler;

    public InlineProgress(Action<T> handler)
    {
        _handler = handler;
    }

    public void Report(T value) => _handler(value);
}

/// <summary>
/// An image model on a server (a paired Mac's, through Emgu.LiteRT.LM.Server's <see cref="ServerImageGenerator"/>): nothing is
/// downloaded or loaded here, the description goes to the server and the picture comes back. The seed is the one asked for.
/// </summary>
public sealed class ServerImageModel : IImageModel
{
    private readonly ServerImageGenerator _generator;

    /// <summary>Draw on a server.</summary>
    /// <param name="generator">The server's image client (disposed with the model)</param>
    /// <param name="name">The name to show, e.g. "Bonsai Image 4B on MacMini"</param>
    /// <param name="sizeLabel">The picture size to show, e.g. "512 x 512"</param>
    /// <param name="steps">The denoising steps a picture takes, or 0 if unknown</param>
    public ServerImageModel(ServerImageGenerator generator, string name, string sizeLabel, int steps)
    {
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        Name = name ?? generator.Model;
        SizeLabel = sizeLabel ?? string.Empty;
        Steps = steps;
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string SizeLabel { get; }

    /// <inheritdoc/>
    public int Steps { get; }

    /// <summary>"server": the picture is drawn there.</summary>
    public string Backend => "server";

    /// <inheritdoc/>
    public long DownloadSize => 0;

    /// <inheritdoc/>
    public long CacheSize => 0;

    /// <inheritdoc/>
    public long DownloadedBytes => 0;

    /// <inheritdoc/>
    public bool IsDownloaded => true;

    /// <summary>The app's cache folder (nothing is kept in it).</summary>
    public string Folder => FileSystem.CacheDirectory;

    /// <inheritdoc/>
    public bool ReportsSteps => false;

    /// <inheritdoc/>
    /// <param name="progress">Not used: nothing is downloaded</param>
    /// <param name="cancel">Not used</param>
    /// <returns>A completed task</returns>
    public Task DownloadAsync(Action<long, long> progress, CancellationToken cancel) => Task.CompletedTask;

    /// <inheritdoc/>
    /// <param name="threads">Not used</param>
    /// <returns>A completed task</returns>
    public Task InitAsync(int threads) => Task.CompletedTask;

    /// <inheritdoc/>
    public string FirstLoadEstimate => null;

    /// <inheritdoc/>
    public bool CachesExist => true;

    /// <inheritdoc/>
    public string GpuFailure => null;

    /// <summary>Null: the server says when a description is too long.</summary>
    /// <param name="prompt">The description of the picture (not looked at)</param>
    /// <returns>Always null</returns>
    public string CheckPrompt(string prompt) => null;

    /// <inheritdoc/>
    /// <param name="prompt">What to draw</param>
    /// <param name="seed">The random seed, sent with the prompt</param>
    /// <param name="stage">Not used</param>
    /// <param name="cancel">Stops the request</param>
    /// <returns>The picture as a PNG (no raw pixels or size), with the time it took</returns>
    public async Task<ImageModelPicture> GenerateAsync(string prompt, long seed, Action<string> stage, CancellationToken cancel)
    {
        ServedPicture picture = await _generator.GenerateAsync(prompt, seed, cancel);
        return new ImageModelPicture(null, 0, 0, picture.Elapsed, picture.Png);
    }

    /// <inheritdoc/>
    public void ClearPromptCache()
    {
    }

    /// <inheritdoc/>
    public void Dispose() => _generator.Dispose();
}
