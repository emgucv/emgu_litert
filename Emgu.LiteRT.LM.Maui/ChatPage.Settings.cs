//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Chat;

namespace Emgu.LiteRT.LM.Maui
{
    // The settings (a sheet, or the side panel on wide screens) and the chips above the message box.
    public partial class ChatPage
    {
        private VerticalStackLayout _settingsView;
        private FlexLayout _chips;
        private ToggleChip _thinkChip;
        private readonly List<(ChatChip Chip, ToggleChip View)> _featureChips = new List<(ChatChip, ToggleChip)>();

        /// <summary>Settings > Developer mode: a notice after each reply with the tools and instructions the model was given.</summary>
        public bool DeveloperMode => _options.Settings.Get("developer_mode", false);

        // The settings, built once: the page's own and each feature's section, folded into groups (SettingsGroups) that open
        // and shut; which are open is kept in the settings ("settings_group_<name>"), so building the view again keeps it.
        private void BuildSettingsView()
        {
            var view = new VerticalStackLayout { Spacing = 0 };
            var sections = new List<(View Section, string Group)>();
            if (_options.ShowCpuThreads)
                sections.Add((CpuThreadsView.Create(() => ReloadModelAsync()), SettingsGroups.General));
            sections.Add((SwitchRow("Read replies aloud", null, _chatView.ReadAloud, on =>
            {
                _chatView.ReadAloud = on;
                _options.Settings.Set("read_aloud", on);
            }), SettingsGroups.General));
            if (_options.History != null && _options.ShowPrivateChat)
                sections.Add((BuildPrivateChatSection(), SettingsGroups.General));
            foreach (ChatFeature feature in _features)
            {
                View section;
                try { section = feature.BuildSettingsSection(); }
                catch (Exception ex) { section = Note(feature.Title + ": " + ex.Message); }
                if (section != null)
                    sections.Add((section, feature.SettingsGroup));
            }
            sections.Add((BuildConversationMemorySection(), SettingsGroups.General));
            sections.Add((SwitchRow("Developer mode", "Shows, after each reply, the tools and instructions the model was given.",
                DeveloperMode, on => _options.Settings.Set("developer_mode", on)), SettingsGroups.DataAndAdvanced));
            foreach (SettingsLayout.Group<(View Section, string Group)> group in SettingsLayout.Sort(sections, s => s.Group))
            {
                var views = new List<View>();
                foreach ((View section, string _) in group.Items)
                {
                    if (views.Count > 0)
                        views.Add(Divider());
                    views.Add(section);
                }
                string key = "settings_group_" + group.Name.ToLowerInvariant().Replace(' ', '_');
                var groupView = new SettingsGroupView(group.Name, views, _options.Settings.Get(key, SettingsGroups.OpenAtFirst(group.Name)));
                groupView.Toggled += (s, open) => _options.Settings.Set(key, open);
                if (view.Children.Count > 0)
                    view.Children.Add(Divider());
                view.Children.Add(groupView);
            }
            if (_settingsView?.Parent is Layout parent)
            {
                int index = parent.Children.IndexOf(_settingsView);
                parent.Children.Remove(_settingsView);
                parent.Children.Insert(index, view);
            }
            _settingsView = view;
        }

        private async void OnSettingsTapped()
        {
            // "Chat settings", not "Settings": an app's own settings page is a different thing.
            await _sheet.ShowAsync("Chat settings", _settingsView, "Done");
            // Back into the side panel, if it was there.
            if (_wide == true && _sideContent != null && _settingsView.Parent == null)
                _sideContent.Children.Add(_settingsView);
        }

        // The chips: Think (for models that can think), then the features'.
        private static IReadOnlyList<ChatChip> FeatureChips(ChatFeature feature)
        {
            try { return feature.BuildComposerChips()?.Where(c => c != null).ToList() ?? new List<ChatChip>(); }
            catch (Exception) { return new List<ChatChip>(); }
        }

        private void BuildChips()
        {
            _featureChips.Clear();
            var chips = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, Margin = new Thickness(0, 0, 0, 2) };
            _thinkChip = new ToggleChip("Think") { Margin = new Thickness(0, 0, 6, 6), IsToggled = _chatView.ThinkingEnabled };
            _thinkChip.Toggled += (s, e) =>
            {
                _chatView.ThinkingEnabled = e.Value;
                _options.Settings.Set("think", e.Value);
            };
            SemanticProperties.SetHint(_thinkChip, "Let the model think before it answers");
            chips.Children.Add(_thinkChip);
            foreach (ChatFeature feature in _features)
            foreach (ChatChip chip in FeatureChips(feature))
            {
                var toggle = new ToggleChip(chip.Text) { Margin = new Thickness(0, 0, 6, 6), IsToggled = chip.IsOn() };
                toggle.Toggled += (s, e) =>
                {
                    chip.Toggled?.Invoke(e.Value);
                    UpdateChips();
                };
                _featureChips.Add((chip, toggle));
                chips.Children.Add(toggle);
            }
            foreach (ChatFeature feature in _features)
            {
                View view;
                try { view = feature.BuildComposerView(); }
                catch (Exception) { view = null; }
                if (view != null)
                {
                    view.Margin = new Thickness(0, 0, 6, 6);
                    chips.Children.Add(view);
                }
            }
            _chips = chips;
            _chatView.Toolbar = chips;
            UpdateChips();
        }

        // Which chips show, and their state, for the model and the features' state.
        private void UpdateChips()
        {
            if (_chips == null)
                return;
            _thinkChip.IsVisible = _options.ShowThinkToggle && _model?.CanThink == true;
            bool any = _thinkChip.IsVisible;
            foreach ((ChatChip chip, ToggleChip view) in _featureChips)
            {
                view.IsVisible = chip.IsVisible?.Invoke() ?? true;
                if (view.IsToggled != chip.IsOn())
                    view.IsToggled = chip.IsOn();
                any |= view.IsVisible;
            }
            // A feature's own view (shown or not) keeps the row.
            any |= _chips.Children.OfType<View>().Any(v => !(v is ToggleChip));
            _chatView.Toolbar = any ? _chips : null;
        }

        /// <summary>Build the settings and the chips again (e.g. after a feature's state changed what it shows).</summary>
        public void RefreshSettings()
        {
            BuildSettingsView();
            BuildChips();
        }
    }
}
