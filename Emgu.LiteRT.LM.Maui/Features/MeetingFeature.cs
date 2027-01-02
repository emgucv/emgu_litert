// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System.Diagnostics;
using System.Text;
using Emgu.LiteRT.LM.Agents;
using Emgu.LiteRT.LM.Chat;
using Microsoft.Extensions.AI;
using Microsoft.Maui.Controls.Shapes;

namespace Emgu.LiteRT.LM.Maui.Features;

/// <summary>
/// Meeting notes (record_meeting, <see cref="AgentTools.RecordMeeting"/>): the tool call lasts as long as the recording. The
/// microphone's samples (<see cref="MicrophoneSoundSource"/>, through <see cref="MicrophoneGate"/>, so other listeners pause)
/// are cut into 30-50 s pieces at quiet moments (<see cref="MeetingAudioChunker"/>), and each piece is written down by the
/// platform's speech recognizer (<see cref="SpeechRecognizer"/>: on the device where it can be) while the recording goes on,
/// so the card shows the transcript as it grows - or by a model on the device when it is the speech engine (<see cref="OmniSpeech"/>,
/// Parakeet or Qwen3-ASR: 15-28 s pieces, each shown as it is written down, the model kept loaded until the meeting is). Stop (the card, or <see cref="Stop"/> from elsewhere - e.g. an app's
/// notification, with a foreground service it keeps running through <see cref="SyncBackgroundService"/>) writes down the
/// rest, then the model writes the notes in requests of its own (<see cref="MeetingNotes"/>: section summaries first when
/// the transcript is longer than the window), shown in the card; the notes and the transcript go to
/// <see cref="WrittenDocumentsFeature"/> as a Word document, the transcript to <see cref="TranscriptAttacher"/> (an app
/// attaches it to the chat as its document, so later questions get the passages they need), and the notes back to the
/// model. The tool comes with <see cref="WrittenDocumentsFeature"/>'s group, which must be on the page too. Android,
/// iOS and Mac Catalyst (<see cref="CanRecord"/>). With <see cref="Voiceprint"/> the speakers are labelled: pieces also end
/// at pauses once 2 s long (people take turns at pauses), each written-down piece gets its voice's fingerprint, and after
/// Stop they are grouped by voice (<see cref="MeetingTranscript.LabelSpeakers"/>) - "Speaker 1", "Speaker 2"... in the
/// transcript, the notes' prompts and the document. What writes the pieces down is Settings > "Meeting transcripts"
/// (<see cref="MeetingTranscription"/>): automatically the chat's model where it takes audio on a desktop (Gemma 4: fewer
/// mistakes than the recognizers, and 5x real time on an M1) and the recognizer on a phone (Gemma 4 E2B took 0.3x real
/// time on a Pixel Fold); the model where there is no recognizer; or the recognizer while recording and the model over
/// every piece after Stop. For the model the pieces are 15-28 s (its audio clips are at most 30 s), each written down
/// in a request of its own. When more than a minute of pieces waits (<see cref="MeetingTranscription.PiecesToSkip"/>: the
/// recognizer runs at ~0.9x real time on a Pixel Fold), the live transcript skips ahead to the latest piece; the skipped
/// ones wait in temporary WAV files and are written down after Stop, by the recognizer or, when the model writes the
/// meeting down, the model, and go back into the transcript in their place. What comes after Stop - the last and skipped
/// pieces, the notes and the reply - goes on with the app in the background (<see cref="BackgroundWork"/>: on Android a
/// foreground service with its progress, a Stop button that stops the reply, and a notification when it's done). With Settings > "Keep meeting recordings" (on by default) the recording itself is written to a
/// temporary WAV as it goes (paused stretches left out), encoded to AAC (.m4a, <see cref="AudioEncoder"/>; the WAV where
/// that isn't supported) at Stop and kept with the reply (<see cref="ChatMessageItem.SavedFiles"/>, kind
/// <see cref="RecordingKind"/>, never given to the model): the card plays it (<see cref="AudioClipPlayer"/>), saves it
/// (<see cref="RecordingSaver"/>) and shares it, also when the chat is reopened.
/// </summary>
public sealed class MeetingFeature : ChatFeature
{
    /// <summary>The instructions that go with record_meeting.</summary>
    public const string Instructions = ChatWrittenDocuments.MeetingInstructions;

    private static readonly TimeSpan MeetingLimit = TimeSpan.FromHours(3);

    private MeetingSession _meeting;

    /// <inheritdoc/>
    public override string Name => "meetings";

    /// <inheritdoc/>
    public override string Title => "Meeting notes";

    /// <summary>Always on (nothing to switch).</summary>
    public override bool PersistEnabled => false;

    /// <summary>The meeting being recorded: its title ("" without one), or null.</summary>
    public string ActiveTitle => _meeting?.Title;

    /// <summary>Called when a recording starts and when it ends: an app keeps a foreground service running meanwhile (Android); or null.</summary>
    public Func<Task> SyncBackgroundService { get; set; }

    /// <summary>Given the transcript (as a text file's bytes and name) when the notes are done: an app attaches it to the chat as its document; or null.</summary>
    public Action<byte[], string> TranscriptAttacher { get; set; }

    /// <summary>
    /// The fingerprint of a piece's voice (16 kHz mono samples to a length-1 vector, or null for too little speech), for
    /// labelling speakers - e.g. Emgu.LiteRT.Models' SpeakerVoiceprints, prepared on its first call; or null for no labels.
    /// Called off the UI thread, one piece at a time.
    /// </summary>
    public Func<float[], CancellationToken, Task<float[]>> Voiceprint { get; set; }

    /// <summary>The kind of a reply's saved file that is a meeting's recording.</summary>
    public const string RecordingKind = "meeting_recording";

    /// <summary>The settings key of "Keep meeting recordings" (on by default).</summary>
    public const string KeepRecordingKey = "meeting_keep_recording";

    /// <summary>
    /// Saves a recording where the user chooses (a Save As dialog, e.g. CommunityToolkit.Maui's FileSaver): given the file's
    /// bytes and name, returns what to tell the user, or null when they cancelled. Without it the card has only Share.
    /// </summary>
    public Func<byte[], string, Task<string>> RecordingSaver { get; set; }

    private bool KeepRecording => Host?.Settings.Get(KeepRecordingKey, true) ?? true;

    /// <summary>The shortest piece that ends at a pause when speakers are labelled, in seconds.</summary>
    public const double TurnSeconds = 2;

    /// <summary>End the recording (the notes are then written, unless the chat is closing).</summary>
    /// <param name="reason">Why, for the log ("the user pressed Stop in the notification")</param>
    public void Stop(string reason) => _meeting?.Ended.TrySetResult(reason);

    /// <inheritdoc/>
    public override void RegisterServices(ChatFeatureServices services) => services.Add(this);

    /// <inheritdoc/>
    public override void OnDetached()
    {
        Stop("the chat was closed");
        EndBackgroundWork(null);
        base.OnDetached();
    }

    private sealed class MeetingSession
    {
        public string Title = "";
        public DateTime Started;
        public MeetingAudioChunker Chunker = new MeetingAudioChunker(16000, 30, 50);
        public Func<float[], CancellationToken, Task<float[]>> Voiceprint;
        public string VoiceprintProblem;
        public MeetingTranscriber Transcriber;
        // The speech model on the device that writes the pieces down (Parakeet, Qwen3-ASR), or null.
        public OmniSpeech SpeechModel;
        // The recording itself, as it goes (null when not kept, or after it failed).
        public WavFileWriter Recording;
        // Temporary WAV files: RecognizerThenModel's written-down pieces, kept for the model after Stop, and the pieces set
        // aside while the live transcript was too far behind, written down after Stop (created when first needed).
        public string PieceFolder;
        public readonly List<(TimeSpan Start, string Path)> KeptPieces = new();
        public readonly List<(TimeSpan Start, string Path)> Skipped = new();
        public TimeSpan SkippedTime;
        public readonly MeetingTranscript Transcript = new MeetingTranscript();
        public readonly TaskCompletionSource<string> Ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly Queue<MeetingAudioChunk> Pending = new();
        public readonly SemaphoreSlim PendingSignal = new(0);
        public volatile bool Paused, Stopping;
        public int Failures;
        public Label Time, Status, Preview;
        // The reply the meeting's tool call ended in (once it is done), its heading and length: for notes written again.
        public ChatMessageItem Reply;
        public string Heading;
        public TimeSpan Duration;
        public Button Pause, Stop;
        public VerticalStackLayout Content;
    }

    /// <summary>
    /// Whether a meeting can be recorded now: a microphone source on this platform (Android, iOS, Mac Catalyst, Windows) and either
    /// the speech recognizer or a chat model that takes audio.
    /// </summary>
    public bool CanRecord =>
#if ANDROID || IOS || MACCATALYST || WINDOWS
        Transcriber != null;
#else
        false;
#endif

    /// <summary>What writes the pieces down now (the setting, what this device has, the chat's model), or null if nothing can.</summary>
    public MeetingTranscriber? Transcriber => MeetingTranscription.Choose(Choice, SpeechRecognizer.CurrentEngine != null, ModelHearsAudio, IsDesktop);

    // The user's choice in the settings (null: automatic).
    private MeetingTranscriber? Choice => MeetingTranscription.FromSetting(Host?.Settings.Get(MeetingTranscription.SettingKey, string.Empty));

    private bool ModelHearsAudio => Host?.Model?.AcceptsAudio == true;

    private static bool IsDesktop =>
#if MACCATALYST || WINDOWS
        true;
#else
        false;
#endif

    private readonly List<(MeetingTranscriber? Value, ToggleChip Chip)> _transcriberChips = new();
    private Label _transcriberNote;
    private bool _updatingChips;

    /// <inheritdoc/>
    public override string SettingsGroup => Emgu.LiteRT.LM.Chat.SettingsGroups.CameraAndMeetings;

    /// <summary>Settings > "Meeting transcripts": automatic, the speech recognizer, the chat's model, or both (where meetings can be recorded).</summary>
    /// <returns>The "Meeting transcripts" section; null on a platform where meetings can't be recorded</returns>
    public override View BuildSettingsSection()
    {
#if ANDROID || IOS || MACCATALYST || WINDOWS
        var chips = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        _transcriberChips.Clear();
        foreach ((MeetingTranscriber? value, string text) in new (MeetingTranscriber?, string)[]
        {
            (null, "Automatic"), (MeetingTranscriber.Recognizer, "Speech recognizer"), (MeetingTranscriber.Model, "Chat model"),
            (MeetingTranscriber.RecognizerThenModel, "Recognizer, then chat model")
        })
        {
            var chip = new ToggleChip(text) { Margin = new Thickness(0, 0, 6, 6), IsToggled = value == Choice };
            MeetingTranscriber? captured = value;
            chip.Toggled += (_, e) => OnTranscriberChipToggled(captured, e.Value);
            _transcriberChips.Add((value, chip));
            chips.Children.Add(chip);
        }
        _transcriberNote = ChatPage.Note(string.Empty);
        UpdateTranscriberNote();
        View keep = ChatPage.SwitchRow("Keep meeting recordings",
            "The recording is kept with the meeting's notes in the chat (about 14 MB an hour), to play, save or share.",
            KeepRecording, on => Host.Settings.Set(KeepRecordingKey, on));
        return new VerticalStackLayout { Spacing = 6, Children = { ChatPage.SectionTitle("Meeting transcripts"), chips, _transcriberNote, keep } };
#else
        return null;
#endif
    }

    /// <inheritdoc/>
    public override void OnModelChanged(ChatModelOption model) => MainThread.BeginInvokeOnMainThread(UpdateTranscriberNote);

    // The chips act as one choice: tapping the chosen one keeps it.
    private void OnTranscriberChipToggled(MeetingTranscriber? value, bool on)
    {
        if (_updatingChips) return;
        if (on) Host.Settings.Set(MeetingTranscription.SettingKey, MeetingTranscription.ToSetting(value));
        _updatingChips = true;
        foreach (var (chipValue, chip) in _transcriberChips) chip.IsToggled = chipValue == Choice;
        _updatingChips = false;
        UpdateTranscriberNote();
    }

    // What the choice means here, now: the model's name, and what is used instead when this device can't.
    private void UpdateTranscriberNote()
    {
        if (_transcriberNote == null) return;
        string model = Host?.Model?.DisplayName ?? "the chat model";
        MeetingTranscriber? used = Transcriber;
        string now = used == MeetingTranscriber.Model ? model + " writes down what is said as it records - more accurate than the speech recognizer, but slow on a phone (Gemma 4 E2B took 3 s per second of speech on a Pixel Fold) and the chat waits meanwhile."
            : used == MeetingTranscriber.RecognizerThenModel ? "The speech recognizer writes it down as it records, then " + model + " again after Stop for a better transcript (on a phone that takes about 3 s per second of speech)."
            : used == MeetingTranscriber.Recognizer ? (SpeechRecognizer.CurrentModel is OmniSpeech speech ? speech.Name + " writes down what is said on the device as it records (Settings > Speech recognition)."
                : "The device's speech recognizer writes down what is said as it records.")
            : "Meetings can't be written down here: there is no speech recognizer and the chat model doesn't take audio.";
        if (used != null)
            now += " When it falls more than a minute behind, it skips ahead to what is being said and writes down what it skipped after Stop"
                + (used == MeetingTranscriber.Recognizer ? "." : " with " + model + ".");
        if (used != null && Choice != null && used != Choice)
            now += ModelHearsAudio ? " (No speech recognizer here.)" : " (" + model + " doesn't take audio.)";
        _transcriberNote.Text = now;
    }

    /// <summary>The record_meeting tool, where a meeting can be recorded and not in a hands-free chat (the microphone is the chat's then).</summary>
    /// <param name="handsFree">Whether the chat is hands-free</param>
    /// <returns>The record_meeting tool alone; empty when a meeting can't be recorded or the chat is hands-free</returns>
    public IEnumerable<AITool> Tools(bool handsFree) =>
        CanRecord && !handsFree ? new[] { AgentTools.RecordMeeting(RecordMeetingAsync) } : Array.Empty<AITool>();

    private Task SyncBackgroundServiceAsync() => SyncBackgroundService?.Invoke() ?? Task.CompletedTask;

    private async Task<string> RecordMeetingAsync(string title, CancellationToken token)
    {
#if ANDROID || IOS || MACCATALYST || WINDOWS
        MeetingTranscriber? transcriber = Transcriber;
        if (transcriber == null)
            return "Writing down speech needs a speech recognizer (Android 13 or later, an iPhone, iPad or a Mac, or Parakeet or Qwen3-ASR in Settings > Speech recognition for the languages they know) or a chat model that hears audio (Gemma 4). Tell the user.";
        if (_meeting != null)
            return "A meeting is already being recorded. Tell the user.";
        var session = new MeetingSession { Title = title ?? "", Started = DateTime.Now, Voiceprint = Voiceprint, Transcriber = transcriber.Value };
        // The model takes clips of at most 30 s; after Stop it writes down the same pieces again. A speech model on the
        // device (Parakeet, Qwen3-ASR) takes the same shorter pieces: it keeps up on a phone, so the text comes sooner.
        OmniSpeech speechModel = session.Transcriber != MeetingTranscriber.Model ? SpeechRecognizer.CurrentModel : null;
        session.SpeechModel = speechModel;
        bool modelPieces = session.Transcriber != MeetingTranscriber.Recognizer || speechModel != null;
        session.Chunker = new MeetingAudioChunker(16000, modelPieces ? MeetingTranscription.ModelMinSeconds : 30,
            modelPieces ? MeetingTranscription.ModelMaxSeconds : 50, session.Voiceprint != null ? TurnSeconds : 0);
        session.PieceFolder = System.IO.Path.Combine(FileSystem.CacheDirectory, "meeting-pieces", Guid.NewGuid().ToString("N"));
        await MainThread.InvokeOnMainThreadAsync(() => AddMeetingCard(session));

        if (KeepRecording)
        {
            try
            {
                string folder = System.IO.Path.Combine(FileSystem.CacheDirectory, "meeting-recordings");
                Directory.CreateDirectory(folder);
                session.Recording = new WavFileWriter(System.IO.Path.Combine(folder, Guid.NewGuid().ToString("N") + ".wav"));
            }
            catch (Exception ex) { Debug.WriteLine("The meeting's recording couldn't be started: " + ex.Message); }
        }
        var source = new MicrophoneSoundSource();
        // A call took the microphone (iOS, Mac): no samples meanwhile, so the gap isn't in the recording or its time.
        source.Interrupted += () => MainThread.BeginInvokeOnMainThread(() =>
            session.Status.Text = "Paused: something else is using the microphone. It goes on by itself afterwards.");
        source.Resumed += () => MainThread.BeginInvokeOnMainThread(() => session.Status.Text = "Recording again.");
        source.Samples += samples =>
        {
            if (session.Paused || session.Stopping) return;
            IList<MeetingAudioChunk> chunks;
            lock (session.Chunker)
            {
                chunks = session.Chunker.Add(samples);
                try { session.Recording?.Write(samples); }
                catch (Exception ex)
                {
                    Debug.WriteLine("Writing the meeting's recording failed: " + ex.Message);
                    session.Recording.Close();
                    session.Recording = null;
                }
            }
            foreach (MeetingAudioChunk chunk in chunks) QueueMeetingChunk(session, chunk);
        };
        await MicrophoneGate.EnterAsync();
        bool started;
        try { started = await MainThread.InvokeOnMainThreadAsync(source.StartAsync); }
        catch (Exception ex)
        {
            MicrophoneGate.Exit();
            await MainThread.InvokeOnMainThreadAsync(() => EndMeetingCard(session, "Couldn't record: " + ex.Message));
            return "Couldn't record: " + ex.Message + ". Tell the user.";
        }
        if (!started)
        {
            MicrophoneGate.Exit();
            await MainThread.InvokeOnMainThreadAsync(() => EndMeetingCard(session, "Microphone access was denied."));
            return "Microphone access was denied, so nothing could be recorded. Tell the user they can allow it in the system settings.";
        }
        _meeting = session;
        // The speech model stays loaded until the meeting is written down.
        if (speechModel != null) speechModel.KeepLoaded = true;
#if IOS
        // Without the audio background mode (UIBackgroundModes in Info.plist), iOS stops the microphone when the screen locks.
        if (!MicrophoneSoundSource.CanRecordInBackground)
            MainThread.BeginInvokeOnMainThread(() => DeviceDisplay.Current.KeepScreenOn = true);
#endif
        await SyncBackgroundServiceAsync();
        Task transcribing = TranscribeMeetingAsync(session);

        string ending;
        using (token.Register(() => session.Ended.TrySetResult("the reply was stopped")))
            ending = await WatchMeetingAsync(session);

        // Stop recording and write down the rest (also when the reply was stopped: the transcript is still saved).
        session.Stopping = true;
        try { await source.StopAsync(); } catch (Exception ex) { Debug.WriteLine("Stopping the microphone failed: " + ex.Message); }
        MicrophoneGate.Exit();
        MeetingAudioChunk last;
        TimeSpan duration;
        lock (session.Chunker)
        {
            last = session.Chunker.Flush();
            duration = session.Chunker.Recorded;
            session.Recording?.Close();
        }
        if (last != null) QueueMeetingChunk(session, last);
        session.PendingSignal.Release();
        // What comes after Stop takes minutes on a phone (the last and skipped pieces, the notes, then the reply): it goes on
        // with the app in the background (BackgroundWork: on Android a foreground service with a notification and a Stop
        // button, begun while the microphone's still runs). Its Stop stops the reply, which leaves out what isn't done yet;
        // the work ends with the reply (OnReplyCompleted), which is when the chat is saved.
        string heading = string.IsNullOrWhiteSpace(session.Title) ? "Meeting notes " + session.Started.ToString("yyyy-MM-dd HH.mm") : session.Title;
        EndBackgroundWork(null);
        _work = await BackgroundWork.BeginAsync("Writing the meeting notes", "Writing down the last part…",
            () => MainThread.BeginInvokeOnMainThread(() => Host?.StopReply()));
        // "the meeting", or its title.
        string named = string.IsNullOrWhiteSpace(session.Title) ? "the meeting" : "“" + session.Title.Trim() + "”";
        _workDone = "The transcript of " + named + " was saved.";
        _finishing = session;
        session.Heading = heading;
        _meeting = null;
        _ = SyncBackgroundServiceAsync();
#if IOS
        if (!MicrophoneSoundSource.CanRecordInBackground)
            MainThread.BeginInvokeOnMainThread(() => DeviceDisplay.Current.KeepScreenOn = false);
#endif
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            session.Pause.IsVisible = false;
            session.Stop.IsVisible = false;
            session.Time.Text = MeetingNotes.FormatTime(duration);
            session.Status.Text = "Writing down the last part…";
        });
        Host.SetStatus("Writing down the last part of the meeting...");
        await transcribing;
        TimeSpan unwritten;
        try
        {
            unwritten = await WriteDownSkippedAsync(session, token);
            if (session.Transcriber == MeetingTranscriber.RecognizerThenModel)
                await RewriteWithModelAsync(session, token);
        }
        finally
        {
            try { if (Directory.Exists(session.PieceFolder)) Directory.Delete(session.PieceFolder, true); } catch (Exception) { }
            if (speechModel != null) speechModel.KeepLoaded = false;
        }
        _work?.Update("Saving the recording…");
        await KeepRecordingAsync(session);

        session.Duration = duration;
        int words = session.Transcript.WordCount;
        int speakers = session.Voiceprint != null ? session.Transcript.LabelSpeakers() : 0;
        if (session.Transcript.IsEmpty)
        {
            await MainThread.InvokeOnMainThreadAsync(() => EndMeetingCard(session, "Nothing was heard in " + MeetingNotes.FormatTime(duration) + "."));
            _workDone = "Nothing was heard in " + named + ".";
            return AgentTools.MeetingResultText(duration, 0, null, null,
                session.Failures > 0 ? "Speech recognition failed, so nothing was written down." : "No speech was heard.");
        }

        // The notes, by the model; if that fails or the reply was stopped, the transcript is still saved.
        string notes = null, problem = null;
        if (!token.IsCancellationRequested)
        {
            try
            {
                Host.SetStatus("Writing the meeting notes...");
                _work?.Update("Writing the notes…");
                int maxPrompt = Host.ContextWindow - MeetingNotes.NotesTokens - 300;
                var progress = new Progress<string>(text =>
                {
                    _work?.Update(text);
                    MainThread.BeginInvokeOnMainThread(() => session.Status.Text = text);
                });
                notes = await ModelStepAsync(session, "write the notes", () => MeetingNotes.WriteAsync(session.Transcript, session.Title, duration,
                    (prompt, maxTokens, cancel) => Host.AskModelOnceAsync(prompt, maxTokens, cancel), Host.TokenCounter, maxPrompt, progress, token), token);
            }
            // Stopped (LiteRT-LM's own cancellation comes as another exception): the transcript is saved, as said below.
            catch (Exception ex) when (ex is not OperationCanceledException && !token.IsCancellationRequested)
            {
                problem = "The notes couldn't be written (" + ex.Message + "); the transcript was saved.";
                Debug.WriteLine("Meeting notes failed: " + ex);
            }
            catch (Exception ex) when (ex is OperationCanceledException || token.IsCancellationRequested) { }
        }
        if (unwritten > TimeSpan.Zero)
            problem = (problem != null ? problem + " " : "") + MeetingNotes.FormatTime(unwritten)
                + " of the meeting, skipped while recording to keep up, wasn't written down.";

        GeneratedDocument document = DocumentWriter.Create(heading,
            MeetingNotes.DocumentMarkdown(heading, session.Started, duration, notes, session.Transcript), "word");
        // Saved with the reply, with a card (WrittenDocumentsFeature).
        await Host.Services.Get<WrittenDocumentsFeature>().SaveAsync(document, CancellationToken.None);
        string transcriptName = DocumentWriter.FileName(heading + " transcript", ".txt");
        string transcriptText = "Transcript of " + heading + ", " + session.Started.ToString("f") + "\n\n" + session.Transcript.Text();
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            session.Status.Text = MeetingNotes.FormatTime(duration) + " · " + words + " words written down"
                + (speakers > 1 ? " · " + speakers + " speakers" : "")
                + (session.VoiceprintProblem != null ? "\nSpeakers weren't told apart: " + session.VoiceprintProblem
                    : session.Transcript.SpeakersUnclear ? "\nSpeakers couldn't be told apart: the recording was too quiet or too noisy." : "")
                + (problem != null ? "\n" + problem : notes == null ? "\nThe transcript was saved." : "");
            session.Preview.IsVisible = false;
            if (notes != null) ShowNotes(session, notes);
            else session.Content.Children.Add(WriteNotesAgainLink(session));
            // Questions about the meeting later get the transcript's passages they need, as for an attached document.
            TranscriptAttacher?.Invoke(Encoding.UTF8.GetBytes(transcriptText), transcriptName);
            Host.SetStatus("Generating...");
        });
        if (notes != null) _workDone = "The notes of " + named + " are ready.";
        // The reply is the model's too: it starts with the app in front where the model needs it.
        try { await WhenInFrontAsync(session, "write the reply", token); }
        catch (OperationCanceledException) { }
        _work?.Update("Writing the reply…");
        return AgentTools.MeetingResultText(duration, words, notes, document.FileName, problem);
#else
        await Task.CompletedTask;
        return "Recording meetings isn't available on this device. Tell the user.";
#endif
    }

    // The work after Stop going on in the background, until the reply is done; what to tell the user then.
    private BackgroundWork _work;
    private string _workDone;

    private void EndBackgroundWork(string done)
    {
        BackgroundWork work = _work;
        _work = null;
        if (done != null) work?.Finish(done);
        else work?.Dispose();
    }

    /// <inheritdoc/>
    public override void OnReplyCompleted(ChatExchangeEventArgs e)
    {
        // The meeting's reply, for notes written again later ("Write the notes again").
        MeetingSession finishing = _finishing;
        _finishing = null;
        if (finishing != null) finishing.Reply = e.Reply;
        EndBackgroundWork(_workDone);
    }

    // The meeting whose reply is being written after Stop.
    private MeetingSession _finishing;

    private static void ShowNotes(MeetingSession session, string notes)
    {
        var view = new ReplyView { Text = notes, FontSize = 14, Margin = new Thickness(0, 6, 0, 0) };
        ChatResources.SetThemeColor(view, ReplyView.TextColorProperty, "ChatPrimaryText");
        session.Content.Children.Add(view);
    }

    // When the notes weren't written (they failed or the reply was stopped): writes them from the transcript, shows them in
    // the card and keeps them as a Word document with the meeting's reply, saved at once. On the card shown when the
    // meeting ended (a reopened chat has its documents and recording, not this card).
    private View WriteNotesAgainLink(MeetingSession session)
    {
        Label link = null;
        bool writing = false;
        link = ChatPage.Link("Write the notes again", async () =>
        {
            if (writing) return;
            if (Host.IsBusy) { session.Status.Text = "Wait for the reply to finish, then write the notes again."; return; }
            writing = true;
            link.IsVisible = false;
            session.Status.Text = "Writing the notes…";
            try
            {
                int maxPrompt = Host.ContextWindow - MeetingNotes.NotesTokens - 300;
                var progress = new Progress<string>(text => MainThread.BeginInvokeOnMainThread(() => session.Status.Text = text));
                string notes = await ModelStepAsync(session, "write the notes", () => MeetingNotes.WriteAsync(session.Transcript, session.Title,
                    session.Duration, (prompt, maxTokens, cancel) => Host.AskModelOnceAsync(prompt, maxTokens, cancel), Host.TokenCounter, maxPrompt, progress,
                    CancellationToken.None), CancellationToken.None);
                ShowNotes(session, notes);
                session.Status.Text = MeetingNotes.FormatTime(session.Duration) + " · " + session.Transcript.WordCount + " words written down · the notes were written again.";
                GeneratedDocument document = DocumentWriter.Create(session.Heading,
                    MeetingNotes.DocumentMarkdown(session.Heading, session.Started, session.Duration, notes, session.Transcript), "word");
                if (session.Reply != null)
                    await Host.Services.Get<WrittenDocumentsFeature>().SaveToReplyAsync(document, session.Reply);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("Writing the meeting notes again failed: " + ex);
                session.Status.Text = "The notes couldn't be written (" + ex.Message + ").";
                link.IsVisible = true;
            }
            finally { writing = false; }
        });
        link.Margin = new Thickness(0, 6, 0, 0);
        return link;
    }

    // iOS refuses GPU (Metal) work from an app in the background, and the model runs there: its steps wait for the app to be
    // in front, and one that failed while the app was away runs again when it's back. Elsewhere the model runs in the
    // background (Android with the work's foreground service, a Mac always).
    private static bool ModelNeedsFront =>
#if IOS
        true;
#else
        false;
#endif

    private readonly object _frontLock = new();
    private volatile bool _away;
    private int _awayCount;
    private TaskCompletionSource<bool> _inFront = CompletedFront();

    private static TaskCompletionSource<bool> CompletedFront()
    {
        var front = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        front.SetResult(true);
        return front;
    }

    /// <inheritdoc/>
    public override void OnAppStopped()
    {
        lock (_frontLock)
        {
            if (_away) return;
            _away = true;
            _awayCount++;
            _inFront = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <inheritdoc/>
    public override void OnAppResumed()
    {
        lock (_frontLock)
        {
            _away = false;
            _inFront.TrySetResult(true);
        }
    }

    // Waits, where the model needs it, until the app is in front, saying so on the card and in the work's notification.
    private async Task WhenInFrontAsync(MeetingSession session, string toDo, CancellationToken token)
    {
        if (!ModelNeedsFront || !_away) return;
        string waiting = "Waiting for the app to be opened to " + toDo + "…";
        _work?.Update(waiting);
        MainThread.BeginInvokeOnMainThread(() => { if (session.Status != null) session.Status.Text = waiting; });
        Task front;
        lock (_frontLock) front = _inFront.Task;
        await front.WaitAsync(token);
    }

    // A step of the model's: with the app in front where the model needs it, and once more if it failed while the app was
    // away (iOS stopped its GPU work).
    private async Task<T> ModelStepAsync<T>(MeetingSession session, string toDo, Func<Task<T>> step, CancellationToken token)
    {
        await WhenInFrontAsync(session, toDo, token);
        int away = _awayCount;
        try { return await step(); }
        catch (Exception ex) when (ModelNeedsFront && ex is not OperationCanceledException && (_away || _awayCount != away))
        {
            Debug.WriteLine("A meeting step failed while the app was away, again when it's back: " + ex.Message);
            await WhenInFrontAsync(session, toDo, token);
            return await step();
        }
    }

    private static void QueueMeetingChunk(MeetingSession session, MeetingAudioChunk chunk)
    {
        lock (session.Pending) session.Pending.Enqueue(chunk);
        session.PendingSignal.Release();
    }

    // Writes down each piece as it comes, one at a time, until the recording has stopped and every piece is done.
    private async Task TranscribeMeetingAsync(MeetingSession session)
    {
        while (true)
        {
            await session.PendingSignal.WaitAsync();
            while (true)
            {
                MeetingAudioChunk chunk;
                var behind = new List<MeetingAudioChunk>();
                lock (session.Pending)
                {
                    if (session.Pending.Count == 0) break;
                    // Too far behind while recording: the oldest pieces wait on disk for after Stop, so what is written
                    // down live is what is being said now.
                    if (!session.Stopping)
                    {
                        int skip = MeetingTranscription.PiecesToSkip(session.Pending.Select(p => p.Duration.TotalSeconds).ToList());
                        for (int i = 0; i < skip; i++) behind.Add(session.Pending.Dequeue());
                    }
                    chunk = session.Pending.Dequeue();
                }
                foreach (MeetingAudioChunk piece in behind) SetAside(session, piece);
                if (chunk.IsSilent && session.SpeechModel == null) continue;
                // The model can't run while the app is away (iOS): the piece waits for after Stop, as a skipped one.
                if (ModelNeedsFront && _away && !session.Stopping && session.Transcriber == MeetingTranscriber.Model)
                {
                    SetAside(session, chunk);
                    ShowMeetingProgress(session);
                    continue;
                }
                string text = null;
                for (int attempt = 0; attempt < 2 && text == null; attempt++)
                {
                    try
                    {
                        byte[] wav = chunk.ToWav();
                        if (session.Transcriber == MeetingTranscriber.Model)
                            text = chunk.HasSpeech ? await ModelStepAsync(session, "write down the meeting", () => TranscribeWithModelAsync(wav, CancellationToken.None), CancellationToken.None) : string.Empty;
                        else
                        {
                            // A speech model on the device tells the text as it goes (every 5 s of the piece): shown under what is written down.
                            var partial = new Progress<string>(writing => ShowMeetingProgress(session, writing));
                            text = await SpeechRecognizer.TranscribeAsync(chunk.Samples, chunk.SampleRate, partial, null, CancellationToken.None);
                            if (session.Transcriber == MeetingTranscriber.RecognizerThenModel && chunk.HasSpeech)
                                KeepPiece(session, chunk, wav);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine("Writing down a meeting piece failed: " + ex.Message);
                        if (attempt == 0) await Task.Delay(3000);
                        else
                        {
                            session.Failures++;
                            string message = ex.Message;
                            MainThread.BeginInvokeOnMainThread(() => session.Status.Text = "Couldn't write down " + MeetingNotes.FormatTime(chunk.Start)
                                + "-" + MeetingNotes.FormatTime(chunk.Start + chunk.Duration) + ": " + message);
                        }
                    }
                }
                if (chunk.IsSilent) text = MeetingTranscription.KeepFromQuietPiece(text);
                session.Transcript.Add(chunk.Start, text, await VoiceprintOfAsync(session, chunk, text), chunk.VoicedSeconds);
                ShowMeetingProgress(session);
            }
            bool done;
            lock (session.Pending) done = session.Stopping && session.Pending.Count == 0;
            if (done) return;
        }
    }

    // The recording, encoded and kept with the reply, with a player in the card. A recording that can't be encoded is kept
    // as the WAV; one that fails altogether is dropped (the transcript is what matters). The temporary WAV goes either way.
    private async Task KeepRecordingAsync(MeetingSession session)
    {
        WavFileWriter recording = session.Recording;
        if (recording == null || recording.Duration < TimeSpan.FromSeconds(1)) { DeleteQuietly(recording?.Path); return; }
        MainThread.BeginInvokeOnMainThread(() => session.Status.Text = "Saving the recording…");
        string path = recording.Path, mediaType = "audio/wav";
        if (AudioEncoder.IsSupported)
        {
            string m4a = System.IO.Path.ChangeExtension(recording.Path, ".m4a");
            try
            {
                await AudioEncoder.ToM4aAsync(recording.Path, m4a);
                path = m4a;
                mediaType = "audio/mp4";
            }
            catch (Exception ex) { Debug.WriteLine("Encoding the meeting's recording failed: " + ex.Message); DeleteQuietly(m4a); }
        }
        byte[] bytes;
        try { bytes = await File.ReadAllBytesAsync(path); }
        catch (Exception ex) { Debug.WriteLine("Reading the meeting's recording failed: " + ex.Message); return; }
        finally { if (path != recording.Path) DeleteQuietly(recording.Path); }
        // The player's file is the one a reopened chat uses (named by the content): one copy in the cache, not two.
        string playable = RecordingCachePath(bytes, mediaType);
        try
        {
            if (File.Exists(playable)) DeleteQuietly(path);
            else File.Move(path, playable);
            path = playable;
        }
        catch (Exception ex) { Debug.WriteLine("Moving the meeting's recording failed: " + ex.Message); }
        string name = DocumentWriter.FileName((string.IsNullOrWhiteSpace(session.Title) ? "Meeting " + session.Started.ToString("yyyy-MM-dd HH.mm") : session.Title)
            + " recording", mediaType == "audio/mp4" ? ".m4a" : ".wav");
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            session.Content.Children.Add(RecordingView(path, bytes, name, mediaType, AudioFileLength.Of(bytes, mediaType) ?? recording.Duration));
            // Kept with the reply (shown again when the chat is reopened, never given to the model).
            Host.AddCardToReply(null, new ChatSavedFile(RecordingKind, mediaType, bytes));
        });
    }

    // Where a recording's player file is: the cache's meeting-recordings folder, named by the recording's content.
    private static string RecordingCachePath(byte[] bytes, string mediaType) =>
        System.IO.Path.Combine(FileSystem.CacheDirectory, "meeting-recordings",
            Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)) + (mediaType == "audio/wav" ? ".wav" : ".m4a"));

    private static void DeleteQuietly(string path)
    {
        try { if (path != null && File.Exists(path)) File.Delete(path); } catch (Exception) { }
    }

    /// <inheritdoc/>
    /// <returns>The recording's card, or a note when the recording couldn't be opened; null for a file of another kind</returns>
    public override View RestoreSavedFile(ChatSavedFile file)
    {
        if (file.Kind != RecordingKind) return null;
        // The player needs a file: the saved recording, written once to the cache by its content.
        string extension = file.MediaType == "audio/wav" ? ".wav" : ".m4a";
        string path = RecordingCachePath(file.Data, file.MediaType);
        try
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                File.WriteAllBytes(path, file.Data);
            }
        }
        catch (Exception ex) { return ChatPage.Note("The meeting's recording couldn't be opened: " + ex.Message); }
        var card = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
            Padding = new Thickness(14, 10), Margin = new Thickness(6, 2), MaximumWidthRequest = 520, HorizontalOptions = LayoutOptions.Start,
            Content = RecordingView(path, file.Data, "Meeting recording" + extension, file.MediaType, AudioFileLength.Of(file.Data, file.MediaType))
        };
        ChatResources.SetThemeColor(card, VisualElement.BackgroundColorProperty, "ChatSurface");
        ChatResources.SetThemeColor(card, Border.StrokeProperty, "ChatRowBorder");
        return card;
    }

    // The recording playing in the chat now (one at a time).
    private static Action _stopPlayingRecording;

    // A recording's player: Play/Pause, its progress and time, Save (with a saver) and Share.
    private View RecordingView(string path, byte[] bytes, string name, string mediaType, TimeSpan? length)
    {
        Color accent = ChatResources.FindColor("ChatAccent");
        var title = new Label { Text = "\U0001F50A  Meeting audio" +(length.HasValue ? " · " + MeetingNotes.FormatTime(length.Value) : "") + " · " + SizeText(bytes.Length) };
        ChatResources.ApplyStyle(title, "ChatListDetailStyle");
        var play = new Button { Text = "Play", FontSize = 14, BackgroundColor = Colors.Transparent, TextColor = ChatResources.FindColor("ChatAccentText"), BorderColor = accent,
            BorderWidth = 1, CornerRadius = 12, Padding = new Thickness(16, 6), MinimumHeightRequest = 40, VerticalOptions = LayoutOptions.Center };
        var progress = new ProgressBar { WidthRequest = 150, ProgressColor = accent, VerticalOptions = LayoutOptions.Center };
        var time = new Label { Text = "", VerticalOptions = LayoutOptions.Center };
        ChatResources.ApplyStyle(time, "ChatListDetailStyle");
        var status = new Label { IsVisible = false };
        ChatResources.ApplyStyle(status, "ChatListDetailStyle");
        AudioClipPlayer player = null;
        IDispatcherTimer timer = Application.Current.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        void Stop()
        {
            if (_stopPlayingRecording == Stop) _stopPlayingRecording = null;
            timer.Stop();
            player?.Dispose();
            player = null;
            play.Text = "Play";
        }
        void Tick()
        {
            if (player == null) return;
            double at = player.Position, total = Math.Max(0.1, player.Duration);
            progress.Progress = Math.Clamp(at / total, 0, 1);
            time.Text = MeetingNotes.FormatTime(TimeSpan.FromSeconds(at)) + " / " + MeetingNotes.FormatTime(TimeSpan.FromSeconds(total));
        }
        timer.Tick += (_, _) => Tick();
        play.Clicked += (_, _) =>
        {
            try
            {
                if (player == null)
                {
                    _stopPlayingRecording?.Invoke();
                    player = AudioClipPlayer.Open(path);
                    player.Completed += () => { Tick(); progress.Progress = 1; Stop(); };
                    _stopPlayingRecording = Stop;
                }
                if (player.IsPlaying) { player.Pause(); play.Text = "Play"; timer.Stop(); }
                else { player.Play(); play.Text = "Pause"; timer.Start(); }
                status.IsVisible = false;
            }
            catch (Exception ex)
            {
                Stop();
                status.Text = "Couldn't play the recording: " + ex.Message;
                status.IsVisible = true;
            }
        };
        SemanticProperties.SetDescription(play, "Play the meeting's recording");
        var actions = new HorizontalStackLayout { Spacing = 16 };
        if (RecordingSaver != null)
            actions.Children.Add(ChatPage.Link("Save…", async () =>
            {
                try
                {
                    string saved = await RecordingSaver(bytes, name);
                    if (saved != null) { status.Text = saved; status.IsVisible = true; }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { status.Text = "Couldn't save the recording: " + ex.Message; status.IsVisible = true; }
            }));
        actions.Children.Add(ChatPage.Link("Share", async () =>
        {
            try { await Share.Default.RequestAsync(new ShareFileRequest("Meeting recording", new ShareFile(path, mediaType))); }
            catch (Exception ex) { status.Text = "Couldn't share the recording: " + ex.Message; status.IsVisible = true; }
        }));
        return new VerticalStackLayout
        {
            Spacing = 6,
            Margin = new Thickness(0, 8, 0, 0),
            Children =
            {
                title,
                new HorizontalStackLayout { Spacing = 10, Children = { play, progress, time } },
                actions, status
            }
        };
    }

    private static string SizeText(long bytes) => bytes < 1024 * 1024
        ? (bytes / 1024.0).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " KB"
        : (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";

    // A piece written down by the chat's model, in a request of its own (as the notes are written): its audio and the
    // instruction, no tools, no thinking.
    private async Task<string> TranscribeWithModelAsync(byte[] wav, CancellationToken token)
    {
        var message = new Microsoft.Extensions.AI.ChatMessage(ChatRole.User, new List<AIContent>
        {
            new DataContent(wav, "audio/wav"),
            new TextContent(MeetingTranscription.Prompt)
        });
        ChatResponse response = await Host.ChatClient.GetResponseAsync(new[] { message },
            new ChatOptions { MaxOutputTokens = 400, Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None } }, token);
        return MeetingTranscription.Clean(new Emgu.LiteRT.LM.Models.ChatReply(response.Text ?? string.Empty).Text);
    }

    private static void KeepPiece(MeetingSession session, MeetingAudioChunk chunk, byte[] wav)
    {
        try
        {
            Directory.CreateDirectory(session.PieceFolder);
            string path = System.IO.Path.Combine(session.PieceFolder, "kept" + session.KeptPieces.Count.ToString("D5") + ".wav");
            File.WriteAllBytes(path, wav);
            lock (session.KeptPieces) session.KeptPieces.Add((chunk.Start, path));
        }
        catch (Exception ex) { Debug.WriteLine("Keeping a meeting piece failed: " + ex.Message); }
    }

    // A piece the live transcript skipped, on disk until after Stop (near silence is dropped, as live, unless a speech model
    // on the device writes the pieces down: a phone far from the speakers recorded speech below the silence level).
    private static void SetAside(MeetingSession session, MeetingAudioChunk chunk)
    {
        if (chunk.IsSilent && session.SpeechModel == null) return;
        session.SkippedTime += chunk.Duration;
        try
        {
            Directory.CreateDirectory(session.PieceFolder);
            string path = System.IO.Path.Combine(session.PieceFolder, "skipped" + session.Skipped.Count.ToString("D5") + ".wav");
            File.WriteAllBytes(path, chunk.ToWav());
            session.Skipped.Add((chunk.Start, path));
        }
        catch (Exception ex) { Debug.WriteLine("Setting a meeting piece aside failed: " + ex.Message); }
    }

    // After Stop, the pieces skipped while recording are written down - by the recognizer, or the model when it writes
    // down the meeting (Model, RecognizerThenModel) - and go into the transcript in their place. Returns how much wasn't
    // (the reply was stopped).
    private async Task<TimeSpan> WriteDownSkippedAsync(MeetingSession session, CancellationToken token)
    {
        var pieces = session.Skipped;
        bool model = session.Transcriber != MeetingTranscriber.Recognizer;
        TimeSpan unwritten = TimeSpan.Zero;
        for (int i = 0; i < pieces.Count; i++)
        {
            MeetingAudioChunk chunk;
            try { chunk = MeetingAudioChunk.FromWav(pieces[i].Start, File.ReadAllBytes(pieces[i].Path)); }
            catch (Exception ex) { Debug.WriteLine("Reading a skipped meeting piece failed: " + ex.Message); continue; }
            if (token.IsCancellationRequested) { unwritten += chunk.Duration; continue; }
            string progress = "Writing down the parts skipped while recording: " + (i + 1) + " of " + pieces.Count + "…";
            MainThread.BeginInvokeOnMainThread(() => session.Status.Text = progress);
            Host.SetStatus(progress);
            _work?.Update(progress);
            string text = null;
            for (int attempt = 0; attempt < 2 && text == null && !token.IsCancellationRequested; attempt++)
            {
                try
                {
                    byte[] wav = chunk.ToWav();
                    text = model ? chunk.HasSpeech ? await ModelStepAsync(session, "write down the skipped parts", () => TranscribeWithModelAsync(wav, token), token) : string.Empty
                        : await SpeechRecognizer.TranscribeAsync(wav);
                    if (text != null && chunk.IsSilent) text = MeetingTranscription.KeepFromQuietPiece(text);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    Debug.WriteLine("Writing down a skipped meeting piece failed: " + ex.Message);
                    if (attempt == 0) await Task.Delay(3000);
                    else session.Failures++;
                }
            }
            if (text == null) { if (token.IsCancellationRequested) unwritten += chunk.Duration; continue; }
            session.Transcript.Add(chunk.Start, text, await VoiceprintOfAsync(session, chunk, text), chunk.VoicedSeconds);
        }
        return unwritten;
    }

    // After Stop, the model writes every kept piece down again (its version replaces the recognizer's), unless the reply
    // was stopped (the caller deletes the pieces' files either way).
    private async Task RewriteWithModelAsync(MeetingSession session, CancellationToken token)
    {
        List<(TimeSpan Start, string Path)> pieces;
        lock (session.KeptPieces) pieces = session.KeptPieces.ToList();
        string model = Host.Model?.DisplayName ?? "the model";
        for (int i = 0; i < pieces.Count && !token.IsCancellationRequested; i++)
        {
            string progress = "Writing the transcript down again with " + model + ": " + (i + 1) + " of " + pieces.Count + "…";
            MainThread.BeginInvokeOnMainThread(() => session.Status.Text = progress);
            Host.SetStatus(progress);
            _work?.Update(progress);
            string path = pieces[i].Path;
            try { session.Transcript.Replace(pieces[i].Start, await ModelStepAsync(session, "write the transcript down again", () => TranscribeWithModelAsync(File.ReadAllBytes(path), token), token)); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Debug.WriteLine("Writing a meeting piece down again failed: " + ex.Message); }
        }
    }

    // A written-down piece's voice fingerprint, when speakers are labelled; after a failure (e.g. the model couldn't be
    // downloaded) no more are asked for, and the card says why.
    private static async Task<float[]> VoiceprintOfAsync(MeetingSession session, MeetingAudioChunk chunk, string text)
    {
        if (session.Voiceprint == null || session.VoiceprintProblem != null || string.IsNullOrWhiteSpace(text))
            return null;
        try { return await Task.Run(() => session.Voiceprint(chunk.Samples, CancellationToken.None)); }
        catch (Exception ex)
        {
            Debug.WriteLine("A meeting piece's voiceprint failed: " + ex);
            session.VoiceprintProblem = ex.Message;
            return null;
        }
    }

    // Updates the card's time twice a second until the recording ends: Stop, the reply stopped, the chat closed, or the limit.
    private async Task<string> WatchMeetingAsync(MeetingSession session)
    {
        while (true)
        {
            if (await Task.WhenAny(session.Ended.Task, Task.Delay(500)) == session.Ended.Task)
                return await session.Ended.Task;
            TimeSpan recorded;
            lock (session.Chunker) recorded = session.Chunker.Recorded;
            if (recorded >= MeetingLimit)
                return "the " + (int)MeetingLimit.TotalHours + "-hour limit was reached";
            MainThread.BeginInvokeOnMainThread(() => session.Time.Text = (session.Paused ? "⏸ " : "● ") + MeetingNotes.FormatTime(recorded));
        }
    }

    private void ShowMeetingProgress(MeetingSession session, string writing = null)
    {
        string tail = session.Transcript.Tail(320);
        if (!string.IsNullOrWhiteSpace(writing))
        {
            // The piece being written down, after the end of what is: the preview keeps its last 320 characters.
            tail = (tail.Length > 0 ? tail + " " : "") + writing.Trim();
            if (tail.Length > 320) tail = "…" + tail.Substring(tail.Length - 319);
        }
        int pending;
        lock (session.Pending) pending = session.Pending.Count;
        int words = session.Transcript.WordCount;
        TimeSpan skipped = session.SkippedTime;
        if (session.Stopping) _work?.Update(pending > 0 ? "Writing down the last " + (pending + 1) + " pieces…" : "Writing down the last part…");
        MainThread.BeginInvokeOnMainThread(() =>
        {
            session.Preview.Text = tail;
            session.Preview.IsVisible = tail.Length > 0;
            session.Status.Text = words + " words written down" + (session.Stopping ? pending > 0 ? " · finishing the last " + (pending + 1) + " pieces…" : ""
                : pending > 1 ? " · " + pending + " pieces waiting" : "")
                + (skipped > TimeSpan.Zero ? "\nSkipped " + MeetingNotes.FormatTime(skipped) + " live - written down after Stop" : "");
        });
    }

    private void AddMeetingCard(MeetingSession session)
    {
        Color accent = ChatResources.FindColor("ChatAccent");
        session.Time = new Label { Text = "● 0:00", FontSize = 28 };
        ChatResources.ApplyStyle(session.Time, "ChatListTitleStyle");
        session.Time.FontSize = 28;
        string writer = session.Transcriber == MeetingTranscriber.Model ? " by " + (Host.Model?.DisplayName ?? "the model")
            : session.Transcriber == MeetingTranscriber.RecognizerThenModel ? ", and again by " + (Host.Model?.DisplayName ?? "the model") + " after Stop" : "";
        session.Status = new Label { Text = "Recording. Make sure everyone knows they are being recorded. What is said is written down as it goes" + writer + "." };
        ChatResources.ApplyStyle(session.Status, "ChatListDetailStyle");
        session.Preview = new Label { IsVisible = false, LineBreakMode = LineBreakMode.WordWrap };
        ChatResources.ApplyStyle(session.Preview, "ChatSectionTextStyle");
        session.Pause = new Button { Text = "Pause", FontSize = 14, BackgroundColor = Colors.Transparent, TextColor = ChatResources.FindColor("ChatAccentText"),
            BorderColor = accent, BorderWidth = 1, CornerRadius = 12, Padding = new Thickness(16, 6), MinimumHeightRequest = 40 };
        session.Pause.Clicked += (_, _) =>
        {
            session.Paused = !session.Paused;
            session.Pause.Text = session.Paused ? "Resume" : "Pause";
            SemanticProperties.SetDescription(session.Pause, session.Paused ? "Resume recording" : "Pause recording");
        };
        SemanticProperties.SetDescription(session.Pause, "Pause recording");
        session.Stop = new Button { Text = "Stop and write notes", FontSize = 14, BackgroundColor = accent, TextColor = ChatResources.FindColor("ChatOnAccent"),
            CornerRadius = 12, Padding = new Thickness(16, 6), MinimumHeightRequest = 40 };
        session.Stop.Clicked += (_, _) => session.Ended.TrySetResult("the user pressed Stop");
        var heading = new Label { Text = "\U0001F399  " + (string.IsNullOrWhiteSpace(session.Title) ? "Meeting notes" : session.Title) };
        ChatResources.ApplyStyle(heading, "ChatListTitleStyle");
        session.Content = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                heading,
                session.Time, session.Status, session.Preview,
                new HorizontalStackLayout { Spacing = 8, Margin = new Thickness(0, 4, 0, 0), Children = { session.Stop, session.Pause } }
            }
        };
        var card = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
            Padding = new Thickness(14, 12), Margin = new Thickness(6, 2), MaximumWidthRequest = 520, HorizontalOptions = LayoutOptions.Start,
            Content = session.Content
        };
        ChatResources.SetThemeColor(card, VisualElement.BackgroundColorProperty, "ChatSurface");
        ChatResources.SetThemeColor(card, Border.StrokeProperty, "ChatRowBorder");
        Host.AddCardToReply(card);
        Host.SetStatus("Recording the meeting…");
    }

    private static void EndMeetingCard(MeetingSession session, string text)
    {
        session.Status.Text = text;
        session.Pause.IsVisible = false;
        session.Stop.IsVisible = false;
        session.Time.IsVisible = false;
    }
}
