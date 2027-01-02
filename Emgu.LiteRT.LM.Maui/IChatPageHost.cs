//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Agents;
using Emgu.LiteRT.LM.Chat;
using Microsoft.Extensions.AI;

namespace Emgu.LiteRT.LM.Maui
{
    /// <summary>
    /// Where a <see cref="ChatPage"/>'s features put their own views: overlays over the chat area (a camera preview, a
    /// monitor panel) and layers over the whole page under the bottom sheet (a hands-free voice screen).
    /// </summary>
    public interface IChatOverlays
    {
        /// <summary>Put a view over the chat area (the transcript and the message box); it lays out as the Grid's child it is.</summary>
        /// <param name="view">The view to put over the chat area</param>
        void AddOverlay(View view);

        /// <summary>Take an overlay away.</summary>
        /// <param name="view">The overlay to take away</param>
        void RemoveOverlay(View view);

        /// <summary>Put a view over the whole page, under the bottom sheet.</summary>
        /// <param name="view">The view to put over the page</param>
        void ShowLayer(View view);

        /// <summary>Take a layer away.</summary>
        /// <param name="view">The layer to take away</param>
        void HideLayer(View view);

        /// <summary>The chat area's size, for an overlay to size itself by.</summary>
        Size ChatSize { get; }

        /// <summary>Raised when <see cref="ChatSize"/> changes.</summary>
        event EventHandler ChatSizeChanged;
    }

    /// <summary>
    /// What a <see cref="ChatPage"/> offers its features (<see cref="ChatFeature.Host"/>): the conversation and the model,
    /// the page's state, its status line, cards on the reply, alerts, prompts, the bottom sheet, and places for views of
    /// their own.
    /// </summary>
    public interface IChatPageHost
    {
        /// <summary>The page.</summary>
        Page Page { get; }

        /// <summary>Where the features put overlays and layers.</summary>
        IChatOverlays Overlays { get; }

        /// <summary>The saved chat being shown (null until its first exchange is saved, or without saved chats).</summary>
        int? CurrentChatId { get; }

        /// <summary>Open a saved chat (when nothing is being answered).</summary>
        /// <param name="chatId">The saved chat's id</param>
        /// <returns>A task that completes when the chat is open (it isn't opened while something is being answered)</returns>
        Task OpenChatAsync(int chatId);

        /// <summary>True while a model is being reloaded: no new work starts meanwhile.</summary>
        bool IsReloadingModel { get; }

        /// <summary>Load the model again (e.g. after a thread count change); the chat goes on.</summary>
        /// <returns>True once the model is ready</returns>
        Task<bool> ReloadModelAsync();

        /// <summary>
        /// Run work during which the models count as reloading (<see cref="IsReloadingModel"/>: nothing new starts, the
        /// settings wait) - another search model, a storage deletion; a page that closes waits for it.
        /// </summary>
        /// <param name="work">The work</param>
        /// <returns>A task that completes when the work has ended</returns>
        Task RunReloadAsync(Func<Task> work);

        /// <summary>Free the chat model's engine (its file is being deleted); the page offers to download or load it again.</summary>
        /// <returns>A task that completes when the engine is free</returns>
        Task ReleaseModelAsync();

        /// <summary>Forget a remote model's connection, so the next message connects again (its settings changed).</summary>
        void ResetRemote();

        /// <summary>
        /// The chosen model's abilities changed (a remote model's, learned after connecting: <see cref="ChatModelOption.AcceptsImages"/>,
        /// <see cref="ChatModelOption.ContextWindow"/>): what can be attached follows, attachments it doesn't take are
        /// dropped from the next message, and the conversation's context window is set.
        /// </summary>
        void ModelCapabilitiesChanged();

        /// <summary>List the models again (their rows changed: a remote model's detail, a model's file deleted).</summary>
        void RefreshModelList();

        /// <summary>Start a new chat (the model's conversation anew; nothing while a reply is being written).</summary>
        void StartNewChat();

        /// <summary>The conversation shown (a new one for each new chat or model).</summary>
        ChatConversation Conversation { get; }

        /// <summary>The chat client with the tools (the model's, through the page's function invocation), for requests of a feature's own.</summary>
        IChatClient ChatClient { get; }

        /// <summary>The model chosen, or null.</summary>
        ChatModelOption Model { get; }

        /// <summary>True once the model is loaded and ready.</summary>
        bool ModelReady { get; }

        /// <summary>The load state of the current on-device model (its file, the download, an update of the file), or null for a remote model.</summary>
        Emgu.LiteRT.LM.Chat.ModelLoadState ModelLoad { get; }

        /// <summary>True while a reply is being written, or the page is busy with a feature's work (<see cref="SetBusy"/>).</summary>
        bool IsBusy { get; }

        /// <summary>True while a reply is being written.</summary>
        bool IsReplying { get; }

        /// <summary>True while a voice message is being recorded (the message box's microphone).</summary>
        bool IsRecording { get; }

        /// <summary>Reads the replies aloud when the user asks (the view's <see cref="ChatView.ReplySpeaker"/>); a voice chat follows it.</summary>
        IReplySpeaker ReplySpeaker { get; }

        /// <summary>Stop the reply being written (as the Stop button does).</summary>
        void StopReply();

        /// <summary>Send a recording as a voice message, with the reply read aloud whatever the setting (a hands-free chat).</summary>
        /// <param name="wav">The recording (WAV)</param>
        /// <param name="length">How long it is, for the message's name</param>
        /// <returns>A task that completes when the reply is over</returns>
        Task SendVoiceMessageAsync(byte[] wav, TimeSpan length);

        /// <summary>True in a private chat: nothing is saved, nothing saved is read.</summary>
        bool IsPrivate { get; }

        /// <summary>True when the user lets the agent remember things about them (and the chat isn't private).</summary>
        bool MemoryOn { get; }

        /// <summary>Settings > Developer mode: show what the model is given.</summary>
        bool DeveloperMode { get; }

        /// <summary>True in a hands-free chat (replies spoken, nothing on the screen looked at; <see cref="Emgu.LiteRT.LM.Agents.ChatMessageContext.HandsFree"/>).</summary>
        bool HandsFree { get; }

        /// <summary>Start or end a hands-free chat (a voice feature's).</summary>
        /// <param name="handsFree">True to start a hands-free chat, false to end it</param>
        void SetHandsFree(bool handsFree);

        /// <summary>The model's context window in tokens.</summary>
        int ContextWindow { get; }

        /// <summary>A token counter for the model (call it off the UI thread).</summary>
        Func<string, int> TokenCounter { get; }

        /// <summary>The page's size.</summary>
        Size PageSize { get; }

        /// <summary>Where the settings are, in words for the model ("this chat's settings (the Settings button at the top)").</summary>
        string SettingsLocation { get; }

        /// <summary>The memories about the user, or null when the page has none.</summary>
        IAgentMemoryStore Memory { get; }

        /// <summary>The page's settings.</summary>
        IChatPageSettings Settings { get; }

        /// <summary>The skills (the features), composed into each message.</summary>
        ChatSkillSet Skills { get; }

        /// <summary>Services the features offer each other.</summary>
        ChatFeatureServices Services { get; }

        /// <summary>The status line under the conversation; null hides it.</summary>
        /// <param name="message">The status to show, or null to hide the line</param>
        void SetStatus(string message);

        /// <summary>Mark the page busy with a feature's work (the message box waits), or done.</summary>
        /// <param name="busy">True for busy, false when the work is done</param>
        void SetBusy(bool busy);

        /// <summary>
        /// Show a card above the reply being written (or the latest reply); on the UI thread. A card with buttons
        /// keeps its SemanticProperties.Description off the card itself (put it on its title): on iOS a description on
        /// a layout makes it one element, and VoiceOver can't reach the buttons inside.
        /// </summary>
        /// <param name="card">The card</param>
        void AddCardToReply(View card);

        /// <summary>
        /// Save what a feature changed on a message after it was saved (its language, a reply's thinking translation),
        /// through the page's history store; nothing in a private chat or without a store.
        /// </summary>
        /// <param name="message">The message</param>
        /// <returns>A task that completes when the changes are saved (at once when nothing is saved)</returns>
        Task SaveMessageChangesAsync(ChatMessageItem message);

        /// <summary>
        /// Show a card above a reply that may already be saved and keep a file with it, saved at once through the page's
        /// history store (e.g. meeting notes written again later); the file is kept in memory only in a private chat or
        /// without a store. On the UI thread.
        /// </summary>
        /// <param name="reply">The reply</param>
        /// <param name="card">The card, or null</param>
        /// <param name="file">The file</param>
        /// <returns>A task that completes when the file is saved</returns>
        Task AddCardToSavedReplyAsync(ChatMessageItem reply, View card, ChatSavedFile file);

        /// <summary>
        /// Show a card above the reply being written (or the latest reply) and keep a file with it: the chats' store
        /// saves the file with the reply (<see cref="ChatMessageItem.SavedFiles"/>), and when the chat is opened again
        /// the feature is asked for the card (<see cref="ChatFeature.RestoreSavedFile"/>). On the UI thread.
        /// </summary>
        /// <param name="card">The card, or null to keep the file only (the card was added before, e.g. while the picture was being drawn)</param>
        /// <param name="file">The file</param>
        void AddCardToReply(View card, ChatSavedFile file);

        /// <summary>Take a card away from whichever message it is on; on the UI thread.</summary>
        /// <param name="card">The card to take away</param>
        void RemoveCard(View card);

        /// <summary>Add a notice to the transcript (the model never sees it); on the UI thread.</summary>
        /// <param name="text">The notice's text</param>
        void AddNotice(string text);

        /// <summary>One question to the model in a request of its own (not part of the conversation); its answer.</summary>
        /// <param name="prompt">The question</param>
        /// <param name="maxTokens">The longest answer, in tokens</param>
        /// <param name="cancellationToken">Cancels it</param>
        /// <returns>The model's answer</returns>
        Task<string> AskModelOnceAsync(string prompt, int maxTokens, CancellationToken cancellationToken = default);

        /// <summary>Send a message as if the user had typed it.</summary>
        /// <param name="text">The message's text</param>
        /// <returns>A task that completes when the reply is over</returns>
        Task SendMessageAsync(string text);

        /// <summary>An alert: true for accept; with cancel null it has one button.</summary>
        /// <param name="title">The alert's title</param>
        /// <param name="message">The alert's text</param>
        /// <param name="accept">The accepting button's text</param>
        /// <param name="cancel">The cancelling button's text, or null for an alert with one button</param>
        /// <returns>True when the user accepted (always with one button); false when they cancelled</returns>
        Task<bool> AskAsync(string title, string message, string accept, string cancel = null);

        /// <summary>A text prompt: the text entered, or null when cancelled; <paramref name="keyboard"/> null for the default.</summary>
        /// <param name="title">The prompt's title</param>
        /// <param name="message">The prompt's text</param>
        /// <param name="accept">The accepting button's text</param>
        /// <param name="cancel">The cancelling button's text</param>
        /// <param name="initialValue">The text the box starts with, or null for none</param>
        /// <param name="maxLength">The most characters that can be entered, or -1 for no limit</param>
        /// <param name="keyboard">The keyboard to show, or null for the default</param>
        /// <returns>The text entered, or null when cancelled</returns>
        Task<string> PromptAsync(string title, string message, string accept, string cancel, string initialValue = null, int maxLength = -1, Keyboard keyboard = null);

        /// <summary>The page's bottom sheet: shows a view (the result is what <see cref="DismissSheet"/> passed, or null).</summary>
        /// <param name="title">The sheet's title</param>
        /// <param name="content">The view to show</param>
        /// <param name="closeText">The closing button's text</param>
        /// <returns>The value <see cref="DismissSheet"/> passed, or null when the sheet was closed otherwise</returns>
        Task<string> ShowSheetAsync(string title, View content, string closeText = "Close");

        /// <summary>Close the bottom sheet with a result.</summary>
        /// <param name="result">The value <see cref="ShowSheetAsync"/> completes with, or null</param>
        void DismissSheet(string result);

        /// <summary>Build the settings and the chips again (e.g. after a feature's state changed what it shows).</summary>
        void RefreshSettings();

        /// <summary>List the saved chats again (e.g. after a feature changed a chat's title).</summary>
        void RefreshChatList();

        /// <summary>Show the chips above the message box again as they are now (a feature's chip changed state on its own).</summary>
        void RefreshChips();
    }
}
