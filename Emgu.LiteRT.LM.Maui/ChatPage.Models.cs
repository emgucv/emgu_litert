//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM;
using Emgu.LiteRT.LM.Chat;
using Emgu.LiteRT.Util;
using Microsoft.Extensions.AI;
using LanguageModel = Emgu.LiteRT.LM.Models.LanguageModel;
using ModelLoadStage = Emgu.LiteRT.LM.Models.ModelLoadStage;

namespace Emgu.LiteRT.LM.Maui
{
    // The models: choosing one (the list in a sheet, or the side panel), loading it with its backend and settings, and
    // reloading it - for another backend, context window or thread count - with the chat going on.
    public partial class ChatPage
    {
        private ChatModelOption _model;
        private string _backend = "cpu";
        private LanguageModel _modelInstance;
        private int _contextTokens;
        private bool _gpuUnavailable;
        private bool _remoteReady;
        private int _reloadDepth;
        private VerticalStackLayout _sideModelList;

        /// <summary>The model chosen, or null before the page is built.</summary>
        public ChatModelOption SelectedModel => _model;

        /// <summary>The LiteRT-LM backend the model runs on: "cpu", "gpu" or "npu" (NVIDIA's TensorRT-RTX on Windows).</summary>
        public string SelectedBackend => _backend;

        /// <summary>The model's instance on the device (loaded or loading), or null for a remote model.</summary>
        protected LanguageModel ModelInstance => _modelInstance;

        /// <summary>The model's instance on the device once it is loaded (its context window and what it accepts), else null.</summary>
        public LanguageModel LoadedModel => _model?.IsRemote == false && ModelReady ? _modelInstance : null;

        /// <summary>True while a model is being reloaded (CPU threads, the context window, a private chat...): no new work starts meanwhile.</summary>
        public bool IsReloadingModel => _reloadDepth > 0;

        /// <summary>True once the model is loaded and ready (a remote model: connected).</summary>
        public bool ModelReady => _model?.IsRemote == true ? _remoteReady : _chatView?.LoadState?.IsReady == true;

        // "Use the GPU" is kept per platform (the key the Emgu LiteRT demo has always used: "use_gpu_Android", "use_gpu_MacCatalyst"...).
        private static string GpuKey => "use_gpu_" + DeviceInfo.Current.Platform;

        // "Use the NPU" (NVIDIA's TensorRT-RTX, Windows), beside it: off by default.
        private static string NpuKey => "use_npu_" + DeviceInfo.Current.Platform;

        private static bool OnPhone => DeviceInfo.Current.Platform == DevicePlatform.Android || DeviceInfo.Current.Platform == DevicePlatform.iOS;

        private void SelectInitialModel()
        {
            string saved = _options.Settings.Get<string>("model", null);
            ChatModelOption option = _options.Models.FirstOrDefault(m => m.Id == saved) ?? _options.Models[0];
            SelectModel(option, ChatModelLoader.PreferredBackend(_options.Settings, option));
        }

        // The backend chosen, remembered for the next start: the GPU and the NPU each have a setting.
        private void RememberBackend(ChatModelOption option, string backend)
        {
            if (option.Backends.Count < 2)
                return;
            _options.Settings.Set(GpuKey, backend == "gpu");
            if (option.Backends.Contains("npu"))
                _options.Settings.Set(NpuKey, backend == "npu");
        }

        /// <summary>
        /// Mark the page as reloading a model until the result is disposed (<see cref="IsReloadingModel"/>): a derived
        /// page's own reloads (another search model, a private chat's cleanup) hold it too.
        /// </summary>
        /// <returns>The mark: dispose of it when the reload is over</returns>
        protected IDisposable BeginReload()
        {
            _reloadDepth++;
            return new ReloadScope(this);
        }

        private Task _reloadTask;

        /// <summary>The reload work going on (<see cref="RunReloadAsync"/>), to wait for before closing; a completed task when there is none.</summary>
        protected Task PendingReload => _reloadTask ?? Task.CompletedTask;

        /// <summary>
        /// Run work under <see cref="BeginReload"/> (<see cref="IsReloadingModel"/> while it runs) and remember it as
        /// <see cref="PendingReload"/>: a feature's own reload (another search model, a storage deletion).
        /// </summary>
        /// <param name="work">The work</param>
        /// <returns>A task that completes when the work has ended</returns>
        protected async Task RunReloadAsync(Func<Task> work)
        {
            if (work == null)
                throw new ArgumentNullException(nameof(work));
            using (BeginReload())
            {
                Task task = work();
                _reloadTask = task;
                try { await task; }
                finally { if (_reloadTask == task) _reloadTask = null; }
            }
        }

        private sealed class ReloadScope : IDisposable
        {
            private ChatPage _page;
            public ReloadScope(ChatPage page) => _page = page;
            public void Dispose()
            {
                if (_page == null) return;
                _page._reloadDepth = Math.Max(0, _page._reloadDepth - 1);
                _page = null;
            }
        }

        /// <summary>
        /// Choose a model (loaded with the next message, or straight away if it is on the device): a new chat, as a
        /// chat belongs to a model. The same model on another backend is reloaded instead, and the chat goes on
        /// (<see cref="ReloadModelAsync"/>). Nothing while a reply is being written.
        /// </summary>
        /// <param name="option">The model (one of the page's)</param>
        /// <param name="backend">"cpu" or "gpu" (one of the model's), or null for the one in use or the model's first</param>
        public void SelectModel(ChatModelOption option, string backend = null)
        {
            if (option == null)
                throw new ArgumentNullException(nameof(option));
            // Not while a reply is being written (the page's own busy work - opening a chat - changes the model itself).
            if (Conversation?.IsBusy == true || IsReloadingModel)
            {
                SetStatus("Wait for the reply to finish before changing the model.");
                return;
            }
            backend = Backend(option, backend ?? _backend);
            bool chosen = _model == option && (_chatView.Model != null || option.IsRemote);
            if (chosen && _backend == backend)
                return;
            if (chosen)
            {
                _ = ReloadModelAsync(backend);
                return;
            }
            _model = option;
            _backend = backend;
            _gpuUnavailable = false;
            _remoteReady = false;
            // The client holds the model's conversation; the old model goes with it.
            _client.Reset();
            LanguageModel previous = _modelInstance;
            ModelLoadState previousState = _chatView.LoadState;
            // The new model's load waits until the old one has let go of its engine.
            TaskCompletionSource<bool> released = HoldLoads();
            _modelInstance = option.IsRemote ? null : NewInstance(option);
            // A new conversation for the model (OnConversationChanged) and its load card; a remote model's conversation
            // runs over the client alone.
            ChatConversation before = Conversation;
            _chatView.Model = _modelInstance;
            // No new conversation (a remote model after none, or after another remote one): this one takes the model's settings.
            if (Conversation != null && ReferenceEquals(Conversation, before))
                ConfigureConversation(Conversation, option, _modelInstance);
            ApplyModelCapabilities();
            _ = ReleaseAsync(previous, previousState, released);
            UpdateModelButton();
            _options.Settings.Set("model", option.Id);
            RememberBackend(option, backend);
            UpdateChips();
            RefreshModelList();
            UpdateContextSection();
            foreach (ChatFeature feature in _features)
            {
                try { feature.OnModelChanged(option); }
                catch (Exception) { }
            }
        }

        private static string Backend(ChatModelOption option, string backend) =>
            option.Backends.Contains(backend) ? backend : option.Backends.FirstOrDefault() ?? "cpu";

        // Loads wait on this: the engines of the models replaced so far are released (see HoldLoads).
        private Task _enginesReleased = Task.CompletedTask;

        // Called before a model is replaced: the load of the model that replaces it, and any after, waits for
        // ReleaseAsync to finish with the old one. Two Gemma 4 E4B engines at once (the old one still being created while
        // the new one starts) need 5-6 GB each on a phone, and Android kills the app for it.
        private TaskCompletionSource<bool> HoldLoads()
        {
            TaskCompletionSource<bool> gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _enginesReleased = Task.WhenAll(_enginesReleased, gate.Task);
            return gate;
        }

        // Releases a replaced model, off the UI thread. A load of it still running is cancelled and waited for first: creating
        // an engine can't be interrupted, and the model must not be disposed before it ends (the engine would be created
        // for a model that is gone). Then the loads held by HoldLoads go on.
        private static Task ReleaseAsync(LanguageModel previous, ModelLoadState previousState, TaskCompletionSource<bool> gate)
        {
            previousState?.Cancel();
            return Task.Run(async () =>
            {
                try
                {
                    if (previousState != null)
                    {
                        try { await previousState.PendingLoad.ConfigureAwait(false); }
                        catch (Exception) { }
                    }
                    previous?.Dispose();
                }
                finally
                {
                    gate.TrySetResult(true);
                }
            });
        }

        // A new, unloaded instance of the model with the context window chosen for it.
        private LanguageModel NewInstance(ChatModelOption option)
        {
            LanguageModel model = option.Create();
            _contextTokens = option.MaxContextWindow > 0
                ? ChatContextWindow.Choose(ContextSetting, option.ContextWindow, option.MaxContextWindow, OnPhone, option.CanUseTools)
                : option.ContextWindow;
            if (_contextTokens > 0)
                model.MaxNumTokens = _contextTokens;
            return model;
        }

        /// <summary>
        /// Load the chosen model again - on another backend, with the context window or CPU threads chosen now - with
        /// the chat going on: the model reads the conversation with the next message. A reply being written finishes
        /// first. Nothing for a remote model.
        /// </summary>
        /// <param name="backend">"cpu" or "gpu", or null for the backend in use</param>
        /// <returns>True once the model is ready</returns>
        public async Task<bool> ReloadModelAsync(string backend = null)
        {
            ChatModelOption option = _model;
            if (option == null || option.IsRemote)
                return false;
            using (BeginReload())
            {
                await _chatView.PendingSend;
                // A feature's model on the GPU lets go of its video memory first (an image model).
                foreach (ChatFeature feature in _features)
                {
                    try { await feature.OnModelReloadingAsync(option); }
                    catch (Exception) { }
                }
                _backend = Backend(option, backend ?? _backend);
                RememberBackend(option, _backend);
                _client.Reset();
                LanguageModel previous = _modelInstance;
                ModelLoadState previousState = _chatView.LoadState;
                TaskCompletionSource<bool> released = HoldLoads();
                _modelInstance = NewInstance(option);
                // The same conversation, on the new engine (LoadStateCreated sets the card up); it is given the chat
                // again with the next message.
                _chatView.ReplaceModel(_modelInstance);
                ConfigureConversation(Conversation, option, _modelInstance);
                RereadNext = Conversation?.Messages.Any(m => m.Role != ChatMessageRole.Notice) == true;
                UpdateModelButton();
                RefreshModelList();
                // Freeing an engine can take a moment: not on the UI thread. The new model's load (started by ReplaceModel)
                // waits for it.
                await ReleaseAsync(previous, previousState, released);
                ModelLoadState state = _chatView.LoadState;
                return state == null || await state.LoadAsync();
            }
        }

        private void UpdateModelButton()
        {
            if (_modelButton != null && _model != null)
            {
                _modelButton.Text = ModelIcon(_model) + " " + _model.DisplayName + (_model.Backends.Count > 1 ? " · " + _backend.ToUpperInvariant() : string.Empty);
                SemanticProperties.SetDescription(_modelButton, "Choose the model. The current model " + ModelWhere(_model));
            }
        }

        /// <summary>The icon of a model that runs on this device: a phone or tablet, or a computer, as the device is.</summary>
        public static string OnDeviceIcon =>
            DeviceInfo.Idiom == DeviceIdiom.Phone || DeviceInfo.Idiom == DeviceIdiom.Tablet || DeviceInfo.Idiom == DeviceIdiom.Watch
                ? "\U0001F4F1" : "\U0001F4BB";

        /// <summary>The icon of a model on the user's own server or computer (its messages leave the device): a globe.</summary>
        public const string RemoteIcon = "\U0001F310";

        /// <summary>The icon of a model in the cloud (Claude; its messages leave the device): a cloud in text form (U+FE0E), so it takes the text color; the emoji cloud is almost white on a light background.</summary>
        public const string CloudIcon = "\u2601\uFE0E";

        /// <summary>The icon of a model on this device whose file isn't there yet: it has to be downloaded first.</summary>
        public const string DownloadIcon = "\u2B07\uFE0F";

        // An icon to tell at a glance where a model runs: on this device (downloaded), on this device but still to download,
        // or away (a server, the cloud).
        private static string ModelIcon(ChatModelOption option) =>
            !option.RunsOnDevice ? (option.IsCloud ? CloudIcon : RemoteIcon) : NeedsDownload(option) ? DownloadIcon : OnDeviceIcon;

        // For screen readers.
        private static string ModelWhere(ChatModelOption option) =>
            !option.RunsOnDevice ? (option.IsCloud ? "is in the cloud: your messages are sent to it." : "is remote: your messages are sent to a server.")
            : NeedsDownload(option) ? "runs on this device, but has to be downloaded first."
            : "runs on this device.";

        // True for a model on the device whose file is known and isn't there (or is only partly downloaded).
        private static bool NeedsDownload(ChatModelOption option)
        {
            DownloadableFile file = option.ModelFile;
            if (!option.RunsOnDevice || file == null)
                return false;
            try
            {
                return !(file.IsLocalFileVerified || (System.IO.File.Exists(file.LocalFile) && new System.IO.FileInfo(file.LocalFile).Length > 0));
            }
            catch (Exception)
            {
                return false;
            }
        }

        // The load card's name, size and backend, the download, and the engine's threads and context window.
        private void ConfigureLoadState(ModelLoadState state)
        {
            ChatModelOption option = _model;
            if (option == null)
                return;
            state.DisplayName = option.DisplayName;
            state.DownloadSize = option.DownloadSize;
            // The icon of a model that was to download becomes the on-device one when its file is there.
            state.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(ModelLoadState.IsReady) && state.IsReady)
                {
                    UpdateModelButton();
                    RefreshModelList();
                }
            };
            state.Backend = _backend;
            // After the model this one replaces has released its engine. The task as it is now: a model that is itself
            // replaced later must not wait for its replacement's wait (which waits for it to end).
            Task replacedReleased = _enginesReleased;
            state.BeforeLoad = () => replacedReleased;
            // The download goes on when the app leaves the screen, as far as the platform allows, and a paused one continues.
            state.Downloader = BackgroundDownloads.DownloadFileAsync;
            state.Hint = BackgroundDownloads.Hint;
            int threads = _options.CpuThreads > 0 ? _options.CpuThreads : CpuThreadSettings.Count;
            int context = _contextTokens;
            Action<EngineSettings> configure = _options.ConfigureEngine;
            state.ConfigureSettings = settings =>
            {
                settings.NumThreads = threads;
                if (context > 0)
                    settings.MaxNumTokens = context;
                configure?.Invoke(settings);
            };
            state.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(ModelLoadState.IsReady) && state.IsReady)
                {
                    RefreshModelList();
                    UpdateMemoryLabel();
                }
            };
        }

        // Loading on the GPU or the NPU failed while creating the engine: offer the CPU (the chat goes on). Other failures show on the card.
        private async void OnModelLoadFailed(object sender, EventArgs e)
        {
            ModelLoadState state = _chatView.LoadState;
            if (state == null || (_backend != "gpu" && _backend != "npu") || _gpuUnavailable || state.FailedStage != ModelLoadStage.LoadingEngine)
                return;
            string which = _backend.ToUpperInvariant();
            bool useCpu = await DisplayAlertAsync(which + " model could not load", state.Error + "\n\nRun this model on CPU instead?", "Run on CPU", "Cancel");
            if (!useCpu)
                return;
            _gpuUnavailable = true;
            await ReloadModelAsync("cpu");
            SetStatus("The " + which + " isn't available on this device - using the CPU.");
        }

        private async void OnModelButtonTapped()
        {
            if (IsWorking || _options.Models.Count < 2)
                return;
            string choice = await _sheet.ShowAsync("Model", BuildModelList(true), "Cancel");
            string[] parts = choice?.Split(':');
            if (parts?.Length == 2 && int.TryParse(parts[0], out int index) && index >= 0 && index < _options.Models.Count && !IsWorking)
                SelectModel(_options.Models[index], parts[1]);
        }

        // The models, one row per model and backend, with the one in use marked and whether each is on the device.
        private View BuildModelList(bool inSheet)
        {
            var list = new VerticalStackLayout { Spacing = 2 };
            // What the icons mean (the ones the list has).
            var legend = new List<string>();
            if (_options.Models.Any(m => m.RunsOnDevice && !NeedsDownload(m)))
                legend.Add(OnDeviceIcon + " on this device, your messages stay on it");
            if (_options.Models.Any(NeedsDownload))
                legend.Add(DownloadIcon + " on this device after a download");
            if (_options.Models.Any(m => !m.RunsOnDevice && !m.IsCloud))
                legend.Add(RemoteIcon + " on a server or computer of yours, your messages are sent to it");
            if (_options.Models.Any(m => !m.RunsOnDevice && m.IsCloud))
                legend.Add(CloudIcon + " in the cloud, your messages are sent to it");
            if (legend.Count > 1)
                foreach (string line in legend)
                    list.Children.Add(Note(line));
            for (int i = 0; i < _options.Models.Count; i++)
            {
                int index = i;
                ChatModelOption option = _options.Models[i];
                string detail = string.Join(" ", new[] { DownloadStatus(option), option.CurrentDetail }.Where(s => !string.IsNullOrEmpty(s)));
                foreach (string backend in option.Backends.Count == 0 ? new[] { "cpu" } : option.Backends)
                {
                    string chosen = backend;
                    bool selected = option == _model && backend == _backend;
                    string title = ModelIcon(option) + " " + option.DisplayName + (option.Backends.Count > 1 ? " · " + backend.ToUpperInvariant() : string.Empty);
                    list.Children.Add(ListRow(title, detail, selected, () =>
                    {
                        if (inSheet)
                            _sheet.Dismiss(index + ":" + chosen);
                        else if (!IsWorking)
                            SelectModel(option, chosen);
                    }, null, null));
                }
            }
            return list;
        }

        // "Downloaded ·", "Download paused at 1.2 GB of 2.6 GB ·", or nothing, from the option's file.
        private string DownloadStatus(ChatModelOption option)
        {
            DownloadableFile file = option.ModelFile;
            if (file == null)
                return null;
            try
            {
                // A complete file beside a partial download (a file copied in after a download attempt) is downloaded: the
                // hash is checked when it is loaded, and the partial file goes then.
                if (file.IsLocalFileVerified || (System.IO.File.Exists(file.LocalFile) && new System.IO.FileInfo(file.LocalFile).Length > 0))
                    return "Downloaded ·";
                if (file.PartialDownloadBytes > 0)
                    return "Download paused at " + FormatSize(file.PartialDownloadBytes) + (option.DownloadSize > 0 ? " of " + FormatSize(option.DownloadSize) : string.Empty) + " ·";
            }
            catch (Exception)
            {
            }
            return null;
        }

        private static string FormatSize(long bytes)
        {
            if (bytes >= 1L << 30)
                return string.Format("{0:0.0} GB", bytes / (double)(1L << 30));
            return string.Format("{0:0} MB", bytes / (double)(1L << 20));
        }

        /// <summary>
        /// Apply what the chosen model takes: for a remote model, the attachment kinds from the option (a model on the
        /// device says itself), dropping the pending attachments it doesn't take, and the conversation's context
        /// window from the option. Called when the model is chosen and when a remote model's abilities are learned
        /// (<see cref="IChatPageHost.ModelCapabilitiesChanged"/>).
        /// </summary>
        protected void ApplyModelCapabilities()
        {
            ChatModelOption option = _model;
            if (option == null || _chatView == null)
                return;
            if (!option.IsRemote)
            {
                _chatView.AttachmentKinds = null;
                return;
            }
            ChatAttachmentKinds kinds = (option.AcceptsImages ? ChatAttachmentKinds.Image : ChatAttachmentKinds.None)
                | (option.AcceptsAudio ? ChatAttachmentKinds.Audio : ChatAttachmentKinds.None);
            _chatView.AttachmentKinds = kinds;
            foreach (DataContent attachment in _chatView.PendingAttachments.ToList())
            {
                bool image = attachment.MediaType != null && attachment.MediaType.StartsWith("image/", StringComparison.Ordinal);
                bool audio = attachment.MediaType != null && attachment.MediaType.StartsWith("audio/", StringComparison.Ordinal);
                if ((image && !kinds.HasFlag(ChatAttachmentKinds.Image)) || (audio && !kinds.HasFlag(ChatAttachmentKinds.Audio)))
                    _chatView.PendingAttachments.Remove(attachment);
            }
            if (Conversation != null && option.ContextWindow > 0)
                Conversation.ContextWindow = option.ContextWindow;
        }

        /// <summary>List the models again (a row's detail changed, e.g. a server's address).</summary>
        protected void RefreshModelList()
        {
            // The header's button too: a remote option may have changed its name ("... on Canming's Mac mini").
            UpdateModelButton();
            if (_sideModelList == null || _wide != true)
                return;
            _sideModelList.Children.Clear();
            _sideModelList.Children.Add(BuildModelList(false));
        }

        /// <summary>
        /// Free the model's engine without loading it again (its file is being deleted): the card offers the download or
        /// the load again, and the chat goes on when it is loaded. Nothing for a remote model.
        /// </summary>
        /// <returns>A task that completes when the engine is free (at once for a remote model)</returns>
        protected async Task UnloadModelAsync()
        {
            ChatModelOption option = _model;
            if (option == null || option.IsRemote)
                return;
            using (BeginReload())
            {
                await _chatView.PendingSend;
                _client.Reset();
                LanguageModel previous = _modelInstance;
                ModelLoadState previousState = _chatView.LoadState;
                TaskCompletionSource<bool> released = HoldLoads();
                _modelInstance = NewInstance(option);
                _chatView.ReplaceModel(_modelInstance);
                ConfigureConversation(Conversation, option, _modelInstance);
                RereadNext = Conversation?.Messages.Any(m => m.Role != ChatMessageRole.Notice) == true;
                RefreshModelList();
                await ReleaseAsync(previous, previousState, released);
            }
        }

        private Window _closingWindow;

        // The page's window closing (the app quits; on Windows and macOS the user closes the window): the page isn't navigated
        // from, so ShutdownModelAsync doesn't run. An engine left to the process's end doesn't save what it saves when it is
        // released: TensorRT-RTX's runtime cache (the "npu" backend, NvidiaTensorRt) stayed empty, and Gemma 4 E4B took ~105 s to
        // load at each start; with the cache saved at the window's close, 9 s (2026-12-07, an RTX 3070).
        private bool _watchingWindowProperty;

        private void HookWindowClosing()
        {
            // The page's Window is set after OnAppearing for a page pushed in a Shell (null there on Windows, 2026-12-07):
            // hook it again when it is set, and meanwhile the app's window when it has only one.
            if (!_watchingWindowProperty)
            {
                _watchingWindowProperty = true;
                PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(Window))
                        HookWindowClosing();
                };
            }
            Window window = Window ?? (Application.Current?.Windows.Count == 1 ? Application.Current.Windows[0] : null);
            if (ReferenceEquals(window, _closingWindow))
                return;
            if (_closingWindow != null)
                _closingWindow.Destroying -= OnWindowDestroying;
            _closingWindow = window;
            if (window != null)
                window.Destroying += OnWindowDestroying;
        }

        // Release an idle model's engine before the process ends (at most 10 s). Not while it is loading or writing a reply:
        // its native engine is in use then, and the process ending is safer than freeing it under its feet.
        private void OnWindowDestroying(object sender, EventArgs e)
        {
            LanguageModel model = _modelInstance;
            if (model == null || Conversation?.IsBusy == true || _chatView?.LoadState?.IsLoading == true)
                return;
            _modelInstance = null;
            try
            {
                _client.Reset();
                Task.Run(() => model.Dispose()).Wait(TimeSpan.FromSeconds(10));
            }
            catch (Exception)
            {
                // Quitting anyway.
            }
        }

        /// <summary>
        /// Free the model's engine for good (the page is closing): a load in progress is cancelled and waited for, a
        /// reply being written finishes first.
        /// </summary>
        /// <returns>A task that completes when the engine is free</returns>
        protected async Task ShutdownModelAsync()
        {
            using (BeginReload())
            {
                await _chatView.PendingSend;
                ModelLoadState state = _chatView.LoadState;
                if (state != null && state.IsLoading)
                {
                    // Creating an engine can't be interrupted: the cancel takes effect once it is done.
                    state.Cancel();
                    try { await state.LoadAsync(); } catch (Exception) { }
                }
                _client.Reset();
                LanguageModel previous = _modelInstance;
                _modelInstance = null;
                if (previous != null)
                    await Task.Run(() => previous.Dispose());
            }
        }
    }
}
