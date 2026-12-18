//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Emgu.LiteRT.LM;
using Emgu.LiteRT.Util;
using LanguageModel = Emgu.LiteRT.LM.Models.LanguageModel;
using ModelCaches = Emgu.LiteRT.LM.Models.ModelCaches;
using ModelLoadStage = Emgu.LiteRT.LM.Models.ModelLoadStage;

namespace Emgu.LiteRT.LM.Chat
{
    /// <summary>
    /// Loading a <see cref="LanguageModel"/> for a UI to show: whether its file is downloaded, the stage
    /// (checking, downloading with its progress, verifying, loading), the error if it failed, and Cancel / Retry. Its
    /// properties change on the synchronization context <see cref="LoadAsync"/> was called on (the model reports its
    /// progress on background threads).
    /// </summary>
    public sealed class ModelLoadState : ChatObservable
    {
        private readonly object _lock = new object();
        private ModelLoadStage? _stage;
        private string _error;
        private long _bytesReceived;
        private long? _totalBytes;
        private bool _isLoading;
        private CancellationTokenSource _cancel;
        private Task _loading;
        private SynchronizationContext _context;
        private bool _progressPosted;
        private string _displayName;
        private long _downloadSize;
        private bool _dismissed;

        /// <summary>
        /// Prepare to load a model.
        /// </summary>
        /// <param name="model">The model</param>
        /// <param name="modelFile">Its file, or null for <see cref="LanguageModel.DefaultModelFile"/></param>
        public ModelLoadState(LanguageModel model, DownloadableFile modelFile = null)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            ModelFile = modelFile ?? model.DefaultModelFile;
            // The file on the device is an older version that still works (LanguageModel.PreviousModelFiles; verified by its
            // marker, so nothing is read): it is loaded as it is, and the new version is an update the app can offer.
            if (modelFile == null && !ModelFile.IsLocalFileVerified)
            {
                foreach (DownloadableFile previous in model.PreviousModelFiles)
                {
                    if (previous.IsLocalFileVerified)
                    {
                        UpdateFile = ModelFile;
                        ModelFile = previous;
                        break;
                    }
                }
            }
            model.LoadStageChanged += (s, stage) => Post(() => Stage = stage);
            model.OnDownloadProgressChanged += OnProgress;
            if (model.Initialized)
                _stage = ModelLoadStage.Ready;
        }

        /// <summary>The model.</summary>
        public LanguageModel Model { get; }

        /// <summary>
        /// The model's file: the one to load. An older version on the device (<see cref="LanguageModel.PreviousModelFiles"/>)
        /// while <see cref="UpdateFile"/> is set; the new one after <see cref="UpdateAsync"/>.
        /// </summary>
        public DownloadableFile ModelFile { get; private set; }

        /// <summary>
        /// The new version of the model's file when the device has an older one that still works (<see cref="ModelFile"/>),
        /// else null. <see cref="UpdateAsync"/> downloads it.
        /// </summary>
        public DownloadableFile UpdateFile { get; private set; }

        /// <summary>True when a newer version of the model's file than the one on the device is available.</summary>
        public bool IsUpdateAvailable => UpdateFile != null;

        // The cache identifier of the file an update replaces, kept until the new file has loaded and the old caches are deleted.
        private string _replacedIdentifier;

        /// <summary>
        /// Update the model's file to its new version: downloads <see cref="UpdateFile"/> (the old file stays until the new
        /// one is complete and verified), deletes the caches made for the old file once the new one has loaded
        /// (<see cref="LanguageModel.DeleteCachesOfReplacedFile"/>) and loads it. A cancel before the new file is in place
        /// goes back to the old version (<see cref="IsUpdateAvailable"/> again true). The model must not be loaded: release
        /// its engine first (Windows can't replace a file that is in use).
        /// </summary>
        /// <returns>True if the new version is loaded</returns>
        public async Task<bool> UpdateAsync()
        {
            DownloadableFile latest = UpdateFile;
            if (latest == null)
                return false;
            if (Model.Initialized)
                throw new InvalidOperationException("Release the model's engine before updating its file.");
            DownloadableFile old = ModelFile;
            try
            {
                if (File.Exists(old.LocalFile))
                    _replacedIdentifier = ModelCaches.CacheIdentifier(old.LocalFile);
            }
            catch (IOException) { }
            // The old file stays until the new one is complete and verified (the download deletes a file in its way otherwise).
            latest.KeepExistingFile = true;
            ModelFile = latest;
            UpdateFile = null;
            Raise(nameof(ModelFile));
            Raise(nameof(UpdateFile));
            Raise(nameof(IsUpdateAvailable));
            Raise(nameof(IsDownloaded));
            bool loaded = await LoadAsync();
            if (!loaded && Error == null && !latest.IsLocalFileVerified && old.IsLocalFileVerified)
            {
                // Cancelled: the old file is still there and works.
                ModelFile = old;
                UpdateFile = latest;
                _replacedIdentifier = null;
                Raise(nameof(ModelFile));
                Raise(nameof(UpdateFile));
                Raise(nameof(IsUpdateAvailable));
                Raise(nameof(IsDownloaded));
            }
            return loaded;
        }

        /// <summary>The LiteRT-LM backend to load the model on: "cpu" (the default) or "gpu".</summary>
        public string Backend { get; set; } = "cpu";

        /// <summary>Adjusts the engine settings before the engine is created (see <see cref="LanguageModel.Init"/>), or null.</summary>
        public Action<EngineSettings> ConfigureSettings { get; set; }

        /// <summary>
        /// Downloads the model's file when it isn't on the device yet, instead of <see cref="LanguageModel.Init"/>'s own
        /// download: (the file, a name to show, a progress callback (total bytes or null, bytes received, percentage or
        /// null), a cancellation token) - the shape of Emgu.LiteRT.LM.Maui's <c>BackgroundDownloads.DownloadFileAsync</c>,
        /// which keeps a download going in the background and continues a paused one. Or null.
        /// </summary>
        public Func<DownloadableFile, string, Action<long?, long, double?>, CancellationToken, Task> Downloader { get; set; }

        /// <summary>A line about downloads for the card (e.g. how the platform keeps them going in the background), or null.</summary>
        public string Hint { get; set; }

        /// <summary>
        /// True when the user put the download off ("Not now"): a card hides itself until loading is asked for again
        /// (sending a message clears it).
        /// </summary>
        public bool Dismissed
        {
            get => _dismissed;
            set => Set(ref _dismissed, value);
        }

        /// <summary>True when a download was started and stopped before it was complete: loading continues it.</summary>
        public bool IsPaused => !_isLoading && !IsReady && ModelFile.PartialDownloadBytes > 0;

        /// <summary>The stage loading had reached when it failed (see <see cref="Error"/>), or null.</summary>
        public ModelLoadStage? FailedStage { get; private set; }

        /// <summary>A name for the model to show, e.g. "Gemma 4 E2B"; defaults to the model's class name.</summary>
        public string DisplayName
        {
            get => _displayName;
            set => Set(ref _displayName, value);
        }

        /// <summary>The size of the download, to show before it starts (the model doesn't know it before then); 0 if unknown.</summary>
        public long DownloadSize
        {
            get => _downloadSize;
            set => Set(ref _downloadSize, value);
        }

        /// <summary>
        /// True if the model's file is on the device and was verified before (a cheap check that doesn't read the file):
        /// loading then needs no download, so a UI may start it straight away.
        /// </summary>
        public bool IsDownloaded => ModelFile.IsLocalFileVerified;

        /// <summary>The stage loading has reached, or null before it started.</summary>
        public ModelLoadStage? Stage
        {
            get => _stage;
            private set
            {
                if (Set(ref _stage, value))
                {
                    Raise(nameof(IsReady));
                    Raise(nameof(IsDownloading));
                }
            }
        }

        /// <summary>True once the model is loaded.</summary>
        public bool IsReady => _stage == ModelLoadStage.Ready && Model.Initialized;

        /// <summary>True while the file downloads.</summary>
        public bool IsDownloading => _isLoading && _stage == ModelLoadStage.Downloading;

        /// <summary>True while loading (from checking the file to creating the engine).</summary>
        public bool IsLoading
        {
            get => _isLoading;
            private set
            {
                if (Set(ref _isLoading, value))
                    Raise(nameof(IsDownloading));
            }
        }

        /// <summary>Why loading failed, or null.</summary>
        public string Error
        {
            get => _error;
            private set
            {
                if (Set(ref _error, value))
                    Raise(nameof(HasError));
            }
        }

        /// <summary>True if loading failed (see <see cref="Error"/>); <see cref="LoadAsync"/> tries again.</summary>
        public bool HasError => _error != null;

        /// <summary>The bytes downloaded so far.</summary>
        public long BytesReceived => _bytesReceived;

        /// <summary>The size of the download, once known.</summary>
        public long? TotalBytes => _totalBytes;

        /// <summary>The part downloaded, 0 to 1, or null if unknown.</summary>
        public double? Progress => _totalBytes > 0 ? Math.Min(1.0, _bytesReceived / (double)_totalBytes.Value) : (double?)null;

        /// <summary>
        /// Download the model if needed and load it. Calling it while it loads returns the same task; after a failure or a
        /// cancel it tries again. A failure sets <see cref="Error"/> (the task doesn't throw), a cancel resets the state.
        /// </summary>
        /// <returns>True if the model is ready</returns>
        public Task<bool> LoadAsync()
        {
            if (IsReady)
                return Task.FromResult(true);
            if (_loading is Task<bool> running && !running.IsCompleted)
                return running;
            _context = SynchronizationContext.Current;
            _cancel?.Dispose();
            _cancel = new CancellationTokenSource();
            Task<bool> task = RunAsync(_cancel.Token);
            _loading = task;
            return task;
        }

        /// <summary>
        /// The load in progress (or the last one): completes when it is done, however it ended. Completed if there was none.
        /// Await it after <see cref="Cancel"/> before disposing the model: creating an engine can't be interrupted, and an
        /// engine created after its model was disposed would never be freed.
        /// </summary>
        public Task PendingLoad => _loading ?? Task.CompletedTask;

        /// <summary>
        /// Awaited when a load starts, before anything else (the file check, the download, the engine): lets an app hold
        /// the load back until the model it replaces has released its engine - two large engines in memory at once need
        /// more RAM than a phone has. Null for no wait. A <see cref="Cancel"/> during the wait ends the load.
        /// </summary>
        public Func<Task> BeforeLoad { get; set; }

        /// <summary>
        /// Stop loading (a partly downloaded file is deleted; creating the engine can't be interrupted, so a cancel then
        /// takes effect once it is done).
        /// </summary>
        public void Cancel()
        {
            _cancel?.Cancel();
        }

        private async Task<bool> RunAsync(CancellationToken cancellationToken)
        {
            Error = null;
            FailedStage = null;
            IsLoading = true;
            _bytesReceived = 0;
            _totalBytes = null;
            RaiseProgress();
            try
            {
                Func<Task> before = BeforeLoad;
                if (before != null)
                {
                    await before();
                    cancellationToken.ThrowIfCancellationRequested();
                }
                // The app's downloader first (a background download, continuing a paused one), then the model's own
                // Init, which finds the file there and verifies it.
                if (Downloader != null && !ModelFile.IsLocalFileVerified)
                {
                    Stage = ModelLoadStage.Downloading;
                    _bytesReceived = ModelFile.PartialDownloadBytes;
                    RaiseProgress();
                    await Downloader(ModelFile, DisplayName ?? Model.GetType().Name, OnProgress, cancellationToken);
                }
                await Model.Init(ModelFile, Backend, ConfigureSettings, cancellationToken);
                // The first load of an updated file: what was compiled for the old one is of no use.
                string replaced = _replacedIdentifier;
                if (replaced != null)
                {
                    _replacedIdentifier = null;
                    string path = Model.ModelPath;
                    await Task.Run(() => Model.DeleteCachesOfReplacedFile(path, replaced));
                }
                Stage = ModelLoadStage.Ready;
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Stage = null;
                return false;
            }
            catch (Exception ex)
            {
                FailedStage = _stage;
                Error = ex.Message;
                return false;
            }
            finally
            {
                IsLoading = false;
            }
        }

        private void OnProgress(long? totalBytesToReceive, long bytesReceived, double? progressPercentage)
        {
            lock (_lock)
            {
                _totalBytes = totalBytesToReceive;
                _bytesReceived = bytesReceived;
                // Many reports a second: one update queued at a time.
                if (_progressPosted)
                    return;
                _progressPosted = true;
            }
            Post(() =>
            {
                lock (_lock)
                    _progressPosted = false;
                RaiseProgress();
            });
        }

        private void RaiseProgress()
        {
            Raise(nameof(BytesReceived));
            Raise(nameof(TotalBytes));
            Raise(nameof(Progress));
        }

        private void Post(Action action)
        {
            SynchronizationContext context = _context;
            if (context == null || context == SynchronizationContext.Current)
                action();
            else
                context.Post(_ => action(), null);
        }
    }
}
