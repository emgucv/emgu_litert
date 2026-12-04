//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Microsoft.Maui.Controls.Shapes;

namespace Emgu.LiteRT.LM.Maui
{
    /// <summary>
    /// A group of settings sections under a header that folds it open and shut ("Voice", "About you"...). The sections stay in the
    /// visual tree while it is folded (only hidden), so a feature that updates its own controls - on a private chat, a finished
    /// download - keeps working. <see cref="Toggled"/> reports the new state so the page can remember it.
    /// </summary>
    public sealed class SettingsGroupView : VerticalStackLayout
    {
        private readonly Label _chevron;
        private readonly VerticalStackLayout _content;
        private readonly string _title;
        private bool _expanded;

        /// <summary>Create the group.</summary>
        /// <param name="title">The header</param>
        /// <param name="sections">The sections, with whatever lines between them</param>
        /// <param name="expanded">Whether it starts open</param>
        public SettingsGroupView(string title, IEnumerable<View> sections, bool expanded)
        {
            _title = title;
            _expanded = expanded;
            Spacing = 0;
            var text = new Label { Text = title, VerticalOptions = LayoutOptions.Center };
            ChatResources.ApplyStyle(text, "ChatListTitleStyle");
            _chevron = new Label { VerticalOptions = LayoutOptions.Center, FontSize = 16 };
            ChatResources.ApplyStyle(_chevron, "ChatSectionTextStyle");
            var header = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                Padding = new Thickness(0, 10),
                MinimumHeightRequest = 44
            };
            header.Add(text, 0, 0);
            header.Add(_chevron, 1, 0);
            // The description goes on the header, which has no controls inside: a description on a layout makes it one
            // element on iOS, and that is what a button is.
            var tap = new TapGestureRecognizer();
            tap.Tapped += (s, e) => IsExpanded = !IsExpanded;
            header.GestureRecognizers.Add(tap);
            SemanticProperties.SetHint(header, "Shows or hides these settings");
            _content = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(0, 0, 0, 6) };
            foreach (View section in sections)
                _content.Children.Add(section);
            Children.Add(header);
            Children.Add(_content);
            SetHeader(header);
            Apply();
        }

        private void SetHeader(View header) => _header = header;

        private View _header;

        /// <summary>The group's name.</summary>
        public string Title => _title;

        /// <summary>Raised with the new state when the user opens or folds the group.</summary>
        public event EventHandler<bool> Toggled;

        /// <summary>Whether the sections are shown.</summary>
        public bool IsExpanded
        {
            get => _expanded;
            set
            {
                if (_expanded == value)
                    return;
                _expanded = value;
                Apply();
                Toggled?.Invoke(this, value);
            }
        }

        private void Apply()
        {
            _content.IsVisible = _expanded;
            _chevron.Text = _expanded ? "▾" : "▸";
            SemanticProperties.SetDescription(_header, _title + ", " + (_expanded ? "expanded" : "collapsed"));
        }
    }
}
