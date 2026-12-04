//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Agents;
using Emgu.LiteRT.LM.Agents.Skills;
using Emgu.LiteRT.LM.Chat;

namespace Emgu.LiteRT.LM.Maui.Features
{
    /// <summary>
    /// Memories about the user (<see cref="MemorySkill"/>): the agent saves lasting facts the user tells it and is given
    /// them with every message. The settings have the "Remember things about me" switch (kept as "memory"; the page's
    /// MemoryOn) and the list of memories, each with a delete button. Nothing in a private chat.
    /// </summary>
    public sealed class MemoryFeature : SkillFeature<MemorySkill>
    {
        private Label _countLabel;
        private View _switchRow;

        /// <summary>Create the feature.</summary>
        /// <param name="store">Where the memories are kept (e.g. Emgu.LiteRT.LM.Chat.Sqlite's SqliteAgentMemoryStore)</param>
        public MemoryFeature(IAgentMemoryStore store) : base(new MemorySkill(store))
        {
        }

        /// <inheritdoc/>
        public override void OnAttached(IChatPageHost host)
        {
            base.OnAttached(host);
            Skill.Changed += OnMemoryChanged;
        }

        /// <inheritdoc/>
        public override void OnDetached()
        {
            Skill.Changed -= OnMemoryChanged;
            base.OnDetached();
        }

        // The agent saved or deleted a memory: say so above its reply, with an Undo. What it saves can come from a page, a
        // document or a tool result somebody else wrote, so the user should see it happen and be able to take it back.
        private void OnMemoryChanged(object sender, AgentMemoryChange change)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    Host?.AddCardToReply(BuildChangeCard(change));
                }
                catch (Exception)
                {
                }
            });
        }

        private View BuildChangeCard(AgentMemoryChange change)
        {
            bool saved = change.Kind == AgentMemoryChangeKind.Saved;
            var text = new Label { Text = (saved ? "🧠  Saved to memory: " : "🧠  Removed from memory: ") + change.Text };
            ChatResources.ApplyStyle(text, "ChatSectionTextStyle");
            var undo = new Button
            {
                Text = "Undo",
                FontSize = 14,
                BackgroundColor = Colors.Transparent,
                TextColor = ChatResources.FindColor("ChatAccentText"),
                BorderColor = ChatResources.FindColor("ChatAccent"),
                BorderWidth = 1,
                CornerRadius = 12,
                Padding = new Thickness(16, 6),
                MinimumHeightRequest = 40,
                VerticalOptions = LayoutOptions.Center
            };
            SemanticProperties.SetDescription(undo, (saved ? "Undo: don't remember " : "Undo: remember again ") + change.Text);
            var row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 10
            };
            row.Add(text, 0, 0);
            row.Add(undo, 1, 0);
            undo.Clicked += async (s, e) =>
            {
                undo.IsEnabled = false;
                try
                {
                    await change.UndoAsync();
                    text.Text = saved ? "↩  Not remembered: " + change.Text : "↩  Remembered again: " + change.Text;
                    undo.IsVisible = false;
                    await RefreshCountAsync();
                }
                catch (Exception ex)
                {
                    text.Text = "Couldn't undo: " + ex.Message;
                    undo.IsEnabled = true;
                }
            };
            var card = new Border
            {
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(16) },
                Padding = new Thickness(14, 10),
                Margin = new Thickness(6, 2),
                MaximumWidthRequest = 420,
                HorizontalOptions = LayoutOptions.Start,
                Content = row
            };
            ChatResources.SetThemeColor(card, VisualElement.BackgroundColorProperty, "ChatSurface");
            ChatResources.SetThemeColor(card, Border.StrokeProperty, "ChatRowBorder");
            return card;
        }

        /// <summary>The switch's state is the page's "memory" setting, not this.</summary>
        public override bool PersistEnabled => false;

        /// <inheritdoc/>
        public override View BuildSettingsSection()
        {
            _switchRow = ChatPage.SwitchRow("Remember things about me", null, Host.Settings.Get("memory", true), on => Host.Settings.Set("memory", on));
            _countLabel = ChatPage.Link("", () => _ = ShowMemoriesAsync());
            SemanticProperties.SetHint(_countLabel, "Shows the memories, to delete one");
            _ = RefreshCountAsync();
            return new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    ChatPage.SectionTitle("Memories about you"),
                    _switchRow,
                    ChatPage.Note("The assistant saves lasting facts you tell it - your name, preferences, plans - and knows them in later chats. They stay on this device; ask it to forget something, or delete it here."),
                    _countLabel
                }
            };
        }

        /// <inheritdoc/>
        public override void OnReplyCompleted(ChatExchangeEventArgs e)
        {
            // The agent may have saved or deleted a memory.
            _ = RefreshCountAsync();
        }

        /// <inheritdoc/>
        public override void OnPrivateModeChanged(bool isPrivate)
        {
            base.OnPrivateModeChanged(isPrivate);
            if (_switchRow != null)
                _switchRow.IsEnabled = !isPrivate;
            if (_countLabel != null)
                _countLabel.IsVisible = !isPrivate;
            if (!isPrivate)
                _ = RefreshCountAsync();
        }

        private async Task RefreshCountAsync()
        {
            if (_countLabel == null || Host == null || Host.IsPrivate)
                return;
            int count = 0;
            try { count = (await Skill.Store.GetMemoriesAsync()).Count; }
            catch (Exception) { }
            _countLabel.Text = count == 0 ? "No memories yet" : count == 1 ? "1 memory - show" : count + " memories - show";
        }

        // The memories in a sheet, each with a button to delete it.
        private async Task ShowMemoriesAsync()
        {
            if (Host == null || Host.IsPrivate)
                return;
            IList<AgentMemory> memories = await Skill.Store.GetMemoriesAsync();
            if (memories.Count == 0)
                return;
            var list = new VerticalStackLayout { Spacing = 2 };
            foreach (AgentMemory memory in memories)
            {
                string id = memory.Id;
                Border row = null;
                row = ChatPage.ListRow(memory.Text, null, false, null, async () =>
                {
                    await Skill.Store.DeleteMemoryAsync(id);
                    list.Children.Remove(row);
                    await RefreshCountAsync();
                }, "Delete this memory");
                list.Children.Add(row);
            }
            await Host.ShowSheetAsync("Memories about you", list, "Close");
            await RefreshCountAsync();
        }
    }
}
