//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Agents;
using Emgu.LiteRT.LM.Chat;
using Emgu.LiteRT.LM.Maui.Features;
using Microsoft.Extensions.AI;

namespace Emgu.LiteRT.LM.Maui
{
    // The page as the host of its features (IChatPageHost).
    public partial class ChatPage
    {
        /// <summary>True when the user lets the agent remember things about them (Settings), there is a memory store, and the chat isn't private.</summary>
        public bool MemoryOn => !IsPrivate && Memory != null && _options.Settings.Get("memory", true);

        /// <summary>The memories about the user (the <see cref="MemoryFeature"/>'s store), or null without one.</summary>
        public IAgentMemoryStore Memory => _features.OfType<MemoryFeature>().FirstOrDefault()?.Skill.Store;

        /// <summary>
        /// True while a reply is being written, or the page is busy with a feature's work (<see cref="SetBusy"/>). (Not
        /// <see cref="Page.IsBusy"/>, the platform's activity indicator.)
        /// </summary>
        public bool IsWorking => _chatView?.IsSending == true || Conversation?.IsBusy == true || _busyDepth > 0 || IsReloadingModel;

        /// <summary>Mark the page busy with a feature's work (new chats and opening chats wait), or done; counted.</summary>
        /// <param name="busy">True for busy</param>
        public void SetBusy(bool busy)
        {
            _busyDepth = Math.Max(0, _busyDepth + (busy ? 1 : -1));
        }

        Page IChatPageHost.Page => this;

        IChatOverlays IChatPageHost.Overlays => this;

        int? IChatPageHost.CurrentChatId => CurrentChatId;

        Task IChatPageHost.OpenChatAsync(int chatId) => OpenChatAsync(chatId);

        bool IChatPageHost.IsReloadingModel => IsReloadingModel;

        Task<bool> IChatPageHost.ReloadModelAsync() => ReloadModelAsync();

        Task IChatPageHost.RunReloadAsync(Func<Task> work) => RunReloadAsync(work);

        Task IChatPageHost.ReleaseModelAsync() => UnloadModelAsync();

        void IChatPageHost.ResetRemote() => ResetRemote();

        void IChatPageHost.ModelCapabilitiesChanged() => ApplyModelCapabilities();

        void IChatPageHost.RefreshModelList() => RefreshModelList();

        void IChatPageHost.StartNewChat() => StartNewChat();

        // ---------- IChatOverlays ----------

        /// <summary>Raised when the chat area's size changes (<see cref="IChatOverlays.ChatSizeChanged"/>).</summary>
        public event EventHandler ChatSizeChanged;

        Size IChatOverlays.ChatSize => _chatView == null ? Size.Zero : new Size(_chatView.Width, _chatView.Height);

        // Overlays and layers added before the template is applied (a feature's OnAttached runs in the constructor, before
        // the page's views exist) wait for it.
        private readonly List<View> _pendingOverlays = new List<View>();
        private readonly List<View> _pendingLayers = new List<View>();

        void IChatOverlays.AddOverlay(View view)
        {
            if (view == null)
                return;
            if (_overlay == null)
            {
                if (!_pendingOverlays.Contains(view))
                    _pendingOverlays.Add(view);
            }
            else if (!_overlay.Children.Contains(view))
                _overlay.Children.Add(view);
        }

        void IChatOverlays.RemoveOverlay(View view)
        {
            if (view == null)
                return;
            _pendingOverlays.Remove(view);
            _overlay?.Children.Remove(view);
        }

        void IChatOverlays.ShowLayer(View view)
        {
            if (view == null)
                return;
            if (_layers == null)
            {
                if (!_pendingLayers.Contains(view))
                    _pendingLayers.Add(view);
            }
            else if (!_layers.Children.Contains(view))
                _layers.Children.Add(view);
        }

        void IChatOverlays.HideLayer(View view)
        {
            if (view == null)
                return;
            _pendingLayers.Remove(view);
            _layers?.Children.Remove(view);
        }

        // The template is applied: the views the features added before go in.
        private void FlushOverlays()
        {
            if (_overlay != null)
                foreach (View view in _pendingOverlays)
                    if (!_overlay.Children.Contains(view))
                        _overlay.Children.Add(view);
            _pendingOverlays.Clear();
            if (_layers != null)
                foreach (View view in _pendingLayers)
                    if (!_layers.Children.Contains(view))
                        _layers.Children.Add(view);
            _pendingLayers.Clear();
        }

        ChatConversation IChatPageHost.Conversation => Conversation;

        IChatClient IChatPageHost.ChatClient => _client;

        ChatModelOption IChatPageHost.Model => _model;

        bool IChatPageHost.ModelReady => ModelReady;

        ModelLoadState IChatPageHost.ModelLoad => _model?.IsRemote == true ? null : _chatView?.LoadState;

        bool IChatPageHost.IsBusy => IsWorking;

        bool IChatPageHost.IsReplying => Conversation?.IsBusy == true;

        bool IChatPageHost.IsRecording => _chatView?.IsRecording == true;

        IReplySpeaker IChatPageHost.ReplySpeaker => _chatView?.ReplySpeaker;

        void IChatPageHost.StopReply() => _chatView?.StopReply();

        // A hands-free chat's recording: sent as a voice message, with the reply read aloud whatever the setting.
        async Task IChatPageHost.SendVoiceMessageAsync(byte[] wav, TimeSpan length)
        {
            if (wav == null)
                throw new ArgumentNullException(nameof(wav));
            bool readAloud = _chatView.ReadAloud;
            _chatView.ReadAloud = true;
            try
            {
                var recording = new DataContent(wav, "audio/wav") { Name = string.Format("Voice message ({0:m\\:ss})", length) };
                await _chatView.SendAsync(string.Empty, new[] { recording }, null, voiceMessage: true);
            }
            finally
            {
                _chatView.ReadAloud = readAloud;
            }
        }

        bool IChatPageHost.IsPrivate => IsPrivate;

        bool IChatPageHost.MemoryOn => MemoryOn;

        bool IChatPageHost.DeveloperMode => DeveloperMode;

        bool IChatPageHost.HandsFree => HandsFree;

        void IChatPageHost.SetHandsFree(bool handsFree) => SetHandsFree(handsFree);

        int IChatPageHost.ContextWindow => Conversation?.ContextWindow ?? 8192;

        Func<string, int> IChatPageHost.TokenCounter => Conversation?.CountTokens ?? ChatConversation.ApproximateTokens;

        Size IChatPageHost.PageSize => new Size(Width, Height);

        string IChatPageHost.SettingsLocation => _wide == true ? "the settings panel beside the chat" : "this chat's settings (the Settings button at the top)";

        IAgentMemoryStore IChatPageHost.Memory => Memory;

        IChatPageSettings IChatPageHost.Settings => _options.Settings;

        ChatSkillSet IChatPageHost.Skills => _skills;

        ChatFeatureServices IChatPageHost.Services => _services;

        void IChatPageHost.SetStatus(string message) => SetStatus(message);

        void IChatPageHost.SetBusy(bool busy) => SetBusy(busy);

        void IChatPageHost.AddCardToReply(View card) => AddCardToReply(card, null);

        Task IChatPageHost.SaveMessageChangesAsync(ChatMessageItem message) =>
            _options.History == null || IsPrivate || message == null ? Task.CompletedTask : _options.History.SaveMessageChangesAsync(message);

        void IChatPageHost.AddCardToReply(View card, ChatSavedFile file) => AddCardToReply(card, file);

        async Task IChatPageHost.AddCardToSavedReplyAsync(ChatMessageItem reply, View card, ChatSavedFile file)
        {
            if (reply == null)
                return;
            if (card != null)
                reply.Decorations.Add(card);
            if (file == null)
                return;
            reply.SavedFiles.Add(file);
            if (_options.History != null && !IsPrivate)
                await _options.History.AddSavedFilesAsync(reply, new[] { file });
        }

        // A card above the latest reply (a notice of its own without a reply yet: a monitor's snapshot before the first
        // message), and a file kept with the reply (dropped without one: nothing to save it with).
        private void AddCardToReply(View card, ChatSavedFile file)
        {
            if ((card == null && file == null) || Conversation == null)
                return;
            ChatMessageItem reply = Conversation.Messages.LastOrDefault(m => m.Role == ChatMessageRole.Assistant);
            if (reply != null)
            {
                if (card != null)
                    reply.Decorations.Add(card);
                if (file != null)
                    reply.SavedFiles.Add(file);
            }
            else if (card != null)
                Conversation.AddNotice(card);
            if (card != null)
                _chatView.ScrollToEnd();
        }

        void IChatPageHost.RefreshChatList() => RefreshChatList();

        void IChatPageHost.RefreshChips() => UpdateChips();

        void IChatPageHost.RemoveCard(View card)
        {
            if (card == null || Conversation == null)
                return;
            foreach (ChatMessageItem item in Conversation.Messages)
                if (item.Decorations.Remove(card))
                    return;
        }

        void IChatPageHost.AddNotice(string text) => Conversation?.AddNotice(null, text);

        Task<string> IChatPageHost.AskModelOnceAsync(string prompt, int maxTokens, CancellationToken cancellationToken) =>
            AskModelOnceAsync(prompt, maxTokens, cancellationToken);

        Task IChatPageHost.SendMessageAsync(string text) => _chatView.SendAsync(text);

        async Task<bool> IChatPageHost.AskAsync(string title, string message, string accept, string cancel)
        {
            if (cancel == null)
            {
                await DisplayAlertAsync(title, message, accept);
                return true;
            }
            return await DisplayAlertAsync(title, message, accept, cancel);
        }

        Task<string> IChatPageHost.PromptAsync(string title, string message, string accept, string cancel, string initialValue, int maxLength, Keyboard keyboard) =>
            DisplayPromptAsync(title, message, accept, cancel, initialValue: initialValue, maxLength: maxLength, keyboard: keyboard ?? Keyboard.Default);

        Task<string> IChatPageHost.ShowSheetAsync(string title, View content, string closeText) => _sheet.ShowAsync(title, content, closeText);

        void IChatPageHost.DismissSheet(string result) => _sheet.Dismiss(result);

        void IChatPageHost.RefreshSettings() => RefreshSettings();
    }
}
