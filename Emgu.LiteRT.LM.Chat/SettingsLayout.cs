// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Emgu.LiteRT.LM.Chat
{
    /// <summary>
    /// The names of the groups a chat's settings are folded into, in the order they are shown. A feature names its group
    /// (<c>ChatFeature.SettingsGroup</c>); one that names none, or a group that is not here, is shown last under
    /// <see cref="Other"/>.
    /// </summary>
    public static class SettingsGroups
    {
        /// <summary>The page's own switches and the conversation: threads, read aloud, private chat, context, task plans. Open at first.</summary>
        public const string General = "General";
        /// <summary>Speech recognition, the voice and its language.</summary>
        public const string Voice = "Voice";
        /// <summary>What the assistant keeps about the user: memories, goals, scheduled tasks, location.</summary>
        public const string AboutYou = "About you";
        /// <summary>Searches and tool servers: web, places, past chats, photos, videos, MCP, the embedding model.</summary>
        public const string SearchAndTools = "Search and tools";
        /// <summary>Where the model runs or comes from: Claude, Apple Intelligence, a server, serving this one, image generation.</summary>
        public const string ModelsAndServers = "Models and servers";
        /// <summary>Camera and sound monitors, meeting transcripts.</summary>
        public const string CameraAndMeetings = "Camera and meetings";
        /// <summary>Storage, export and developer mode.</summary>
        public const string DataAndAdvanced = "Data and advanced";
        /// <summary>Where a section with no group of its own goes: last.</summary>
        public const string Other = "Other";

        /// <summary>The groups in the order they are shown (<see cref="Other"/> last).</summary>
        public static readonly IReadOnlyList<string> Order = new[]
        {
            General, Voice, AboutYou, SearchAndTools, ModelsAndServers, CameraAndMeetings, DataAndAdvanced, Other
        };

        /// <summary>The groups shown folded open the first time (the rest start folded).</summary>
        /// <param name="group">A group's name</param>
        /// <returns>True for <see cref="General"/> only</returns>
        public static bool OpenAtFirst(string group) => group == General;
    }

    /// <summary>
    /// Sorts the settings sections into their groups, with no UI in it so it is tested: the groups in a given order, each
    /// holding its items in the order they came, and the items of no known group last in <see cref="SettingsGroups.Other"/>.
    /// </summary>
    public static class SettingsLayout
    {
        /// <summary>One group of settings sections.</summary>
        /// <typeparam name="T">What a section is (a view, a feature...)</typeparam>
        public sealed class Group<T>
        {
            internal Group(string name)
            {
                Name = name;
            }

            /// <summary>The group's name.</summary>
            public string Name { get; }

            /// <summary>Its sections, in the order they were given.</summary>
            public List<T> Items { get; } = new List<T>();
        }

        /// <summary>The non-empty groups, in <see cref="SettingsGroups.Order"/>.</summary>
        /// <typeparam name="T">What a section is</typeparam>
        /// <param name="items">The sections, in their registration order</param>
        /// <param name="groupOf">The group a section names; null or an unknown name means <see cref="SettingsGroups.Other"/></param>
        /// <returns>The groups that have sections, each with its sections in the order they came</returns>
        public static IReadOnlyList<Group<T>> Sort<T>(IEnumerable<T> items, Func<T, string> groupOf) => Sort(items, groupOf, SettingsGroups.Order);

        /// <summary>The non-empty groups, in the given order (a name that is not in it, or null, goes to the last one).</summary>
        /// <typeparam name="T">What a section is</typeparam>
        /// <param name="items">The sections, in their registration order</param>
        /// <param name="groupOf">The group a section names</param>
        /// <param name="order">The group names in the order to show; the last one takes the sections with no known group</param>
        /// <returns>The groups that have sections, each with its sections in the order they came</returns>
        public static IReadOnlyList<Group<T>> Sort<T>(IEnumerable<T> items, Func<T, string> groupOf, IReadOnlyList<string> order)
        {
            if (items == null)
                throw new ArgumentNullException(nameof(items));
            if (groupOf == null)
                throw new ArgumentNullException(nameof(groupOf));
            if (order == null || order.Count == 0)
                throw new ArgumentException("At least one group is needed.", nameof(order));
            var groups = order.Select(name => new Group<T>(name)).ToList();
            foreach (T item in items)
            {
                string name = groupOf(item);
                int index = name == null ? -1 : order.ToList().IndexOf(name);
                groups[index < 0 ? groups.Count - 1 : index].Items.Add(item);
            }
            return groups.Where(g => g.Items.Count > 0).ToList();
        }
    }
}
