//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Agents;
using Microsoft.Maui.Controls.Shapes;

namespace Emgu.LiteRT.LM.Maui
{
    /// <summary>
    /// The card shown above a reply when the agent saved or removed something lasting for the user - a memory, a goal, a
    /// scheduled task - with an Undo (<see cref="AgentMemoryChange"/>). What the model saves can come from a page or a
    /// document it read, so the user can see it happen and take it back.
    /// </summary>
    public static class AgentChangeCard
    {
        /// <summary>The line on the card: "Saved to memory: ...", "Saved goal: ...", "Scheduled task: ...".</summary>
        /// <param name="change">The change</param>
        /// <returns>The line: an icon, what happened and the change's text</returns>
        public static string Describe(AgentMemoryChange change)
        {
            bool saved = change.Kind == AgentMemoryChangeKind.Saved;
            switch (change.Subject)
            {
                case "goal": return (saved ? "🎯  Saved goal: " : "🎯  Removed goal: ") + change.Text;
                case "scheduled task": return (saved ? "⏰  Scheduled task: " : "⏰  Removed task: ") + change.Text;
                default: return (saved ? "🧠  Saved to memory: " : "🧠  Removed from memory: ") + change.Text;
            }
        }

        /// <summary>The line after Undo: "Not remembered: ...", "Goal removed again: ...".</summary>
        /// <param name="change">The change</param>
        /// <returns>The line: what the Undo did and the change's text</returns>
        public static string DescribeUndone(AgentMemoryChange change)
        {
            bool saved = change.Kind == AgentMemoryChangeKind.Saved;
            switch (change.Subject)
            {
                case "goal": return (saved ? "↩  Goal not kept: " : "↩  Goal saved again: ") + change.Text;
                case "scheduled task": return (saved ? "↩  Task not scheduled: " : "↩  Task scheduled again: ") + change.Text;
                default: return (saved ? "↩  Not remembered: " : "↩  Remembered again: ") + change.Text;
            }
        }

        /// <summary>Make the card.</summary>
        /// <param name="change">The change</param>
        /// <param name="undone">Called on the UI thread after a successful Undo (a feature refreshes its list), or null</param>
        /// <returns>The card: the change's line with an Undo button</returns>
        public static View Create(AgentMemoryChange change, Func<Task> undone = null)
        {
            var text = new Label { Text = Describe(change) };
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
            SemanticProperties.SetDescription(undo, "Undo: " + Describe(change));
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
                    text.Text = DescribeUndone(change);
                    undo.IsVisible = false;
                    if (undone != null)
                        await undone();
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
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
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
    }
}
