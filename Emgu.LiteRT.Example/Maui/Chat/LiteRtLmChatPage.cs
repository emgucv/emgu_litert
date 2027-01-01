//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Agents;
using Emgu.LiteRT.LM.Agents.Skills;
using Emgu.LiteRT.LM.Chat;
using Emgu.LiteRT.LM.Chat.Sqlite;
using Emgu.LiteRT.LM.Extensions.AI;
using Emgu.LiteRT.LM.Maui;
using Emgu.LiteRT.LM.Maui.Documents;
using Emgu.LiteRT.LM.Maui.Mcp;
using Emgu.LiteRT.LM.Maui.OpenAI;
using Emgu.LiteRT.LM.Maui.Apple;
using Emgu.LiteRT.LM.Maui.Claude;
using Emgu.LiteRT.LM.Maui.Images;
using Emgu.LiteRT.LM.Maui.CV;
using Emgu.LiteRT.LM.Agents.CV;
using Emgu.LiteRT.LM.Maui.Features;
using Emgu.LiteRT.LM.Models;
using Emgu.LiteRT.Models;
using Microsoft.Extensions.AI;

namespace Maui.Demo.Lite;

/// <summary>
/// The chat demo: Emgu.LiteRT.LM.Maui's ChatPage with the library's models (Emgu.LiteRT.LM.Chat's ChatModelCatalog, and the
/// user's own server), its saved chats, memories and goals (ChatHistoryStore and the agent stores, SQLite), and the libraries'
/// features the demo chooses and wires up (the camera and sound monitors, documents, tool servers, the voice chat, the server,
/// storage, export, photo and past-chat search, image generation, goals, device actions, meeting notes, exercise counting...).
/// The page itself adds what the demo does around a message: the document's excerpts, the task planner, the memories a
/// reply drew on, and saving each exchange with the pictures and documents it made.
/// </summary>
public sealed class LiteRtLmChatPage : ChatPage
{
    private const int SummaryMaxTokens = 400;

    // The saved chats, memories, goals, documents and indexes (one database for the app).
    private static readonly ChatHistoryStore SharedStore = new ChatHistoryStore(System.IO.Path.Combine(FileSystem.AppDataDirectory, "chats"));

    // The agent's memories (remember / forget) and the user's goals, in the same database; none while private.
    private static readonly SqliteAgentMemoryStore Memories = new SqliteAgentMemoryStore(SharedStore);
    private static readonly SqliteAgentGoalStore Goals = new SqliteAgentGoalStore(SharedStore);

    // The scheduled tasks (TODO item 30), in the same database; their runs (ScheduledTaskRunner) save to it too.
    private static readonly SqliteAgentTaskStore Tasks = new SqliteAgentTaskStore(SharedStore);

    /// <summary>
    /// Configure the scheduled tasks' runs (MauiProgram, when the app starts: a task's alarm can start the process with no
    /// page): the chat's models and settings, the stores, and the run's skills - the date and calculator, the web (with
    /// "Web search" on), the memories and goals; nothing that needs the screen or changes things outside the app.
    /// </summary>
    internal static void ConfigureScheduledTasks()
    {
        var options = new ScheduledTaskRunnerOptions
        {
            Tasks = Tasks,
            Settings = new ChatSettingsAdapter(),
            History = SharedStore,
            SaveRunAsync = async (task, message, reply, model) =>
            {
                int chatId = await SharedStore.CreateChatAsync(ScheduledTaskRun.ChatTitle(task), model);
                await SharedStore.SaveExchangeAsync(chatId, message, reply);
                return chatId;
            },
            CreateSkills = task =>
            {
                var settings = new ChatSettingsAdapter();
                var web = new WebSkill { Enabled = settings.Get("web_search", false) };
                try { web.TavilyApiKey = SecureStorage.Default.GetAsync(WebFeature.KeyStorageName).GetAwaiter().GetResult(); }
                catch (Exception) { }
                return new ChatSkill[] { new CoreToolsSkill(), web, new MemorySkill(Memories), new GoalsSkill(Goals) };
            }
        };
        foreach (ChatModelOption model in ChatDevicePlatform.AvailableModels())
            options.Models.Add(model);
        ScheduledTaskRunner.Configure(options);
    }

    // The demo's features (made before the page, so the base constructor attaches them).
    private sealed class Parts
    {
        public ChatPageOptions Options;
        public CameraFeature Camera;
        public PhotoEffectsFeature PhotoEffects;
        public DocumentsFeature Documents;
        public McpFeature Mcp;
        public VoiceModeFeature VoiceMode;
        public ServerFeature Server;
        public ServeModelsFeature ServeModels;
        public ClaudeFeature Claude;
        public AppleIntelligenceFeature Apple;
        public ExportFeature Export;
        public StorageFeature Storage;
        public SearchModelFeature SearchModel;
        public TaskFeature Tasks;
        public ImageFeature Images;
        public TranslationFeature Translations;
        public DeviceActionsFeature DeviceActions;
        public WrittenDocumentsFeature WrittenDocuments;
        public GoalsFeature Goals;
        public PastChatsFeature PastChats;
        public PhotoSearchFeature PhotoSearch;
        public VideoMomentsFeature Videos;
        public VideoSearchFeature VideoSearch;
        public MeetingFeature Meetings;
        public ExerciseFeature Exercises;
        public MemoryFeature Memory;
        public ScheduledTasksFeature ScheduledTasks;
        public IIndexingWorkload Workload;
        public SearchServices Search;
    }

    private readonly Parts _parts;
    private readonly MenuSheet _menu = new MenuSheet();
    private int _sessionVersion;
    private IDisposable _privateDiagnostics;
    private ChatConversation _hooked;

    // The reply's bubble gets the user message's data and the document step of the send being made.
    private UserMessageInfo _pendingUserInfo;
    private string _pendingDocumentStep;

    public LiteRtLmChatPage() : this(Build())
    {
    }

    private LiteRtLmChatPage(Parts parts) : base(parts.Options)
    {
        _parts = parts;
        Chat.AttachmentSource = new DemoAttachmentSource(ShowMenuAsync, () => IsPrivate, () => _sessionVersion,
            (bytes, name) => { if (!_parts.SearchModel.DownloadRequired) _parts.Documents.AttachDocument(bytes, name); },
            (path, name) => _parts.Videos.AttachVideoAsync(path, name), SetStatus);
        Chat.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(ChatView.Conversation))
                HookConversation();
        };
        HookConversation();
    }

    private static Parts Build()
    {
        // No device models in a build without LiteRT-LM: then only Claude and the user's server (below).
        IList<ChatModelOption> models = ChatDevicePlatform.AvailableModels();
        var parts = new Parts
        {
            Camera = new CameraFeature(new VisualDetectors(FileSystem.CacheDirectory, DetectorFactory.ValidationImage)),
            PhotoEffects = new PhotoEffectsFeature(new DepthEstimator(FileSystem.CacheDirectory, DetectorFactory.ValidationImage)),
            Mcp = new McpFeature(),
            VoiceMode = new VoiceModeFeature(),
            Export = new ExportFeature((id, stream, cancel) => ChatExporter.ExportAsync(SharedStore, id, stream, cancel)),
            SearchModel = new SearchModelFeature(SearchModelOptions()),
            Tasks = new TaskFeature(),
            Translations = new TranslationFeature(),
            DeviceActions = new DeviceActionsFeature(),
            WrittenDocuments = new WrittenDocumentsFeature(),
            Goals = new GoalsFeature(Goals),
            Meetings = new MeetingFeature(),
            Exercises = new ExerciseFeature(),
            Memory = new MemoryFeature(Memories),
            ScheduledTasks = new ScheduledTasksFeature(Tasks)
        };
        // Claude through the Claude API with the user's key, then the user's own server: the remote options go last in the
        // model list ("Claude" and "Server", the ids saved chats have).
        parts.Claude = new ClaudeFeature();
        models.Add(parts.Claude.Option);
        // Apple's on-device model (Apple Intelligence) where the operating system has it (iOS and Mac Catalyst 26 and later).
        if (AppleIntelligenceFeature.IsSupported)
        {
            parts.Apple = new AppleIntelligenceFeature();
            models.Add(parts.Apple.Option);
        }
        parts.Server = new ServerFeature();
        models.Add(parts.Server.Option);
        // The other side (Mac Catalyst): this Mac serving its chat's model to the phones (TODO item 29).
        parts.ServeModels = new ServeModelsFeature();
        parts.Workload = new DeviceIndexingWorkload();
        // Pictures drawn with the demo's image models (Settings > Image model), and a Save As dialog.
        parts.Images = new ImageFeature(parts.Workload)
        {
            ModelOptions = ImageModelOptions(),
            PictureSaver = SaveAs("image")
        };
        // Item 29: a phone draws with the paired Mac's image model (offered after the demo's own), and a Mac draws for its
        // phones with the image model chosen here.
        parts.Server.ServerModelsChanged += (s, e) => parts.Images.RemoteOption = ServerImageOption(parts.Server);
        parts.ServeModels.ServedImages = () => parts.Images.ServedImages(parts.ServeModels.BeginDrawing);
        // What the library's searches share: the demo's search model and workload (the storage feature adds the
        // deleted-model notice and check).
        parts.Search = parts.SearchModel.CreateServices(parts.Workload);
        parts.Storage = new StorageFeature(CreateStorageCatalog, parts.Search);
        parts.PastChats = new PastChatsFeature(SharedStore, parts.Search);
        parts.Documents = new DocumentsFeature(SharedStore, parts.Search);
        parts.PhotoSearch = new PhotoSearchFeature(SharedStore, parts.Search);
        parts.Videos = new VideoMomentsFeature(parts.Search);
        parts.VideoSearch = new VideoSearchFeature(SharedStore, parts.Search);
        // Snapshots the user keeps go through a Save As dialog, as the generated pictures do.
        parts.Camera.SnapshotSaver = SaveAs("snapshot");
        // Blurred photos too.
        parts.PhotoEffects.PhotoSaver = SaveAs("photo");
        // And meeting recordings.
        parts.Meetings.RecordingSaver = SaveAs("recording");
        // Meetings keep the camera feature's foreground service running (Android) and attach the transcript to the chat.
        parts.Meetings.SyncBackgroundService = () => parts.Camera.SyncBackgroundServiceAsync();
        parts.Meetings.TranscriptAttacher = (bytes, name) =>
        {
            if (!parts.SearchModel.DownloadRequired)
                parts.Documents.AttachDocument(bytes, name);
        };
        // Speakers told apart by voice (WeSpeaker, 13 MB, downloaded at the first meeting).
        var voices = new SpeakerVoiceprints(FileSystem.CacheDirectory);
        var voicesBusy = new SemaphoreSlim(1, 1);
        parts.Meetings.Voiceprint = async (samples, token) =>
        {
            await voicesBusy.WaitAsync(token);
            try
            {
                await voices.PrepareAsync(CocoDetector.CanTryGpu, 2, null, token);
                return voices.Voiceprint(samples);
            }
            finally { voicesBusy.Release(); }
        };
        var options = new ChatPageOptions
        {
            Title = "LiteRT-LM Chat",
            History = SharedStore,
            AutoSave = false,
            Settings = MoveSearchModelSetting(new ChatSettingsAdapter()),
            ShowBackButton = true,
            // The title has a row of its own in ChatTemplates.xaml, so it stays on narrow screens too.
            ShowTitleWhenNarrow = true,
            ShowCpuThreads = true,
            ReplySpeaker = parts.Camera.ReplySpeaker,
            ConfigureEngine = settings =>
            {
                settings.EnableBenchmark();
                settings.AudioNumThreads = CpuThreadSettings.Count;
            }
        };
        foreach (ChatModelOption model in models)
            options.Models.Add(model);
        options.ChatActions.Add(parts.Export.Action);
        // The settings' order: the library's (CPU threads, read aloud, private chat), then these sections, then the
        // conversation memory and developer mode.
        // The "Check homework" chip is hidden (2027-01-01): Emgu.LiteRT.LM.Maui.CV's HomeworkFeature is not added. To show it
        // again, add a new HomeworkFeature() after parts.Tasks.
        foreach (ChatFeature feature in new ChatFeature[]
        {
            new SpeechEngineFeature(), new VoiceFeature(), new VoiceLanguageFeature(),
            new CoreToolsFeature(), parts.Memory, new WebFeature(), new LocationFeature(), new PlacesFeature(), new ClipboardFeature(),
            parts.Camera, parts.PhotoEffects, parts.Claude, new HuggingFaceTokenFeature(), new ModelUpdateFeature(), parts.Apple, parts.Server, parts.ServeModels, parts.Mcp, parts.SearchModel, parts.Images, parts.Storage, parts.Export,
            parts.Documents, parts.VoiceMode, parts.Tasks, parts.Translations, parts.DeviceActions,
            parts.WrittenDocuments, parts.Goals, parts.ScheduledTasks, parts.PastChats, parts.PhotoSearch, parts.VideoSearch, parts.Videos, parts.Meetings, parts.Exercises
        })
            if (feature != null)
                options.Features.Add(feature);
        parts.Options = options;
        return parts;
    }

    // A Save As dialog (CommunityToolkit.Maui's FileSaver) for the features' savers: "Saved to <path>", null when the user
    // cancelled, else the error.
    private static Func<byte[], string, Task<string>> SaveAs(string what) => async (bytes, fileName) =>
    {
        using var stream = new System.IO.MemoryStream(bytes, writable: false);
        var result = await CommunityToolkit.Maui.Storage.FileSaver.Default.SaveAsync(fileName, stream);
        if (result.IsSuccessful)
            return "Saved to " + result.FilePath;
        if (!PictureGallery.SaveWasCancelled(result.Exception))
            throw result.Exception ?? new System.IO.IOException("The " + what + " could not be saved.");
        return null;
    };

    // ---------- Services ----------

    private SearchEmbedder Embedder => _parts.SearchModel.Embedder;

    // Settings > Embedding model: the library's two EmbeddingGemma 2 models on the CPU, and also on the GPU where the app
    // has LiteRT's GPU plugin - Windows (WebGPU over Direct3D 12), Mac Catalyst (Metal) and Android (OpenCL; since
    // LiteRT-LM v0.19.0, whose LiteRT fixed the plugins' crash on these models). iOS has no GPU plugin. A failed GPU load
    // offers the CPU.
    private static List<SearchModelOption> SearchModelOptions()
    {
        var options = new List<SearchModelOption> { SearchModelOption.EmbeddingGemma2TextVision(), SearchModelOption.EmbeddingGemma2Multimodal() };
#if WINDOWS_WEBGPU || MACCATALYST || ANDROID
#if WINDOWS_WEBGPU
        const string gpu = "Windows GPU", gpuNote = " A compatible Direct3D 12 GPU is required.";
#elif MACCATALYST
        const string gpu = "the Mac's GPU (Metal)", gpuNote = " The first load compiles the GPU programs (about 20 s), later ones take seconds.";
#else
        const string gpu = "the phone's GPU (OpenCL)", gpuNote = " The first load compiles the GPU programs (about 20 s), later ones take seconds.";
#endif
        options.Add(new SearchModelOption("text_vision_gpu", "EmbeddingGemma 2 Text Vision 440M · GPU",
            () => new EmbeddingGemma2TextVision { VisionBackend = "gpu", AudioBackend = "gpu" },
            options[0].Detail + " Text and vision embeddings use " + gpu + "." + gpuNote) { Backend = "gpu", CpuFallback = "text_vision" });
        options.Add(new SearchModelOption("multimodal_gpu", "EmbeddingGemma 2 Multimodal 740M · GPU",
            () => new EmbeddingGemma2Multimodal { VisionBackend = "gpu", AudioBackend = "gpu" },
            options[1].Detail + " Text, vision and audio embeddings use " + gpu + "." + gpuNote) { Backend = "gpu", CpuFallback = "multimodal" });
#endif
        return options;
    }

    // The demo kept the embedding model as "embedding_model" (1 Text Vision, 2 Multimodal) and "embedding_windows_gpu"
    // before the library's SearchModelFeature: carried over once to its "search_model" key.
    private static IChatPageSettings MoveSearchModelSetting(IChatPageSettings settings)
    {
        if (!settings.Contains(SearchModelFeature.SettingKey) && settings.Contains("embedding_model"))
            settings.Set(SearchModelFeature.SettingKey, (settings.Get("embedding_model", 1) == 2 ? "multimodal" : "text_vision")
                + (settings.Get("embedding_windows_gpu", false) ? "_gpu" : string.Empty));
        return settings;
    }

    // Settings > Image model: LiteRT-LM's Bonsai Image 4B (the default) and FLUX.2-klein 4B where libomniextern is in the
    // app, on the CPU and - where the app has LiteRT's GPU plugin (Mac Catalyst's Metal, Android's OpenCL, Windows' WebGPU
    // when the GPU runtime package is in the build: WINDOWS_WEBGPU) - on the GPU, Bonsai at 512 x 512 on Mac Catalyst (and
    // on the GPU, not the CPU, on Windows), then
    // Z-Image-Turbo. A model's CPU and GPU choices share its file.
    // What the first load of a GPU choice does, once: it compiles the model's GPU programs and keeps them (the app says so while it works).
#if WINDOWS_WEBGPU
    private const string GpuFirstLoad = "The first time you use it, once, it compiles the GPU programs: up to about 10 minutes on a Windows PC (the app tells you while it works).";
#else
    private const string GpuFirstLoad = "The first load compiles the GPU programs (about 30 s).";
#endif

    // True on computers, and on iOS devices with 12 GB of memory or more (they report a little less: an iPad Air M4's 12 GB
    // as 12.44e9 bytes; 8 GB devices about 8.0e9): Bonsai 512 on an iPad Air M4's GPU took about 3 GB, with 9 GB still
    // allowed (the memory entitlements), and drew in 21-26 s.
    private static bool LargeMemoryDevice =>
#if IOS && !MACCATALYST
        Foundation.NSProcessInfo.ProcessInfo.PhysicalMemory >= 11_000_000_000UL;
#else
        true;
#endif

    // Not the GPU choices on a device with little memory: on an iPhone 12 (4 GB) Bonsai on the GPU loaded, then took the
    // phone's interface down while drawing (SpringBoard restarted, no jetsam report: the GPU's memory isn't the app's);
    // on its CPU it drew a picture in 61 s with 1.5 GB still left (2026-11-09).
    // The paired Mac's image model as one of Settings > Image model's choices, or null.
    private static ImageModelOption ServerImageOption(ServerFeature server)
    {
        ServerFeature.ServerImageModelInfo info = server.PairedImageModel;
        if (info == null)
            return null;
        string where = server.ServerDisplayName;
        return new ImageModelOption(ServerFeature.ImageOptionKey, where + " · " + info.Name,
            "Drawn on " + where + (string.IsNullOrEmpty(info.SizeLabel) ? "" : ", " + info.SizeLabel) +
            ": nothing to download here; the description goes to it and the picture comes back.", null,
            () => new ServerImageModel(server.CreateImageGenerator(info.Id), info.Name + " on " + where, info.SizeLabel, info.Steps));
    }

    private static List<ImageModelOption> ImageModelOptions()
    {
        var options = new List<ImageModelOption>();
        if (Emgu.LiteRT.LM.OmniInvoke.IsAvailable)
        {
            const long caches = 3_600_000_000L;
            string bonsai = System.IO.Path.GetFileName(BonsaiImage4B.DefaultModelFile.LocalFile);
            string klein = System.IO.Path.GetFileName(Flux2Klein4B.DefaultModelFile.LocalFile);
            options.Add(new ImageModelOption("bonsai", "Bonsai Image 4B · CPU",
                "256 x 256, 4 steps; a 4.3 GB download. About 25 s a picture on a computer, 4-5 minutes on an older phone.", bonsai,
                () => new OmniImageModel(new BonsaiImage4B(), "cpu", caches)));
#if MACCATALYST || ANDROID || IOS || WINDOWS_WEBGPU
            if (!ChatDevicePlatform.LowMemory)
            {
                options.Add(new ImageModelOption("bonsai_gpu", "Bonsai Image 4B · GPU",
                    "The same model on the GPU: about 11 s a picture on a Mac, 8-9 s on an iPad Air (21 s on its CPU), 4 s on a Windows PC with an RTX 3070 (20-40 s while the chat model is on the same 8 GB GPU). " + GpuFirstLoad + " A GPU without enough memory (an 8 GB phone's) falls back to the CPU.", bonsai,
                    () => new OmniImageModel(new BonsaiImage4B(), "gpu", caches)));
            }
#endif
#if MACCATALYST || WINDOWS_WEBGPU || IOS
            // 512 x 512 on computers, and on iOS devices with 12 GB of memory on the GPU: on a phone's CPU a picture would take
            // a quarter of an hour, an Android phone's GPU ran out of memory (a Pixel Fold), and 8 GB iPhones weren't tried.
            string bonsai512 = System.IO.Path.GetFileName(BonsaiImage4B512.DefaultModelFile.LocalFile);
            if (LargeMemoryDevice)
            {
                options.Add(new ImageModelOption("bonsai_512_gpu", "Bonsai Image 4B 512 · GPU",
                    "512 x 512, 4 steps; a 4.3 GB download (Emgu's repackaging). About 25 s a picture on a Mac's GPU, 21-26 s on an iPad Air, 13-15 s on a Windows PC with an RTX 3070 (it needs about 5 GB of video memory, so not beside a chat model on the same 8 GB GPU). " + GpuFirstLoad, bonsai512,
                    () => new OmniImageModel(new BonsaiImage4B512(), "gpu", caches)));
            }
#endif
#if MACCATALYST
            options.Add(new ImageModelOption("bonsai_512", "Bonsai Image 4B 512 · CPU",
                "The same model on the CPU: about 65 s a picture on a Mac.", bonsai512,
                () => new OmniImageModel(new BonsaiImage4B512(), "cpu", caches)));
#endif
            options.Add(new ImageModelOption("flux2_klein", "FLUX.2-klein 4B · CPU",
                "256 x 256, 4 steps; a 4.7 GB download. About 25 s a picture on a computer, minutes on a phone.", klein,
                () => new OmniImageModel(new Flux2Klein4B(), "cpu", caches)));
#if MACCATALYST || ANDROID || IOS || WINDOWS_WEBGPU
            if (!ChatDevicePlatform.LowMemory)
            {
                options.Add(new ImageModelOption("flux2_klein_gpu", "FLUX.2-klein 4B · GPU",
                    "The same model on the GPU: about 17 s a picture on a Mac, 10 s on an iPad Air (22 s on its CPU), 10-20 s on a Windows PC with an RTX 3070 (more while the chat model is on the same GPU). " + GpuFirstLoad + " A GPU without enough memory (an 8 GB phone's) falls back to the CPU.", klein,
                    () => new OmniImageModel(new Flux2Klein4B(), "gpu", caches)));
            }
#endif
        }
        options.Add(ImageFeature.ZImageTurboOption);
        // Not on iOS's GPU: an iPad Air M4 ran out of memory compiling its graphs (2026-11-04).
#if WINDOWS_WEBGPU
        options.Add(ImageFeature.ZImageTurboGpuOption);
#endif
        return options;
    }

    // What the storage page lists: the catalog's models, the two search models (downloadable again from the page), the
    // speech model, the image model's folder, the searched videos' folder, and the store's documents, indexes and attachments.
    private static StorageCatalog CreateStorageCatalog()
    {
        IList<ChatModelOption> catalog = ChatDevicePlatform.AvailableModels();
        var models = catalog.Select(m => new StorageModel(m.DisplayName, System.IO.Path.GetFileName(m.ModelFile.LocalFile))).ToList();
        using var vision = new EmbeddingGemma2TextVision();
        using var multimodal = new EmbeddingGemma2Multimodal();
        models.Add(new StorageModel("EmbeddingGemma 2 Text Vision 440M", System.IO.Path.GetFileName(vision.DefaultModelFile.LocalFile), isSearch: true) { Download = vision.DefaultModelFile });
        models.Add(new StorageModel("EmbeddingGemma 2 Multimodal 740M", System.IO.Path.GetFileName(multimodal.DefaultModelFile.LocalFile), isSearch: true) { Download = multimodal.DefaultModelFile });
        if (OmniSpeech.IsAvailable)
        {
            // The files the app used before LiteRT-LM v0.19.0 are counted and deleted with Parakeet, if still there.
            models.Add(StorageModel.Speech(OmniSpeech.Parakeet.Name, System.IO.Path.GetFileName(OmniSpeech.Parakeet.ModelFile.LocalFile),
                ParakeetTdt06BV3.ObsoleteFileNames,
                "Speech recognition model (25 European languages). Deleting it when it is chosen goes back to the device's speech recognizer.",
                new[] { ParakeetTdt06BV3.RegisteredName }));
            models.Add(StorageModel.Speech(OmniSpeech.Qwen3Asr.Name, System.IO.Path.GetFileName(OmniSpeech.Qwen3Asr.ModelFile.LocalFile),
                null,
                "Speech recognition model (30 languages, Chinese, Japanese and Korean among them). Deleting it when it is chosen goes back to the device's speech recognizer.",
                new[] { Qwen3Asr06B.RegisteredName }));
        }
        if (Emgu.LiteRT.LM.OmniInvoke.IsAvailable)
        {
            using Kokoro82M kokoro = KokoroSpeech.CreateModel();
            models.Add(StorageModel.Voice("Kokoro (voices)", System.IO.Path.GetFileName(kokoro.ModelFile.LocalFile),
                "Voice model and its caches. Deleting goes back to the device's voices.", kokoro.CacheFolderName));
            using var bonsai = new BonsaiImage4B();
            using var klein = new Flux2Klein4B();
            using var bonsai512 = new BonsaiImage4B512();
            foreach (TextToImageModel model in new TextToImageModel[] { bonsai, bonsai512, klein })
                models.Add(StorageModel.Image(model.DisplayName, System.IO.Path.GetFileName(model.ModelFile.LocalFile),
                    "Image model and its CPU/GPU caches. Deleting the chosen one turns image generation off.", model.CacheFolderName));
        }
        using var image = new ZImageTurbo();
        return new StorageCatalog(SharedStore, System.IO.Path.GetDirectoryName(catalog[0].ModelFile.LocalFile), ExportFeature.ExportFolder, models,
            new[]
            {
                new StorageFolder(ImageFeature.StorageKey, "Z-Image-Turbo", image.Folder, "Image model, host tensors, and prepared weight caches. Deleting turns image generation off."),
                new StorageFolder(VideoMomentsFeature.StorageKey, "Searched videos", VideoMomentsFeature.Folder, "Copies of the videos attached to chats, and what was seen in them. Deleting removes them from the chats; their moments can't be played any more.")
            });
    }

    // ---------- Lifecycle ----------

    protected override void OnPageBuilt()
    {
        base.OnPageBuilt();
        Shell.SetNavBarIsVisible(this, false);
        // The Emgu CV demo's chat page header (Chat/ChatTemplates.xaml's ChatPageTemplate): the breadcrumb ends with the
        // title, the subtitle says what the chat runs, and the composer asks as Emgu CV's does.
        if (GetTemplateChild("DEMO_CrumbTitle") is Span crumb)
            crumb.Text = Options.Title.ToLowerInvariant();
        if (GetTemplateChild("DEMO_Subtitle") is Label subtitle)
            subtitle.Text = Emgu.LiteRT.LM.LiteRtLmInvoke.IsAvailable
                ? "Chat with Gemma 4 or Qwen on this device - images, voice and web search too."
                : "Chat with Claude or your own server - images, voice and web search too.";
        Chat.Placeholder = "Type your message...";
        // Emgu CV's side panel (model, performance, the C# behind it) in place of the library's.
        _sidePanel = new ChatSidePanel(this, () => (GetTemplateChild("PART_NewChat") as Button)?.SendClicked(), ShowCodeSheet);
        if (GetTemplateChild("DEMO_SidePanel") is Border panel)
            panel.Content = _sidePanel;
        ExchangeCompleted += (s, e) => _sidePanel.ReplyFinished();
        // The panel is hidden until the header's "Panel" pill shows it (wide windows): the conversation then has the whole width.
        if (GetTemplateChild("DEMO_PanelToggle") is Button toggle)
        {
            ChatResources.ApplyStyle(toggle, "ChatHeaderButtonStyle");
            SemanticProperties.SetDescription(toggle, "Show or hide the model and performance panel");
            toggle.Clicked += (s, e) =>
            {
                _showSidePanel = !_showSidePanel;
                ApplySidePanel(_narrowHeader ?? false);
            };
        }
    }

    private ChatSidePanel _sidePanel;

    // Whether the user opened the side panel (hidden at every start: the chat is what the page is for).
    private bool _showSidePanel;

    // The side panel and what depends on it: its column, the header's New pill (the panel has its own while shown) and the
    // "Panel" pill.
    private void ApplySidePanel(bool narrow)
    {
        bool show = !narrow && _showSidePanel;
        if (GetTemplateChild("DEMO_SidePanel") is View panel)
            panel.IsVisible = show;
        if (GetTemplateChild("DEMO_Body") is Grid body)
            body.ColumnSpacing = show ? 24 : 0;
        if (GetTemplateChild("PART_NewChat") is Button newChat)
            newChat.IsVisible = !show;
        if (GetTemplateChild("DEMO_PanelToggle") is Button toggle)
        {
            toggle.IsVisible = !narrow;
            toggle.Text = _showSidePanel ? "Hide panel" : "Panel";
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _sidePanel?.Start();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _sidePanel?.Stop();
    }

    // "View the C# behind this": how the page is made, in the library's bottom sheet.
    private async void ShowCodeSheet()
    {
        if (GetTemplateChild("PART_Sheet") is not BottomSheet sheet)
            return;
        const string code =
            "// Emgu.LiteRT.LM.Maui's chat page, with the models for this device\n" +
            "// and the saved chats (SQLite).\n" +
            "var options = new ChatPageOptions\n" +
            "{\n" +
            "    Title = \"LiteRT-LM Chat\",\n" +
            "    History = new ChatHistoryStore(\n" +
            "        Path.Combine(FileSystem.AppDataDirectory, \"chats\")),\n" +
            "    ShowBackButton = true\n" +
            "};\n" +
            "foreach (ChatModelOption model in ChatDevicePlatform.AvailableModels())\n" +
            "    options.Models.Add(model);\n" +
            "\n" +
            "// The features: web search, the camera, documents, voice...\n" +
            "foreach (ChatFeature feature in ChatPage.DefaultFeatures())\n" +
            "    options.Features.Add(feature);\n" +
            "\n" +
            "await Navigation.PushAsync(new ChatPage(options));";
        var view = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                new Label { Text = "The chat is Emgu.LiteRT.LM.Maui's ChatPage: the model runs with LiteRT-LM, and the page streams its reply, keeps the chats and adds the features' tools.", FontFamily = Theme.BodyFont, FontSize = 14, TextColor = Theme.SecondaryText },
                new Border
                {
                    BackgroundColor = Color.FromArgb("#141414"),
                    Stroke = Colors.Transparent,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 14 },
                    Padding = new Thickness(16, 14),
                    Content = new Label { Text = code, FontFamily = DeviceInfo.Platform == DevicePlatform.Android ? "monospace" : "Menlo", FontSize = 12, TextColor = Color.FromArgb("#F4F4F2"), LineBreakMode = LineBreakMode.WordWrap }
                }
            }
        };
        await sheet.ShowAsync("The C# behind this", view, "Close");
    }

    // A narrow window (a phone): a smaller title, no breadcrumb or subtitle, and the conversation without its card, so the
    // messages keep the room; wide, Emgu CV's giant title and outlined card.
    private bool? _narrowHeader;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0)
            return;
        // The library's side panel shows from 820 wide; the header and card switch with it.
        bool narrow = width < 820;
        // The giant title is never shown: the breadcrumb in the header names the page (at every width), and the room goes to the
        // conversation. (The library's page hides its own title below its wide layout's width; this one has a row of its own.)
        if (GetTemplateChild("PART_Title") is Label shownTitle)
            shownTitle.IsVisible = false;
        if (_narrowHeader == narrow)
            return;
        // The header's pills: narrower on a phone, so the back button and all three fit.
        foreach (string name in new[] { "PART_Chats", "PART_NewChat", "PART_Settings", "DEMO_PanelToggle" })
            if (GetTemplateChild(name) is Button pill)
            {
                pill.Padding = new Thickness(narrow ? 12 : 16, 0);
                pill.CharacterSpacing = narrow ? 0.6 : 1.2;
                // Wide, New chat is the side panel's pill (as Emgu CV's); narrow, the header's "New".
                // "Chat settings" says they are the chat's (thinking, voice, memories...), not the app's (the home page's
                // gear); a phone has no room for it beside Chats and New.
                if (name == "PART_Settings")
                    pill.Text = narrow ? "Settings" : "Chat settings";
                if (name == "PART_NewChat")
                {
                    pill.Text = "New";
                }
            }
        _narrowHeader = narrow;
        if (GetTemplateChild("PART_Title") is Label title)
        {
            title.FontSize = narrow ? 36 : 64;
            title.CharacterSpacing = Theme.Tracking(title.FontSize, -0.05);
        }
        // Wide, the tag, the model and the subtitle sit beside the title (as Emgu CV's); narrow, under it.
        if (GetTemplateChild("DEMO_Meta") is View meta)
        {
            Grid.SetRow(meta, narrow ? 1 : 0);
            Grid.SetColumn(meta, narrow ? 0 : 1);
        }
        if (GetTemplateChild("DEMO_HeaderRow") is Grid headerRow)
            headerRow.Padding = narrow ? new Thickness(16, 10, 16, 0) : new Thickness(24, 16, 24, 0);
        if (GetTemplateChild("DEMO_TitleRow") is Grid titleRow)
        {
            // Only the tag and the model are left in this row (no title, no subtitle): a thin strip.
            titleRow.Padding = narrow ? new Thickness(16, 6, 16, 10) : new Thickness(24, 6, 24, 12);
            titleRow.ColumnSpacing = 0;
            titleRow.RowSpacing = 0;
        }
        // The breadcrumb ("Demos / Chat / litert-lm chat") at every width: it names the page now that the title is not shown; it
        // truncates when the window is too narrow for it beside the header's buttons.
        if (GetTemplateChild("DEMO_Crumbs") is View crumbs)
            crumbs.IsVisible = true;
        // The sentence under the title ("Chat with Gemma 4 or Qwen on this device...") is not shown: the room goes to the conversation.
        if (GetTemplateChild("DEMO_Subtitle") is View subtitle)
            subtitle.IsVisible = false;
        if (GetTemplateChild("DEMO_Category") is View category)
            category.IsVisible = !narrow;
        if (GetTemplateChild("DEMO_Body") is Grid body)
        {
            body.Padding = narrow ? new Thickness(0) : new Thickness(24, 0, 24, 24);
        }
        ApplySidePanel(narrow);
        if (GetTemplateChild("DEMO_ChatCard") is Border card)
        {
            card.StrokeThickness = narrow ? 0 : 1;
            card.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = narrow ? 0 : 28 };
        }
    }

    // The "+" menu (the demo's MenuSheet): a layer over the page while it is open.
    private async Task<string> ShowMenuAsync(string title, IReadOnlyList<(string Section, string Glyph, string Text, string Value)> rows)
    {
        IChatOverlays overlays = this;
        overlays.ShowLayer(_menu);
        try
        {
            return await _menu.ShowAsync(title, rows);
        }
        finally
        {
            overlays.HideLayer(_menu);
        }
    }

    // Leaving the chat: the monitors, the camera, the microphone, the models and the indexes are let go of.
    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        if (Navigation.NavigationStack.Contains(this) || Navigation.ModalStack.Contains(this))
            return;
        _sessionVersion++;
        _parts.VoiceMode.EndVoiceMode();
        Chat.ReplySpeaker?.Stop();
        _parts.Meetings.Stop("the chat was closed");
        LogFailure(_parts.Camera.ShutdownAsync(), "Closing the camera");
        LogFailure(_parts.Mcp.ShutdownAsync(), "Closing the tool servers");
        if (!IsPrivate)
            LogFailure(Chat.CancelRecordingAsync(), "Cancelling the recording");
        _parts.Documents.RemoveDocument();
        _parts.Videos.RemoveVideo();
        _parts.PhotoSearch.CancelIndexing();
        _parts.VideoSearch.CancelIndexing();
        _parts.PastChats.CancelIndexing();
        _parts.Storage.CancelRestore();
        _ = CloseAsync();
    }

    // A shutdown that runs on its own (not awaited, so the others don't wait for it): its failure is logged, not lost.
    private static void LogFailure(Task task, string what) =>
        task.ContinueWith(t => UiStallWatchdog.Mark(what + " failed: " + t.Exception?.GetBaseException().Message),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    private async Task CloseAsync()
    {
        try
        {
            if (IsPrivate)
            {
                await Chat.CancelRecordingAsync();
                await _parts.Documents.FinishPrivateDocumentsAsync();
            }
            try { await PendingReload; } catch (Exception) { }
            await _parts.PastChats.StopIndexingAsync();
            await _parts.Videos.RemoveVideoAsync();
            await ShutdownModelAsync();
            await Embedder.ReleaseAsync();
            await _parts.Images.ReleaseModelAsync();
            if (IsPrivate)
            {
                ClearPrivateSessionContent();
                Conversation?.Clear();
            }
        }
        catch (Exception ex)
        {
            UiStallWatchdog.Mark("Closing the chat failed: " + ex.Message);
        }
        finally
        {
            _privateDiagnostics?.Dispose();
            _privateDiagnostics = null;
        }
    }

    // ---------- The conversation ----------

    // A message the conversation adds: the user's gets the page's data for it (UserMessageInfo), a reply its bubble data
    // with the send's document step, and the status follows it. Only the conversation shown is watched.
    private void HookConversation()
    {
        ChatConversation conversation = Conversation;
        if (conversation == null || conversation == _hooked)
            return;
        if (_hooked != null)
        {
            _hooked.Messages.CollectionChanged -= OnMessagesChanged;
            _hooked.Compacted -= OnConversationCompacted;
        }
        _hooked = conversation;
        conversation.Messages.CollectionChanged += OnMessagesChanged;
        conversation.Compacted += OnConversationCompacted;
    }

    private void OnMessagesChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != System.Collections.Specialized.NotifyCollectionChangedAction.Add || e.NewItems == null)
            return;
        foreach (ChatMessageItem item in e.NewItems)
        {
            if (item.Tag != null)
                continue; // restored, or the page's own
            if (item.Role == ChatMessageRole.User && _pendingUserInfo != null)
            {
                item.Tag = _pendingUserInfo;
            }
            else if (item.Role == ChatMessageRole.Assistant)
            {
                StreamingBubble bubble = BubbleFor(item);
                if (_pendingDocumentStep != null)
                {
                    bubble.DocumentStep = _pendingDocumentStep;
                    AddCard(bubble, StepLine(_pendingDocumentStep));
                }
                WatchReply(item);
            }
        }
    }

    // A reply's bubble data (its translate row is the library's TranslationFeature's, the reply's ThinkingAccessory).
    private static StreamingBubble BubbleFor(ChatMessageItem item) => new StreamingBubble(item);

    // While a reply streams: the status (the tool being called, "Generating..." between calls) and the memory tool's
    // step line.
    private void WatchReply(ChatMessageItem item)
    {
        item.PropertyChanged += (s, e) =>
        {
            if ((e.PropertyName == nameof(ChatMessageItem.Text) || e.PropertyName == nameof(ChatMessageItem.Thinking))
                && item.IsStreaming && item.Steps.All(step => !step.IsRunning))
                Chat.SetStatus(null);
        };
        item.Steps.CollectionChanged += (s, e) =>
        {
            if (e.NewItems == null)
                return;
            foreach (ChatToolStep step in e.NewItems)
            {
                if (step.Call == null)
                    continue;
                UiStallWatchdog.Mark("Tool call: " + step.Description);
                Chat.SetStatus(step.Description + "...");
                step.PropertyChanged += (o, p) =>
                {
                    if (p.PropertyName != nameof(ChatToolStep.IsRunning) || step.IsRunning)
                        return;
                    UiStallWatchdog.Mark("Tool result" + (step.Error != null ? ": " + step.Error : ""));
                    string resultText = step.Result?.Result?.ToString() ?? string.Empty;
                    // A fact the model tried to save again isn't a new memory: say so instead of "Remembering".
                    if (resultText.StartsWith("Already remembered", StringComparison.Ordinal))
                        step.Description = "Already remembered";
                    if (item.IsStreaming)
                        Chat.SetStatus("Generating...");
                };
            }
        };
    }

    // A card above a reply (one of its decorations); without a reply, a notice of its own in the transcript.
    private void AddCard(StreamingBubble bubble, View card)
    {
        if (bubble != null)
            bubble.Item.Decorations.Add(card);
        else
            Conversation?.AddNotice(card);
        Chat.ScrollToEnd();
    }

    // The conversation was compacted (before a message, or "compact now"): the excerpts given with the messages that
    // were summarized or dropped are no longer in the model's context, the transcript gets its divider, and the summary
    // is saved with the chat. (The library resets the tool groups and has the model re-read the conversation.)
    private async void OnConversationCompacted(object sender, ChatCompactedEventArgs e)
    {
        // Only the conversation shown (a late event of one replaced would save into the current chat).
        ChatConversation conversation = Conversation;
        if (conversation == null || sender != conversation)
            return;
        // An async void handler: nothing may be thrown out of it.
        try
        {
            UiStallWatchdog.Mark(string.Format("Compacted at message {0}, summarized {1}", e.ContextStart, e.Summarized));
            _parts.Documents.ResetDocumentContext();
            if (e.ContextStart < conversation.Messages.Count && conversation.Messages[e.ContextStart].Tag is UserMessageInfo info)
                info.DividerText = e.Summary != null ? "Earlier messages summarized · tap to read" : "Earlier messages dropped from the model's memory";
            // The store knows each message it saved or loaded, so it finds the last one the model no longer sees.
            if (CurrentChatId != null && !IsPrivate)
                await SharedStore.SaveCompactionAsync(CurrentChatId.Value, conversation);
        }
        catch (Exception ex)
        {
            SetStatus("Could not save the chat: " + ex.Message);
        }
    }

    // The conversation's settings for the selected model: what the instructions and the tool groups in use take, and the
    // summary's size (the base gives a server its own summary options).
    protected override void ConfigureConversation(ChatConversation conversation, ChatModelOption option, LanguageModel model)
    {
        base.ConfigureConversation(conversation, option, model);
        conversation.OverheadTokens = option?.CanUseTools == true ? 900 + GroupTokens(Skills.Router.Active) : 50;
        conversation.SummaryMaxTokens = SummaryMaxTokens;
    }

    // The groups in use, for the context estimate before a send (LiteRtLmChatClient counts the real size): the camera
    // group's tools and instructions are ~1,100 tokens, the others ~150-500.
    private static int GroupTokens(IEnumerable<string> active) => active.Sum(name =>
        name == ChatCamera.GroupName ? 1100 : name == ChatDeviceActions.GroupName || name == Emgu.LiteRT.LM.Agents.Skills.GoalsSkill.GroupName ? 500
        : name.StartsWith("mcp_", StringComparison.Ordinal) ? 400 : name == ChatCamera.SoundGroupName ? 600 : 200);

    // ---------- The model ----------

    // The model on the device, with the watchdog told about its context management (the base makes a server's client).
    protected override IChatClient CreateChatClient(ChatModelOption option, LanguageModel model)
    {
        if (option?.Remote != null)
            return base.CreateChatClient(option, model);
        var client = new LiteRtLmChatClient(model) { EnableContextManagement = true };
        client.ContextChanged += info => UiStallWatchdog.Mark("Context: " + info);
        return client;
    }

    // ---------- Sending ----------

    // Given to the model before a message: image references for the tools, then document excerpts; null for none.
    private static string JoinContext(string imageReferences, string document)
    {
        string context = (imageReferences ?? string.Empty) + (document ?? string.Empty);
        return context.Length > 0 ? context : null;
    }

    // A message: the features' additions (the document's excerpts as the message's context, and maybe a picture or page),
    // in task mode planned and run step by step; the reply streamed, sent again when a tool group's stub asks (or a
    // server rejected the reasoning option); then the memories it drew on, and the exchange saved.
    protected override async Task SendCoreAsync(ChatSendRequest request, CancellationToken cancellationToken)
    {
        _parts.Camera.ClearCameraTurn();
        ChatConversation conversation = Conversation;
        if (conversation == null || !await EnsureRemoteAsync(cancellationToken))
            return;
        string prompt = request.Text ?? string.Empty;
        UiStallWatchdog.Mark(string.Format("Send: {0} chars, {1} attachment(s), model {2}, think {3}", prompt.Length, request.Attachments.Count,
            SelectedModel?.DisplayName, Chat.ThinkingEnabled));
        bool canUseTools = SelectedModel?.CanUseTools == true;
        Chat.SetStatus("Generating...");
        try
        {
            // The model is given references to the attached images for the camera tools, before the features' additions.
            int attachedImages = request.Attachments.Count(a => a.MediaType != null && a.MediaType.StartsWith("image/", StringComparison.Ordinal));
            // Only to count or locate (or for a model that can't see images): offered for "what is this?", the COCO detector took a bowl of kimchi for a bowl.
            string imageReferences = canUseTools && attachedImages > 0 && Emgu.LiteRT.Models.CV.Maui.LiveCamera.Supported
                && Emgu.LiteRT.LM.Agents.Vision.VisualAgentTools.OfferImageReferences(SelectedModel?.AcceptsImages == true, prompt)
                ? "Attached image references for analyze_visual_image: " + string.Join(", ", Enumerable.Range(1, attachedImages).Select(i => "image-" + i)) + "\n"
                : null;
            // The features' additions: the document's excerpts (and maybe a picture or page) most related to the message.
            ChatSendRequest prepared = await PrepareRequestAsync(
                new ChatSendRequest(prompt, request.Attachments, JoinContext(imageReferences, request.Context)) { IsVoiceMessage = request.IsVoiceMessage },
                cancellationToken);
            List<DataContent> attachments = prepared.Attachments.ToList();
            var info = new UserMessageInfo();

            ChatOptions options = await ComposeOptionsAsync(request);
            _sendingUserItem = null;
            _pendingUserInfo = info;
            _pendingDocumentStep = PendingStepLines.FirstOrDefault();

            // A feature's client for this message (task mode's, with the Plan chip on), or none.
            IChatClient client = CreateMessageClient(prepared);
            ChatMessageItem reply = null;
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    reply = reply == null
                        ? await conversation.SendAsync(prompt, attachments, options, prepared.Context, cancellationToken, client)
                        : await conversation.RegenerateAsync(reply, options, cancellationToken, client);
                }
                catch (Exception ex) when (attempt == 0 && !(ex is OperationCanceledException) && ShouldResend(ex, options))
                {
                    // The server doesn't take reasoning_effort: send it again without (ShouldResend took it out).
                    UiStallWatchdog.Mark("Request refused, sending it again: " + ex.Message);
                    reply = conversation.Messages.LastOrDefault(m => m.Role == ChatMessageRole.Assistant);
                    continue;
                }
                if (attempt < 2 && reply.State == ChatMessageState.Done && Skills.TakeRerun() && !cancellationToken.IsCancellationRequested)
                {
                    // A stub ended the request (rerunAfterStub): the message again, now with its group - without the
                    // stub's turn, which the model handled worse.
                    UiStallWatchdog.Mark("Sending the message again with the tool group: " + string.Join(", ", Skills.Router.Active));
                    options = await ComposeOptionsAsync(request);
                    continue;
                }
                break;
            }

            bool interrupted = reply.State == ChatMessageState.Interrupted;
            if (interrupted)
                UiStallWatchdog.Mark("Reply interrupted");
            StreamingBubble bubble = reply.Tag as StreamingBubble;
            await ShowMemoriesUsedAsync(prompt, reply, bubble);
            UiStallWatchdog.Mark(string.Format("Reply done: {0} chars, {1} chars thinking", reply.Text.Length, reply.Thinking.Length));
            // The features' progress during the reply ("Step 2 of 3", "Waiting for you to confirm...") is on the page's
            // status line; the save's error, if any, replaces it.
            SetStatus(null);
            if (_sendingUserItem != null)
                await SaveExchangeAsync(_sendingUserItem, reply, bubble);
            Chat.SetStatus(null);
        }
        finally
        {
            _sendingUserItem = null;
            _pendingUserInfo = null;
            _pendingDocumentStep = null;
        }
    }

    // The message being sent, as the conversation holds it (for the save).
    private ChatMessageItem _sendingUserItem;

    protected override async Task OnBeforeStreamingAsync(ChatMessageItem message, CancellationToken cancellationToken)
    {
        _sendingUserItem = message;
        await base.OnBeforeStreamingAsync(message, cancellationToken);
        _sidePanel?.ReplyStarted();
    }

    // Under a finished reply: the memories it drew on (AgentTools.MemoriesUsed: by their words - the model doesn't say), as a line
    // that opens them, and saved with the chat as a step line. Not for memories deleted in the same turn ("forget that...").
    private async Task ShowMemoriesUsedAsync(string prompt, ChatMessageItem reply, StreamingBubble bubble)
    {
        IList<AgentMemory> given = _parts.Memory.Skill.LastGiven;
        if (bubble == null || given == null || given.Count == 0 || reply.State != ChatMessageState.Done || !reply.HasText)
            return;
        try
        {
            HashSet<string> kept = (await Memories.GetMemoriesAsync()).Select(m => m.Id).ToHashSet();
            List<AgentMemory> used = AgentTools.MemoriesUsed(given, prompt, reply.Text).Where(m => kept.Contains(m.Id)).ToList();
            if (used.Count == 0)
                return;
            bubble.MemoryStep = MemoryStepText(used);
            var line = StepLine(bubble.MemoryStep);
            line.Text = "\U0001F9E0 " + bubble.MemoryStep;
            SemanticProperties.SetHint(line, "Shows these memories, to delete one");
            line.OnTap(() => ShowMemoriesAsync(used.Select(m => m.Id).ToHashSet()));
            AddCard(bubble, line);
        }
        catch (Exception ex)
        {
            // Only a decoration: the reply stands without it.
            UiStallWatchdog.Mark("Memories used: " + ex.Message);
        }
    }

    // "Used a memory: The user is vegetarian." / "Used 2 memories: ... · ..."
    private static string MemoryStepText(IList<AgentMemory> used) =>
        (used.Count == 1 ? "Used a memory: " : "Used " + used.Count + " memories: ") + string.Join(" · ", used.Select(m => m.Text));

    // The memories a reply used, in a sheet, each with a button to delete it.
    private async Task ShowMemoriesAsync(HashSet<string> only)
    {
        if (IsPrivate) return;
        IList<AgentMemory> memories = (await Memories.GetMemoriesAsync()).Where(m => only.Contains(m.Id)).ToList();
        if (memories.Count == 0)
            return;
        var list = new VerticalStackLayout { Spacing = 2 };
        foreach (AgentMemory memory in memories)
        {
            string id = memory.Id;
            var row = new Grid
            {
                Padding = new Thickness(10, 7),
                ColumnSpacing = 6,
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
            };
            row.Add(new Label { Text = memory.Text, FontFamily = Theme.BodyFont, FontSize = 14, TextColor = Theme.PrimaryText, VerticalOptions = LayoutOptions.Center }, 0, 0);
            var delete = new Label
            {
                Text = Theme.GlyphClose,
                FontFamily = Theme.IconFont,
                FontSize = 18,
                TextColor = Theme.SecondaryText,
                Padding = new Thickness(6),
                VerticalOptions = LayoutOptions.Center
            };
            SemanticProperties.SetDescription(delete, "Delete this memory");
            delete.OnTap(async () =>
            {
                await Memories.DeleteMemoryAsync(id);
                list.Children.Remove(row);
            });
            row.Add(delete, 1, 0);
            list.Children.Add(row);
        }
        await ((IChatPageHost)this).ShowSheetAsync("Memories this reply used", list, "Close");
        RefreshSettings();
    }

    // ---------- Saved chats ----------

    // Save a completed exchange: the message (with its attachments), any tool steps, and the reply - with the page's
    // extras: the step lines, the pictures the reply drew and the documents it wrote, the chat's document. (The message's
    // language and the reply's thinking translation are the items' own, saved by the base store.)
    private async Task SaveExchangeAsync(ChatMessageItem userItem, ChatMessageItem reply, StreamingBubble bubble)
    {
        if (IsPrivate) return; // Write nothing to SQLite or attachments.
        UserMessageInfo info = userItem.Tag as UserMessageInfo ?? new UserMessageInfo();
        try
        {
            int id = CurrentChatId ?? await SharedStore.CreateChatAsync(ChatHistoryStore.TitleOf(userItem), SelectedModel?.Id);
            // The step lines: the document's (a card above the reply), then the tool calls, then the memories it used.
            List<string> steps = new List<string>();
            if (bubble?.DocumentStep != null)
                steps.Add(bubble.DocumentStep);
            steps.AddRange(reply.Steps.Select(step => step.Description));
            if (bubble?.MemoryStep != null)
                steps.Add(bubble.MemoryStep);
            // The pictures the reply drew and the documents it wrote are the reply's SavedFiles (kept with it, shown
            // again when the chat is reopened, not given to the model).
            ChatSavedExchange saved = await SharedStore.SaveExchangeAsync(id, userItem, reply, null, steps);
            info.MessageId = saved.MessageId;
            // The document the chat uses now (or none), restored when it is opened again.
            await SharedStore.SetChatDocumentAsync(id, _parts.Documents.DocumentReady?.IsCompletedSuccessfully == true ? _parts.Documents.DocumentId : null);
            SetCurrentChat(id);
            // (A voice message's words written down later are kept by the base page, which watches them.)
        }
        catch (Exception ex)
        {
            SetStatus("Could not save the chat: " + ex.Message);
        }
    }

    // Open a saved chat: switch to its model, show its messages with the page's data and cards, and give the model
    // the conversation so far (the chat's document comes back through DocumentsFeature.OnChatOpened).
    public override async Task OpenChatAsync(int chatId)
    {
        if (IsWorking)
            return;
        if (IsPrivate && !await SetPrivateAsync(false))
            return;
        ChatRecord chat = await SharedStore.GetChatAsync(chatId);
        if (chat == null || IsWorking)
            return;
        UiStallWatchdog.Mark("Open saved chat " + chatId);
        SetBusy(true);
        try
        {
            PrepareForChat(new ChatHistoryEntry(chat.Id, chat.Title, chat.Model, chat.Updated));
            ChatConversation conversation = Conversation;
            if (conversation == null)
                return;
            // The messages, with each reply's step lines (ChatHistoryStore reads them back, and the model sees those
            // after the last compaction and the summary of the ones before); the page's data and cards with them.
            ChatHistory history = await SharedStore.LoadAsync(chatId);
            if (history == null)
                return;
            // (A message's language and a reply's thinking translation come back on the items; the library's
            // TranslationFeature offers the translate rows again from OnChatOpened.)
            foreach (ChatMessageItem item in history.Messages)
            {
                ChatMessageRecord record = history.RecordOf(item);
                if (item.Role == ChatMessageRole.User)
                {
                    var info = new UserMessageInfo { MessageId = record.Id };
                    if (chat.Summary == null)
                        info.DividerText = "Earlier messages dropped from the model's memory";
                    item.Tag = info;
                    continue;
                }
                BubbleFor(item);
                // The documents the reply wrote and the pictures it drew: cards above it, not given to the model.
                RestoreSavedFiles(item);
            }
            SetStatus($"Opening conversation: {history.Messages.Count} messages...");
            await Task.Yield();
            history.Load(conversation);
            SetCurrentChat(chatId);
            UiStallWatchdog.Mark($"Opened saved chat: {history.Messages.Count} messages");
        }
        finally
        {
            SetBusy(false);
            SetStatus(null);
        }
        OnChatOpened(chatId);
    }

    // A new chat: the page's data for the reply being written, the pictures drawn and the documents written go (the
    // features reset themselves: the camera closes, the monitors and the document go).
    public override void StartNewChat()
    {
        if (IsWorking)
        {
            SetStatus("Hang on - still answering.");
            return;
        }
        _sessionVersion++;
        base.StartNewChat();
    }

    // ---------- Private chats ----------

    // Starting or ending a private chat: what the indexes and the search model hold is finished or released first, and
    // nothing of the session is kept (the document, the pictures, the prompt caches).
    protected override async Task<bool> OnPrivateModeChangingAsync(bool isPrivate)
    {
        _sessionVersion++;
        // Cancel every producer before awaiting the shared embedding load.
        Task<bool> documentReady = _parts.Documents.DocumentReady;
        _parts.Documents.RemoveDocument();
        Task videoGone = _parts.Videos.RemoveVideoAsync();
        _parts.PastChats.CancelIndexing();
        _parts.PhotoSearch.CancelIndexing();
        _parts.VideoSearch.CancelIndexing();
        await videoGone;
        await _parts.PastChats.StopIndexingAsync();
        await _parts.PhotoSearch.WaitForIndexingAsync();
        await _parts.VideoSearch.WaitForIndexingAsync();
        if (documentReady != null) { try { await documentReady; } catch (OperationCanceledException) { } }
        await _parts.Documents.FinishPrivateDocumentsAsync();
        Chat.ReplySpeaker?.Stop();
        ClearPrivateSessionContent();
        // Drop generated-image prompt/caption caches as well as transcript references.
        if (IsPrivate)
        {
            await Embedder.ReleaseWithGateAsync();
            await _parts.Images.ResetModelAsync();
        }
        if (isPrivate) _privateDiagnostics ??= UiStallWatchdog.SuppressPrivateDetails();
        else { _privateDiagnostics?.Dispose(); _privateDiagnostics = null; }
        return true;
    }

    private void ClearPrivateSessionContent()
    {
        _parts.Documents.RemoveDocument();
        Chat.PendingAttachments.Clear();
        _parts.Images.ClearPromptCache();
        _parts.Documents.ForgetFinishedPrivateDocuments();
    }
}
