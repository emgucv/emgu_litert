# MAUI demo features

How the demo's chat features work, and what was measured or verified on which device. File names are the demo's
(`Chat/`, `Services/`... - see [ARCHITECTURE.md](ARCHITECTURE.md)) unless a library is named. Open work
is in [TODO.md](TODO.md); the GPU and add-on packages themselves are in [docs/packaging.md](../../docs/packaging.md).

## Saved chats

- The library's `ChatHistoryStore` (`Emgu.LiteRT.LM.Chat.Sqlite`; the demo's own `ChatStore` until 2026-10-27) keeps the chats in SQLite (`sqlite-net-pcl`), in `chats/chats.db3` in the app data folder - a subfolder,
  because an unsandboxed Mac Catalyst app's data folder is `~/Library` itself. Photos and audio are files in
  `chats/attachments/<id>/`.
- Each completed exchange is saved: the user's message with its attachments, the tool step lines, and the answer with its
  thinking.
- A history button (narrow windows) or a Chats section in the side panel (wide ones) lists the chats, with delete, which
  asks first. A new chat, or switching to another model, starts a new saved chat.
- Opening a chat switches to its model, redraws the transcript and gives the model the conversation with the next message
  (`ChatConversation.Load(messages, summary, contextStart)`); each reply's saved steps and cards are restored with it.
- Verified across an app restart on Mac Catalyst with Gemma 4 E2B (agent) and Qwen3 (plain chat).

## Loading models

- When the page opens, the last-used model (Preferences) is selected. A selected model starts loading in the background
  straight away if its file is on the device; otherwise a card offers the download, with its size and a note when not on
  Wi-Fi.
- The card at the top of the conversation shows the stage, a download progress bar, Cancel, and errors with Retry. A message
  sent while the model loads waits for it.
- Switching models cancels the load, waits for a cancelled load to finish before loading another, and releases the old
  model on a background thread.
- Verified on the Pixel Fold: the first load took 11 s (9 s of it a one-time hash) with no UI stall; later loads take under
  3 s.
- On an iPhone 12 (iPhone13,2, iOS 27.2, 4 GB of RAM - the smallest Apple device tried), Gemma 4 E2B, copied from the
  Mac with its `.sha256ok` (`README.md`, "iOS"), loads and chats. Measured with temporary self-tests (`Chat.SendAsync`,
  thinking off, 8192-token context) and WebDriverAgent, 2026-11-08/09:
  - Memory: the build's memory entitlements are in its profile for this phone too, but iOS lets the app have only
    ~2.2 GB here (12.2 GB on the iPad Air).
  - Speed: on the CPU it loaded in 5.5 s and wrote ~12 tokens/s (3.7 s to the first token of the chat's first reply,
    under 1 s after); on the GPU (its caches already built) it loaded in 0.8-1.4 s and wrote ~21 tokens/s, slowing to
    ~18 by the seventh turn of a chat that still remembered the first question. ~1.36 GB was left while it ran on
    either, and all came back when released.
  - A picture: a 720x960 one was described in 8.0-8.7 s on the GPU; its encoding needs ~650 MB.
  - The first prompt's cost: the model has two prefill signatures, 128 and 1024 tokens, and on the GPU LiteRT-LM
    prefills any prompt of 512 tokens or more with `prefill_1024` (`GetOptimizedPrefillWorkGroups`), whose buffers stay
    allocated for the engine's life. The chat's first prompt, with its instructions and tools, is over 512 tokens.
    Memory left (GPU):

    | | Before | After |
    |---|---|---|
    | 290- or 452-token first prompt | 1877 MB | 1359 MB (~520 MB used; nothing more for the second) |
    | 704-token first prompt | 2021 MB | 758 MB (~1.26 GB; a 290-token prompt after it nothing more) |
    | the same with `SmallPrefillOnly` | 1895 MB | 1671 MB (~220 MB; first token 3.2 s against 3.5 s) |
    | a picture after the short prompts | 1359 MB | 696 MB at the least, described |
    | a picture after the 704-token prompt, `SmallPrefillOnly` | 1671 MB | 1008 MB at the least, described in 8.0 s |
    | chat page: the first message ("Open the camera.") | 1834 MB | ~535 MB |
    | chat page, `SmallPrefillOnly` | 1969 MB | 1453 MB |
    | opening the camera | | almost nothing |

  - The crash, fixed on 2026-11-09: in the chat page with the camera open, "Take a snapshot." - which Gemma answers with
    `capture_camera_frame`, the frame sent to the model, not a capture - got the app killed (signal 9, no jetsam report)
    on the GPU and the CPU at the picture's encoding (2394 patches): it went from 468 to 111 MB left in 0.1 s. The fix:
    LiteRT-LM can limit the model to chosen signatures (`LlmExecutorSettings::SetSelectedSignatures`), but not through
    the C API, so `omniextern_engine_settings_set_selected_signatures` sets it (`EngineSettings.SelectedSignatures`),
    `Gemma4.SmallPrefillOnly` keeps the model to `prefill_128` on the GPU, and `ChatDevicePlatform.LowMemory` (iOS
    devices under 5 GB) turns it on for the catalog's Gemma 4. Then "What do you see through the camera?" was answered
    with 784 MB left at the least (the phone lay face down: "very dark").
  - `EngineSettings.MaxVisionTokensPerImage` (70 or 140) doesn't help in LiteRT-LM v0.19.0: the Gemma 4 preprocessor
    still sizes every picture to the model's 2520 patches (it enlarges small ones too), then finds no encoder that small
    ("No signature found with prefix vision_ ...").
  - Which models fit (2026-11-09; a temporary self-test, one model per launch, the models copied in and deleted after; a
    chat model read a ~1500-token system message, then a Gemma one a picture; an image model drew one 256 px picture):

    | Model | Load | Then | Offered on 4 GB devices |
    |---|---|---|---|
    | Qwen3.5 2B · CPU | 13.6 s | prompt in 33.8 s, 356 MB left at the least | yes |
    | Qwen3.5 4B · CPU | 21.3 s, 811 MB left | killed reading the prompt | no |
    | Gemma 4 E4B · CPU | 14.3 s | prompt in 43.3 s (335 MB left), killed encoding the picture | no |
    | Gemma 4 E4B · GPU, `SmallPrefillOnly` | 14.0 s | prompt in 21.2 s (1431 MB left), picture in 127 s (767 MB left) | yes, GPU only |
    | Bonsai Image 4B · CPU | 23.7 s | drawn in 61 s, 1544 MB left | yes |
    | Bonsai Image 4B · GPU | 33.0 s, 705 MB left | took the phone's interface down while drawing | no |
    | FLUX.2-klein 4B · CPU | 24.4 s | drawn in 62.6 s, 593 MB left | yes |
    | FLUX.2-klein 4B · GPU | not run (as Bonsai's GPU) | | no |

    Bonsai on the GPU left no jetsam report: SpringBoard and backboardd restarted (newer process ids than the app), the
    USB connection dropped, WebDriverAgent ended and the phone asked for its passcode - the GPU's memory isn't charged to
    the app, so iOS didn't stop it first. `ChatModelCatalog.For(platform, lowMemory)` leaves out Qwen3.5 4B and offers
    E4B on the GPU only, and `LiteRtLmChatPage.ImageModelOptions` leaves out the GPU image models, on
    `ChatDevicePlatform.LowMemory` devices (iOS under 5 GB); Z-Image-Turbo (a 10.6 GB download, ~9 GB of caches) wasn't
    tried and is still offered. A model chosen before stays harmless: an unknown saved model falls back to the first one,
    a saved chat of a hidden model opens on the current one, and an unknown image model on the first image model.
  - The captures at the phone's width (through WebDriverAgent, a sound monitor for speech taking photos while the Mac
    spoke): two photos in the strip, the photo viewer with its four buttons on one line, a switch to the selfie camera
    and back adding no row, Close adding the row "Camera · 2 pictures" on the reply, and Keep all marking both. Seen on
    the way: the sound monitor card covers the message box and the chips at this width, and Gemma made "record a 5
    second clip" into playing 'white noise' for 5 s.
- `Chat.SendAsync` and `LiteRtLmChatClient` create their LiteRT-LM conversation on a background thread: on the caller's (UI)
  thread it stalled the demo for ~2.5 s after Send on a Pixel Fold, which the stall watchdog found.

## Layout and controls

- Where a model runs is an icon beside its name (2026-11-22; the model button, each row of the model list, the model of each saved chat
  and the button's accessibility description): a phone, tablet or computer (📱 / 💻) for a model on this device whose file is
  there, ⬇️ for a model on this device that has to be downloaded first (it becomes the device icon when its load finishes), 🌐 for
  the user's own server or computer (a server, a paired Mac) and ☁︎ for a cloud service (Claude), whose messages leave the device.
  `ChatModelOption.RunsOnDevice` says it (every option with a factory; Apple Intelligence sets it, since its option has none) and
  `IsCloud` picks the cloud (Claude's feature sets it); the list starts with a legend line for each icon it uses. The cloud is the
  text form of the character (U+2601 U+FE0E, which takes the text color): the emoji cloud (☁️) is almost white on a light
  background, which is why the globe came first. The text cloud is visible on both the S10 (a thin outline) and the iPad Air (a small
  solid grey one), but lighter than the other icons. Seen on the iPad Air (⬇️
  for the Qwen models it lacks, 📱 for Gemma 4 E2B, E4B and Bonsai 8B) and on the Galaxy S10 (⬇️ Bonsai 8B, 🌐 the Mac mini's 12B,
  Claude with the globe before the cloud was split out). A grey icon for the not-downloaded ones was considered: emoji can't be tinted, and grey reads as disabled.
- Since 2026-10-26 the page is `Emgu.LiteRT.LM.Maui`'s `ChatPage` (`Chat/LiteRtLmChatPage.cs` derives from it; see
  [ARCHITECTURE.md](ARCHITECTURE.md)): a one-line header - back, a model button that opens the model list, new chat,
  settings - then the conversation, then the message box with per-message chips: "Think" and "Web search" (the library's),
  "Plan" (`TaskFeature`) and "Voice chat" (`VoiceModeFeature`). Each feature's settings section comes from its
  `BuildSettingsSection`, folded into collapsible groups (General, Voice, About you, Search and tools, Models and servers,
  Camera and meetings, Data and advanced; only General starts open, and the groups the user opens stay open),
  in the order the page lists the features inside a group.
- Read-aloud and the Tavily key are in the settings sheet.
- Windows at least 820 points wide - desktops, a foldable's inner screen - show the model list and the settings in a side
  panel instead (the library's layout). Verified on Mac Catalyst (wide) and a Pixel Fold's cover screen (narrow).
- On phones the settings open in the library's `BottomSheet`, whose content scrolls with the title and closing button
  fixed - a port of the demo's sheet, which had no scroll view or height limit, so a long settings view ran off the top of
  the screen and its end (the context window) couldn't be reached (verified on a Galaxy Z Fold3 and a Pixel 8 emulator).
  The demo's own sheet, `MenuSheet` (`Theme.cs`), remains for menus of rows: the "+" menu (`DemoAttachmentSource`) and the
  vision demo page.
- The model picker offers Qwen3, Qwen3.5 0.8B VL, Qwen3.5 2B (since 2026-11-03; on Windows' GPU too since 2026-12-07: 50 tokens/s on an
  RTX 3070 against 8.4 on its CPU, `TestQwen35_2BChatGpu`), Qwen3.5 4B, Gemma 4 E2B and E4B (and Gemma 4 12B on Mac Catalyst and
  Windows, from `Emgu.LiteRT.LM.Chat`'s `ChatModelCatalog`). Each model's `AcceptsImages`, `AcceptsAudio` and `CanThink` flags decide which of the
  attach, talk and thinking controls show.
- Gemma 4 always gets the agent's tools and instructions. The Web search chip sets `ChatToolMode.Auto` or `None` per
  message, so it can change in the middle of a conversation.

- The on-screen keyboard makes room instead of moving the page (`ChatPage.Keyboard.cs`; iOS 2026-11-05, Android 2026-11-22): the
  system moved the whole window up (iOS: MAUI's `KeyboardAutoManagerScroll`; Android 15 and later, which draw edge to edge:
  the window panned), pushing the header and the reply being read off the top, and on Android the message box stayed half under the
  keyboard. While the chat page shows, that is turned off (Android: `SoftInput.AdjustNothing`, the old mode restored on leaving) and the
  page's bottom padding is how far the keyboard covers it (iOS: the keyboard's frame; Android, API 30 and later: the IME inset
  against the content view's bottom, read on each layout), so the conversation gets shorter and `ChatView` keeps its end in view.
  Seen on the Android 15 emulator (a reply streaming in stays above the message box), the Galaxy S10 (Android 12) and the Pixel
  Fold (Android 17). Not tried: a floating keyboard, split screen, the folded layout.

## Replies: Markdown, code, maths and thinking

- `Emgu.LiteRT.LM.Maui`'s `ReplyView` (it was the demo's `ReplyBody.cs`; the parsing is `Emgu.LiteRT.LM.Chat`'s
  `ReplyMarkdown`) renders basic Markdown as `FormattedString` spans: headings, **bold**, *italic*, `inline code`, bullet and
  numbered lists, quotes, rules and links (a tap opens http/https links only). Underscores inside words, as in snake_case,
  aren't italics, and unclosed markup shows as typed while it streams.
- Tables (since 2026-10-27): `ReplyMarkdown` makes a header row followed by a separator row (`|---|:---:|---:|`, any number
  of dashes, a bar required) and the rows with bars after it a `ReplyBlockKind.Table` block (`TableHeader`, `TableRows`,
  `TableAlignments`; a missing cell is empty, an escaped `\|` stays in its cell; a table still streaming grows row by row).
  `ReplyView` draws it as a grid with a full border - lines around it and between every row and column (in thin grid rows
  and columns of their own, so they show over any bubble colour), the header in bold on a light shade, inline Markdown in
  cells - in a horizontal `ScrollView`, and a reply with a table uses the full width like one with code. A column whose
  text is longer than 220 points gets that width and wraps: an `Auto` column measured a wrapping label at its one-line
  width, so the row was one line high and the rest was cut off ("No confirmed natural" without "satellites").
  Read aloud, a row is its cells ("Chip, A18.") and the separator row is skipped. Checked on Mac Catalyst: Gemma 4 E2B's
  table of Mercury, Venus and Earth (three rows, wrapped cells) drew while streaming and in full - though its numbers came
  from Wikipedia snippets and one was wrong (Mercury's diameter as 1,550 km). Not yet seen on a phone's width, where the
  horizontal `ScrollView` is what to watch (see the code blocks below).
- Code blocks are dark monospace panels with the language and a Copy button (`Clipboard`). A reply with code uses the full
  width instead of the 420-point bubble limit. The reply updates in place while streaming; code lines wrap, because a
  horizontal `ScrollView` around the code label was measured once and showed only the first line of streamed code.
- LaTeX maths is converted to Unicode text by `Emgu.LiteRT.LM.Models`' `MathText`: `$...$` and `\(...\)` within a line,
  `$$...$$` and `\[...\]` as centred blocks (also across lines, and shown while streaming), also inside bold, italic and link
  text, and for read-aloud.
  - It uses superscripts and subscripts where Unicode has them, else `^(...)`; `\frac` becomes a/b with parentheses around
    multi-term parts; it handles `\sqrt`, Greek letters, operators, arrows, sets, `\mathbb`, `\text` and accents;
    `lim_{x \to 0}` becomes "lim x→0"; unknown commands lose their backslash.
  - There is no typesetting - no stacked fractions or matrices, which would need a WebView with KaTeX per reply.
  - A `$` only starts maths when followed by a non-space and closed by a `$` after a non-space and not before a digit, so
    "$5 and $10" stays as it is.
  - Verified on Mac Catalyst with Gemma 4 E2B explaining the quadratic formula.
- Thinking: the Think chip is on by default and remembers its last setting (Preferences `litert_lm_chat_think`); it only
  applies to `CanThink` models.
  - While the model thinks, the reply shows a "Thinking..." header with a spinner and the thinking's last ~180 characters.
    That preview stays plain text - maths converted; code fences, `**`, backticks and heading marks removed - since a tail
    cut out of formatted text can't be laid out.
  - Once the answer starts, it collapses to a tappable "Thought for N s" header (the time from the first thinking text to
    the first answer text; "Thoughts" in reopened chats). It stays expanded if a reply ends without an answer.
  - Expanded, the thinking is rendered like the answer: `Emgu.LiteRT.LM.Maui`'s `ThinkingView`, whose body is a `ReplyView`
    in the thinking colour at 13 pt, with Markdown, code blocks with Copy, and maths. Verified on Mac Catalyst with Gemma 4
    E2B.
  - Emoji shortcodes (2026-11-05): text copied from Slack arrives as `:slightly_smiling_face:`, and `Emgu.LiteRT.LM.Chat`'s `EmojiShortcodes.Replace` turns the names it knows into the emoji, in the user's message (`ChatConversation.SendAsync`: shown, saved and sent as the emoji), in the model's reply (the whole reply so far on every update, since a shortcode can arrive in pieces; the model's own text stays in `ModelMessages`) and in chats saved earlier (`Load`). The table is iamcal/emoji-data's names with their aliases (MIT, Emoji 17, 1,980 names, 14 KB embedded as `emoji_shortcodes.tsv.gz`, made by `tools/make_emoji_shortcodes.py`); a name not in it (a workspace's own `:partyparrot:`), `10:30:45` and code blocks and spans stay as written. No .NET package was used: EmojiToolkit 17 is net10-only, EmojiNet has no replace API, Mojee is netstandard2.1, EmojiKit net11-only, EmojiOne stale (checked 2026-11-05), and the Chat library is netstandard2.0. `UnitTestEmojiShortcodes`, `UnitTestChatConversation`.

## Attachments and voice messages

- For the Gemma models a "+" button attaches, to the next message: a photo (from the library, or "Take Photo" through
  `MediaPicker.CapturePhotoAsync` when `IsCaptureSupported`), a sample image, a WAV, MP3 or FLAC file, or LiteRT-LM's
  `audio_sample.wav` (linked from the submodule as a `MauiAsset`).
  - Camera access is declared for every platform: Android's `CAMERA` plus an `IMAGE_CAPTURE` intent query,
    `NSCameraUsageDescription` on iOS and Mac Catalyst, and the Windows `webcam` capability. (The image demos' existing
    "Take Photo" lacked them.)
  - Images are decoded with Emgu CV, downscaled to 1024 px and re-encoded as JPEG, since LiteRT-LM's stb can't read e.g.
    HEIC.
  - Verified on Mac Catalyst: Gemma 4 E2B describes an image and transcribes audio, though given both in one message it
    ignored the audio.
- A microphone button records a voice message with `Emgu.LiteRT.LM.Maui`'s `VoiceRecorder`: 16 kHz mono WAV through
  AVAudioRecorder, Android's AudioRecord or, on Windows, `MicrophoneSoundSource`'s AudioGraph (MediaCapture until 2026-11-23), at most 30 s, with the microphone permission in each
  platform's manifest. It is sent with empty text, which Gemma 4 answers directly (checked with WAVs generated by `say`).
- The voice classes moved from the demo into the libraries step by step (history/CHAT_VOICE_AND_HISTORY_PLAN.md):
  - Step 1: `VoiceRecorder`, `SpeechRecognizer` and `MicrophoneGate` into `Emgu.LiteRT.LM.Maui`, and `VoiceLanguages` into
    `Emgu.LiteRT.LM.Chat`.
  - Step 2 gave `ChatView` a microphone (`ChatView.Voice.cs`, `PART_Talk`, `VoiceMessages` Auto/Audio/Text/Off) and
    `ChatMessageItem.Transcript`; verified on a Galaxy S10 and Mac Catalyst by playing a spoken question through the device's
    speaker while recording. An app that replaces `ChatViewTemplate` in its resources replaces it for every `ChatView`, so a
    test page in the demo sets the library's `ChatStyles` templates itself. (The demo's own `ChatViewTemplate` override - the
    transcript without the message box, for its old page - went with the move to `ChatPage` on 2026-10-26.)
  - Step 3 added the saved-chats package `Emgu.LiteRT.LM.Chat.Sqlite`: `ChatHistoryStore` over the demo's
    `Conversation`/`Message` tables, `ChatHistory`, and `UnitTestChatHistoryStore`, which also reads the demo's saved chats.
  - Step 4 added `Attach(conversation, chatId)` (`ChatHistoryBinding`), which saves exchanges, regenerated replies,
    compaction and late transcripts in order. The `MauiChat` sample reopens its last chat, kept in `MauiChat/chats` in the
    app data folder - on Mac Catalyst that is `~/Library`, where the demo keeps `chats/`.
  - Step 5 made the demo's `ChatStore` a `ChatHistoryStore` with its own tables and columns: `ConversationRecord` and
    `MessageRecord` derive from the library's records, and its `AddMessageAsync` takes a language as its last parameter and
    hides the library's. Verified with the existing saved chats on Mac Catalyst and a Galaxy S10.

- Picture questions go to the model, not the object detector (2026-11-22): with "what is this?" and a photo of kimchi, Gemma 4 E4B
  called `analyze_visual_image` with the COCO SSD MobileNet agent ("it's food"), which only knows 80 classes (a bowl, a pizza) and
  can't say what a dish is. Two things pushed it: the message carried "Attached image references for analyze_visual_image: image-1"
  whenever a picture was attached, and the instructions said to use the tool for detecting objects. Now the references are added
  only for a model that can't see images (the detector is its only way to look) or when the message asks to count, detect or
  locate ("how many", "count", "where is", "detect", "find all": `VisualAgentTools.OfferImageReferences`), and the tool's
  description and the instructions say it counts or locates COCO classes and is never for identifying or describing a picture.
  Checked on the Pixel Fold (Gemma 4 E4B, GPU) with another photo: no detector row, only the web search (the "Web search" chip was on),
  then the answer. The kimchi photo itself wasn't re-sent.

## Voice (Kokoro on the device)

- Settings > Voice (2026-11-01; the library's `VoiceFeature`, shown where `libomniextern` is in the app - not Windows
  yet): "This device's" or "Kokoro (on device, 295 MB)". Everything the app says goes through `ChatVoice`
  (`Emgu.LiteRT.LM.Maui/TextSpeakers.cs`): read-aloud replies and the voice chat (`TextToSpeechReplySpeaker.SpeakAsync`),
  the camera and sound monitors' alerts (their `AlertVoice` is one), and the exercise counts (`ChatVoice.SpeakTextAsync`).
  With Kokoro chosen and downloaded, a text in one of its 9 languages and dialects (`VoiceEngines.KokoroLanguage`: English
  is British on a device in the UK, Ireland, Australia or New Zealand) is said by Kokoro, the others by the device's
  voices, and a Kokoro failure falls back to them.
- `KokoroSpeech` (like `OmniSpeech`, `ParakeetSpeech` then): downloaded in the background when chosen, the GPU file on Android and Mac
  Catalyst (OpenCL, Metal; falling back to the CPU if the GPU can't load it) and the CPU file elsewhere, freed after 2
  minutes unused. `KokoroTextSpeaker` cuts a text into pieces (`VoiceEngines.SpeechPieces`: the first sentence alone,
  then sentences together up to about 120 characters, since every Kokoro run costs about the same), writes each to a WAV
  file and plays it with `AudioFilePlayer`, making the next piece while one plays.
- The section has a voice per language (the language list, then that language's voices from the model, e.g. "Heart
  (female)"; the `kokoro_voice_<language>` settings) and "Try it" (a sample sentence in that language), and the credit
  line. Storage lists "Kokoro (voices)" (`StorageModel.Voice` with its cache folder); deleting it goes back to the
  device's voices.
- On a Galaxy S10 (2026-11-01, driven by uiautomator and a temporary self-test): the section, Kokoro chosen with the file
  copied from the Mac, "Try it" heard (the first time 7 s to the first sound - loading and compiling for the GPU -
  then about 2.8 s). Kokoro on its GPU (Adreno 640, OpenCL): loaded in 2.3-2.8 s, about 2.2 s a run whatever its
  length (so "Hello." costs as much as a 5.6 s sentence: RTF 1.6 and 0.4), a new language's engine 4.8 s, PSS about
  0.5-0.6 GB. Three sentences (12.8 s of speech) were said in 18.8 s with a piece per sentence and 15.6 s with the
  pieces - about 2.3 s before the first sound, then about 0.5 s at each join. Not yet tried there: a hands-free
  voice-chat turn, a camera alert's `speak_text` and memory beside Gemma 4 E2B.

## Reading replies aloud

- "Read replies aloud" uses `Emgu.LiteRT.LM.Maui`'s `TextToSpeechReplySpeaker`, which speaks through `ChatVoice` (the device's voices, MAUI's TextToSpeech, or Kokoro - see "Voice") (the demo's
  own `ReplySpeech.cs` was a copy of it, removed on 2026-10-25; the monitors' spoken alerts use one too). It picks a voice for the reply's language -
  detected from the writing system most of its letters use (Han → zh, kana → ja, Hangul → ko, Cyrillic, Arabic...),
  preferring the device's own region - because the default voice read e.g. Chinese with an English voice. It strips
  Markdown, links and emoji first. Verified on a Pixel Fold: zh-CN and ja-JP voices were chosen.
- Replies are read while they stream, sentence by sentence: `ReplyReader` over `SpeechSegmenter`
  (`Emgu.LiteRT.LM.Agents/VoiceConversation.cs`, namespace `Emgu.LiteRT.LM.Agents.Audio`, with `VoiceActivityDetector` and
  `IVoiceInput`). Thinking, code blocks and table rows aren't read.

## Voice chat (hands-free)

- The "Voice chat" chip (Gemma 4, or another model with a speech recognizer; on Windows since 2026-11-23, see below) is a hands-free conversation
  (the library's `VoiceModeFeature` since phase C, 2026-10-27, a layer over the page; it follows the page's `IReplySpeaker`,
  whose `Speaking` event and `Completion` task are the interface's now, and sends through `IChatPageHost.SendVoiceMessageAsync`). A full-screen view listens; `VoiceActivityDetector` ends the message after 0.9 s of quiet
  (levels from AVAudioRecorder's metering, or Android's and Windows' samples); the audio is sent without thinking, the reply is read, and
  it listens again.
- A tap interrupts: the reply is cancelled, kept with "…" (`ChatMessageState.Interrupted`), and given to the model as text
  from then on. With headphones, speaking interrupts too.
- Verified on Mac Catalyst with `say` recordings in place of the microphone (`IVoiceInput`), and with real microphones and
  loudspeakers on Mac Catalyst (a Mac mini with a USB microphone) and a Pixel Fold. On the Pixel Fold, Android's recorder
  read 200 ms at a time and left most 50 ms level readings empty; as digital silence they dragged the background level down,
  so a noisy room's peaks kept speech from ending. It now reads 20 ms at a time, and the detector ignores digital silence.
  Not yet tried with headphones.
- Windows (2026-11-23): `VoiceRecorder` records through `MicrophoneSoundSource` (the AudioGraph the meetings and sound monitors
  use, 16 kHz mono, 10 ms at a time) and measures each piece, so `SupportsLevel` is true everywhere and the chip shows. Checked
  outside the app (the screen was locked) with the demo's own `Emgu.LiteRT.LM.Maui.dll`: `StartAsync` true, a level every
  100 ms, a 7.04 s 16 kHz WAV, and Parakeet wrote down a sentence played from the speakers ("Please remind me to water the ...",
  the end garbled: the webcam's microphone a metre from the speakers). That room's background was -22 dBFS, the played speech
  only ~10 dB above it, so `VoiceActivityDetector` over the recording found a start but no end in 7 s. Not yet tried: a voice
  chat in the app, with a person speaking.

## Context window and compaction

- Sizes: the models ran with a 4,096-token context window (`LanguageModel.MaxNumTokens`, set on the engine; LiteRT-LM picked
  4096 anyway), except that Gemma 4 E2B and E4B got 8,192 on Mac Catalyst and Windows (`ModelOption.DesktopContextTokens`);
  since 2026-11-04 the default is 8,192 everywhere (`LanguageModel.MaxNumTokens`, and the chat's Automatic on phones too);
  the Qwen models cap it at their files' 4,096 themselves (`LanguageModel.MaxSupportedContextTokens`), so the chat's
  window matches the engine's (LiteRT-LM clamps a larger setting with a warning).
  The Qwen files are fixed at 4096; both Gemma 4 files allow up to ~32k (E2B's model info says dynamic 32003; E4B's says 0,
  but its model has the same 32003 magic number and accepted 8k and 16k).
- What a bigger window costs, measured by filling the window with a fact at its start (recalled at every size). Reading the
  whole conversation - what opening a saved chat or compacting costs:

  | | 4k | 8k | 16k | 32k |
  |---|---|---|---|---|
  | Gemma 4 E2B, Apple Silicon Mac CPU | 12 s (2.9 GB) | 27 s (4.1 GB) | 82 s (4.6 GB) | 262 s (5.2 GB) |
  | Gemma 4 E4B, Apple Silicon Mac CPU | 28 s | 61 s | 168 s | |
  | Gemma 4 E2B, Pixel Fold CPU | 123 s | 342 s (4.9 GB; 1.5 GB of the phone's RAM left) | | |

  (Peak RSS in brackets.) A short follow-up in the open conversation took 6-8 s either way.
- So phones kept 4k by default - until the agent's instructions and tool definitions alone grew to ~4k tokens (~14.5k
  characters; 7 of the 21 tools were the live camera's). Adding the goal tools made every Gemma 4 E2B message on a Galaxy
  S10 fail with "This request and its tools do not fit in the current context window". Now Automatic gives models with
  tools (`CanUseTools`: Gemma 4) their `DesktopContextTokens`, 8k, on phones too; the other models stayed at 4k until
  2026-11-04, when 8k became the default for every model and platform.
- Settings > Context window (Gemma 4 only, up to `ModelOption.MaxContextTokens` 32000, under the files' 32003 limit; Qwen
  hides it) chooses Automatic - 8k - or 4k, 8k, 16k or 32k, saved for all models
  (the page's "context_tokens" setting). `ContextTokensFor(option)` is what `LoadModelAsync` sets `MaxNumTokens` to, and
  `ModelReady`/`PrepareModelAsync` compare it with the loaded or loading window, so a change reloads the model and the chat
  continues (compacted with the next message if it no longer fits).
  - Verified with memories off, a code word recalled after each reload: Mac Catalyst's Metal GPU 8k → 16k → 32k → 8k,
    reloads 1-8 s; a Galaxy Z Fold3's OpenCL GPU 4k → 16k → 32k → 4k, reloads 8-17 s. The GPU cache grows with the window
    (Z Fold3 program cache 15 → 64 MB).
- A conversation that outgrows the window fails with "Input token ids are too long..." (a new conversation) or "Prefill
  input length exceeds available state entries" (a continued one); a reply that hits the limit just ends. While the model
  re-reads the conversation, the status says "Reading the conversation so far...".
- Before each send the page estimates the conversation: text by `LanguageModel.CountTokens` (the tokenizer, within ~1% of
  LiteRT-LM's count), plus 8 per message, 270 per image and 25 per second of audio, plus thinking and 450 per tool step until
  the conversation is rebuilt. The image and audio costs were measured with a 128-token window, whose error message reports
  the exact count: Gemma 4 and Qwen3.5 VL images ~260 tokens, `audio_sample.wav` (5.8 s) ~146.
- If the estimate plus the message exceeds the window less 1024 for the reply and 50 (chat template) or 600 (agent
  instructions and tools):
  - Models that summarize well (`CanSummarize`: Gemma 4, Qwen3.5 4B) summarize the earlier messages in a conversation of
    their own, keeping the latest exchanges up to a quarter of the window.
  - The others (Qwen3 0.6B, Qwen3.5 0.8B) drop them - Qwen3 0.6B's summaries copied the instructions' example and repeated
    themselves.
  - The model is then given the summary as a user/assistant message pair plus the kept messages (`ChatConversation` sends
    the summary pair and the messages since with every request).
  - If LiteRT-LM still reports the context full, all earlier messages are dropped and the send is retried once.
- The transcript keeps everything, with a divider above the first message the model still sees (tap it for the summary).
  The summary and the last message it covers are saved with the chat (`ConversationRecord.Summary`/`SummaryUpTo`) and
  restored on reopening. Settings shows the estimated usage and "Compact now".
- Verified on Mac Catalyst: Gemma 4 E2B summarized and then answered from the summary, also after reopening the chat; Qwen3
  dropped messages; the retry and "Compact now" worked.

## The GPU

- Android: Gemma 4 E2B runs on the GPU (`ModelOption.GpuOnAndroid`; Settings "Use the GPU", on by default) through LiteRT's
  OpenCL accelerator `libLiteRtOpenClAccelerator.so`, with `Init(backend: "gpu")` and `ActivationDataType.Float32`. If the
  engine fails at the LoadingEngine stage, `_gpuUnavailable` falls back to the CPU for the rest of the session. The app must
  declare `<uses-native-library android:name="libOpenCL.so" android:required="false" />` (Android 12+); our `libLiteRt.so`
  (`gpu_registry.cc`) dlopens the accelerator by name.
- Gemma 4 E4B on Android's GPU too since 2026-10-27 (`ChatModelCatalog`; it had never been tried). On the Pixel Fold
  (11.7 GB, 5.7 GB free): the first message 118 s including the GPU load, the next one 38 s with thinking and a tool call,
  both right ("17 times 23" = 391, then back); the iPhone 16e/17e comparison 404 s (284 s thinking): it searched "iPhone 16e
  vs iPhone 17e specs comparison", read MacRumors' buyer's guide with `read_web_page`, and wrote a 9-row table (A18 vs
  A19, 128 vs 256 GB base, Qi 7.5 W vs MagSafe, C1 vs C1X...) without calling the 17e a rumour, where E2B on the GPU
  had made one search and called it "hypothetical". Long chats, 16k/32k and memory pressure on E4B's GPU aren't measured.
- fp32, because with the default fp16 Gemma 4 E2B doubled digits after a long conversation ("73342" for 7342) at every
  window size, while short chats were fine. fp32 fixed it at ~1.5 times the time. On the Pixel Fold a full 4k chat re-reads
  in 8 s (CPU 123 s), and follow-ups take ~1 s (CPU ~6 s). Details and the fp16/fp32 table are in
  [Performance.md](Performance.md).
- LiteRT-LM's GPU top-k sampler prebuilt isn't shipped: it added ~25 s to every load and fixed nothing (sampling falls back
  to the CPU).
- The GPU keeps `<model>_..._mldrift_{program,weight}_cache.bin` next to the model (~0.8 GB for E2B; it grows when the
  window size changes): the first load takes ~30 s, later ones ~2.6 s. Turning the switch off reloads on the CPU, continues
  the chat (a new client, given the conversation) and deletes the cache.
- Mac Catalyst: the Gemma 4 models (`ModelOption.GpuOnMac`: E2B, E4B, 12B) run on the GPU through LiteRT's Metal accelerator
  `libLiteRtMetalAccelerator.dylib`. fp16 was wrong on the M1's GPU as well (Gemma 4 E2B "732" for 7342, 12B "7341"), so
  `Gemma4.CreateEngineSettings` itself sets `ActivationDataType.Float32` for the "gpu" backend (an Init `configureSettings`
  can override it), and the demo no longer sets it.
- `Gemma4_12B` (`litert-community/gemma-4-12B-it-litert-lm`'s `gemma-4-12B-it.litertlm`, 6.9 GB, with the vision and audio
  encoders - the repo's 6.0 GB `-gpu`/`-web` files lack them) is offered on Mac Catalyst and Windows (`ChatModelCatalog`;
  ~8 GB of memory). On an M1 with 16 GB: ~8.6 tokens/s, a full 4k chat re-read in 38 s, warm load 3.3 s, GPU cache 6.0 GB.
- The Catalyst demo keeps its models in `~/Library/Application Support/LiteRT-LM`, the same folder as the test runner (until 2026-12 it used `~/Documents/LiteRT-LM`, `LocalApplicationData` on Mac Catalyst, and macOS asked the user to let the app read their Documents folder; `DownloadableFile.DataFolder`).
- Windows, the NPU (2026-12-07): with NVIDIA's TensorRT-RTX (`NvidiaTensorRt`; an RTX GPU, the plugins `bazel_build_litert.ps1`
  builds when it finds CUDA 12.9 and `TENSORRT_RTX_ROOT`, NVIDIA's DLLs from those SDKs), the model list offers "Gemma 4 E2B
  · NPU", "Gemma 4 E4B · NPU" and "Gemma 4 12B · NPU" (the 12B since 2026-12-07: 7.5 tokens/s on an 8 GB RTX 3070 against
  2.5 on the CPU, pictures right; 44 s for a first chat reply) (`ChatModelCatalog`'s `npuAvailable`, `ChatDevicePlatform.NpuAvailable`). The choice is
  remembered (`use_npu_<platform>`); a failed load offers the CPU; the first load shows "Compiling the model for the NPU"
  (about 3 minutes for E2B, the engines then kept next to the model and counted and deleted with it on the Storage page).
  On an RTX 3070 (8 GB): E2B loaded in seconds and answered with a tool call (8 s for the first reply with the chat's
  instructions); E4B fit (6.7-7.8 GB of the GPU's memory), its first reply took 69 s, the next ones 8 and 4 s; the next start loaded
  it in 9 s and answered in 6 s, once `ChatPage` released the model when the window closed (TensorRT-RTX saves its
  runtime cache only then; before, ~105 s at every start). The list shows CPU, GPU and NPU entries together when the
  WebGPU package is in too. Speculative decoding (Gemma 4's MTP drafter) is on for the NPU: up to 2x faster on long,
  predictable answers (E4B 234 against 116 tokens/s), about the same on short ones; not on the GPU, where WebGPU's short
  answers got ~20% slower with it. Details in
  `platforms/windows/README.windows-tensorrt.md`.
- `UnitTest1.TestLiteRtMobilenetGpu` (skipped without the Metal plugin) runs MobileNet through `CompiledModel` with
  `HwAccelerators.Gpu`: the same top class as the Interpreter, max abs diff 0.0015 on an M1.

## The chat agent and its tools

- Every message goes through `Emgu.LiteRT.LM.Chat`'s `ChatConversation`, over `ChatClientBuilder(...).UseFunctionInvocation()`
  on the model's `LiteRtLmChatClient` or the server's client (`ChatPage`'s stable client proxy, so a reloaded model keeps
  the conversation; the server's client comes from the page's `CreateChatClient` override). It replaced a `ChatClientAgent`
  and, for Qwen, `Models.Chat`.
- For Gemma 4 each message passes its tools in `ChatOptions.Tools` (`ChatPage.ComposeOptionsAsync`, `ChatToolMode.Auto`),
  so settings can change them in the middle of a conversation: the page's `ChatSkillSet` asks each feature for its tools
  (`Tools`, or the `ToolGroups` its router turns on when the message mentions them) and instructions. The core tools,
  memories, web search, location and the clipboard are the library's features (`CoreToolsFeature`, `MemoryFeature`,
  `WebFeature`, `LocationFeature`, `ClipboardFeature`); the memories are an `Emgu.LiteRT.LM.Chat.Sqlite`
  `SqliteAgentMemoryStore` over the chat store. Each tool call shows as a step line.
- Always: `get_current_date_time`, `convert_units` and `calculate` (`Emgu.LiteRT.LM.Agents.Calculator`, a recursive-descent
  evaluator: + - * / ^ %, parentheses, pi and e, sqrt/ln/log/sin/.../round/min/max/pow, × ÷ − ·, a trailing % as percent;
  -2 ^ 2 is -4). Small models get arithmetic wrong: Gemma 4 E2B called it for "1234.5 times 678.9" and answered 838,102.05.
- Memories - `remember` and `forget`, with Settings > "Memories about you" > "Remember things about me" on (on by default):
  - Kept in the chats database's `Memory` table (`SqliteAgentMemoryStore`), on the device only. The latest memories, up to 1,200 characters, go into each
    message's `ChatOptions.Instructions`, after the agent's own instructions.
  - `remember` skips a fact whose words (less stop words) are all in one already saved, since the model re-saves known facts
    in other words; the step line then says "Already remembered". Settings lists the memories, with delete.
  - Under a reply, a line names the memories it drew on ("Used a memory: The user is vegetarian."); tapping it lists them with
    delete. The model doesn't say which it used, so `AgentTools.MemoriesUsed` judges by words: a memory with a distinctive word
    in the reply that the message didn't have, or two in the reply. Not for a memory deleted in the same turn. Saved with the
    chat as a step line. Checked on Gemma 4 E2B's replies (Metal GPU, six memories, ten questions): "What should I cook
    tonight?" -> vegetarian, a birthday message -> Mia, a sleep tip -> night shifts, a weekend plan -> Paris and hiking, maths
    and general questions -> none; missed: a Spanish phrase for "learning Spanish" (no shared word). The line and its sheet verified in the app on a Pixel Fold (2026-10-25).
  - Verified: it saved "The user is vegetarian and their daughter's name is Mia." and, in a new chat, answered "Your
    daughter's name is Mia" and suggested a vegetarian dinner.
- `get_current_location`, with Settings > "Share my location" on (off by default):
  - `Permissions.LocationWhenInUse` is asked on first use; then `Geolocation`'s last known position if under 30 minutes
    old, else a low-accuracy fix; then `Geocoding.GetPlacemarksAsync` for "sub-locality, locality, region, country" (online,
    through Apple or Google; coordinates only where it fails, e.g. Windows without a map key). Coordinates are rounded to
    2 decimals, and it all runs on the UI thread.
  - Declared: Android's `ACCESS_COARSE/FINE_LOCATION`, `NSLocationWhenInUseUsageDescription` on iOS and Mac Catalyst, the
    Windows `location` capability.
  - Verified on the arm64 API 35 emulator with a `geo fix`: "The user is in Shibuya, Tokyo, Japan (latitude 35.66, longitude
    139.70)", and "Location services are turned off" when they are.
- With the Web search chip on:
  - `get_weather` (Open-Meteo, no key): its geocoding API for a place name - the whole name, then its first comma-separated
    part - or coordinates, then the current conditions and a 3-day forecast with the WMO weather codes in words. Verified
    for Paris.
  - `convert_currency`, and `read_web_page` (the built-in reader, or Tavily's with a key).
  - `search_wikipedia`: MediaWiki search plus intro extracts, with most of the ~1,500-character budget for the best match.
  - With a Tavily API key (kept in `SecureStorage`): `search_web` and `read_web_page` through Tavily's `/search` and
    `/extract`. Since 2026-10-27 a search asks for 5 results at "advanced" depth (2 credits, so the free plan's 1,000 monthly
    credits are about 500 searches) and gives the model about 2,500 characters of them; before, 3 "basic" results in 1,500
    characters gave Gemma 4 E2B little to go on. A query with news words ("news", "latest", "recent", "update"...) searches
    Tavily's news over the past month (`AgentTools.NewsTimeRange`; "day" for today, yesterday or breaking news, "week" for
    this week), each result with its publication date and the answer starting with today's date; if that finds nothing, an
    ordinary search follows. The tool's description asks the model to put "news" or "latest" in such queries. Checked on
    the Pixel Fold: "the latest news about the James Webb Space Telescope" gave recent articles, where the ordinary search
    had included one dated January 2025.
  - With a Twelve Data API key (free at twelvedata.com: 800 requests a day; kept in `SecureStorage` as
    "twelvedata_api_key", entered under Settings > Web search since 2026-10-27): `get_stock_quote` (the price, the change
    from the previous close, the day's and the 52-week range) and `get_stock_history` ("1 week" to "10 years", or "year to
    date": daily bars up to 3 months, weekly up to 2 years, monthly beyond; the tool works out the change, the high and the
    low and lists up to 12 closes, so the model needs no arithmetic). Both take a ticker or a company name, looked up with
    `/symbol_search` (a US stock or ETF first). The key goes in the request's header, not its URL. `AgentTools.Stocks.cs`;
    `UnitTestStocks` checks the reading of Twelve Data's responses. Checked against the live service with its demo key
    (Apple's quote, its past year and this year so far).
  - Charts: a quote also fetches the day's prices every 5 minutes (one more credit) and a history plots its closes - a
    card above the reply (`StockChartView`, `Emgu.LiteRT.LM.Maui`: the last price and its change, green or red, a line with
    the previous close dashed, the times or dates below and the high and low beside it), from the skill's
    `StockChartReady` (`StockChart`, `Emgu.LiteRT.LM.Agents`, kept with the reply as a saved file of kind "stock_chart" and
    drawn again when the chat is reopened). Checked on Mac Catalyst with the demo key: Apple's day (09:30-15:55), its past
    year, and the day's chart back on reopening the chat.
  - Verified on Mac Catalyst and the iOS simulator (Wikipedia; Tavily wasn't verified - no key).

## Document questions

- "+" > Document attaches a PDF, Word (.docx) or text file to the chat (the library's `DocumentsFeature` in `Emgu.LiteRT.LM.Maui.Documents`
  since 2026-10-26, over the demo's `ChatHistoryStore` and `SearchServices`; `DocumentReader` and the saved-document search are in
  the `Emgu.LiteRT.LM.Agents.Documents` package, `PdfPageRenderer` in `Emgu.LiteRT.LM.Maui`, since 2026-10-25). It shows as a chip above the message box - indexing progress, then e.g. "5 pages · 2 pictures ·
  1 page as image". Its cross removes it, as do New chat and opening a saved chat.
- Reading:
  - `DocumentReader` extracts each PDF page's text with PdfPig 0.1.16 (`ContentOrderTextExtractor`) and its pictures
    (`page.GetImages()`: `TryGetPng`, else the raw JPEG; skipped below 100 px or 4% of the page, and image masks).
  - Pages with fewer than 80 letters or digits of text - scans, vector charts - are rendered with the platform's renderer
    (`PdfPageRenderer`: Android's `PdfRenderer` from a temporary file, PDFKit's `PdfPage.GetThumbnail` on iOS and Mac
    Catalyst, `Windows.Data.Pdf` on Windows - the Windows one is unbuilt and untested).
  - .docx: the paragraphs from `word/document.xml` and the pictures from `word/media`.
  - All images are re-encoded as JPEG of at most 1024 px with Emgu CV. Pictures and page images (at most 24 on desktops, 10
    on phones, page images first) are only indexed when the selected model takes images; only the first 150 pages are read.
- The index uses the shared search model (`SearchEmbedder`, EmbeddingGemma 2 Text Vision by default; downloaded on first use,
  kept while the page is open, released with it). Settings > Embedding model also lists both models on the GPU on Windows
  (WebGPU builds), the Mac (Metal) and Android (OpenCL), falling back to the CPU when the GPU load fails; the first GPU load
  compiles its programs (about 20 s). On a Galaxy S10 (2026-11-01, temporary self-test, the 740M model): 4 photos indexed in
  6.2 s against 29.0 s on the CPU, a 20 s video in 15.8 s against 72.5 s, the same search results; with Gemma 4 E2B also
  on the GPU the app used 4.1 GB (PSS) with 1.1 GB left, and wasn't killed.
- Indexes are saved in the chat database: `ChatHistoryStore`'s `Document` (id = the file's SHA-256 in hex, name, pages, chip
  summary, `Settings`) and `DocumentItem` (each passage's text and location, or each image's bytes, media type, location and
  page flag, with its embedding as floats), plus `Conversation.DocumentId`.
  - Attaching a file whose saved index has the current settings (`IndexSettings`: embedding model file, passage size and
    overlap, image and page limits) loads it instead of indexing: 0.02 s instead of 6.2 s for the test report on an M1.
    `DocumentIndex.AddPassage(text, location, embedding)` and `AddImage(..., embedding)` rebuild a saved index without
    `Build`.
  - Each saved exchange records the chat's document, and opening a saved chat restores it from the database without the
    file (`RestoreDocumentAsync`); passages that its visible messages' contexts already contain are marked as given.
  - Deleting a chat deletes the documents no other chat uses, as does opening the page for documents attached to chats that
    were never saved.
- Each message gets a context: `ChatMessageItem.Context`, saved as `MessageRecord.Context` and given to the model before the
  message text (`ModelText`); the transcript shows only the message.
  - It is excerpts in document order with their pages, up to 1,600 characters with a 4k window or 3,200 with 8k: the whole
    text if it fits; the beginning for summary-type questions; else the best passages and any within 0.1 of the best, with
    the passages of a page the message names first.
  - Passages already given since the last compaction are left out (`_givenPassages`, reset by compaction and new chats),
    except for summary-type questions, which always get the text.
  - If sending the message compacts the conversation, the excerpts are searched again afterwards
    (`RefreshDocumentContextAsync`, `_compactions`). They were chosen before it, so a passage given earlier and then
    summarized away was left out: on a Galaxy Z Fold3, "How many people does the bakery employ?" after compaction got no
    excerpt, and the summary lacked the number.
- For image models, one picture or page image also goes with the message as an attachment:
  - the one on a page the message names; or on the page whose text has a figure caption the message names ("Figure 1"); or,
    for a question about a picture, the one on the best passage's page;
  - else the best image, if it scores at least 0.6 and no more than 0.02 below the best passage (0.52 and 0.08 for questions
    about a picture). An absolute threshold alone failed: a paper's diagrams, full of text, scored 0.62-0.76 against every
    question about it;
  - always for a document of scans only, and never for a summary-type question about a document with text (given one page's
    image with "Summarize this document", Gemma 4 E2B summarized only that page).
- A grey step line says what was used, e.g. "Looked in report.pdf: pages 2 and 5 and the image of page 3" (not counted as a
  tool step).
- Verified:
  - Mac Catalyst, Gemma 4 E2B: a generated 5-page report (text, two photos with captions, a scanned page) - 5/5 answers
    right, including the departure time read from the scanned page, and "What does Figure 1 show?"; "Attention Is All You
    Need" (15 pages) - 5/5 (the heads and d_k, BLEU 28.4, 3.5 days on 8 P100s, Figure 1, the attention formula); a .docx -
    3/3. Indexing took 4.5-14 s on the M1 once the search model was loaded.
  - Pixel Fold, Gemma 4 E2B on the GPU, 4k window: the report's first four questions were right (the scanned page rendered by
    Android's `PdfRenderer`), with indexing 318 s including the first 388 MB download, and 60-140 s per answer (each turn's
    images are encoded on the CPU, the previous message's again too). The fifth failed with LiteRT-LM's "Provided less images
    than expected in the prompt", which led to the thinking fix in [docs/litert-lm.md](../../docs/litert-lm.md). With it,
    all six questions (the five plus a sixth) were right on the phone, the chat compacting twice on the way (questions 4 and
    6): indexing 21 s with the model already downloaded, 60-140 s per answer.
  - Galaxy Z Fold3 (SM-F926W, Snapdragon 888, Android 15, 11.6 GB; Gemma 4 E2B on its GPU through the OpenCL plugin): the
    same six were right after both fixes; model load 4-11 s, indexing 28-42 s, 51-136 s per answer.

## Photo search

- Settings > "Search my photos" (off by default; since 2026-10-26 the library's `PhotoSearchFeature`, `PhotoIndex` and
  `PhotoLibrary` in `Emgu.LiteRT.LM.Maui`, over the demo's `ChatHistoryStore` and `SearchServices`; the place list is embedded in
  the library) asks for photo access:
  - Android: `READ_MEDIA_IMAGES` - a custom permission class, since MAUI's `Permissions.Photos` also asks for videos - plus
    `READ_MEDIA_VISUAL_USER_SELECTED`, and `READ_EXTERNAL_STORAGE` up to API 32.
  - iOS and Mac Catalyst: `NSPhotoLibraryUsageDescription` and PhotoKit, local images only.
  - Windows: the `picturesLibrary` capability and the Pictures folder (unbuilt and untested).
- Indexing, in the background, of the most recent photos (Settings > Search my photos > "Photos to index": 200, 1,000, 5,000 or
  All, the "photos_to_index" setting since 2026-10-27 - by default 1000 on desktops, 200 on phones, `MaxIndexedPhotos`; a
  smaller choice removes the older photos from the index; newest first; thumbnails at
  512 px from MediaStore's `LoadThumbnail`, `PHImageManager` or Emgu CV), with the shared search model:
  - At 140 vision tokens per image - EmbeddingGemma 2's default and higher-quality setting (`EmbeddingModel.EmbedImage(...,
    visionTokensPerImage)` chooses). 70 was 2.3 times faster on an M1's CPU (461 vs 1041 ms per photo) with the same 6/6
    text matches, but sees less detail. `PhotoEmbedding.VisionTokens` records it, so a change re-embeds the photos.
  - It pauses while the chat answers, and shares the model with document search through `SearchEmbedder.Gate`.
  - Embeddings are kept in `ChatHistoryStore`'s `PhotoEmbedding` table (photo id, version, date, floats), so later runs only embed
    new or edited photos (by the library's modification date: MediaStore's `date_modified`, PhotoKit's `ModificationDate`)
    and drop those no longer among the most recent. Turning the setting off deletes them.
  - A pass runs when the page opens, when it is shown again, and when the app returns to the foreground (`Window.Resumed`,
    subscribed when the page's `Window` is set - it is still null in `OnAppearing` when the page is pushed in the Shell), at
    most once a minute.
  - `find_photos` checks its results against the library (`PhotoLibrary.GetExistingAsync`; nothing if photo access was taken
    away), forgets photos deleted since the last pass, and searches again. Verified on the Pixel 8 emulator: a duplicate
    deleted in between dropped out of the results (index 26 → 25), and a photo added while the app was in the background was
    indexed on its return.
- Each photo's details are kept with it (`PhotoEmbedding`: latitude and longitude, `Place` from `PlaceLookup`, camera, size,
  kinds; `DetailsVersion` re-reads them without re-embedding):
  - Android: MediaStore's size, `relative_path` (Screenshots) and `is_favorite`; then the EXIF through AndroidX's
    `ExifInterface` (Android's own `android.media.ExifInterface` returned an empty LensModel) for GPS (which needs
    `ACCESS_MEDIA_LOCATION`, asked for separately and optional, and `MediaStore.SetRequireOriginal`), the camera, the capture
    date (MediaStore's `datetaken` was the file's date for copied photos) and selfies (a LensModel naming the front camera).
    While the locations can't be read, Settings > Search my photos shows a note and "Allow photo locations…"
    (`PhotoLibrary.RequestLocationsAsync`: the permission request, or the app's settings page when Android answers at once
    without asking). On the Pixel Fold (API 37, photo access allowed) Android granted it at once, without a dialog. Once
    the locations can be read, the next pass reads every photo's details again with its embedding kept (the
    "photo_locations_indexed" setting records what the index was built with), so the places appear without re-embedding.
  - iOS and Mac Catalyst: PhotoKit's location, size, favourite flag and subtypes (`Screenshot`, `PhotoPanorama`,
    `PhotoDepthEffect`), the Selfies smart album, and the camera from the image data's `{TIFF}` properties.
  - Windows: `StorageFile`'s image properties (untested).
  - Very wide or tall photos count as panoramas.
- Searching: Gemma 4 always gets `find_photos`, with an instruction to pass the request in the user's words.
  - With the setting off, it returns that photo search is off and where to turn it on (the settings button, or the side
    panel), so the model tells the user. Verified on Mac Catalyst with Gemma 4 E2B: "You can turn on "Search my photos" in the
    settings panel beside the chat".
  - The page parses the request with the indexed photos' places and cameras, filters by the details, then ranks by the
    description - or, without one, lists the 12 most recent matches.
  - It returns photos that stand out: `Emgu.LiteRT.LM.Chat`'s `ChatPhotos.SelectMatches` (since 2026-10-27) keeps a photo
    whose similarity is at least 0.6 and whose lift - the similarity minus its similarity to "a photo" - is at least 0.035
    and within 0.04 of the best lift, up to 8. The old rule (a similarity of 0.6, within 0.04 of the best) showed eight photos
    of walls for "show me cat photos" on the Pixel Fold, which has no cat photos: with nothing to find, ordinary photos score
    0.62-0.65 against any text. Measured with EmbeddingGemma 2 Text Vision at 140 tokens on 18 photos (the repository's test
    photos, and drawn walls, doorways and a screenshot): the right photo's lift was 0.040-0.162, the best photo's with nothing
    to find ("cat", "a car", "food", "a birthday cake", "mountains", "snow") 0.026 at most; `UnitTestPhotoMatches` keeps the
    numbers. Checked on the Fold: "show me cat photos" finds none. (Before, 0.06 below the best let three screenshots of shapes
    through for "a piece of fruit", at 0.63 against the apple's 0.687.) They show as a row of thumbnails above the reply, with date
    and town captions (tap one to see it larger, in a sheet), and the model is told how many were found and when, where and
    with what each was taken.
- Verified:
  - Pixel 8 emulator, 6 test photos among 25: each of six descriptions found its photo first (0.69-0.78, at 70 tokens);
    indexing 65 s including the model download; searches 0.4-1 s. `TestAgentTools` checks that Gemma 4 E2B calls
    `find_photos` for "Show me my photos of the beach".
  - With EXIF-tagged test photos on the emulator (Paris, Arlington, Amsterdam, Santa Cruz, Cape Canaveral, Valencia;
    iPhone, Canon and Pixel; one front-camera selfie): "photos from Paris", "people surfing in California", "photos from
    Spain in summer 2025", "selfies", "photos taken with my Pixel in 2025", "pictures from the USA", "flowers in the
    Netherlands" and "a rocket" each found exactly the right photos, and "photos from Japan" and "screenshots" none.
    Searches by details only take under 60 ms.
  - `TestPlaceLookup`, `TestPhotoRequest` (14 requests against a fixed date) and `TestAgentTools` (Gemma passes "beach
    photos from Spain last summer") cover the parts.
  - Not tried on a real phone's library yet.

## Video moments

"+" > Video Library / Video File attaches a video to the chat to search it: "when does the dog jump in?" finds the moments and shows them. This is the library's `VideoMomentsFeature` over `Emgu.LiteRT.LM.Models`' `VideoMomentIndex`, the way Google AI Edge Gallery's Video Moment Finder does it (see `docs/litert-lm.md`).
- **Attaching:**
  - The demo's `DemoAttachmentSource` hands the picked file's path to `AttachVideoAsync`. It doesn't read it into memory: a picker that gives only a stream is copied to the cache first.
  - The feature copies the video into `AppDataDirectory/video_moments/<sha1>.<ext>`, named by its content, so the same video is copied and watched once. A private chat's copy goes in the cache instead and is deleted with the chat.
  - Videos up to 5 minutes (`ChatVideos.MaxDurationMs`); a longer one is refused in the status line.
  - The chip above the message box shows "Watching the video... 40%", then the length and "seen and heard" or "seen". Its ✕ removes the video.
  - A saved chat remembers its video (the setting `video_chat_<id>` = file|name) and gets it back when reopened.
- **Watching:**
  - `VideoSource` (`Emgu.LiteRT.LM.Maui`) reads frames and sound with each platform's own decoders:
    - Android: `MediaMetadataRetriever.GetScaledFrameAtTime` with `Option.Closest` for frames (the frame at that time; `ClosestSync`'s key frame was seconds away in the test video, so on the S10 the shuttle and the surfers were both found at 00:10-00:20); `MediaExtractor` + `MediaCodec` for the sound, mixed to mono and averaged to 16 kHz with `BoxResampler`.
    - iOS and Mac Catalyst: `AVAssetImageGenerator` (a key frame within 0.5 s) for frames; `AVAssetReader` for the sound, which outputs 16 kHz mono PCM itself.
    - Windows: `MediaComposition.GetThumbnailAsync` for frames; `MediaTranscoder` to a 16 kHz WAV for the sound.
  - Frames are 512 px JPEGs. The sound is read only when the search model hears (Multimodal 740M); with Text Vision it's frames only.
  - Each 2 s window is embedded through the shared `SearchEmbedder` with `IIndexingWorkload.RunEmbeddingAsync`: the gate is taken for one window at a time, and indexing pauses while the device is hot or its battery is low.
  - The work is `BackgroundWork` ("Watching the video", with Stop), so it goes on with the app in the background on Android. The index is saved next to the copy as `<sha1>.<search model file>.vmi`; another search model watches the video again.
- **Searching:**
  - `find_video_moment` comes with every message while a video is attached, with its instructions, and not otherwise. A routing group's stub would cost every chat's messages: it put the per-message tool budget over its limit (`EveryMessageCarriesLittle`).
  - With the first message after attaching, the model is told the video's name and length (`ChatVideos.Context`).
  - The tool ranks the windows (the best 5, merged into moments) and keeps the moments within 0.04 of the best, at most 4 (`ChatVideos.CountShown`).
  - It shows them in a card: a 320 px frame of each with a play mark and "01:04–01:08". The model gets their times and is told it can't see the video (`ChatVideos.Reply`).
  - While the video is still being watched, the windows done so far are searched and the reply says how much.
  - The card is saved with the reply as a `ChatSavedFile` ("video_moments", JSON with the thumbnails) and restored with the chat.
- **Playing:** tapping a moment opens the sheet with `InlineVideoView` playing from it, with Pause/Play and "From 01:04 again". `InlineVideoView` now has a handler on every platform:
  - Android: VideoView;
  - iOS and Mac Catalyst: AVPlayer in an AVPlayerLayer;
  - Windows: MediaPlayerElement.
  
  If the copy was deleted (Settings > Storage > "Searched videos"), the sheet says so.
- **Checked in the iOS simulator** (iPhone Duo, iOS 27.1, 2026-10-29), with a synthetic 30 s video: six 5 s scenes of the test pictures (tulips, dog, space shuttle, surfers, Grace Hopper, apples), with "have a wonderful day" spoken at 20 s and LiteRT-LM's speech sample at 25 s. A temporary self-test attached it and searched.
  - Multimodal 740M watched it, seen and heard, in 19.6 s. Searches took 90-250 ms.
  - Each query's first moment was its scene: "tulip flowers" 00:00-00:06, "a dog" 00:04-00:10, "a space shuttle launch" 00:08-00:16, "people surfing on waves" 00:14-00:20, "a woman in a military uniform" 00:18-00:26, "a red apple" 00:24-00:30.
  - "Someone saying have a wonderful day" found 00:20-00:22, where it is said.
  - Before `CountShown` every search also showed one or two other scenes. After it, only "a dog" did (the apples, 00:24-00:28).
  - Opened again, the saved index loaded in 0.8 s.
- **On an iPad Air M4** (2026-11-04, the same video and queries, a temporary self-test through `VideoSource` and `VideoMomentIndex`): watched, seen and heard, in 7.8 s; every query's first moment its scene, "have a wonderful day" at 00:20-00:22; searches about 50 ms.
  - The sheet played the copy from 00:05 to the end.
- **Checked on Mac Catalyst** (M-series Mac, macOS 27, 2026-10-30) with the same video and self-test, on the CPU.
  - Multimodal 740M watched it in 17.7 s and found the same moments as in the simulator, including "have a wonderful day" at 00:20-00:22. "A dog" again also showed the apples.
  - Text Vision 440M watched the frames only in 16.0 s. The six scenes were found the same way (surfers at 00:12-00:20). "Someone saying have a wonderful day" can't be heard, so it showed three weak moments, the best 00:20-00:26 (Grace Hopper).
  - Searches took 120-220 ms. Each model keeps its own index beside the video's copy (`<sha1>.<model file>.vmi`).
  - The sheet played the copy from 00:05.
- **Checked on the Galaxy S10** (SM-G973W, Android 12, 2026-10-30) with the same video and self-test, on the CPU.
  - Multimodal 740M watched it, seen and heard, in 227 s, and found what the Mac did: each scene, and "have a wonderful day" at 00:20-00:22. "A dog" showed only its scene.
  - Text Vision 440M watched the frames only in 144 s. The six scenes were found ("a dog" at 00:04-00:14), and the speech query showed three weak moments.
  - So a 5-minute video takes about 25 min (Text Vision) to 40 min (Multimodal) on this phone. Searches took 0.9-1.8 s.
  - The sheet played the copy from 00:05.
- **Checked on the Galaxy Z Fold 3** (SM-F926W, Android 15, 2026-10-30), the same way.
  - Text Vision 440M watched the video in 239 s and Multimodal 740M in 335 s, the phone reaching thermal status 3 (severe) both times. Both found what the S10 did, and Multimodal found "have a wonderful day" at 00:20-00:22. "A dog" also showed the apples.
  - The notification read "Watching the video... 6%" while it watched. The sheet played the copy from 00:05 to the end.
  - Searches took about 7 s while photo search was indexing the phone's photos: each search waited for the shared search model's one-slot gate behind the background embeddings (photo indexing takes it for one photo at a time, several seconds there). With photo search off they took 0.7-1.0 s. Fixed by searches going first (see "Search my videos", 2026-10-30).
- **Not checked yet:** the Pixel Fold, Windows (built only on the Mac for Catalyst, iOS and Android; the Windows code isn't compiled here), picking from the photo library, a real video, a video longer than a minute, and a chat reopened with its cards.

## Search my videos

Settings > "Search my videos" (off by default; the library's `VideoSearchFeature`, `VideoLibraryIndex` in `Emgu.LiteRT.LM.Chat` and `VideoLibrary` in `Emgu.LiteRT.LM.Maui`, 2026-10-30) indexes the device's newest videos in the background with the shared search model, and the find_videos tool shows the matches; it is "Video moments" for a whole library.
- **Reading the library** (`VideoLibrary`):
  - Android: MediaStore videos (READ_MEDIA_VIDEO on 13+; READ_EXTERNAL_STORAGE before), ids are content:// URIs, which `VideoSource` and `InlineVideoView` open directly.
  - iOS and Mac Catalyst: PhotoKit videos ("phasset:" + the local identifier), opened as AVAssets with network access off, so videos only in iCloud are skipped and counted as unreadable.
  - Windows: the Videos folder and its subfolders.
- **Indexing, sparsely** (`VideoLibraryIndex`): a video's full-density index (2 s windows of 2 frames) takes about 7.5 min per minute of video on a Galaxy S10, too slow for a library, so each video gets one 2 s window every 10 s (`VideoMomentIndex.StrideMs`) with one frame (512 px, 70 tokens) and, with Multimodal 740M, its sound - the first 10 minutes (`MaxWindows` 60). The sound is read once per video up to there (`VideoSource.ReadAudioAsync(untilMs)`) and sliced per window.
  - Newest first, up to "Videos to index" (20, 100, 500 or All; 20 on phones, 100 on desktops); videos gone or past the limit are dropped, edited ones (a new version) or another search model's are indexed again. A video's windows are saved together once it is done (the `VideoEntry` and `VideoWindow` tables), so a stopped pass redoes at most one video.
  - "Index videos only while charging" (on by default on phones), the workload's heat and battery rules, and no embedding while the chat model replies. A `BackgroundWork` notification ("Indexing your videos · Indexing video 2 of 4", with Stop on Android) while it runs.
  - Storage lists "Video search index".
- **Searching** (find_videos): its tool joins photo search's group (a group of its own would have pushed every message's tool text over its budget; with both, 4,488 of the 4,500 characters), with the video words ("video", "clip", "footage"...).
  - The request is read by the photo parser for its dates; what it takes for a place or kind goes back into the description. The parsed description and the request as said are both embedded, and each video is judged by the one it stands out most for: its best window's similarity minus that window's similarity to "a video" (the lift) must be at least 0.02 (`ChatVideoLibrary.MinLift`; photos need 0.035 - a video's windows are all closer to "a video"), its score at least 0.6, within 0.04 of the best video's lift, at most 6 videos.
  - A video's moments are its windows within 0.04 of its best, merged within 10 s.
  - The card: a strip of the videos, each with the frame of its best moment (read from the video then; the index keeps only a first-frame thumbnail), "00:20 · yesterday"; tapping one plays it in the sheet from that moment, with "Find the exact moment", which exports a copy (Android: from the content URI; iOS: AVAssetExportSession passthrough) and attaches it to the chat for "Video moments"' full-density search. The card is saved with the reply and comes back with the chat.
- **Searches go first.** `SearchEmbedder` now has a `SearchFirstGate` (`Emgu.LiteRT.LM.Agents`): searches take it with `EnterSearchAsync`, background indexes (`RunEmbeddingAsync`) with `EnterBackgroundAsync`, which doesn't start an embedding while a search waits or runs, or while the chat model replies (`HoldBackground`). A search waits at most for the embedding already running. Every search (photos, documents, past chats, video moments, videos) uses it.
- **Checked** with four synthetic 30 s clips made from the test pictures (a dog; the space shuttle with "have a wonderful day" spoken at 10 s; surfers then tulips; Grace Hopper with LiteRT-LM's spoken question), EmbeddingGemma 2 Multimodal 740M, a temporary self-test, 2026-10-30:
  - iOS simulator (iPhone Duo, iOS 27.1; the clips added with `simctl addmedia`): indexed in 12 s; searches 120-170 ms. "find the video of my dog", "a space shuttle", "the clip where someone says have a wonderful day" (the shuttle clip, at 00:10, by its sound), "tulip flowers" (00:20), "people surfing", "a woman in a military uniform" each showed only their clip; "a cat playing the piano" nothing. The sheet played the Photos video; "Find the exact moment" exported it in 0.3 s, watched it in 18.9 s and found "have a wonderful day" at 00:10-00:12.
  - Galaxy S10 (the clips pushed to Movies/EmguTest and media-scanned, "Videos to index" 4): about 31 s per clip (a minute of work per minute of video), the notification as above; a search during indexing took 1.8 s; the same seven results, 1.4-2.4 s each (two wordings and the moment's frame); playback from the content URI; "Find the exact moment" in 0.6 s, watched in 193 s, 00:10-00:12.
  - Pixel Fold (Android 17, the same setup with `READ_MEDIA_VIDEO` granted, on battery, photo search on too): about 18 s per clip, 77 s for the four; a search during indexing took 1.5 s (with only one clip indexed, not the dog's, so nothing was shown, as it should be); the same seven results, 1.2-1.9 s each - the dog, the shuttle and Grace Hopper at 00:00 rather than later (their windows score alike: each clip shows one still picture); "Find the exact moment" attached in 0.2 s, watched in 135 s (no index yet, unlike the S10), 00:10-00:12.
  - Before the two wordings, "a woman in a military uniform" missed: the photo parser made it "woman military uniform", 0.022-0.033 above the baseline, against 0.053-0.064 as said.
- **Not checked yet:** a real library (the thresholds come from four synthetic clips), Mac Catalyst (it would read the Mac's Photos library), Windows (not compiled here), the Z Fold 3, iCloud-only videos, and a video edited after indexing.

## Image generation

- Settings > Image model (2026-11-01): the library's `ImageFeature` draws with an `IImageModel` the app lists
  (`ModelOptions`, kept in the "image_model" setting). The demo offers LiteRT-LM's Bonsai Image 4B (the default) and
  FLUX.2-klein 4B through `OmniImageModel` (`Emgu.LiteRT.LM.Models`' `TextToImageModel`, `libomniextern`), each on the CPU
  and - on Mac Catalyst, Android and Windows (when the GPU runtime package is in the build: `WINDOWS_WEBGPU`) - the GPU, then Z-Image-Turbo.
  Both omni models draw 256 x 256 in 4 steps from one 4.3-4.7 GB file plus a cache folder of ~3.6 GB per backend; on an
  M1 Bonsai takes 24 s on the CPU and 11 s on Metal (`Emgu.LiteRT.Models/MODELS.md`). On Mac Catalyst the demo also
  offers "Bonsai Image 4B 512" (GPU and CPU; on Windows with the GPU runtime the GPU choice only, 13-15 s a picture on an RTX 3070, about 5.2 GB of video memory): Emgu's repackaging for 512 x 512 from its public S3, 25 s on Metal and 66 s
  on the CPU. They draw a picture in one call,
  so the tile shows "Drawing the picture (12 s)" instead of the steps, and Stop leaves the picture to finish in the
  background (thrown away). Switching models lets the old one go and asks before downloading the new one; each model is
  its own Storage row (`StorageModel.Image` with its cache folder; Z-Image-Turbo's folder as before), and deleting the
  chosen one turns image generation off. The PNG's Software text and the enlarged picture's caption name the model and
  its steps. A GPU choice whose load fails falls back to the CPU (`OmniImageModel.GpuFailure`) and the status line says
  so once. On a Galaxy S10 (2026-11-01, driven by uiautomator): the five choices listed, the GPU choice kept across
  Settings, the switch on without asking (the model copied from the Mac), "Draw a red fox sitting in the snow" with Gemma
  4 E2B on the GPU drew the fox in 319 s on the CPU after the GPU (Adreno 640) ran out of memory, beside the chat model
  (peak PSS 4.9 GB, no kill); the caption read "Seed ... · Bonsai Image 4B, 4 steps".
- iOS on the GPU (2026-11-04, LiteRT's Metal accelerator; the same iPad): Bonsai Image 4B 8-9 s a picture (19 s for the first load, which builds the GPU caches) and FLUX.2-klein 10 s, so iOS offers both "· GPU"; Z-Image-Turbo was killed by iOS while compiling its graphs for the GPU, so it stays on the CPU there. Bonsai 512 on the iPad's GPU drew in 21-26 s (the CPU 56-69 s), so iOS devices with 12 GB of memory or more also list "Bonsai Image 4B 512 · GPU" (`LargeMemoryDevice`).
- iOS (2026-11-04, an iPad Air M4, through the app's `IImageModel` in a temporary self-test, on the CPU): Bonsai Image 4B loaded in 5.9 s and drew in 21 s, FLUX.2-klein 4B in 9.0 s and 22 s (3.9 GB of caches each), Z-Image-Turbo 48 s for the first picture (9.8 GB of caches) and 19 s after; the pictures right. Only with the memory entitlements (`Platforms/iOS/Memory.entitlements.plist`, the App ID `com.emgu.litert`): without them iOS allowed 5 GB and the first picture failed to map its cache ("Cannot allocate memory"); with them 12.2 GB, at least 10.5 GB left while drawing.
- Windows (2026-11-02, an RTX 3070 8 GB): `libomniextern.dll` is in the app, so the Bonsai and FLUX.2-klein choices are listed, and with the GPU runtime their "· GPU" choices too. In the demo (Gemma 4 E4B on the GPU, Think on) "Draw a red fox sitting in the snow at sunrise" drew the fox on the GPU ("18 s" under the picture; the next one 38 s: the chat model and the image model share the 8 GB card), and FLUX.2-klein on the GPU loaded from its caches in the background after it was chosen. Numbers in `Emgu.LiteRT.Models/MODELS.md`.
- Z-Image-Turbo on the GPU (2026-11-02): Settings > Image model also lists "Z-Image-Turbo · GPU" on Windows with the GPU runtime. `ZImageTurbo` compiles the nine graphs every step runs for the GPU when it loads (the first time about 2 minutes, the tile and Settings say so: `ZImageTurboImageModel.FirstLoadEstimate`) and keeps them there - about 5.5 GB of video memory, a picture in 4-5 s instead of 2 minutes on the CPU; the graphs that don't fit the free video memory (`GpuMemory`: DXGI, this process's budget less what it uses, so a chat model on the same GPU counts) run on the CPU and the page's status line says so once (`ZImageTurbo.GpuFailure`). It shares Z-Image-Turbo's files and Storage row with the CPU choice, and adds 5.6 GB of compiled programs (`gpu-cache/`, about 15 GB of caches in all, deleted with the model). The image model on the GPU is let go of when another chat model is chosen or the chat model is reloaded (`ChatFeature.OnModelChanged` and the new `OnModelReloadingAsync`): the chat model's GPU load then has the room, and the image model loads again from its program cache (about 40 s) with the next picture. Any image model on the GPU (Bonsai, FLUX.2-klein, Z-Image-Turbo) is also let go of after 3 idle minutes (`ImageFeature.GpuIdleRelease`, null keeps it loaded), so its 5 GB of video memory isn't held for the rest of the session (2026-11-05; watched in the demo with a 20 s test timeout: Z-Image GPU, video memory 7.4 to 3.2 GB 20 s after the picture, the next picture 48 s with the reload). Numbers and findings (FP32 needed, int8 kept, running out of video memory aborts the process): `Emgu.LiteRT.Models/MODELS.md`.
- The first load of an image model (2026-11-02): LiteRT-LM compiles the model's graphs for the backend on the first load and keeps them in the caches, and on a Windows GPU that took about 10 minutes (a Mac's GPU 30 s) with nothing on screen. `ImageFeature` now shows it: the picture's tile is there from the start with "Preparing the image model for the first time: up to about 10 minutes (3 s). It happens once; the picture follows." counting every second (then "Loading the image model (N s)..." when the model has loaded before, then "Drawing the picture (N s)"), Stop works during the load (the load goes on and is kept for the next picture), and Settings > "Image generation" shows the same text and elapsed time while it loads, "Ready. The first picture prepares the model first: ..., once." before the first load, and "Ready" after. A choice that hasn't done its first load is loaded in the background when it is chosen or the feature is turned on (or its download ends), with the page's status line "Preparing the image model: the first time takes up to about 10 minutes. You can go on chatting." and "The image model is ready." at the end. "Done its first load" is the `image_prepared_<choice>` setting plus the cache folder still existing (`IImageModel.CachesExist`; deleting the model's files resets it); `IImageModel.FirstLoadEstimate` is the wording ("up to about 10 minutes" on a Windows GPU, "about a minute" on other GPUs, "a few minutes" on the CPU, null for Z-Image-Turbo). The picker's GPU descriptions say it too (`GpuFirstLoad`). Checked by UI Automation with screenshots: the tile's text and ticker, the picker text, the warm-up status.
- Before that, Settings > "Image generation" (off by default; the library's `ImageFeature` in `Emgu.LiteRT.LM.Maui.Images` since
  2026-10-27, its PNG written by `Emgu.LiteRT.Models`' `PngEncoder` instead of Emgu CV; the demo gives it its model
  selector and a Save As dialog) asks before downloading `Emgu.LiteRT.Models`'
  `ZImageTurbo` (10.6 GB) to its default folder, `LocalApplicationData/Z-Image-Turbo` (`~/Documents/Z-Image-Turbo` for the
  Catalyst app - on this Mac a link to the data volume), with progress in the settings. An interrupted download resumes on
  the next start; Storage deletes the model.
- Gemma 4 then gets `generate_image` (with `ChatImageGeneration`'s instructions). The page checks the description's length
  (`CountPromptTokens`, at most 24 tokens - if it's too long, it asks the model for a shorter one), draws 8 steps with a random
  seed on the CPU, and shows a 220-point tile above the reply (a spinner with the stage and the seconds while drawing; tap it
  to see it larger, in a sheet).
- The PNG is saved with the reply as an attachment of kind `generated` and restored above the reply when the chat is
  reopened, but never put in the message's `Attachments`, so the model, the token estimate and summaries don't see it.
- Like `find_photos`, the tool is offered with the setting off, and then tells the model where to turn it on (or that the
  model is still downloading).
- The tool's first result text ("...shown to the user above your reply. You can't see it: say briefly what you drew...") made
  Gemma 4 E2B end its turn without any answer, twice in a row. Asking for "one short sentence that says what you drew, e.g.
  "Here is ..."" fixed it.
- The enlarged picture (`ShowGeneratedImageLarge`, TODO item 17) shows its description and seed - kept in the PNG as iTXt
  chunks (`Emgu.LiteRT.Models`' `PngMetadata`), so saved chats and files have them - with "Draw it again" (which sends "Draw
  this again, using exactly this description: ..."), "Add to Photos" (the library's `PictureGallery` since 2026-10-26: MediaStore on Android, add-only
  PhotoKit with `NSPhotoLibraryAddUsageDescription` on iOS and Mac Catalyst, the Pictures folder on Windows), "Share..." and
  "Save image...".
  - Tried on an iPad Air M4 (iOS 27.2, 2026-11-16, Gemma 4 12B drawing with Bonsai Image 4B 512): "Share..." opens the iOS share
    sheet for the PNG (nothing was sent), "Save image..." opens the Files save dialog ("generated-image-...", On My iPad;
    cancelled), and "Add to Photos" asked for the add-only Photos permission (tapped by the user, not by the test), then the
    sheet said "Saved to Photos". Not tried: Windows, an iPhone (no image model fits there).
- iOS: `Emgu.LiteRT` uses `LiteRt.framework` there, and the model folder (the app's Documents; `LocalApplicationData` on
  iOS) is excluded from iCloud backups (`NSUrl.IsExcludedFromBackupKey`).
  - Verified in an iPhone 18 Pro simulator (iOS 27) with the models linked in from the Mac: two 8-step pictures, and Gemma 4
    E2B drawing through the chat, at ~205-225 s per picture there - about 10 times slower than the Mac's CPU with the weight
    caches in use, probably XNNPACK picking slower kernels in the simulator. Not tried on an iPhone (memory: the text encoder
    maps 3.5 GB).
  - In Mono's interpreter, which iOS Debug builds use for hot reload, the second picture crashed: an
    `ArrayTypeMismatchException` (`RunGraph`'s returned `float[]` came back as the `finally` block's `TensorBuffer`) and,
    with that worked around, a SIGSEGV in `mono_interp_exec_method`. Tiering wasn't the cause (`--interp=-tiering` changed
    nothing). Ahead-of-time compiled code drew picture after picture, so the demo sets `UseInterpreter=false` for iOS (Debug
    builds compile ahead of time too; no hot reload).
  - That needed the demo's `System.Drawing.Common` exclusion (Emgu.CV.Models' netstandard2.0 dependency, whose
    `System.Private.Windows.Core.dll` crashes Mono's AOT compiler with exit code 139) on iOS as well as Android; iOS Release
    builds had been failing that way.
- Verified on Mac Catalyst with Gemma 4 E2B (temporary self-test): "Draw a red fox sitting in fresh snow, in watercolor
  style." and "Can you paint a lighthouse at sunset?" were drawn and answered ("Here is a lighthouse at sunset, dramatic
  lighting, painterly style."), saved, and shown again on reopening. Not yet tried on Android or Windows.

## Photo effects

- "Blur the background of this photo" (since 2026-10-28; `Emgu.LiteRT.LM.Maui.CV`'s `PhotoEffectsFeature`, the router's
  `photo_effects` group - "blur", "bokeh", "portrait mode"...): the model calls `blur_photo_background` (an image reference
  and "light", "medium" or "strong"); the feature takes the message's photo, or the latest one in the chat for a follow-up
  ("make the blur stronger"), estimates its depth with Depth Anything V2 Small (`DepthEstimator`, a 27.7 MB download on
  first use into the app's cache folder, GPU at FP16 when it passes its check) and blurs what is behind the subject
  (`DepthEffects.BlurBackground`). The photo is shown above the reply (tap: large, with "Save photo..." - the demo's Save As
  dialog, as for snapshots) and kept with the reply (saved file kind `edited_photo`, not given to the model).
- Verified on Mac Catalyst with Gemma 4 12B (GPU): the yoga photo blurred in one call, then "Make the blur stronger" reused
  it with "strong"; both photos saved with their replies and shown again when the chat is reopened. The first call took
  ~85 s with the model's thinking and the depth model's download.
- On the Pixel Fold with Gemma 4 E2B (GPU), the surfers sample: the depth model passed its GPU check (OpenCL, FP16), and
  each blur took 0.5 s ("Background blurred in 0.5 s (GPU)" under the photo); the follow-up "Make the blur stronger" worked
  too. E2B answers with the tool's result itself - word for word with a longer result that had an example reply - so
  `AgentTools.PhotoBackgroundBlurredResult` starts with the sentence the user should read ("Here is your photo with its
  background blurred (medium blur) - I can make the blur lighter or stronger.").

## Your own server

- Settings > "Your own server" (the library's `ServerFeature`, in `Emgu.LiteRT.LM.Maui.OpenAI` since phase C, 2026-10-26; the
  its own remote option, id "Server", is last in the model list) takes an OpenAI-compatible server's address ("host:port" gets
  `http://` and `/v1`), an optional API key (kept in `SecureStorage`) and one of its models (`GET /models`). LM Studio's
  `/api/v0/models` adds the model type - embeddings are left out, `vlm` takes images - and a loaded model's context length;
  otherwise 4096 is assumed until the first reply loads it. The feature is the option's `IRemoteChatModel`
  (`ChatModelOption.Remote`): the library page connects through it before the first message, makes the client, drops the
  reasoning option it rejected, writes the summaries and answers `AskModelOnceAsync` - the demo's page overrides nothing for it.
- "Your server" in the model list (not one of the catalogue's models: it's index `Models.Length`, and saved chats record
  `Server`) chats through the same conversation, tools and compaction as Gemma 4, over `Microsoft.Extensions.AI.OpenAI`'s
  `IChatClient`. Its version 10.10.1 turns the servers' `reasoning_content` into `TextReasoningContent`, so thinking shows as
  it does for local models.
- The Think chip is sent as `reasoning_effort` (medium or none; LM Studio honours both, `none` giving 0 reasoning tokens). A
  server whose 400 response names it gets the message again without it, and no more for that address
  (`ServerRejectedReasoning`, through `IRemoteChatModel.ShouldResend` - the page's `ShouldResend`, asked by `ChatView.DefaultSendAsync`'s
  `ResendRequested` and the demo's send loop); the message is sent again into the same reply (`ChatConversation.RegenerateAsync`), so nothing
  is duplicated. A model that doesn't take images (`llm` in LM Studio's list) has the attach button and the pending images
  dropped (`IChatPageHost.ModelCapabilitiesChanged`). Checked on Catalyst with a mock server (the scratchpad's
  `mock_openai_server.py`: the model list, a 400 for `reasoning_effort`, streamed replies): connect in the settings, the row
  in the model list, a reply after the resend, a second message without the option, the chat saved under "Your own server".
- Token counts are estimated (`ApproximateTokens`: ~3.5 ASCII characters a token). Summaries are written by the server's
  model without thinking, and allowed `SummaryMaxTokens` + 1600 tokens in case it thinks anyway: LM Studio runs Gemma 4 with
  thinking on by default, which used up 400 tokens before any summary came out.
- Voice messages and the voice chat are sent as text, written down by the platform's speech recognizer (`SpeechRecognizer`,
  which was the demo's `SpeechToText.cs`; also used for the Qwen models, which don't take audio):
  - Android 13+: `SpeechRecognizer` reads the recording from a pipe (`EXTRA_AUDIO_SOURCE`), fed at recording speed, then
    0.6 s of silence and `StopListening`, falling back to the last partial results, with one recognizer per recording -
    Google's on-device recognizer dropped words when given the audio at once, didn't end at the pipe's end, and passed a
    reused recognizer's late results on. Verified on a Pixel Fold with a voice message to LM Studio.
  - iOS and Mac Catalyst: Apple's Speech framework (built, not yet run; it asks for permission on first use). Not on Windows.
- Verified on Mac Catalyst (temporary self-test) against a mock server and LM Studio on a Windows PC
  (`google/gemma-4-26b-a4b-qat`, 16k context read from `/api/v0/models`): a tool call (`get_current_date_time`), the
  conversation carried on, an image (the tulips described), compaction and the summary used afterwards, thinking shown with
  Think on and none with it off, and (mock) a wrong address and a server rejecting `reasoning_effort`; 5-60 s per answer.
- Also works on a Pixel Fold, which needed `android:usesCleartextTraffic="true"` in the Android manifest: such servers are
  plain `http://` at an address the user types, which Android blocks by default (on iOS and Mac Catalyst, ATS exempts IP
  addresses and unqualified host names).
- Requests to the server go through `ServerRetryHandler`, which sends a request that failed without a response once more
  after the app is back in front (`Window.Stopped`/`Resumed`). On a Galaxy S10 the connection ended ("unexpected end of
  stream") when Google Maps, opened by `open_directions`, came to the front, and the reply was lost. (The retry itself hasn't
  been seen to run.)

## Serving the Mac's model

- Since 2026-11-05 (TODO item 29): on the Mac, Settings > "Serve this model on the network" serves the chat's model (the
  page's own client: the Mac's chat and the phones take turns) over an OpenAI-compatible API on port 11435
  (`Emgu.LiteRT.LM.Server`), announced with Bonjour by the Mac's name. "Pair a phone" shows a 6-digit code for 5 minutes;
  the settings list the paired phones with their last request, and Remove ends a phone's token ("This device isn't paired
  with the server (any more)"). macOS asks the first time for Local Network (System Settings > Privacy & Security > Local
  Network): without it the phones' connections opened but were never answered, while 127.0.0.1 worked.
- On the phone: Settings > Your own server > Find a Mac lists the Macs serving (with their model), asks for the code, and
  sets the server up (its address, the token); the model list then shows "Gemma 4 E2B on MacMini M1 2020 (7)". Tools run on
  the phone. When the Mac's address changes, the phone finds it again by its name before giving up.
- Verified (Mac mini M1 serving Gemma 4 E2B on Metal; a Galaxy S10 over Wi-Fi): Find a Mac found it, the code paired it, "What
  is 12 times 7?" called `calculate` on the phone and answered 84 in 18 s (with the connection), the follow-up "divided by
  4" in 5 s (the conversation carried over). `curl` from the Mac: a streamed reply in 4 s.
- Since 2026-11-10 it also serves the Mac's search model at `POST /v1/embeddings` (OpenAI's shape, plus `input_type`
  "query" / "document" for EmbeddingGemma's prefixes), listed in `GET /v1/models` with `"type": "embeddings"` and named by
  its file. A phone offers it in Settings > Embedding model ("<Mac> · <model>"); chosen, past-chat and document search embed on
  the Mac and no search model loads on the phone, and photo and video search are off (text only). The same model file on both
  keeps the phone's indexes. Verified on the Galaxy S10 with the Mac mini: past chats indexed and found through the Mac.
- Since 2026-11-10 it can serve the Mac's image model too (`POST /v1/images/generations`, OpenAI's shape plus "seed"), while
  image generation is on there and the model downloaded; a phone offers it in Settings > Image model ("<Mac> · Bonsai Image
  4B"), nothing to download. Verified on the Galaxy S10: a fox drawn by Bonsai Image 4B on the Mac's GPU came back in 22 s.
  While a picture is drawn the reply gets a space every 2 s (`ChatServer.DrawingKeepAlive`; JSON allows it before the
  object), because HttpListener only tells that a client went away when it writes: a phone that stopped waiting is found
  within seconds and its picture stopped - one still waiting for the model (behind the Mac's own picture, or the model
  loading) isn't drawn; Bonsai and FLUX, which can't stop mid-picture, finish one already started and throw it away. The
  status (200) goes with the first space, so a failure after it is only in the body's `{"error": ...}`
  (`ServerImageGenerator` reads it). One picture is drawn at a time on the Mac: a phone's asked for while the Mac draws its
  own waits for it (up to the phone's 20 minutes). Verified on the Galaxy S10 with the Mac's Bonsai GPU: Stop tapped 2 s into
  a picture, the Mac's "Drawing a picture for <phone>..." cleared about 3 s later (an unstopped picture took 15 s).
- A Mac that isn't answering (asleep, its app stopped, at another address) fails within seconds instead of the system's
  minutes: connections give up after 6 s (`ServerReachability`), the message names the Mac ("... isn't answering - it may be
  asleep or on another network ..."), nothing is sent again, and the model list's row says when it last failed until the next
  connection. Tried on the Galaxy S10 by quitting the Mac's app; a Mac really asleep wasn't tried.
- What a paired Mac serves besides its chat model (its search and image models) is read when the phone connects, when the
  app comes back to the front and after each reply from the Mac: image generation turned on there shows up in the phone's
  Settings > Image model without pairing again.
- Verified on the iPad Air (iPadOS 27.2): iOS's Local Network prompt on the first Find a Mac (a search running while it
  is up finds nothing; the next one finds the Mac), pairing ("iPad" in the Mac's list: iOS gives apps the generic device
  name), "What is 12 times 7?" through the Mac in about 10 s, and a fox from the Mac's Bonsai Image 4B (GPU) in 27 s.
- On iOS the first Find a Mac that finds nothing looks again for about 28 s ("allow Local Network if iOS asks"), once
  (`server_searched_before`), so answering the prompt doesn't need a second tap; the pairing code is typed on the number
  pad.
- Two phones at once (the Galaxy S10 and the iPad, sent within 3 s of each other): each reply went to the phone that asked
  ("12 times 7 is 84" with the S10's calculator in about 40 s, "The capital of France is Paris" with the iPad's Wikipedia
  search in about 55 s - the Mac answers one at a time), and two pictures asked for together came back one after the other
  (the Mac draws one at a time): a lighthouse on the iPad in 28 s, an owl on the S10 in 44 s, having waited for it.
- A chat doesn't wait for another phone's picture: with two pictures being drawn for two test clients (curl, paired with the
  Mac's code), a chat sent 5 s in was answered at 14-18 s while the first picture went on to 22-24 s and the second to
  37-39 s. The Mac's status line lists every request still running ("Drawing a picture for Test A, drawing a picture for
  Test B, answering Test A...") and the page stays busy until the last ends (`ServeModelsFeature.BeginRequest`); before,
  each request set the line and the first to end cleared it and the busy mark, so the line said the wrong phone and was
  blank while a picture was still being drawn.
- A picture and a recording from the phone (the Galaxy S10, the Mac on Gemma 4 E2B GPU): "Sample: surfers" with "What is in this
  picture? One sentence." - "Three men are walking along a wet beach, each carrying a surfboard." in 17 s; a 2 s WAV asking
  "What is the capital of France?" (Attach > Audio File, no text) - "The capital of France is Paris." in about 19 s. The
  phone offers Audio File only for a model that hears audio, and sends the recording itself (as a voice message is), not a
  transcript: the Mac's Gemma heard it.
- The model list names the Mac's model ("Gemma 4 E2B on MacMini M1 2020 (7)") from the start: the name the server last gave
  is kept with its address and shown until the phone connects again.
- The Mac's address changing (the Galaxy S10, the Mac at 192.168.86.36): with the server address set by hand to a wrong
  one (192.168.86.99, "Could not connect: No route to host"), the next message ("Hi") was answered by the Mac in 18 s,
  and Settings then showed 192.168.86.36 again: the phone looked for the paired Mac by its Bonjour name when the old
  address didn't answer, and saved the new address.
- Gemma 4 12B on the Mac (loaded from its list, GPU; the Galaxy S10): "What is 12 times 7?" - "12 times 7 is 84." in 45 s
  (the first message after the load), "Name three planets and one fact about each." - three planets with a fact each in
  29 s; the phone's model button changed from the saved "Gemma 4 E2B on ..." to "Gemma 4 12B on MacMini M1 2020 (7)" with the
  first reply. Setting the Mac's saved model to the 12B and opening Chat did not load it: the phone got "The server has no
  chat model" until the 12B was chosen in the Mac's list.
- Not yet: a Mac on Tailscale.

## Claude

- Settings > "Claude" (`ClaudeFeature`, the `Emgu.LiteRT.LM.Maui.Claude` package, since 2026-10-29; its remote option, id
  "Claude", comes before "Your own server" at the end of the model list) chats with Anthropic's Claude through the Claude API
  with an API key of the user's own from the Claude Console (kept in `SecureStorage`; usage is billed to their account),
  over the official Claude SDK for C# (`Anthropic` 13.3.0, Apache-2.0) and its `IChatClient` (`AsIChatClient`). The model
  list (`client.Models.List`, newest first, retired ones left out) gives each model's context window (`MaxInputTokens` -
  1M for the 4.6 and later models, 200K before: the conversation isn't compacted early), its longest reply (a reply asks
  for at most 16,000 tokens), whether it takes images, and which thinking it accepts: adaptive thinking for the models
  that have it, extended otherwise; "no thinking" (the Think chip off, summaries, one-off questions) becomes the lowest
  effort for a model that can't stop thinking, and temperature/top_p are never sent (current models refuse them). The
  thinking comes back as text (`ReasoningOutput.Summary`) and shows as a local model's. Each request asks the API to cache
  the conversation so far (`MessageCreateParams.CacheControl` through `RawRepresentationFactory`). No audio: voice
  messages are written down by the speech recognizer, and meetings use it too. The model picker is the page's sheet, a
  row per model with what it takes ("1M context · images · released 2026-09 · claude-sonnet-5-5"): the system's action
  sheet stacked the twenty-odd models as plain buttons on Mac Catalyst. The list is the library's `ChatChoices.ChooseAsync`
  (`Emgu.LiteRT.LM.Maui`), which the server's model ("loaded · images · 8K context", from LM Studio's API) and the search
  model (its note as the line) use too since the same day. The chosen model's name is kept
  ("claude_model_name") for the button before the list is fetched.
  - Verified on Mac Catalyst (2026-10-29, Claude Sonnet 5.5): the calculator tool (1234 × 5678 = 7,006,652); a word problem
    with "Thought for 2 s" shown and the right answer; Think off accepted; the weather tool (Vancouver, with a 3-day
    forecast); the tulips sample image described; the chat saved as a "Claude" chat. Caching, from the usage of three
    messages in a row (a temporary log): 4,597 input tokens with 4,593 written to the cache, then 4,765 with 4,593 read
    from it, then 4,956 with 4,761 read - about 96% of each later request read at a tenth of the price. Not tried on
    iOS yet (it builds).
  - Pixel Fold (2026-10-29, the user's key): the calculator, the word problem with its thinking, the weather tool with
    Think on and off. It found a bug of the base `ChatPage`: the view's first conversation is made before the page
    listens for new ones, and a remote model chosen at start keeps it (its model stays null), so it never had the
    page's settings - its steps read "Called get_weather" (the conversation's default description), and the features'
    step callbacks, the reread status and the compaction settings were missing too. The page now takes up the
    conversation it finds when it starts listening (once per conversation), and a model chosen without a new
    conversation configures the one there; then "Checked the weather in Ottawa". The key needs the account's workspace: a personal key not scoped to one
    would also need the `anthropic-workspace-id` header, which isn't asked for yet.

## Apple Intelligence

- The `Emgu.LiteRT.LM.Maui.Apple` package (2026-11-11; `AppleIntelligenceFeature`, kept out of `Emgu.LiteRT.LM.Maui` so that package
  doesn't depend on `Microsoft.Maui.Essentials.AI`, a preview package) offers Apple's on-device model, the Foundation Models
  framework, as the remote option "Apple Intelligence" of the model list, on iOS and Mac Catalyst 26 and later
  (`AppleIntelligenceFeature.IsSupported`; the demo adds the option only then). Nothing is downloaded by the app and nothing
  leaves the device.
- Connecting calls `AppleIntelligenceChatClient.GetModelStatusAsync`: available, or "isn't ready yet: the system may still be
  preparing it", "can't run Apple Intelligence" (device not eligible) or "is turned off: turn it on in Settings > Apple
  Intelligence & Siri". Settings > Apple Intelligence shows the state with a Check again button, and the model list's row says it.
- The model's context is 4,096 tokens on the Mac mini and 8,192 on the iPad Air (M4, iPadOS 27.2: "Provided 15,647 tokens, but the
  maximum allowed is 8,192"), all of it counted (instructions, tools' descriptions and parameters, tool results, the
  conversation, the reply). The feature reads the size from the device once per run (`LearnContextWindowAsync`: one request far over
  any window is refused with that message, and the page's "The model takes in about N tokens" and the tool budget - 1,600
  characters per 4,096 tokens - follow; verified on the iPad: 8,192, a calculator question answered). It doesn't think aloud (no Think chip). Measured through the model's own usage report: the page's
  24 tools and its instructions are 3,654 tokens before a word is said, and one Wikipedia search came to "Provided 4,825
  tokens, but the maximum allowed is 4,096". So `AdjustOptions` fits the message to the window: short instructions (189
  characters), no `use_*` stubs, and the tools whose compact forms fit 1,600 characters: the date and the calculator, then the
  tools the message is about (those of a tool group the message's words brought in - goals, documents, camera... - and any tool
  whose name or description shares words with the message, `AppleIntelligenceFeature.PrepareAsync` keeps the message), then the
  rest in this order: units, Wikipedia, reading a page, weather, currency, web search. A tool's description is cut to its first
  sentence, its schema loses the parameters' descriptions, and its result is cut to 1,200 characters. That is about 8 tools and
  923 tokens for "Hello", about 2,000 after four exchanges; the page's compaction then summarizes ("Earlier messages summarized") and no
  request overflowed in a run of 9 messages with Wikipedia pages and a unit conversion.
- By what the message is about (Mac mini): "What is Apple's stock price?" - 355.63 USD (the stock tool, not among the 8 standard
  ones), "Remember that my favorite color is blue." - "Remembered", "Set a goal to read 20 pages a day." - "Saved your goal"
  (a goals group tool), the weather in Ottawa as before; the memory and the goal were deleted afterwards.
- Verified on the Mac mini (Mac Catalyst) and the iPad Air M4 (iPadOS 27.2): "Called calculate" - 1234 times 5678 is 7,006,652;
  the weather in Ottawa; units; Wikipedia's Eiffel Tower and Paris pages; saved chats list "Apple Intelligence" as the model.
  The model is tool-happy: "write a haiku about rain" went to Wikipedia and came back "I cannot write a haiku" (the same
  request without tools worked). So a creative request (write, compose, rewrite, translate, a haiku, poem, story, joke, lyrics;
  not when it names a link, Wikipedia or a search) sends no page tools at all - even the date tool was still called for a haiku
  with the core tools left in; on the Mac mini "Write a haiku about autumn leaves." answered with no tool calls and a
  question about 17 times 23 and the weather in Ottawa still called both tools (2026-11-13). The Web search chip off takes
  Wikipedia and the web away.
- The same `Microsoft.Maui.Essentials.AI` package has `GeminiNanoChatClient` (Android) and `WindowsAIChatClient`: TODO item 27.

## Check homework and Gemma 4 12B on the iPad

- **Hidden in the demo** (2027-01-01): `LiteRtLmChatPage` no longer adds `HomeworkFeature`, so the chat has no "📝 Check homework" chip. The
  feature is still in `Emgu.LiteRT.LM.Maui.CV`; adding `new HomeworkFeature()` to the page's features shows it again. The notes below
  describe it as it was.
- A picture in the chat opens full screen when tapped (2026-11-15; `ChatImageViewer`, opened by `ChatAttachmentView`: the picture
  waiting to be sent and the one in a sent message): pinch to zoom up to 8x, drag when zoomed, double-tap to zoom in and out, and
  the buttons -, Fit and + (for a mouse) and Close. Before, the thumbnail had only its remove button, so an attached
  worksheet couldn't be read at full size. Verified on Mac Catalyst with the surfers sample: it opens, + zoomed to about 2x,
  Fit and Close returned to the chat; pinch and drag weren't tried (no touch screen on the Mac): try them on the iPad.

- The "📝 Check homework" chip (2026-11-15; `HomeworkFeature` in `Emgu.LiteRT.LM.Maui`, its prompts in `Emgu.LiteRT.LM.Agents`'s
  `HomeworkCheck`, tested in `UnitTestHomeworkCheck`) is shown for a model that takes images. Asked "can you check my homework?"
  with a photo, the model only solved the questions (nothing told it to read the student's answers). With the chip on, the
  message with a photo is three separate requests per page, each small enough for Gemma 4 E2B/E4B: it reads each question (each
  part, 2a, 2b...) and exactly what the student wrote (`[blank]` for an empty answer, `[?]` for a character it can't read: it
  must not guess a digit; shown as "What I read", so a misread is seen), solves each question from the question alone ("My own
  answers"; the student's answers are cut from what it is given so they can't sway it), then compares: ✅ correct / ❌ not the
  same, with a hint / ❓ can't tell ("The check"; answers that mean the same, 0.5 and 1/2, are correct, so is an answer that fits
  a question with many right ones, and a `[?]` isn't marked wrong). Several photos are several pages, each its own run under
  "Page 1 of 2": both in one request had their question numbers run together. A blank answer is "❓ Not answered" and the score
  line is counted from the marks, both in code (`HomeworkCheck.TidyCheck`, `Summary`): the model marked blanks wrong and wrote
  "Score: 3 of 16" for 8 questions. Without a photo it says to attach one.
- Tried on a real worksheet (2026-11-15, two photos of a Grade 8 page of decimals and of square roots, Gemma 4 12B on the Mac's
  GPU, about 8 minutes for both pages): page one's 15.68 cm² (the question wants 3 significant digits, 15.7) and 24.49 (24.5 from
  the given 2.45) were flagged as not the same, the right call; page two's 1a-1f and 2a-2d (5.67, 2.71, 21.76, 0.65, 4.64, 5.99;
  3.48, 50.4, 15.479, 0.4) correct, 3 ("3 pens for $2.88": 5 pens for $4.65 is cheaper) not the same, 6 correct, 7 and 8 not
  answered: "14 of 23 correct, 4 not the same, 5 not answered or can't tell". Where it went wrong: an answer written in the gap
  between two questions (4d's 100.74, just above question 5) was read as question 5's, so 4d showed "not answered"; 4a's "3, 4, 2, 1"
  (the table rows in order) was marked wrong since the model took the lengths for the answer; 4b's scribble was read as right. The
  first run, with both pages in one request and no part letters, scored the same pages "3 of 16". The reading is shown for a reason:
  handwriting between questions still needs a person's glance.
- The same two photos with Gemma 4 E4B on the Mac's GPU (2026-11-15): 2 minutes 40 seconds against about 8 for the 12B, but
  weaker where it counts - "5 of 17 correct, 6 not the same, 6 not answered". Page one: the same two verdicts, but one reason
  was invented (it said the student forgot to divide by 2, from a misread 31.36). Page two: the reading was good (25 for 4b, 43.5, 300 min,
  the blanks; "3, 9, 2, 1" for 4a), but its own answers were not: 154.79 for 15.479, "3 pens for $2.88" for question 3, so the
  student's wrong answer to 3 was marked correct, and the check lost the part letters (1-3 as one line each) and listed 4 and 4a
  twice. So the E4B reads a page about as well as the 12B but solves worse; where the 12B isn't available (the phones: the
  iPad can run it, 2026-11-15), the reading is the part to trust and the verdicts are not. Gemma 4 E4B on the iPad: not tried.
- **Two homework chips** (2026-11-15): "📝 Check homework" is the quick check and "🔬 Check each question" is the slow one below (one
  at a time, per message). The quick one runs the whole-page check (read, solve, compare: three requests a page) and *then* attaches
  each question's region of the page to its result (`HomeworkPageCheck` in `Emgu.LiteRT.LM.Agents` turns the three texts into one item
  per part and one section per top-level question; PP-OCR cuts the page as below). A question with parts (Q2 with a, b, c) is **one
  card**: the whole question's picture, then a block per part (the question, the answer read from the handwriting, ✅ or ❌ with what
  the comparison said: what the student wrote, the answer and a hint, or ❓), one mark for the question (❌ if any part is, ✅ if all
  are); the model's stem line ("2. Question: ...", no answer) is not a part. No Run/Skip step: segmenting, then the checks start, the
  cards appear after each page, and a summary card and the score end the reply ("one mark per question"). Gemma 4 12B on the Mac's
  GPU, the same two photos: **6 minutes** for both pages (23:29 to 23:35, 23:37 to 23:43), against about 35 for the slow check, 10
  cards; "3 of 10 correct, 3 not the same, 4 not answered or can't tell": page one 1 ❌ (15.7 cm² to 3 significant digits) and 2 ✅ (the
  slow check said ❌: the page check accepted 24.49), page two 3 ✅ (wrong: the page check accepted "3 pens for $2.88", the slow check
  caught it), 4 ❌, 5 ❌, 6 ✅, 7 and 8 not answered. 1 and 2 of page two showed ❓ in both runs because the model listed the stem with
  "Student's answer: [blank]" and that counted as an unmarked part (fixed after, with tests; not run again: its parts were all ✅).
  So the quick check is about six times faster and sees the same pictures, but it keeps the page check's misses (a question
  accepted that the per-question check catches; answers written in a gap above a question): the picture next to the verdict lets a
  parent see it. Saved chats restore the cards (verified). Not tried: the E4B, the iPad.
  **With Claude** (Claude Sonnet 5.5 through the Claude API, 2026-11-16, the same two photos, sent to Anthropic with the saved key):
  **about 1.5 minutes** (09:01:21 to 09:02:50), 10 cards, "3 of 10 correct, 5 not the same, 2 not answered or can't tell". It
  catches both answers the 12B's quick check accepted (page one's 24.49 is ❌ with "10 x 2.45 = 24.5", page two's question 3 is ❌
  with $0.96 against $0.93 a pen), reads the handwriting better (5.67, 3.48, 15.479), and page two's 1 and 2 are ✅ (the stem-line fix
  works in the UI). Checked against the photo: 4d ✅ is right (3 x 33.58 = 100.74, written in the gap above question 5); 5 ❌ is right
  (the average is 15.03, the student wrote 43.5); 6 ✅ is right; 7 and 8 are blank on the page, so ❓ is right (they are "not
  answered"; the card's mark is the same ❓ for that and for "can't tell"); 4b ❓ is a careful read of "25 00[?]" (25.66 is the
  answer, and the writing runs into the table), not a guess; 4c ❌ is arguable (7.92 / 2.13 = 3.7, "about 4" against the student's
  3x). One miss: **4a is ❓ but the student's 3, 4, 2, 1 is right** (turtle, sunfish, shark, whale, in the table's order): the model
  said the lengths were not given, though the table is beside the question, so the check did not use it. So with a strong model the
  page check's misses mostly go away, and what is left is a table beside a question; no handwriting misread became a ❌.
  **The table and the stem, second round** (Gemma 4 12B, the same photos, 09:10 and 09:18, about 6 minutes each): the read prompt now
  says a question can refer to a table, chart or figure beside it and to copy its labels and numbers into the question; the 12B did
  ("Table: Blue Whale 33.58, Great White Shark 7.92, ..."), so 4a is compared with real lengths. It is still not right: the student's
  3, 4, 2, 1 (positions in the table) was read as "3, 4, 21" and compared with the lengths in order, so 4a is ❌ (it was ❓). The
  first run scored 0 of 10: the stem lines ("1. Question: Write a decimal for each description. | [blank]") got a solve answer and a
  "can't tell" from the comparison, so the first stem fix (dropped only a stem with no solve answer) did not drop them and every
  question with parts was ❓ again; a blank stem is now dropped whatever was said about it (test added). Second run: **2 of 10
  correct, 6 not the same, 2 not answered or can't tell**: page two's 1 and 2 are ✅, 4 and 8 have no stem row; the ❌ are the 12B's own
  misreads (4b 25.00 for 25.66, 4d blank because the answer sits in the gap above question 5, 5 given the gap answer 100.74, 6 read as
  "300.5 hours") and page one's two, which are right.
  **With Claude, after both changes** (09:37 to 09:39, about 1.5 minutes): "3 of 10 correct, 5 not the same, 2 not answered or can't
  tell", the same count as the first Claude run, but **4a is now ✅** (3, 4, 2, 1 compared with the table's lengths: the table copy
  helps a strong model), 4d ✅, 5 ❌ (15.03 against 43.5), 6 ✅, page one 1 and 2 ❌, page two 1, 2 ✅ and 3 ❌ (all as before). Question 4
  stays ❌ because of 4c (3x against "about 4", arguable) and 4b is ❓ ("25 00[?]"). Questions 7 and 8 are blank on the page and show ❓
  with "Can't tell: the student's answer was blank" instead of "Not answered": the tidy step only recognises "[blank]", "(blank)"
  and "left blank". (Fixed since: any "❓" line that says "blank" is "Not answered"; run on Claude again, 7 and 8 show it.)
  **4a, third round** (Gemma 4 12B, 17:46 to 17:52, 6 minutes): the read prompt now says to copy a list of numbers with the student's
  commas, and the compare prompt says an ordering can be answered with the table's row numbers. The read is fixed: "3, 4, 2, 1"
  (not "3, 4, 21"). The compare step still marks it ❌: it worked out the rows correctly in its own words ("2.13 (3), 2.95 (4),
  7.92 (2), 33.58 (1)", which is 3, 4, 2, 1) and then wrote the answer as "4, 2, 1, 3". Score 4 of 10 correct, 4 not the same, 2 not
  answered or can't tell: page one's 2 is ✅ again (24.49 accepted, wrong), page two's 4b read 25.66 and is ✅ (the earlier runs read
  25.00), 4c ❌ (4x against 3.7, arguable), 4d blank (the answer sits in the gap), 5 ❌ with "100.74 (on top), 43.5 (below)" as the
  answer, 6 ✅. So the 12B reads 4a right now, but its compare step does not do the ordering reliably.
  **4a in code** (2026-11-23): `HomeworkCheck.CheckOrderings` now replaces the comparison's line for an ordering of a copied table's
  rows: when the read line has "Table: <label> <number>, ..." (numbers all different), the question says which way ("shortest to
  longest", "least to greatest", "descending"...) and the answer names every row once ("3, 4, 2, 1", or the labels), the table is
  sorted and the line is ✅ or ❌ with the right rows and their numbers; anything less certain keeps the model's line. Unit-tested
  with the third round's read (the 12B's ❌ becomes ✅); not yet run on the photos.
  **The E4B** (Gemma 4 E4B on the Mac's GPU, 18:24 to 18:28, **4 minutes** against 6 for the 12B, the same two photos): "1 of 10
  correct, 6 not the same, 3 not answered or can't tell". Page one's two are ❌ (15.7 is right; 24.49 is right to refuse here). On
  page two it lost the part letters of question 1 and 2 (one line, "5.07, 2.70, 2.80, 2.17, 6, 0.6, 0.7, 4.64, 5.9", compared with
  a made-up list), so both are ❌; 3 is ✅ (wrong: "3 pens for $2.88"); 4 is ❓ on every part ("25", "3x", "100 - 14" are misreads or
  copies of the table); 5 ❌ (43.5, the answer it gets is 14.3, the average is 15.03); **6 is ❌ although the student is right**
  ("The student's answer is correct, but the answer key provides 3000": the solve step said 3000 and the compare step contradicted
  itself); 7 and 8 are blank on the page, so ❓ is right. So the E4B is a third faster but not usable for this check: it misreads
  the handwriting (5.07 for 5.67, 154.79 for 15.479), drops part letters and contradicts itself; the 12B and Claude are the ones
  that work, on this page.
  **On the iPad Air (M4)** (2026-11-16, Gemma 4 12B on the GPU, the current build installed over the old one, the two photos picked
  one at a time from the app's Photo Library picker, which takes a single photo per tap): two runs, **4 of 10 correct, 4 not the same,
  2 not answered or can't tell** both times, the same marks per question as the Mac's 12B run (page one 1 ❌, 2 ✅ (wrong: 24.49
  accepted); page two 1 ✅, 2 ✅, 3 ❌, 4 ❌, 5 ❌, 6 ✅, 7 and 8 ❓ blank). Time: the second run was sent at 19:06:28 and its chat was last
  saved at 19:12, so about 6 minutes, the same as the Mac (I did not read a clock at the end). Tapping a question's picture on the
  summary card opens it full screen with Close, -, Fit and + (verified). The two PP-OCR graphs and the 12B did not run the iPad out of
  memory (no crash in two runs); the memory itself was not measured.
  **The iPad Air's memory, measured** (2026-12-04, the same two photos, Gemma 4 12B on the GPU, with the gap re-read and the second look;
  `EMGU_HW_MEM=1` makes `HomeworkMemory.Log` print what `os_proc_available_memory` says at each step, here through
  `DEVICECTL_CHILD_EMGU_HW_MEM=1 xcrun devicectl device process launch --console`): 11,053 MB available before the text finder,
  11,023 MB with both PP-OCR graphs ready (they cost about 30 MB at rest) and 10,874 / 10,867 MB after segmenting page one / page two
  (about 190 MB at the peak, all released afterwards); the 12B then loaded and the check ran with 9,060 MB available after page one,
  9,035 MB after page two and 9,048 MB at the end - the 12B takes about 1.8 GB of that limit, and
  the PP-OCR step is not what threatens it. Time: sent 10:46:59, the last card at 10:58:31, **11.5 minutes** (page one done 1.5 minutes in,
  page two 7.5 minutes in; the rest is the second look and the cards), against about 6 minutes in the 2026-11-16 run before the gap
  re-read and the second look (the Mac takes about 12 minutes for them). Score both runs: **3 of 10 correct, 4 not the same, 3 not
  answered or can't tell** (one fewer correct than on 2026-11-16: the second look turned the 24.49 check mark into "can't tell"). The
  photos and the chats were deleted from the iPad afterwards.
  **Gap answers, a prompt tried and dropped** (Gemma 4 12B, Mac, 19:41 to 19:47, "5 of 10 correct, 3 not the same, 2 not answered or
  can't tell"): the read prompt got "a student writes the answer just below its question, so handwriting in the gap between two
  questions belongs to the question above it". It changed nothing for the case it was meant for: 4d was still "[blank]" and question 5
  still got the gap answer (read as 100.79 this time). The other differences from the earlier 12B run are the usual run-to-run
  variation (3 ✅ wrong, 4a and 4b read right). So a sentence does not move the 12B's attribution; the sentence was reverted.
  Claude got 4d right without any hint, so this is a small-model problem.
- **Gap answers, read again from the question's own picture** (2026-11-30, Gemma 4 12B, Mac GPU, page two of the two photos): an answer
  written in the gap above the next question (4d's 100.74, above question 5) is read by the page request as the next question's, and the
  question above it as `[blank]`. Segmenting already gives that handwriting to the question above (4d's region has the line "100.74"),
  but the page request never sees the regions. Now, after the page read, `RereadGapAnswersAsync` (`HomeworkFeature.cs`) looks at each
  item the read left blank whose region seems to hold an answer (`HomeworkPageCheck.HasWrittenAnswer`: a line the recognizer was unsure
  of, or a line that is only a number the question does not contain - the recognizer reads handwritten digits confidently, so
  "unsure" alone missed 4d; a number inside a printed sentence does not count, which kept 7 and 8a-8c, blank, from being read again:
  the first version counted those and took about 16 minutes instead of 8, five re-reads at about a minute each). That region's
  picture is read alone (`HomeworkCheck.RereadPrompt`, with thinking: without it the digits were read 100.79 once, with it 100.74
  twice); an answer found replaces the blank, any other item whose read answer holds the same number is read again from its own picture
  (`Rivals`), the page's solve is run again for an item it skipped (4d had no answer of its own, so the comparison said "can't tell:
  the answer is missing"), and only those items are compared again. A bare number that equals the number of the model's own answer
  ("100.74" against "100.74 m") is never wrong (`AcceptSameNumber`: the comparison marked 4d "check units"). Result: 4d is 100.74 ✅
  (was "Not answered"), 5 stays ❌ with the student's 43.5 (right), the run takes about 8 minutes as before, 3 of 8 on the page. Unit
  tests: `UnitTestHomeworkPageCheck`.
- **A second look at the questions marked right** (2026-11-30, Gemma 4 12B, Mac GPU, the two photos): the page's solve can miss what a
  question itself says - page one's 2 says "use sqrt 6 = 2.45", so 24.5 is right and the student's 24.49 is wrong, yet the page check
  solved 24.49 and marked it ✅ (the per-question check used to catch it). After the first marks (and the gap re-read), each question
  marked right is solved again from its own picture (`SecondLookAsync` in `HomeworkFeature.cs`: one request per question, its parts
  together, `HomeworkPageCheck.SecondLookCandidates` / `ForSecondLook`), the student's answers are compared with those answers in one
  request per page, and a disagreement turns the ✅ into ❓ "a second look at the question's own picture gets 24.5 cm, but the student
  wrote 24.49, which the first check accepted: check it yourself" (`ApplySecondLook`; not ❌, since the second look is the same small
  model and can be wrong; the bare-number rule of `AcceptSameNumber` applies to it too). Result: page one's 2 is ❓ with that text,
  page two's ✅ questions (1, 2, 6) stay ✅, the two photos took about 16 minutes (page one about 5, page two about 11) against about 12
  without, "3 of 10 correct, 4 not the same, 3 not answered or can't tell". Not measured: a second look on the E4B, and the second look
  on a page whose ✅ are all right (it should add only its requests: one per question and one comparison).
- **One homework chip** (2026-11-16): "🔬 Check each question" is removed; "📝 Check homework" (the quick check above) is the only
  homework check. It still segments each page with PP-OCR for the question pictures, but there is no plan step (Skip, Check them,
  Stop) and no per-question requests. The summary card that ends the reply is now a plain card. Chats saved with the old per-question
  cards and plan still restore. `HomeworkQuestionCheck` and `HomeworkQuestionChecker` are removed from `Emgu.LiteRT.LM.Agents`, along with
  their tests and the two per-question spikes in `UnitTestPpOcr`. `HomeworkVerdict` moved to `HomeworkPageCheck.cs`. The entry
  below describes the removed check.
- **Check homework, question by question** (2026-11-15; `HomeworkFeature` moved to `Emgu.LiteRT.LM.Maui.CV`, the layout and
  checks in `Emgu.LiteRT.LM.Agents` (`HomeworkLayout`, `HomeworkQuestionCheck`, `HomeworkQuestionChecker`), the segmenter in
  `Emgu.LiteRT.LM.Agents.CV` (`HomeworkSegmenter`), PP-OCR in `Emgu.LiteRT.Models` and `.Models.CV`). Asked to segment a page
  question by question, Gemma 4 can't place boxes (spike, `TestHomeworkSegmentationSpike`: E4B drew evenly spaced invented boxes,
  the 12B loose ones that swallowed the next question and overran 1000, 133 s a page), so **PaddleOCR finds the text**: the
  PP-OCRv6 Small detector (LiteRT, CPU fp32, 640 x 640) gives four-point quads, so a tilted line keeps its shape, and the
  recognizer reads the question numbers ("1.", "a)") at the start of each line (a left-extended read for lines at the margin,
  where the detector often leaves the bold number out of the line). `HomeworkLayout.Segment` makes a region from one label to the
  next (an answer written in the gap above a question goes to the question above), splits parts on one row ("a) ... b) ...") by x,
  and widens each to its slot so a thin answer box the detector missed is in the crop; the crops are made with Emgu CV
  (`WarpPerspective`). Emgu CV's own DNN text detector isn't usable: the demo's mini runtime is built without dnn.
  The reply is a **plan card** ("The questions to check": a row per question with its crop, tap to enlarge, Skip, Check them,
  Stop) and then **one card per question**: the crop photo, "Question", "Answer read from the handwriting", then ✅ Correct, or
  ❌ Not right with "How to solve it" and "What went wrong", or ❓ Not answered; the plan rows turn ✅/❌/❓ and the
  "Score: 11 of 23 correct, ..." line is counted in code. Per question: a yes/no "is anything written?" (100% on 23 questions;
  blank skips every other request), the read (the question's OCR lines are given, those the recognizer is under 90% sure of are
  marked `[unsure]`: trusting the OCR text broke boxed digits, ignoring it let the model copy wrong digits), the solve (on the
  whole-question crop, told to follow the question's own values and rounding) and the judge (JSON, with a retry); equal answers are
  ✅ in code. A text match of the read answer against the OCR was tried and dropped: it rejected true answers. No question found
  (the surfers sample) falls back to the whole-page check with "I couldn't find numbered questions on the photos, so each page is
  checked as a whole" (verified). Cards are saved (`homework_plan`, `homework_question`, crop as base64) and come back from Saved
  chats (verified: all 23 marks and the score line). The PP-OCR models (12.4 MB and 21.5 MB, a 168 KB dictionary) are downloaded on
  first use. Attached pictures are now kept up to 2048 pixels (were 1024), so a crop is readable.
- The same two photos, Gemma 4 12B on the Mac's GPU, through the cards (2026-11-15): 23 questions found (page one: 1, 2; page two:
  1a-1f, 2a-2d, 3, 4a-4d, 5, 6, 7, 8a-8c), about 1.5 minutes each, 35 minutes for all. "11 of 23 correct, 8 not the same, 4 not
  answered": 1a-1d, 1f, 2a-2d, 4d (100.74, now with the right question) and 6 are ✅; 1, 2, 3, 5 are ❌ as before; 7 and 8a-8c are
  not answered. Not as hoped: 1e was read as 4.69 (the same question read 4.64 in the test harness on 1600-pixel copies: the
  boxed digits are at the recognizer's limit, and the explanation then invented "0.15"), and 4a-4c are ❌ (4a's "3, 4, 2, 1" is
  the table's rows, 4b's "25 ooo", 4c's "3x": arguable). The reading is on the card, so a parent sees which verdict rests on a
  misread. The E4B was not tried with the cards.
- Gemma 4 12B on an iPad Air M4 (2026-11-15): the catalog offers it where `ChatDevicePlatform.HighMemory` (12 GB or more, an
  iPad) - the model list shows it on the iPad now, GPU or CPU. The 6.9 GB file copied over USB (about 30 minutes). On the GPU it
  loaded and answered "What is the capital of Japan? One word." - "Tokyo", thinking for 13 s. Speed with a picture and a
  worksheet, memory pressure with other apps open, and how long a cold load takes: not measured. The iPad was left on this model.

## Device actions

- The agent gets `AgentTools.DeviceActions` - timers, alarms, calendar events, reminders and directions (the library's
  `DeviceActionsFeature` and `DeviceActions` in `Emgu.LiteRT.LM.Maui` since phase C, 2026-10-26, with the group's constants
  in `Emgu.LiteRT.LM.Chat`'s `ChatDeviceActions`; TODO item 24) - except in the voice chat. Each call shows a card above the
  reply with Confirm and Cancel.
- A cancelled action returns `DeviceActionCancelled`, which starts "CANCELLED - NOT done": with a gentler text, Gemma 4 E2B
  told the user the alarm was set.
- Android does timers and alarms through `AlarmClock` intents (`EXTRA_SKIP_UI`; alarms within 24 hours), events through the
  calendar's insert intent (the user saves there), and directions through a Google Maps URL. iOS and Mac Catalyst save
  events and reminders with EventKit and open Apple Maps. Windows only does directions.
- Verified on a Galaxy S10 (Android 12) with Gemma 4 E2B (a timer) and LM Studio's Gemma 4 26B-A4B with thinking on (an
  alarm cancelled, a calendar event, directions on foot, by car and by transit); on an iPad Air through the chat
  (2026-11-05, TODO item 24); and on the Mac (Mac Catalyst, 2026-11-05) through `DeviceActions.PerformAsync` from a
  temporary self-test, as the card calls it: macOS asked for the app's calendar (add only) and Reminders access with
  the app's own texts, an event tomorrow at 15:00 and a reminder at 9:00 were saved ("Added to the calendar",
  "Reminder added"), and Apple Maps opened with walking directions to Boston Common; a full-access step then removed
  both. Started from a terminal (`run_catalyst` runs the binary directly to pass the environment), macOS asked whether
  *Terminal* could use the calendar: start such a test with `open --env NAME=value` instead.

## The clipboard

- `read_clipboard` (`AgentTools.ReadClipboard`, TODO item 26) gives the model the text the user last copied, wrapped as their
  data, cut to 3,000 characters, and ending with an instruction to act on it - without that, Gemma 4 E2B repeated the text
  for "Summarize".
- It isn't a tool group, so there is no stub the model could call by itself: the library's `ClipboardFeature` adds it only
  to a message for which `AgentTools.MentionsClipboard` is true ("clipboard", "what I just copied", "the text I copied"; not a
  plain "paste" or "copy"), with the step line "Reading the clipboard". Verified on Mac Catalyst with Gemma 4 E2B;
  `UnitTestClipboardTool`.

## Languages, translation and voice transcripts

- `Emgu.LiteRT.LM.Maui`'s `TextLanguage` (TODO item 39) gives the language of a text: the script check first
  (`ReplySpeechText.DetectScriptLanguage`), then for Latin script `TextLanguage.IdentifyLatin` - the demo sets it on Android to ML
  Kit's language identification (`Services/MlKitLanguage.cs`; ML Kit stays out of the library because of the pin below), with its bundled model:
  26 of 26 test phrases right on a Galaxy S10, 2-3 ms each, short ones included) and Apple's `NLLanguageRecognizer` on iOS and
  Mac Catalyst. ML Kit's Common library needs `Xamarin.AndroidX.Fragment.Ktx` 1.9.0 pinned in the demo for Android; otherwise
  D8 fails with `FragmentKt` defined twice.
- Windows (2026-11-23) uses its own identifier, Extended Linguistic Services' language detection (`elscore.dll`, in Windows
  since 7: nothing to ship), whose ranked guesses `ReplySpeechText.ChooseLanguage` weighs with the user's Windows languages:
  one of them other than English wins if it is among the first three guesses, English counts only as the first. Measured
  on 144 short chat messages in 12 languages (English, Spanish, French, German, Italian, Portuguese, Dutch, Polish, Swedish,
  Turkish, Vietnamese, Indonesian), 0.1-0.3 ms each:
  - The first guess alone: 117 right (81%). Its misses are mostly a close neighbour - Catalan for Spanish, Afrikaans for
    Dutch, Danish for Swedish, Czech for Polish, Azerbaijani for Turkish, Malay for Indonesian - or English, and three
    short ones got no guess. That is what a user whose Windows is in English only gets (this machine's run through the
    built library: 117 of 144).
  - With the message's language among the user's Windows languages: 135 (94%), and none of the English messages or the
    model's English thinking was taken for the user's other language.
  - SearchPioneer.Lingua, for comparison, got 133 (92%) but needs ~71 MB of model files and took 1.9 GB of memory with all
    its languages loaded; it wasn't added. One English message ("Set a timer for ten minutes") is Danish to Windows, so it
    gets a "Translate to dansk" row nobody needs.
- `TextToSpeechReplySpeaker` uses it to pick the reading voice, and each saved user message keeps it
  (`ChatMessageItem.Language`, the base store's `ChatMessageRecord.Language`).
- Gemma 4 thinks in English whatever the language, so the opened thinking of a reply to a non-English message offers
  "Translate to <language>" (the library's `TranslationFeature`, `Emgu.LiteRT.LM.Maui/Features/`, since 2026-10-27; the
  demo's before). The row is the reply's `ThinkingAccessory`, which the thinking view shows under its header; the feature
  detects the message's language when the reply is done and saves it with `IChatPageHost.SaveMessageChangesAsync`. The
  model translates the thinking on request, in conversations of its own like a summary (the agent's conversation is
  released and re-read with the next message; `LanguageText.SplitForTranslation` cuts a long one into pieces). The
  translation is the reply's `ThinkingTranslation`, shown instead of the English through `ThinkingDisplayText`, saved with
  the reply (`ChatMessageRecord.ThinkingTranslation`, the same column the demo used, so older chats keep theirs) and shown
  again after reopening. Verified on Mac Catalyst with Spanish, German and Chinese; after the move, again with Spanish
  (Gemma 4 E2B on the GPU: translated, the chat reopened with the translation and the row, the row back to the English).
- A voice message that a model hears as audio (Gemma 4) also gets its words written down by the platform's speech recognizer
  in the background (`SpeechRecognizer`; the base `ChatPage` keeps them for a page that saves its chats itself, as the
  demo's does - the demo's own `TranscriptFeature` until 2026-10-27). The words show under the chip, are kept in
  `ChatMessageRecord.Transcript` (not given to the model), become the title of a chat still called "Voice message", and go into
  exports; the recording is kept too (`chats/attachments/...`). Verified on a Pixel Fold.
- Settings > "Voice language" (the library's `VoiceLanguageFeature` since phase C, 2026-10-27; `VoiceLanguages`, set as
  `SpeechRecognizer.Language`; the errors end with `SpeechRecognizer.ChooseLanguageHint`) is the language the speech
  recognizer listens in. It's the device's by default, which
  gave nothing for Chinese speech on an English phone. On Android 13+ it asks the recognizer what it supports
  (`CheckRecognitionSupport`; the on-device recognizer lists only installed languages, Mandarin as `cmn-Hans-CN`), requests the
  language pack, and falls back to the normal recognizer meanwhile. Verified on a Pixel Fold with Chinese and Japanese
  recordings.

## Speech recognition with Parakeet and Qwen3-ASR

Settings > "Speech recognition" (the library's `SpeechEngineFeature`, 2026-10-31; `SpeechEngines` in `Emgu.LiteRT.LM.Chat`, `OmniSpeech` in `Emgu.LiteRT.LM.Maui` - `ParakeetSpeech` before 2026-11-02) chooses what writes down voice messages, the voice chat's words for models that can't hear, and meetings: the device's recognizer, or a model on the device - NVIDIA's Parakeet-TDT-0.6B-v3 (`Emgu.LiteRT.LM.Models`' `ParakeetTdt06BV3`) or, since 2026-11-02, Alibaba Qwen's Qwen3-ASR-0.6B (`Qwen3Asr06B`; see `docs/litert-lm.md`, "Speech recognition").
- **Qwen3-ASR** (2026-11-02): a third chip, "Qwen3-ASR (on device, 960 MB)", for the 30 languages it has - Chinese, Cantonese, Japanese, Korean, Arabic, Hindi, Thai, Vietnamese and others Parakeet lacks, and English, Spanish, French, German... It is about three times slower than Parakeet and takes about three times its memory (365 MB against 114 MB on a Mac, 790 MB of caches on disk) but makes fewer mistakes on the same clips. `SpeechEngines.Choose`: the model chosen when it has the language; else the other model when it is downloaded and has it (Parakeet chosen, Japanese spoken: Qwen3-ASR if downloaded); else the device's recognizer; with no recognizer of the device's (Windows, the S10) whichever model has the language, downloaded when used. `OmniSpeech` keeps one of the two loaded at a time: loading one frees the other (unless it is kept for a meeting). The section shows the chosen model's download, state and credit ("Qwen3-ASR-0.6B by Alibaba Qwen, Apache-2.0"); Storage has a row for each model, and deleting the chosen one goes back to the device's recognizer. Checked on the Mac (`UnitTestQwen3Asr`, `UnitTestSpeechEngines`); in the iOS simulator (2026-11-03: the same clips as on the Mac, a 1%-volume one too); on a Galaxy S10 (2026-11-03, a temporary self-test in the demo through `SpeechRecognizer`, `say` clips in place of the microphone): Japanese, Chinese, Korean and English as on the Mac, short clips in 2.4-2.9 s and long ones in about real time; Parakeet chosen with Chinese went to Qwen3-ASR, English to Parakeet, which freed Qwen3-ASR; a 77 s meeting fed in real time and cut as `MeetingFeature` does (15-28 s pieces, the model kept loaded) was written down one piece behind, each piece 22-27 s after its speech, ending 24 s after the speech; beside Gemma 4 E2B on the GPU both worked. Settings > Speech recognition on the S10 shows the two model chips (no recognizer of its own), the description, "Qwen3-ASR is downloaded." and the credit. Through the microphone (2026-11-03, the `say` clips played from a Mac mini's speakers, the S10 a few metres away): voice messages with Qwen3 0.6B - Parakeet chosen and Japanese spoken went to Qwen3-ASR, ready ~10 s after Stop with the load; Chinese word for word in ~5 s; the 26 s Japanese clip in ~30 s, its text growing every 5 s - but Japanese came out with 29-45% of its characters wrong, since the phone recorded the speakers quietly. A meeting card first wrote down nothing ("Nothing was heard in 3:44"): its speech peaked at -43 dBFS and its loudest 100 ms stayed under -50 dBFS, so `MeetingAudioChunk.IsSilent` dropped every piece, though Qwen3-ASR on the Mac wrote down that recording with 5% (Chinese) and 3% (English) wrong. Since then a speech model on the device gets the near-silent pieces too (`MeetingTranscription.KeepFromQuietPiece` drops what it writes from them without words, such as "嗯。"; the near-silent skip stays for the chat model), and `OmniSpeech` raises quiet recordings to -6 dBFS, at most 100 times (`SpeechEngines.Boost`: that recording's Japanese 46% -> 21% wrong; Parakeet's English the same either way). The same meeting again: written down live 10-20 s behind, 87 words, and Gemma 4 E2B's notes with the .docx and transcript. Near the speakers it is another matter: an iPad Air's microphone beside the Mac's speakers (2026-11-04) recorded the clips at -14 to -19 dBFS, and Qwen3-ASR wrote down 26 s of Japanese with 8.7% of the characters wrong, Chinese 1.0%, English 1.4%.
- **On the GPU** (2026-11-04): with Qwen3-ASR chosen, "Run Qwen3-ASR on the GPU" (off by default, Android, iOS and Mac Catalyst; `OmniSpeech.UseGpu`, saved as `speech_model_gpu`) loads it on the GPU, and on the CPU when the GPU can't; switching frees the model, so the next recording loads it again. On the Galaxy S10 beside Gemma 4 E2B on the GPU: about 1.6 times as fast (26 s in 16.9 s), the same text, 13 s more to load, and 1.2 GB left available instead of 2.0 GB; the section's state line says "loaded on the GPU". In the Mac Catalyst demo (M1, Metal) about 1.4 times as fast (26 s in 5.1 s against 7.3 s), 10 s to load.
- **Choosing** (`SpeechEngines.Choose`): Parakeet when it is chosen, or when there is no recognizer of the device's (Android before 13, Windows), and it has the language spoken - the Voice language, else the device's. It has 25 European languages and finds which is spoken; for the others (Chinese, Japanese...) the device's recognizer writes the recording down, and without one the error says to choose another language. By default the device's recognizer where there is one (no surprise download), else Parakeet. The section is shown where `libomniextern` is in the app (`OmniInvoke.IsAvailable`: Android arm64 and x86_64, iOS, Mac Catalyst, and Windows since `libomniextern` is built there - Parakeet
  writes down Windows' voice messages, which have no recognizer of the system's).
- **Downloading and loading** (`OmniSpeech`, as for Parakeet here): choosing it downloads the model (one 614 MB `.litertlm` with its tokenizer since LiteRT-LM v0.19.0; the `.tflite` and `tokenizer.json` of before are deleted once it loads) through `BackgroundDownloads`, with the progress in the section; a voice message before that goes to the device's recognizer while the download goes on (with no other recognizer it waits for it). It loads on the CPU (`CpuThreadSettings.Count` threads), writes down one recording at a time, and is freed 2 minutes after its last one, except during a meeting (`KeepLoaded`). The section credits NVIDIA (CC-BY-4.0, linking the model card), and so do About > Open-source licences. Storage lists "Parakeet-TDT-0.6B-v3" (the model and tokenizer, `StorageKind.SpeechModel`); deleting it frees the model and goes back to the device's recognizer.
- **Live text:** Parakeet reports its text every 5 s window. A voice message in Text mode shows "Writing down: ..." in the status; a meeting cuts 15-28 s pieces (the model's, not the recognizer's 30-50 s) and the card shows the piece being written down after the transcript so far.
- **Checked** with the synthetic meeting's ten turns (macOS voices, clean and with room noise at about 15 dB SNR), English and French clips, and the whole 56 s meeting cut by `MeetingAudioChunker`, in a temporary self-test (2026-10-31):

  | | Load | Voice messages (160 s) | Clean | Room noise | Meeting (56 s, 3 pieces) |
  |---|---|---|---|---|---|
  | Mac Catalyst | 3.9 s | 9.7 s (16x real time) | 0% WER | 15.2% | 3.5 s |
  | Galaxy S10 (Android 12) | 11.1 s | 61.6 s (2.6x) | 0% | 15.8% | 24.0 s |
  | iOS simulator | 15.6 s with the download | 10.0 s | | | 3.8 s |

  - Against the same turns: Apple's recognizer on the Mac 0.6% clean / 5.7% with noise, Google's on a Pixel Fold 3.2% / 4.4% at 0.9x real time, Gemma 4 E2B 0% / 2.5%. Parakeet is the fastest on a phone and perfect on clean speech, but worse in noise: it misheard words ("the new hour", "the frame right there") and in one noisy turn made up a phrase - so the device's recognizer stays the default where there is one.
  - Most of that was text LiteRT-LM v0.18.0's merger dropped at window seams (22.8% of the clean 56 s meeting in one session, 45.6% of a Pixel Fold's recording of it from across a room). LiteRT-LM v0.19.0 fixed it (2026-11-01, docs/litert-lm.md, "The Levenshtein merger dropped text"): the noisy turns now 1.3% wrong (fewer than Apple's and Google's recognizers), the whole meeting in one session 1.9%, the Fold recording 11.4%; in the Catalyst demo and on the Galaxy S10 a noisy turn came back word for word. The device's recognizer is still the default where there is one (no 614 MB download unasked).
  - The S10 has no recognizer of its own (Android 12), so Parakeet is its only one: voice messages in Text mode and meeting notes now work there.
  - English and French were recognised without a language setting; Japanese went to the device's recognizer (none on the S10: the error); each meeting piece showed 5-7 partial texts; the model was freed after its idle time.
  - The iOS simulator downloaded both files through `BackgroundDownloads` (the only run that downloaded; the Mac's and S10's were already there).
- **On the Galaxy S10 with Gemma 4 E2B** (GPU), in a second temporary self-test (2026-11-01):
  - Memory: Gemma 4 E2B loaded took the app from 1.36 GB to 3.27 GB PSS, Parakeet beside it to 4.09 GB, with 0.8 GB left available of 7.6 GB. Both kept working (Gemma's answers in 1.5-2.5 s, Parakeet's 7 s clip in 5.1 s with its load). Android didn't stop the app; when Parakeet loaded again after the download, it closed 13 cached background apps.
  - A meeting through the card (`record_meeting` from the main thread, the synthetic meeting fed in real time by a `ClipSoundSource` in place of the microphone): the card's preview grew every 2-7 s, a few seconds behind the speech, ending with 156 words and 3 speakers. Parakeet stayed loaded through it (`KeepLoaded`) and was freed after Stop. Gemma wrote the notes in 34 s; their summary matched the meeting.
  - Deleting the model on the Storage page (its delete path, without the confirmation) freed the loaded model and deleted both files; the row showed 0 MB. With no other recognizer, the next voice message downloaded it again (614 MB in 48 s over Wi-Fi), loaded it and wrote the message down, in 57 s in all.
  - That test found that deleting didn't free the model: `SpeechEngineFeature` was registered only as `IStorageParticipant`, and the page's services keep one service per type, so another feature's registration replaced it. It now registers by its own type, like the other participants.
- **Not checked yet:** a recording from a real microphone, the Pixel Fold and Z Fold 3, and Windows (`libomniextern` isn't built for it).

## Task mode

- The Plan chip (TODO item 23; the library's `TaskFeature` in `Emgu.LiteRT.LM.Maui` since phase C, 2026-10-26 - the page runs
  the message through the client of its `CreateMessageClient`, a `ChatFeature` hook; `Emgu.LiteRT.LM.Agents`' `TaskPlan`) has the model write a short numbered
  plan (`TaskPlan.PlanPrompt`/`Parse`), shown as a checklist card the user can edit, skip steps of, and stop.
- The card is kept with the reply when it closes (a saved file of kind `task_plan`, JSON: the steps, their states and
  results, how it ended) and comes back, closed, when the chat is reopened (2026-10-27; checked on Catalyst).
- Each step then runs as a request of its own (`TaskModeClient`, the `IChatClient` of that one message), given only the task,
  the plan and the earlier steps' short results (`StepPrompt`). Its tool calls show as step lines (its own bubble stays
  hidden), and the final answer is written from the results into the reply (`FinalPrompt`).
- The saved chat holds the request, the step lines and the answer; the reply is given to the model as text afterwards (a
  reply written by a per-message client).
- Verified on Mac Catalyst with Gemma 4 E2B: a Paris weekend (weather, Wikipedia, a web page and a packing-list document in
  ~2.5 minutes), including skip, stop and a follow-up.
- Attachments (since 2026-10-28): the planner sees them, and with them a page of numbered questions is planned as a step
  per question (`PlanPrompt(..., attachments: true)`); every step and the final answer get them again
  (`TaskPlan.WithAttachments`; research still gives them to its first part only). Before, only the first step had them:
  with a photo of a five-question geometry worksheet (cylinders, prisms, paper tubes), Gemma 4 12B on the Mac's GPU planned
  by process ("extract the text", "measure", "calculate"...), the later steps worked from the earlier ones' 700-character
  results, and the answer had questions 10 and 11, half of 12 and called 13 and 14 "not found". After: the plan was "Solve
  question 10" ... "Solve question 14", and all five were answered correctly (24 minutes).
- The chat before the request (2026-11-05): the plan and each step are requests of their own, which saw only the request,
  so "plan the same trip but cheaper" had nothing to go on. They now get the earlier chat's latest messages - their text
  only, not tool calls or thinking, at most 1,600 characters (about 400 tokens, which a phone's 8k window holds beside the
  step prompts) - with the request; the planner is asked to name in each step what it is about, so the steps make sense
  on their own. On the Mac with Gemma 4 E2B, after "Plan a weekend in Rome for two in May, staying at a hotel near the
  Pantheon", the planned "Plan the same trip but cheaper." became steps such as "Search for current flight and hotel
  prices to find cheaper accommodation options in Rome for two people in May", and the answer a cheaper Rome weekend
  near the Pantheon (122 s).
- Fewer, different steps (2026-11-05): the planner's list of tools named several twice (the core tools and the skills'
  groups: "date and time, calculator, ... date and time, calculator") and the prompt asked for 3 to 7 steps with "research
  and checks first"; Gemma 4 E2B planned searches for the same prices twice, a "calculate the savings" step, stock prices for
  a trip and the user's location for restaurants in a named city. The list now names each tool once and the prompt asks for
  2 to 7 steps that each do something different, a tool only where the request needs it, and 2 steps for a question with
  one answer. Five requests on the Mac, old prompt then new: the cheaper trip 6 steps (stock prices, currency, a savings
  calculation) then 5 (Rome hotels near the Pantheon, budget activities, compare, write); phones 6 and 6; packing list 5
  and 4; Paris weather 3 and 3 (the weather tool once, not twice); vegetarian restaurants 6 (the user's location, the same
  search twice) and 4. One sample each, and Gemma varies: with the duplicated list the new prompt once gave the weather 6
  steps.
- On the iPad (Gemma 4 E2B on the GPU): the same two messages gave a 5-6 step plan naming Rome, two people and May, run in
  196-222 s with a Word document. Its first step searched places for "budget-friendly hotels near the Pantheon in Rome"
  with the town in the query and none in `near`, so near the user, whose location wasn't shared: "your location is not
  known". `PlaceSearchService` now searches in a capitalised town at the end of the query ("... in Rome") when `near` is
  empty and the town is found (else near the user, as before), and the step line says "in Rome"; the step then found Via
  del Pantheon. Apple Maps' answers to such long phrases are thin (one hotel, no vegetarian restaurant).
- Offered without the chip (2026-11-05): a message that looks like a task - 20 to 300 words with a list of two or more
  items, or two sequencing words ("then", "after that", "finally"; not "next" or "first") - goes through the planner, and
  the card asks "A plan for this?" with Run, Edit and "Just answer"; Settings > "Offer a plan for long tasks" turns it
  off. On the Mac with Gemma 4 E2B the card came in 7 s for a three-part hotel request, and a plain question got none.

## Research mode

- The "🔎 Research" chip (since 2026-10-28; `TaskFeature`, the same step runner and card as task mode, `TaskPlan` with
  `research: true`). It shows for a model with tools when a Tavily key is set (the web feature registers itself as a
  service now, with `HasSearchKey` and `TurnOn`); turning it on turns web search on and the Plan chip off. A feature can
  now declare several chips (`ChatFeature.BuildComposerChips`), re-checked with each `RefreshChips` - a chip view of its
  own was shown or hidden only once, before the key had loaded.
- The question becomes 1 to 6 sub-questions (`ResearchPlanPrompt`: facts to find, never how or where to find them; 1 or 2
  for a simple question, one per stock for prices), in a "Research" card with an estimate (up to 5 Tavily credits a part,
  following the skipped parts) and "Start research", Edit, "Just answer".
- A part uses the tools that answer directly before the web (`StepPrompt` with `TaskPlan.ToolNames`): the stock tools for
  prices (yesterday's close from `get_stock_history` over "1 week"), `get_weather`, `convert_currency`; they are listed as
  sources (`ToolSource`: Twelve Data, Open-Meteo, Frankfurter). Before this the plan for "Can you show me yesterday's intel
  stock price" on the Mac was "how to find" questions answered from web searches. Twelve Data's name search then gave the
  OTC penny stock "AI Maverick Intel" for "Intel" ($0.13) - it lists no INTC for the bare name - and today's price so far
  as yesterday's close; the tools now ask for tickers, take only listings named like the company (NASDAQ/NYSE first,
  searching again with " Inc"/" Corp"), and a daily history says which close is today's so far (2026-10-28: $93.74,
  INTC's close of 27 October). A part researches only its own question ("Research only this part", when more than one runs): asked to
  compare Intel's and AMD's closes, Gemma 4 E2B on the Fold fetched AMD's week in Intel's part too (seen with a trace of the
  parts' tool calls, 1 run in 1), then again in AMD's own, and the reply showed two identical AMD charts; with the line, 3
  runs of 3 made one call a part. The web feature also shows a chart only once per reply (by its data).
- Each part is a request of its own (`StepPrompt`): search, read the best page with `read_web_page` and `lookFor`, at most
  2 of each by the prompt and 6 tool calls in all (`MaxResearchToolCalls`: the part is stopped beyond that), then up to 8
  sentences of notes (1,200 characters kept, `ResearchNotesLength`), "not found" for gaps. Its sources are the pages it
  read - titled from the search results - or the search's top two (`SearchResultPages`, `AddSources`: one number per
  address across the parts).
- The report is written without tools from the notes alone (`FinalPrompt`: each part's notes with its sources' numbers),
  citing [n]; the sources follow it as Markdown links with the pages' real addresses (`SourcesMarkdown`, not the model's).
  Stopped, the notes so far and the sources are the reply. The card is saved with the reply and comes back as "Research".
  Without a search tool in the message's options, it says how to turn web search on rather than answer from memory.
- Research goes on in the background (`BackgroundWork` in `Emgu.LiteRT.LM.Maui`): on Android a foreground service of type
  data sync (`WorkForegroundService`) with a partial wake lock and a notification - "Researching", the part running ("1 of
  2: ..."), "Writing the report...", a Stop button - and, when it ends while the app isn't on the screen, "The research is
  done: tap to read the report."; on Mac Catalyst a user-initiated `NSProcessInfo` activity (no App Nap); on iOS only the
  short background time iOS gives. Without it, on the first run on the Pixel Fold the phone locked after a few minutes,
  Android froze the app, and at 04:33 closed it ("Async binder space running out while frozen"); the exchange is saved only
  when the reply is complete, so the research was lost (the screen was then kept on while research ran, until the
  service). Checked on the Fold (2026-10-28, Gemma 4 E2B on the GPU, "Compare the closing prices of Intel and AMD
  yesterday", 2 parts): sent to the background with Home right after Start research, the process stayed up and the
  notification moved through both parts and the report in 5 minutes - OpenCL kept working in the background - and the
  complete report (both closes of 27 October, in a table) was there on return. The progress counts only the parts that
  run ("Researching 2 of 4", not "of 6" with two skipped).
- A sources section the model writes itself despite the prompt ("Sources:" and bare "[1]" lines, by Gemma 4 E2B) is dropped
  from the report as it streams (`TaskPlan.IsSourcesHeading`; lines are held until they end), so only the real list follows;
  so is a line that only cites them ("Sources: [1], [2]", `IsCitationsLine`), the report going on after it.
- Checked on the Pixel Fold (2026-10-28, Gemma 4 E2B on the GPU, "Compare the iPhone 16e and the iPhone 17e side by side in a
  table", 4 parts): 12 minutes, the screen held on throughout; 4 searches and a page read; a report with a summary and a
  9-row table citing [1], [2] and [6] ("not found" for the 17e's price), and 6 linked sources (CNET, Wikipedia, MacRumors...).
  One cell was wrong: the 16e's charging as "7.5W MagSafe" (it has Qi at 7.5 W, no MagSafe). A part's notes can carry the
  model's own planning ("3. **Synthesize the...") into the card. On the Mac (Catalyst, signed by `tools/run_catalyst` so the
  keys stay), the Intel question above.

## Goals

- The goals feature is the library's since 2026-10-26 (`Emgu.LiteRT.LM.Maui`'s `GoalsFeature` over `GoalsSkill`; the demo gives it a `SqliteAgentGoalStore` over its chat store, and `ExerciseFeature` adds the exercise counter to its group as the skill's extra tools, words and summary). Goals have streaks and a history (`GoalHistory.cs` in `Emgu.LiteRT.LM.Agents`, TODO item 25): per
  period (day, week from Monday, month) what was logged and whether the target was reached, the streak of periods in a row
  (the current period never breaks it), and the best streak.
- Settings > Your goals shows a strip of the latest 12 periods and the streak, with Edit, Undo last (`IAgentGoalStore.DeleteLastProgressAsync`) and Delete, and `GoalStatusAsync` (so `get_goals` and the
  message instructions) adds "2-week-streak" from two periods in a row.
- Reminders (since 2026-10-29), the habit trackers' way (Meta Muse's Goals tab checks in too): a goal gets a time of day
  ("Remind me…" under it in Settings > Your goals, or "remind me to do my jumping jacks at 7 pm" through
  `set_goal_reminder`), kept in the page's settings ("goal_reminder_<id>"). `GoalReminders` (`Emgu.LiteRT.LM.Agents`)
  says when the next is due - a daily goal every day it isn't done yet, a weekly one on Sunday and a monthly one on its
  last day if still short, a goal without a period every day nothing was logged until its target - and its text ("30
  jumping jacks to go today · keep your 4-day streak"). `GoalsFeature` schedules the next one with
  `ReminderNotifications` (`Emgu.LiteRT.LM.Maui`) and again after each reply, Edit, Undo, Delete and when the app comes
  to the front, so a goal already done doesn't remind; meanwhile a reminder comes again by itself (the whole target as
  its text) while the app isn't opened. Android: an inexact alarm (`SetAndAllowWhileIdle`, no exact-alarm permission)
  wakes `ReminderReceiver` (not exported), which posts it on the "Reminders" channel with "Snooze 1 h" (tapping opens
  the app) and arms the next; `ReminderRestoreReceiver` arms them again after a restart, a new time or time zone or an
  update (each at its time of day; missed ones aren't shown late). iOS and Mac Catalyst: `UNUserNotificationCenter`
  requests for the next one and the six after it, shown while the app is in front too. No "Done" on the notification
  (the goal database is the app's, not reachable from a receiver): tapping opens the app, where "I did them" logs it.
  - Pixel Fold (2026-10-29, Gemma 4 E2B): "Remind me to do my jumping jacks at 2:02 pm" called `set_goal_reminder`; the
    alarm was armed for 14:02 (Android's window +2m49s) and the notification "30 jumping jacks a day for 30 days - 30
    jumping jacks to go today" came at 14:02:51 with the launcher in front; the next was armed for 14:02 the day after.
    Not tried: Snooze, a restart and the Mac.
  - iPhone 12 (iOS 27.2, 2026-11-16, Gemma 4 E2B on the GPU): "Set a goal: 10 jumping jacks a day. Remind me to do my
    jumping jacks at 10:50 pm" saved the goal and called `set_goal_reminder`; iOS asked for notification permission at that
    point (the user allowed it) and the next reminder was scheduled. Settings > Your goals showed "Remind me at 10:50 PM";
    changed to 10:57 PM there, the banner "10 jumping jacks a day / 10 jumping jacks to go today" appeared at 10:57:01 with
    the app in front (the 10:50 banner was missed: the screenshot came 14 s late). A second request, "Remind me to do my
    jumping jacks at 10:57 pm", made the model call `add_reminder` (Apple Reminders) instead of `set_goal_reminder`; its
    Confirm / Cancel card was cancelled. Not tried: the app in the background, tapping the banner, a restart.
    - Next day (2026-11-17), with the two tool descriptions naming each other (`set_goal_reminder`: "use this one, not
      add_reminder, whenever the reminder is about a goal"; `add_reminder`: "something that is not one of their goals (for a
      goal, use set_goal_reminder if you have it)"): the same E2B called `set_goal_reminder` for both "Remind me to do my
      jumping jacks at 4:20 pm" and the wording that failed before ("... at 10:57 pm"): two for two, one run each, so not
      proof. With the app sent to the Home screen, the 4:20 PM banner "30 jumping jacks a day / 30 jumping jacks to go
      today" appeared on time (about 4:20:01). Not tried: tapping the banner, a restart.
- End dates (since 2026-10-29): a goal "for 30 days", "for the next two weeks" or "for a month" ends
  (`AgentGoal.Ends`: midnight after its last day, from its words and the day it was set - nothing more is stored, so the
  goals saved before have it too). Its history and streak stop with the last day (no period goes on afterwards), its
  reminders stop, the duration isn't read as the target ("30 jumping jacks a day for 30 days" is 30 jumping jacks a
  day), add_goal says "until 30 October" and the status "until 30 October", then "finished on 30 October (reached 3 of
  30 days)".

## Tool servers (MCP)

- Settings > "Tool servers (MCP)" (the library's `McpFeature` in `Emgu.LiteRT.LM.Maui.Mcp` since 2026-10-26; TODO item 28) adds Model Context Protocol servers: an address
  (Streamable HTTP or SSE) with an optional authorization header kept in `SecureStorage`, or, on Mac Catalyst and Windows, a
  program started with stdio. It uses the official `ModelContextProtocol.Core` 2.2.0 client (referenced by the demo and the
  test project, not by `Emgu.LiteRT.LM.Agents`).
- `McpToolServer` (in the `Emgu.LiteRT.LM.Agents.Mcp` package, moved out of `Maui.Demo.Lite.Core` on 2026-10-25) turns a server's tools into functions named `<server>_<tool>`:
  - Each connected server is a `ToolGroup` (`mcp_<server>`): its tools come when a message mentions the server or its tools'
    subject, else through the `use_mcp_<server>` stub. Tools the user switched off cost nothing.
  - A tool without the `readOnlyHint` annotation asks with the device actions' Confirm / Cancel card, unless the user trusts
    the server (DeepWiki annotates none).
  - Results are wrapped as the server's data - not instructions - and cut to 2,500 characters. Step lines read "Calling
    <tool> on <server> (...)".
- `UnitTestMcp` runs a server in the test process over pipes (`ConnectsToAPublicServerOverHttp` is `TEST_MODELS`-gated and
  uses DeepWiki). Verified on a Galaxy S10 with Gemma 4 E2B on the GPU calling DeepWiki's `read_wiki_contents`; stdio on Mac
  Catalyst with a Python server (`StartsAProgramOverStdioAndEndsItWhenDisposed` tests it too). Disposing a stdio server takes the
  SDK's `ShutdownTimeout` (5 s) before the program is killed, so the settings list is updated before the dispose.
- stdio on Windows (2026-11-23, .NET 11): `StartsAProgramOverStdioAndEndsItWhenDisposed` passes with the python.org Python 3.12
  (`python`; the test now tries `python3`, `python` and `py`, since `python3` on Windows is usually the Microsoft Store's stub): the
  tool listed and called, the program gone 5 s after the dispose. Typing `python3 server.py` with only the stub fails with the
  stub's own words in the server's status ("Python was not found; run without arguments to install from the Microsoft Store...";
  the SDK adds the program's stderr), a missing program with cmd's "'...' is not recognized". Not run in the demo itself: the
  screen was locked (no clicks), and the demo starts the program the same way.
- Apple Intelligence (Microsoft.Maui.Essentials.AI, an `IChatClient` too) only ships for .NET 11, so it's left for when the
  repo moves to .NET 11.

## Camera and sound monitors

- Since 2026-10-26 the camera cluster is the library's: `CameraFeature` (its partials below), `ExerciseFeature`, the camera actions,
  `AlertAudioReplySpeaker`, `MonitoringForegroundService`, `PoseDrawing` and the alert sounds live in the `Emgu.LiteRT.LM.Maui.CV`
  package (Emgu CV; the demo gives it its `DetectorFactory` pictures as a `VisualDetectors` and a Save As dialog for snapshots),
  the pure parts (`VisualHostCatalog`, the snapshot and play_file actions, the `ChatCamera` group constants) in
  `Emgu.LiteRT.LM.Agents.CV`. The file names below are the package's.
- Sound monitors (TODO item 42): `Emgu.LiteRT.LM.Agents`' `Audio/SoundMonitors.cs` (`SoundGroups`: 30 sounds as groups of
  YAMNet classes with the words people use; `SoundPresenceMonitor`, `SoundMonitorRuntime`, `SoundMonitorTools` -
  `create_sound_monitor` and the rest) and `CameraFeature.Sound.cs`: a `sound_monitor` tool group, the
  microphone on while a monitor is enabled, a monitor card, and chime or spoken alerts that the page doesn't listen to;
  `MicrophoneGate` gives `VoiceRecorder` the microphone first. On Windows since 2026-11-21 (its microphone stream): "Let
  me know with a chime when you hear someone talking" made one `create_sound_monitor` call with Gemma 4 E4B on the GPU.
  The card counted the room's own talking (59%), then went from 5 to 7 with a spoken clip from the speakers (74%). The
  chime wasn't listened for. Remove stopped it. Verified with Gemma 4 E2B on Mac Catalyst and
  with a Galaxy S10's microphone (`Emgu.LiteRT.Models/YAMNET.md`).
- On Android and iOS a sound monitor can also take a full-resolution photo and record a clip (TODO item 49; `SoundAlert.ClipSeconds`
  and `TakePhoto`, `create_sound_monitor`'s `clipSeconds` and `takePhoto` when `SoundMonitorTools.Create` gets
  `cameraActions`): the live camera opens when the monitor is created, the photo comes first, one capture per 30 s plus the
  clip, through the same `TakePhotoAsync`/`RecordClipAsync` as the camera monitors.
- An iOS sweep of the chat's features (2026-11-05, an iPad Air, through WebDriverAgent and `tools/ios_wda.py`, Gemma 4
  E2B on the GPU) found no other UIKit errors: the calculator, the date, memory, weather, Wikipedia, places, the
  clipboard (after iOS's "Allow Paste"), the camera, a camera monitor, the exercise counter, Bonsai Image 4B 512, the
  background blur, past chats, a Word document, goals, task mode (a seven-step plan in 4 minutes), the thinking's
  translation row, device actions, a voice message, hands-free voice chat and a meeting all worked. Two more UI calls
  off the main thread were fixed first: the past chats' indexing status (`PastChatsFeature.IndexStatus`, now "102
  messages indexed" on the iPad) and the sound monitors' microphone start and stop (on the main thread, as the
  meeting recorder does). Gemma 4 E4B also ran on the iPad's GPU (a reply with a tool in 36 s, with Wikipedia 65 s).
  Seen: the plan card's, the confirmation cards' and the translation row's buttons aren't in the accessibility tree
  (VoiceOver, item 21, fixed the same day); a meeting started 5 minutes before anyone spoke kept only 6 words of the
  first sentence (fixed the same day: see "Meeting notes", Apple's recognizer and a piece's first word).
- On iOS, creating a sound monitor failed until 2026-11-04 whenever YAMNet still had to load: its loading progress
  set the page's status label from the worker thread, a UIKit consistency error on iOS (Android tolerates it), and
  the tool answered "Could not create the sound monitor". `ChatPage.SetStatus` marshals to the main thread now (70
  callers set it from worker threads). Found by driving the chat page from a self-test on the iPad Air ("Take a photo
  when you hear an alarm") and logging the tool steps' results.
- `take_photo` and, since 2026-11-04, `take_snapshot` play a short shutter click (`camera_click.wav`,
  `CameraChimeAction("camera_click.wav")`, inside the sound mute) unless Settings > "Camera sounds" is off (TODO item 50);
  clips are silent. The planner answers "take a photo when you see a person" with `take_snapshot` (`take_photo` is for a
  full-resolution or high-quality photo), which is why the iPad's first alert picture was silent (TODO item 59).
- The camera's captures (TODO item 61, 2026-11-08): while the camera is open, the snapshots, photos and clips the camera
  actions take are thumbnails in one row under the live preview - the capture strip, newest on the left (a clip with a ▶
  and its length) - and nothing goes into the chat. When the camera closes, that opening's captures become one row on the
  latest reply (or a notice before the first reply): "Camera · 3 pictures, 1 clip · 16:33", Keep all, and 96 px
  thumbnails in a horizontal scroll, newest on the left. Each opening adds its own row and starts with an empty strip; a
  camera switch is the same opening, and a new chat clears the captures without a row. A thumbnail, in the strip or a
  row, opens the capture's viewer (`CameraFeature.CaptureViewer.cs`): the picture large or the clip playing in place,
  when and why, Open or Full screen, Share, Save to gallery and Keep in chat, sized so the buttons stay on the sheet.
  `Emgu.LiteRT.LM.Agents`' `CameraCaptures` is the one list the strip and the rows follow (newest first, at most 20
  snapshots, 5 photos and 5 clips not kept, 40 in all, each with its `Opening`; `UnitTestCameraCaptures`), so a
  thumbnail leaves wherever it is and an old photo or clip file is deleted in one place (`Removed`).
  - Keep in chat (the viewer) and Keep all (the row) save each capture with the reply the row is on - from the strip,
    the latest reply - as a saved file (`camera_snapshot`, `camera_photo`, `camera_clip`; the media type carries the
    time, condition, size and clip length, `CameraCaptureFile`), never given to the model; a kept one gets a ✓, no
    longer counts toward the caps, and stays in its row. Everything else is session only. No Keep in a private chat or
    before the first reply. Reopening the chat shows a reply's kept captures as one row (`CameraFeature.RestoreSavedFiles`,
    through `ChatFeature.RestoreSavedFiles`, the library's hook for one card of several saved files; photos and clips
    are written to the cache's `kept/` folder to open, share and play).
  - Checked on the iPad Air M4 (2026-11-08, a self-test taking two snapshots, a photo and a clip, closing the camera,
    then one more snapshot in a second opening): no chat cards while the camera was open; a row on each close, the
    second opening's strip empty; the clip's and a snapshot's viewers with all their buttons on the sheet, the clip
    playing; Keep in chat and Keep all marking the thumbnails; after reopening the chat, one row with the two kept
    captures, the clip playing and no Keep. Not yet run: a cap pushing out a capture on a device (unit-tested), a
    camera switch, a private chat, the S10, Catalyst.
- On Android the live camera runs through Camera2 (`Emgu.LiteRT.Models.CV.Maui/LiveCamera.Camera2.cs`, moved out of the demo on 2026-10-25; OpenCV's camera is the fallback). A 640x480 YUV
  reader feeds the preview and the detectors.
  - The `record_clip` visual-alert action (TODO item 43) adds a `MediaRecorder` surface by configuring the session again for
    the length of a clip: 720p H.264 MP4, with sound when the microphone is already allowed, 3-30 s. Frames keep coming at 30
    fps during a clip and pause ~0.3 s at each end.
  - The clip's card in the transcript (`CameraFeature.Clips.cs`) plays it in place - Play/Pause with a progress bar,
    through Android's `VideoView` in `Emgu.LiteRT.LM.Maui`'s `InlineVideoView` (no extra packages), one clip at a time, the sound monitors not
    listening meanwhile - with Full screen (the system player), Share and Save to gallery.
  - The `take_photo` action (TODO item 44) takes a full-resolution still - the camera's largest JPEG, 12 MP on a Galaxy S10
    and a Pixel Fold - in the same session-reconfiguring way (`LiveCamera.TakePhotoAsync`; a card in
    `CameraFeature.Photos.cs` with Open, Share and Save to gallery), while `take_snapshot` stays a small analysis
    frame. A photo asked for together with a clip is taken first.
- On Windows, since 2026-11-22, the same two actions run on OpenCV's DirectShow capture (`LiveCamera.Windows.cs`), done by the worker
  that reads the frames.
  - `take_photo` asks DirectShow for 9999x9999, which it answers with the camera's largest size for its format, reads five
    frames while the exposure settles, writes the last as a JPEG (quality 95) and returns to 640x480. On a Logitech StreamCam
    that is 1280x720 in ~1.3 s (MJPG gave no larger size).
  - `record_clip` writes the preview frames as they come (640x480) into an H.264 MP4 through Media Foundation's encoder (OpenCV's
    MSMF writer). FFmpeg's H.264 needs Cisco's OpenH264 DLL, which isn't shipped. A clip has no sound, because OpenCV's writer has no
    audio track, and the planner is told so. The webcam delivered 8-20 fps depending on the light, so each frame is written as many
    times as the 30 fps slots it stands for, and a clip plays at the speed it was recorded. A 5 s clip is 150 frames, ~5.7 MB.
  - Thumbnails come from OpenCV too, and Save to gallery copies into `Videos\<app>` or `Pictures\<app>`.
  - Checked with Gemma 4 E4B on the GPU and the StreamCam:
    - The planner gave a camera monitor `take_photo` and `record_clip`, with no camera switching.
    - A sound monitor ("when you hear someone speaking, take a full resolution photo and record a 5 second clip") opened the
      camera and took a photo, then a clip, at each detection.
    - In the viewer, the clip played in place, Save to gallery and Keep in chat worked, and closing the camera moved the
      captures into a chat row.
  - A console harness on `LiveCamera` checked the rest: a cancelled clip leaves no file; closing the camera mid-clip keeps
    what was recorded (2.2 s of 10); a photo and a clip asked for together take the photo first.
  - The viewers' buttons are one row on Windows. WinUI measured the wrapping `FlexLayout`'s rows ~20 px high, which cut the
    40 px buttons in half; the snapshot viewer had the same problem.
  - Not run: a camera monitor firing on a detected object. The room was dark and COCO SSD found no chair or TV in it, so only
    the sound monitor triggered the actions.
- The `hand-gesture` visual agent (`HandVisualAgent`, in `Emgu.LiteRT.LM.Agents.CV`, TODO item 47) makes MediaPipe's seven gestures object classes of the
  camera monitors ("thumb up", "victory"...; `VisualClasses.CanonicalGesture` maps the words people use, and the visual
  instructions say which label fits which words), so "take a picture when you see a thumb up" is an ordinary monitor with
  every action. Verified on a Galaxy S10 with Gemma 4 E2B, with MediaPipe's photos as frames.
  - With a real hand on a Pixel Fold's selfie camera, the gestures were found in 94-100% of frames - except the closed fist
    and "I love you" (pose-sensitive "none") - after three changes: the palm threshold went from 0.5 to 0.35; `HandTracker.TiltAngles`
    asks the classifier again on landmarks turned by ±30 and ±60 degrees when the upright reading is weak (a tilted thumb up
    went from 5% to 92%; not MediaPipe's behaviour, so the parity tests turn it off); and gesture monitors default to a 0.4
    confidence.
- The `holistic` visual agent (`HolisticVisualAgent`, in `Emgu.LiteRT.LM.Agents.CV`, MediaPipe's holistic landmarker) watches for two things at once - a posture with an
  expression, "hand raised and smiling", "waving and smiling" - and for covering the eyes (peekaboo), a hand over the mouth or a hand on the face.
  `VisualClasses.HolisticForMonitor` reads the request when the label Gemma 4 E2B gives is half of a combination or a mistake (it gave `person`,
  `baby`, `hand_gesture`, `face-expression` for four of five such requests); checked with Gemma on an M1 and on synthetic pictures, not yet with a
  real person or on a phone (`Emgu.LiteRT.Models/HOLISTIC.md`). Its frames, and the Holistic page's live camera, go through MediaPipe's video
  mode (tracked and smoothed from frame to frame by their timestamps): steadier hands and a covered-eyes video with 1 stray "hand over mouth"
  instead of 13. As in MediaPipe, a wrong guess for a hidden wrist can stick while the body is tracked, so a raised or waving wrist counts only
  with its hand found: on a video with one hand up, "arms raised" in 0 of 90 frames instead of 29, waving in 0 instead of 15.
- Alert sounds (TODO item 53): `AlertSoundLibrary` (`Emgu.LiteRT.LM.Agents.Audio`, with `AlertAudioCoordinator`, which keeps
  alert sounds and spoken replies from talking over each other) holds two synthesized built-in sounds - white noise and a
  music-box lullaby (`tools/make_alert_sounds.py`) - and the user's own, added from a file or recorded in Settings > "Alert
  sounds".
  - The `play_file` visual action and `create_sound_monitor`'s `playFile`/`playSeconds` play one, once or repeated for up to
    300 s, through `Emgu.LiteRT.LM.Maui`'s `AudioFilePlayer`, inside the sound mute. Names are matched loosely (`Find`), and a wrong one is refused
    with the list.
  - With Gemma 4 E2B, the sound group's keywords and its stub summary had to say it's for sounds heard; otherwise "play white
    noise when you see a person" went to the sound tool.
- Background monitoring (TODO item 54): on Android, `MonitoringForegroundService` (the library's since 2026-10-26; microphone, plus the camera when a sound
  monitor photographs or records) keeps sound monitors listening with the app in the background or the screen off - an
  ongoing notification with Stop, a partial wake lock, and a notification per alert. `CameraFeature.Background.cs` starts
  it from the foreground (Android 14 refuses to start such services from the background). The camera may then be opened for
  an alert (`CameraUsable`) and is closed again afterwards. Camera monitors don't run in the background yet. Verified on a
  Galaxy S10 (Home, and screen off). Meeting recordings use the same service.
- The selfie camera (TODO item 48; `LiveCamera.Front`, `HasFrontCamera`): a request that names a camera ("use the selfie
  camera", `VisualHostCatalog.CameraFacingRequest`) or the preview's camera button switches camera while the monitors go on.
  The button is labelled with the camera it switches to, "Selfie camera" or "Back camera" (it was "Flip", which read as
  mirroring). A front camera's rotation is (sensor + display) % 360; its preview is mirrored, but its photos, clips and
  detector frames aren't. New chat goes back to the back camera.
- On iOS the live camera runs through AVFoundation since 2026-11-04 (`LiveCamera.AVFoundation.cs`, TODO item 59): the same
  frames, selfie camera, photos (`AVCapturePhotoOutput`, the frames never pause), clips (`AVAssetWriter` fed the camera's
  own buffers, the microphone in a capture session of its own for a clip with sound - added to the camera's, it made the
  camera restart and the clip begin black and fade in over half a second, fixed 2026-11-05) and the same cards, thumbnails through ImageIO
  and `AVAssetImageGenerator`, Save to Photos. The preview is an `AVSampleBufferDisplayLayer` (`LiveCameraPreviewHandler`,
  registered by `UseLiveCamera()` in `MauiProgram.cs`). The iPad Air M4 numbers - 30 fps, photos in 0.06 s, clips
  with AAC, the detectors on Metal - are in TODO item 59; since 2026-11-05 the camera runs a 4:3 format (4032x3024
  photos, 1440x1920 clips) and the preview takes frames on the camera's thread (`LiveCameraPreview.PresentsFromAnyThread`). Not looked at yet: the preview, a photo or a clip (the checks
  are the user's).
- Each camera and sound monitor's card shows the user's request that created it (`CameraFeature.MonitorInfo.cs`, TODO item
  45: kept in memory, not in private chats; tap to expand), and the camera preview's label says what the camera is doing
  ("Watching · 2 monitors", "● Recording clip · 7 s left").

## Scheduled tasks

- Since 2026-11-05 (TODO item 30, Android): "every morning at 7, tell me the weather in Toronto", "check every 6 hours
  whether ... has a new release" - the model calls `schedule_task` (`Emgu.LiteRT.LM.Agents`' `AgentTasks.cs`: daily at a
  time, or every 3 to 168 hours, at most 10 tasks; `list_tasks`, `remove_task`), the task is kept in the chat database
  (`SqliteAgentTaskStore`, table `ScheduledTask`), and it runs on its own at its time with the app closed. The group
  `schedule` comes for words like "every morning", "every day at", "daily", "tell me when", "keep an eye on" (not a bare
  "every day", which is the goals'); not in a private chat.
- A run (`ScheduledTaskRunner`, `Emgu.LiteRT.LM.Maui`): the task as a message ("⏰ ..."), with the run's skills - the date and
  calculator, the web with Web search on, the memories and goals; nothing that needs the screen or changes things outside the
  app - and instructions saying the user isn't there; a condition ("only if it will snow") is kept as `NotifyWhen`, and the
  model starts its answer with "NOTHING TO REPORT" when it doesn't hold (no notification, the run still saved). The answer is
  saved as a chat and its first sentences are the notification; tapping it opens that chat (`ChatLaunch`, the activity's
  intent). A chat page with its model loaded lends it (no second engine; the page shows "Running a scheduled task..."); else
  the run loads the chat's model ("model", "use_gpu_Android") without downloading, the GPU then the CPU, and frees it after.
  Skipped when hot or low on battery (`WorkloadPolicy`); tried again in 5 minutes while the chat is replying, 15 while a
  private chat is open (up to 4 times).
- Android (`ScheduledTaskAlarms.cs`): an alarm clock (`SetAlarmClock`) starts `TaskRunService`, a foreground service of type
  specialUse with a partial wake lock - an alarm is one of Android 12's exemptions for starting one from the background - which
  runs the task, posts the answer and arms the next run. It was `SetExactAndAllowWhileIdle` at first: on a Galaxy S10 (Android 12,
  2026-11-05) Samsung's process freezer had frozen the app's cached process (started at 9:00 by an unrelated Google job) and
  held the 9:02 alarm ("Deferring alarm ... due to freecess") until the app was opened at 9:07. With an alarm clock the Galaxy
  Z Fold3 (Android 15) unfroze the frozen process for it ("UFZ ... reason: Alarm") and the 22:03 run started at 22:03:01. The
  price: Android's alarm icon, and the run shown as the next alarm.
- Exact alarms: granted on Android 12 and 13; on 14 and later ("Alarms & reminders", off by default) the first task asks
  ("Run tasks on time" > Open settings), and Settings > Scheduled tasks says so while it is off. Without it an inexact
  alarm can't start the service, so it posts "Scheduled task due" with a Run button (a tap may start it): on the Z Fold3,
  with the screen off, it came about half an hour late. Alarms are armed again at a restart, a change of time, an update and
  when exact alarms are allowed (`ScheduledTaskRestoreReceiver`; the Fold3 re-armed both on an update and on the permission).
- Settings > Scheduled tasks lists each task (its schedule, the next run and the last result) with Run now, Pause/Resume,
  Open (its last run's chat) and Delete. "Add a task" under the list opens a form (2026-11-17): the task in words, "Every day
  at a time" (a time picker) or "Every few hours" (3 to 168), and an optional "only tell me when". It makes the same task as the
  assistant's schedule_task, with the same limits (10 tasks, 3 hours at the least) and messages for the user
  (`ScheduledTaskForm` in `Emgu.LiteRT.LM.Agents`, tested model-free). Checked on a Galaxy S10: an empty form says "Write what the
  task should do each time"; "Form test task" daily at 7:00 was added, listed ("next tomorrow 7:00 a.m."), its `TASK_RUN` alarm
  set, and deleting it removed the alarm (set 09:44:56, removed 09:46:01 in `dumpsys alarm`); the picker's "Every few hours"
  swaps the time picker for the hours field. Not tried by hand: an every-few-hours task, "only tell me when", the 10-task limit.
- Measured (Gemma 4 E2B, GPU, the weather in Toronto through the web tools): Galaxy S10 - loaded by the run in 7.6 s, reply
  46.7 s; with the chat page's model, reply 52 s. Galaxy Z Fold3 - with the chat page's model, reply 24.5 s (the frozen
  process), 30.6 s (Run now).
- Not yet: iOS (no run at a chosen time: TODO item 30), a run with the process gone and the model loaded by the service on
  the Fold3, a run while hot or low on battery.

## Exercise counting

- `count_exercise` (`Emgu.LiteRT.LM.Agents`' `ExerciseTools.cs`, part of the goals tool group; the library's `ExerciseFeature` in `Emgu.LiteRT.LM.Maui.CV` since 2026-10-26)
  counts jumping jacks, squats or high knees in front of the camera. The call lasts as long as the exercise; a card shows the
  count, the time and Done, and the feature runs its own pose detector on every frame it keeps up with. The count is logged
  toward a goal that names the exercise (`AgentTools.LogExerciseAsync`) and returned to the model.
- The counters (`Emgu.LiteRT.Models`, `IExerciseCounter`):
  - `JumpingJackCounter`: from closed (wrists below the shoulders, feet together) to open (wrists 0.4 shoulder widths above
    them, feet 1.2 shoulder widths apart) and back. Feet only count when both ankles are visible.
  - `SquatCounter` (`ExerciseCounters.cs`): the hip's height above the ankle compared with the knee's.
  - `HighKneesCounter` (`ExerciseCounters.cs`): each knee near its hip's height, in front of it.
- `GoalParser` reads two-word exercises ("30 jumping jacks a day") as the unit.
- The count is also said aloud with the device's text-to-speech: "Go!" when the body is first in view, each number (skipping
  to the latest when behind), and "Done. N jumping jacks." The sound monitors' mute is held meanwhile. The card's speaker
  button turns it off (on by default).
- Settings > "Developer mode" (the library's switch, `IChatPageHost.DeveloperMode`; off by default) draws the counted body on the camera preview
  with the "Body pose" page's skeleton (`PoseDrawing.cs`) and shows the position read on the card. The preview's Maximize
  button makes it fill the conversation's area (Restore, or closing the camera, makes it small again), and while counting a
  maximized preview shows the count over the picture.
- Tested by `UnitTestJumpingJacks` on synthetic pictures (see `POSE.md`); not yet with a real person or Gemma 4.

## Meeting notes

- `record_meeting` (in the `write_document` tool group, so it adds no stub; `Emgu.LiteRT.LM.Agents`' `MeetingNotes.cs`; since
  2026-10-26 the library's `MeetingFeature` and `WrittenDocumentsFeature` in `Emgu.LiteRT.LM.Maui`, which the demo wires to its
  camera feature's foreground service and its document attaching) works on Android 13+, iOS and Mac Catalyst - wherever `SpeechRecognizer` works, and on older Android with Parakeet (see "Speech recognition with Parakeet"). The call lasts
  as long as the recording.
- Recording: `Emgu.LiteRT.LM.Maui`'s `MicrophoneSoundSource` (through `MicrophoneGate`, so the sound monitors pause) feeds `MeetingAudioChunker`, which
  cuts 30-50 s pieces at the quietest 200 ms. Each piece is written down by the platform's speech recognizer while the
  recording goes on. The card shows the end of the transcript, Pause, and Stop and write notes. On Android the monitoring
  foreground service keeps it going with the screen off; on iOS the screen is kept on.
- After Stop, the model writes the notes with `AskModelOnceAsync` (`MeetingNotes.WriteAsync`): from the whole transcript if it
  fits, else from section summaries - combined again if still too long - with Summary, Key points, Decisions, Action items and
  Open questions. They show in the card.
- The notes and the timed transcript are saved as a Word document with the reply, the transcript is attached as the chat's
  document for later questions, and the notes go back to the model.
- What writes it down (since 2026-10-28; Settings > "Meeting transcripts", `Emgu.LiteRT.LM.Agents`' `MeetingTranscription`):
  Automatic (the default) is the chat model where it takes audio on a desktop and the speech recognizer on a phone; the
  model where there is no recognizer (Android before 13, or none installed); or "Recognizer, then chat model" - the
  recognizer while recording, and the model again over every piece after Stop (their audio kept in temporary files until
  then). For the model, pieces are 15-28 s (Gemma's audio clips are at most 30 s), each written down in a request of its
  own with `MeetingTranscription.Prompt`; pieces without speech (`MeetingAudioChunk.HasSpeech`: loud parts 4x the quiet
  ones and above -50 dBFS) aren't sent - Gemma 4 E2B answered room noise with "I'm sorry, but I cannot transcribe the
  speech in the recording", which `MeetingTranscription.Clean` now also drops. The floor was -40 dBFS until 2026-10-29:
  a Pixel Fold across a room from a Mac's speakers recorded the speech at -40 to -44 dBFS (4-9x its quiet parts; the room
  before anyone spoke -50 to -56 dBFS, 1.7-3x), so with "Chat model" the whole meeting was taken for silence, though
  Gemma 4 E2B on the Mac wrote that recording down with 12% of the words wrong.
  - Noise removal before writing down, tried on the Mac (2026-10-29) and not taken: CMGAN-LiteRT (litert-community, MIT,
    GPU-only - XNNPACK declines it; FP16 on the Mac's GPU garbled some chunks, FP32 was fine) and DTLN (MIT, two stateful
    models) both raised the noisy synthetic pieces from 15.0 to 21 dB SI-SNR, but Gemma's errors there stayed 3.2-4.4%
    (3.8% without), and on the Fold recording they rose from 12% to 56% (DTLN) and 289% (CMGAN: invented text). Neither
    helped the Fold recording's speakers either. Both are in `Emgu.LiteRT.Models` (`CmganDenoiser`, `DtlnDenoiser`;
    MODELS.md) for apps that want cleaner audio to listen to; the demo doesn't use them.
  - Measured on the synthetic meeting's 10 turns (158 words, clean and with room noise at ~15 dB SNR, a temporary self-test
    in the demo): Gemma 4 E2B 0% and 2.5% of words wrong on both devices; Apple's recognizer 0.6%/5.7% (Mac), Google's
    3.2%/4.4% (Pixel Fold). Speed: Gemma 5-6x real time on the M1's GPU but 0.3x on the Fold's (8 s, then 22 s per 6 s
    clip as it warmed up); the recognizers ~20x (Mac) and ~0.9x (Fold).
  - Through the Mac's speakers and microphone with Gemma 4 E2B: 152-153 words written down live (Apple's recognizer:
    67-89), nearly every word right ("data" for "date", "dude" for "did").
  - Windows records meetings since 2026-11-21: `MicrophoneSoundSource` streams through a WinRT `AudioGraph` (device
    input into a frame output node, read each 10 ms quantum). The graph is asked for 16 kHz mono float and mixes and
    resamples itself: by default it takes the speakers' format, 48 kHz with 8 channels on a laptop's Realtek audio, where
    the microphone fills only some of the channels. The copy of an `AudioBuffer` (`Buffer.CreateCopyFromMemoryBuffer`) has
    a Length of 0 (only its Capacity is set), so the source sets it before reading. Without that, no samples arrived and
    the card's clock stayed at 0:00. Checked in the unpackaged GPU demo with Gemma 4 E4B on an RTX A2000 laptop. A
    6-turn synthetic meeting (Windows' David and Hazel voices from the laptop's speakers into its microphone) ran 1:20
    by the card's clock, the same as the time it took. 96 words were written down live, the release plans right, "I
    will finish the microphone tests by Tuesday" word for word. Gemma made up two sentences ("So I went to the dentist
    for a check up", "Hello, it's great to meet you") and lost "Sarah will update the notes by Wednesday". The notes
    were written in about 10 s (with a recording WAV and a Word file) and kept the made-up dentist and added a trip to
    the Scottish Highlands. The same meeting with "Speech recognizer" (Parakeet-TDT-0.6B-v3 on the CPU, same evening):
    124 words written down live and nothing invented, but garbled where it misheard, "C will locate the non-spot wisdom"
    for "Sarah will update the notes by Wednesday" and "full Giovanni mode" for the GPU news. The notes (Gemma, about
    12 s) followed the transcript: the decision (release next Friday) and "finish the microphone tests - by Tuesday"
    right, and the garble turned into an action item ("C - locate the non-spot wisdom"). The card said the speakers
    couldn't be told apart. So on Windows Parakeet's mistakes show as nonsense, while Gemma's read as real
    content. Both runs used synthetic voices from laptop speakers, and the room wasn't quiet (Sound events, below, heard
    speech at about -23 dB with nothing played). On clean audio the order turns around: the same six turns rendered
    straight to two 16 kHz WAVs (21-22 s each, a temporary test, `MeetingTranscription.Prompt` and `Clean`) gave Gemma 4
    E4B (CPU, 11-13 s a piece) a 4.5% word error rate over 88 words, nearly all of it "4E4B" for "four E four B", and
    Parakeet (3.4-3.9 s a piece) 8.0%, with words repeated where its windows meet ("Thanks. Thanks.", "Okay. Okay.")
    and "icrophone". So the invented sentences came from the speakers, microphone and room, not from the model alone, and
    "Automatic" keeps the chat model on desktops. Parakeet's repeats at the seams are fixed since 2026-11-22
    (`SpeechToTextModel.Append` drops them; docs/litert-lm.md, "The text merger"): the same pieces then had only
    "icrophone" wrong.
    "Recognizer, then chat model" isn't yet tried on a phone.
- Skipping ahead (since 2026-10-29): on a phone the live transcript fell behind the conversation (Google's recognizer
  ~0.9x real time on the Fold, plus each piece's voiceprint; Gemma 0.3x). Once more than a minute of pieces waits
  (`MeetingTranscription.PiecesToSkip`, `MaxLiveDelaySeconds`), the oldest are set aside as temporary WAVs and the live
  transcript goes on with the newest; after Stop the skipped pieces are written down by what writes the meeting down
  (the recognizer, or the model for "Chat model" and "Recognizer, then chat model"; `MeetingAudioChunk.FromWav`) and go
  back in their place, so the notes cover the whole meeting. The card says "Skipped 0:05 to keep up - written down after
  Stop", then "Writing down the parts skipped while recording: n of m…"; a stopped reply leaves them out and says so.
  Pixel Fold, the synthetic meeting played twice from a Mac (2:38): with "Chat model" it skipped 3 pieces (7 waiting),
  wrote them down in ~15 s after Stop, and the transcript had 323 words for the 316 spoken, 3 speakers; with the
  recognizer it kept up (nothing waiting at 2:04) and didn't skip. The same "Chat model" run showed Gemma echoing its
  prompt into short pieces through the phone's microphone ("...how many installs we can transcribe the speech in this
  recording exactly, word for word..."); `MeetingTranscription.Clean` now cuts those sentences out (a second run: none).
  Speaker counts through the phone's microphone varied for the same 3 voices (3, 4 and 5 in three runs), and a later run
  gave 18 for 18 pieces. Its recording, pulled from the Fold and fingerprinted on the Mac's CPU, gave 18 too (so not the
  GPU): it was at -44 dBFS against the original's -17.5, cut at many short pauses into 20 pieces (11 for the original) of
  1-1.5 s of speech, and the same voice's pieces were 0.45-0.66 alike (0.85-0.89 in the original), under the 0.70 that
  joins them. Since then a grouping that doesn't look like speakers - 4 or more, more than half as many as the pieces, most
  heard for under 5 s (`SpeakerClustering.IsPlausible`) - isn't labelled: `MeetingTranscript.SpeakersUnclear`, and the
  card says "Speakers couldn't be told apart: the recording was too quiet or too noisy." Longer pieces for the
  fingerprints of a quiet recording, tuned on a real one, could recover some of it.
- In the background (since 2026-10-29): what comes after Stop - the last and skipped pieces, the recording's encoding,
  the notes and the model's reply - runs as `BackgroundWork` ("Writing the meeting notes"), begun at Stop while the
  microphone's foreground service still runs and ended with the reply (`OnReplyCompleted`, when the chat is saved). On
  Android its notification shows the progress ("Writing down the last 7 pieces…", "Saving the recording…", "Writing the
  notes…", "Writing the reply…"), its Stop stops the reply, and with the app away it ends with "The notes of the meeting
  are ready." (tapping it opens the app). Before, the microphone's service and its wake lock stopped at Stop, and with the
  app away Android froze it. `WorkForegroundService`'s notification id moved from 1402 (also the monitoring service's) to
  1404, and it asks for the notification permission only when it isn't granted. Pixel Fold, "Stop and write notes" then
  Home: the work's service ran with the launcher in front and finished in 110 s, the chat saved with its reply. Stop from
  the meeting's notification with the app away isn't tried yet.
- On iOS (since 2026-10-29): the demo's Info.plist has `UIBackgroundModes` audio, so a meeting goes on recording with
  another app in front or the screen locked (`MicrophoneSoundSource.CanRecordInBackground`; the screen is kept on only
  without it), and after a call or a route change the microphone starts again by itself ("Paused: something else is using
  the microphone…", then "Recording again."). iOS doesn't let an app in the background use the GPU and suspends it ~30 s
  after it leaves the screen, so the model's steps wait for the app (`ModelStepAsync`: "Waiting for the app to be opened
  to write the notes…") and go on by themselves when it is back; one that failed while the app was away runs once more.
  While away, "Chat model" sets its pieces aside, written down after Stop; the reply starts with the app in front too.
  When the notes weren't written, the card has "Write the notes again": they are written, shown, and kept as a Word
  document with the meeting's reply, saved at once (`IChatPageHost.AddCardToSavedReplyAsync`,
  `ChatHistoryStore.AddSavedFilesAsync`; on the card shown when the meeting ended, not a reopened chat's). The notes'
  model calls now get the reply's cancellation (stopping the reply didn't stop notes being written), and a stopped notes
  step says the transcript was saved rather than "CANCELLED: Task cancelled". Verified in the iPhone simulator (iOS 27.1,
  Gemma 4 E2B on the CPU, the synthetic meeting played from the Mac; the simulator needed the Mac's microphone permission,
  without which `AVAudioEngine.inputNode` aborted the app): with the app sent away (`simctl launch` of Settings) the
  recording went on (1:16) with Gemma's pieces set aside; Stop while away showed "Waiting for the app to be opened…";
  back in front it wrote down the 13 pieces, the notes and the reply by itself (156 words of 158, 3 speakers, 51 s);
  with the reply stopped while the notes were written, "Write the notes again" wrote them in 8 s and the chat's reply
  kept the new document (`9_2.docx` after `9_0.m4a` and `9_1.docx`). Not on a real iPhone: there the GPU's refusal and
  the suspension are real, which the simulator doesn't reproduce. One simulator run labelled 9 speakers for 3.
- The recording (since 2026-10-29; Settings > "Keep meeting recordings", on by default): the microphone's samples also go
  to a temporary WAV as they arrive (`Emgu.LiteRT.LM.Agents`' `WavFileWriter`, paused stretches left out), encoded at Stop
  to AAC in an .m4a (`Emgu.LiteRT.LM.Maui`'s `AudioEncoder`: AVAudioFile on iOS and Mac Catalyst, MediaCodec and
  MediaMuxer on Android, 32 kbit/s, ~14 MB an hour; the WAV is kept where that fails) and kept with the reply (saved file
  kind `meeting_recording`, never given to the model; the chat store now names `audio/mp4` files `.m4a`). The card plays
  it (`AudioClipPlayer`: Play/Pause, progress and time), Save... (the demo's Save As dialog) and Share; a reopened chat
  shows the same player, both from one copy in the cache named by the content. Verified on Mac Catalyst: a 1:25 meeting
  became a 360 KB AAC .m4a that played in the card and again after reopening the chat, stored as `<id>_0.m4a`. On the
  Pixel Fold (2026-10-29, Gemma 4 E2B, the synthetic meeting played aloud from a Mac): 1:40 became a 405 KB .m4a (AAC
  mono 16 kHz, 32 kbit/s, 100.9 s by `afinfo`), the temporary WAV was gone, it played to the end, played again from the
  start, and played after reopening the chat. Both cards show the saved file's length from its header
  (`AudioFileLength`: the WAV's data size or the .m4a's movie header), so a reopened one shows it before it plays.
  (A 10 s clip cut off mid-sentence got 3 speakers for 2: the second voice's two 1-2 s fragments were
  too unlike each other to be one turn and too unlike the first voice to join it - a few seconds from someone can still
  come out as a speaker of their own.)
- Speaker labels (since 2026-10-28; the feature's `Voiceprint`, which the demo sets to `Emgu.LiteRT.Models`'
  `SpeakerVoiceprints`, downloaded at the first meeting, 13.4 MB): the recording is also cut at each pause once a piece is
  2 s long (people take turns at pauses), each written-down piece gets its voice's fingerprint, and after Stop the pieces
  are grouped by voice - "[0:09] Speaker 2: ..." in the transcript (a speaker's pieces in a row are one line), the
  document and what the model writes the notes from, with a note that the voices were told apart automatically and names
  are only known when said. One voice: no labels. If the voice model fails, the card says so and the transcript has no labels.
  Verified end to end except the speech recognizer on a synthetic three-voice meeting (`UnitTestSpeakerVoiceprints`, with
  room noise, a late start and a turn split in two), and on Mac Catalyst with the microphone: the same meeting played
  through the Mac's speakers, recorded by the meeting card (Gemma 4 12B writing the notes). The first try found 5
  speakers for 3 - a piece that was mostly the silence before the playback had the room's fingerprint, and a 3 s piece of
  a split turn made a speaker of its own; since fingerprints are taken from the speech frames only, speakers are counted
  in seconds of speech (`MeetingAudioChunk.VoicedSeconds`) and need 5 of them, the second try (2:44 of silence first) had
  3 speakers with every line right, and the notes named "Speaker 3" for the action item she took. With Gemma writing
  it down (pieces cut at sentence pauses too, 1-5 s of speech each), two similar voices were merged: one voice's pieces
  were only 0.48-0.75 alike, as alike as the two voices (0.40-0.52), so none grouped, and each joined the other voice as
  a "speaker" with too little speech. Since then `SpeakerClustering.ClusterSequence` first makes pieces in a row that
  sound alike (at least 0.6) one turn with an averaged, steadier fingerprint, and a speaker with too little speech joins
  another only if it is at least 0.5 alike; the same recording then had every line right. The recognizer lost
  words through the speakers and one whole turn. Not yet tried with real people. Speaker changes without a pause, and a
  turn of under 2 s, go with the piece around them.
- Tested by `UnitTestMeetingNotes`; not yet tried with a real meeting.

- Apple's recognizer and a piece's first word (2026-11-05, an iPad Air): a meeting with a minute of quiet, then the
  Mac saying two sentences across the room, kept only the first sentence. The pieces end at pauses, so the piece with
  the second sentence (5.7 s) began with its first word, and Apple's recognizer gave back nothing for it, twice in a
  row; the same piece with a second of silence on each side came back as "We agreed on Friday and will update the
  documentation by Thursday" (louder, only "Thursday": the 6 words of the first run were the first sentence and that).
  Synthetic speech cut the same way came out whole either way, and neither the microphone running nor a piece's float
  path changed it. So every recording given to Apple's recognizer gets a second of silence on each side
  (`MeetingAudioChunk.WithSilence`, in `SpeechRecognizer`); the meeting then kept 16 of the 23 words (the rest misheard
  through the Mac's speakers, not lost). Seen meanwhile: a piece that ends with the first second or two of speech after
  a long quiet stretch wasn't `HasSpeech` (its loud 5% was the room), and the chat model, which is given only pieces
  with speech, never heard those words. Fixed the same day: in a piece longer than 10 s the loud parts are its loudest
  half second when that is louder (`UnitTestMeetingNotes.TellsSpeechFromRoomNoise`: 28 s of a room ending with 1.6 s of
  speech, near or far, is speech; 28 s of the room alone isn't). On the Mac, Gemma 4 E2B writing down a synthetic
  meeting (45 s of room noise at -55 dBFS, then "Good morning.", a pause and a long sentence, through a temporary clip
  in place of the microphone): the piece with "Good morning." at the end of 25 s of noise was no speech by the old
  rule and is now written down ("Good morning.", 19 words in all).

## Watch and listen

- "Tell me what you see and hear", over and over: the home screen's LiteRT-LM tab has a "Watch and listen" row
  (Android, iOS, Mac Catalyst and, since its microphone stream on 2026-11-21, Windows). On Windows (the unpackaged GPU
  demo, Gemma 4 E4B on an RTX A2000 laptop's GPU, the laptop's webcam and microphone) a round took 3.9-5.1 s (the first
  7.6 s); every round described the room and the person at the desk, and the round during a spoken clip heard "Hello,
  can you hear me? I". One quiet round heard "Oi, Jesus.". The answers alternate between "See: / Hear:" and "The
  pictures show ... / "nothing"". Stop ended it. It first offered Gemma 4 E2B, not downloaded there, so Start would have
  begun its 2.6 GB download. With no model chosen on the page yet, it now picks one already on the device (E4B there,
  checked with the saved choice removed). The page is
  `Emgu.LiteRT.LM.Maui.CV`'s `WatchAndListenPage`, its loop `Emgu.LiteRT.LM.Agents`' `SceneNarrator` (TODO item 60).
- LiteRT-LM has no video input, so each round sends Gemma 4 three frames from `LiveCamera.CaptureAsync` (JPEG,
  at most 960 px), taken over a 5 s window, and the sound since the last round (`MicrophoneSoundSource`, as a 16 kHz
  WAV, at most 15 s; left out when silent) in one request. It is a page of its own rather than part of the chat: the
  chat frees its model when it closes, and a round is ~1k tokens of images and sound that would fill a chat's context
  in a few rounds. Each request here is a fresh conversation.
- The camera keeps taking a frame every 1.7 s while the model answers, and each round sends the newest three, so the
  pictures are the last 5 s before the request; the sound keeps arriving, so nothing said is missed between rounds. At
  first the next round's frames were taken right after a request was sent and then waited for the answer: on the iPad
  the user saw the delay, as a caption's pictures were 2L-3 to 2L s old when it showed (L the answer time; 33-36 s
  on the S10), against L to L+3 s now (2026-11-07). Checked on the iPad Air the same day: each frame was 30 ms old when
  taken (AVFoundation drops late frames and a snapshot is the next one), one every 1.7 s, and Gemma 4 E2B answered in
  3-8 s (longer with speech), so a caption's pictures are at most ~11 s old when it shows. On the Mac a new picture
  each round was described at once (`TestGemma4E2BSceneFollowsNewPictures`): no earlier image is carried over. Each
  card shows its frames (the newest 10 cards), to tell an old picture from a description that missed a change. It stops on Stop, when the page closes or the app goes to the background, after 10 minutes, and when the
  device is hot or the battery low (`WorkloadPolicy`). The screen stays on while it runs. Nothing is saved: the
  descriptions stay on the page (newest first, with the time, how long the model took and a 🔇 when nothing was heard),
  with Copy.
- The model loads when Start is first tapped (after asking to download it), through `ChatModelLoader` (the chat's GPU
  setting, the CPU if the GPU fails; scheduled tasks use it too), with a 4,096-token context and Gemma 4's vision
  encoder on the same backend as the model. Gemma 4 E2B by default; E4B where offered.
- The request (measured with Gemma 4 E2B, `UnitTestLiteRtLm.TestGemma4E2BSceneRoundTime`): the frames after a
  "Camera pictures:" label, the sound after "Microphone audio:", then the instructions, asking for two lines, "See: ..."
  and "Hear: ..." with the words spoken quoted. Without the labels it described the pictures and answered
  "Hear: nothing" to speech it quoted word for word when sent the sound alone. Asked only to describe what it saw and
  heard, it answered the question spoken in the recording. As a system message the instructions were ignored for the
  sound. Given the last description, it repeated "Hear: nothing" over new speech, so each round stands alone.
- One round on an M1 Mac (Gemma 4 E2B on Metal, 3 frames and 5.8 s of speech): 4.3-5.3 s with the vision encoder on the
  GPU, 9.5-10.6 s on the CPU (as the chat loads it).
- On a Galaxy S10 (2026-11-06, Gemma 4 E2B on the GPU with its vision encoder there too, which loaded): 26 s for the
  first round, then 17.6-19.9 s a round; the descriptions matched the scene ("a white object and cables on a black
  stand": a router). The room was quiet, so every round was judged silent (🔇), and speech hasn't been heard on a phone
  yet. While it ran, Samsung's camera service logged a stream start every 4-8 s (not while idle); the preview and the
  frames went on. Leaving the page freed the model (the app back to ~390 MB).

## The TF Lite pages, the live camera and the About page

- The TF Lite tab's photo demos (`DemoPage` subclasses: COCO SSD MobileNet, YOLOX, PicoDet, hand gestures, body pose,
  MobileNet, Inception; not D-FINE) have a Live Camera button where `LiveCamera.Supported` (Android, iOS since 2026-11-04,
  Mac Catalyst, Windows; Flip where `HasFrontCamera`).
  `LiveDemoPage` runs the page's `PrepareAsync` once and its `Analyze(input, render)` on every frame, skipping frames while
  one is analyzed. The page's default `RunAsync` uses the same two, so photo and camera share one model; classifiers set
  `DrawsOnPhoto` false and draw labels on live frames only. On a Galaxy S10: 30 fps at 12-23 ms; on an M1 with a Logitech
  StreamCam: 30 fps at 6-9 ms.
- `LiveCamera` doesn't set a frame size on Mac Catalyst any more (OpenCV's AVFoundation backend turned 640x480, larger than the
  StreamCam's active format, into an Objective-C exception that ended the app). It scales frames over 960 px down, and retries
  empty first reads for 3 s (AVFoundation starts asynchronously). `LiveCamera.FrameRotation(front)` is the Android rotation
  the chat used (null on iOS: AVFoundation delivers the frames upright).
- The About page lists the TensorFlow Lite, LiteRT and LiteRT-LM versions (not XNNPACK, though Mac Catalyst's static
  tfliteextern is built without it). LiteRT's and LiteRT-LM's come from the `Emgu.LiteRT` and `Emgu.LiteRT.LM` assembly
  versions, since neither C API has a version function. LiteRT-LM's is shown once `liblitert-lm` loads (in the background):
  "older than 0.18.0" for an older library, and "Not included" without one.
- It links "Open-source licences" (`LicensesPage.cs`: grouped, searchable, each entry with its licence text), built from
  `Resources/Raw/licenses.json.gz`, which `tools/make_licenses.py` generates. Rerun it after changing packages, native
  dependencies, models or assets. It collects:
  - the .NET packages `dotnet list package --include-transitive` reports for Android, iOS and Mac Catalyst (licences from the
    NuGet cache; Microsoft's and the AndroidX bindings grouped);
  - the Bazel repositories that `deps(//c:litert-lm)` and our runtime targets depend on (licence files from
    `bazel_output/*/external`; Rust crates with their Cargo licence; build-only and other-platform crates left out);
  - OpenCV and the libraries its build information lists in Emgu CV's runtime;
  - a hand-kept list of models (all Apache-2.0 per their Hugging Face cards), fonts (Inter OFL-1.1, Open Sans and Material
    Symbols Apache-2.0), data and services (GeoNames and Open-Meteo CC BY 4.0, Wikipedia CC BY-SA 4.0, Frankfurter, Tavily).
  - Texts not on the machine are fetched at pinned versions with curl into `tools/.license_cache` (gitignored).
- On Mac Catalyst a long label in a `Theme.CenteredScroll` column widened its card and was cut off instead of wrapping, so the
  pages limit such labels to the column's width (`LicensesPage.LimitWidth`).

## Platform notes

- The chat (and its `Emgu.LiteRT.LM` and `.LM.Models` references) is enabled for Windows, iOS, Android and Mac Catalyst. On
  Android, iOS and Mac Catalyst the demo also references the `Emgu.LiteRT.Runtime/Maui/LM/{Android,iOS,Mac}` add-on projects,
  which carry `liblitert-lm.so` and `libGemmaModelConstraintProvider.so`, the two xcframeworks, and the macOS dylibs.
- Verified on the arm64 API 35 emulator with Qwen3, including a fix: the transcript scrolls to `Math.Max(0, content -
  viewport)` rather than `double.MaxValue`, which Android doesn't clamp, so it scrolled the transcript out of view.
- Like the Mac Catalyst app, the iOS app needs the UIScene life cycle (`Platforms/iOS/Info.plist`'s
  `UIApplicationSceneManifest` and `SceneDelegate.cs`), or UIKit kills it at launch when it's built with the iOS 27 SDK.
  Building it with Xcode 27 needs `-p:ValidateXcodeVersion=false`.
