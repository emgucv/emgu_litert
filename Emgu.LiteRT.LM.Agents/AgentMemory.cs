//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Emgu.LiteRT.LM.Agents
{
    /// <summary>
    /// A fact an agent remembers about the user ("The user is vegetarian.").
    /// </summary>
    public class AgentMemory
    {
        /// <summary>
        /// Create a memory
        /// </summary>
        /// <param name="id">The store's id of the memory</param>
        /// <param name="text">The fact</param>
        public AgentMemory(String id, String text)
        {
            Id = id;
            Text = text;
        }

        /// <summary>
        /// The store's id of the memory
        /// </summary>
        public String Id { get; }

        /// <summary>
        /// The fact
        /// </summary>
        public String Text { get; }
    }

    /// <summary>
    /// Where the remember and forget tools (AgentTools.Memory) keep their facts - e.g. a database of the app, so they
    /// last across chats.
    /// </summary>
    public interface IAgentMemoryStore
    {
        /// <summary>
        /// All memories, oldest first
        /// </summary>
        /// <returns>The memories, oldest first; empty when there are none.</returns>
        Task<IList<AgentMemory>> GetMemoriesAsync();

        /// <summary>
        /// Save a memory.
        /// </summary>
        /// <param name="text">The fact</param>
        /// <returns>False if the same text is already saved</returns>
        Task<bool> AddMemoryAsync(String text);

        /// <summary>
        /// Delete a memory.
        /// </summary>
        /// <param name="id">Its id</param>
        /// <returns>A task that completes when the memory is deleted.</returns>
        Task DeleteMemoryAsync(String id);
    }

    /// <summary>What the remember and forget tools did.</summary>
    public enum AgentMemoryChangeKind
    {
        /// <summary>A fact was saved.</summary>
        Saved,
        /// <summary>A saved fact was deleted.</summary>
        Forgotten
    }

    /// <summary>Something the agent saved or deleted for the user (a memory, a goal, a scheduled task), with a way to take it back, for an app to show the user.</summary>
    public sealed class AgentMemoryChange
    {
        private readonly Func<Task> _undo;

        /// <summary>A change.</summary>
        /// <param name="kind">What was done</param>
        /// <param name="text">The fact</param>
        /// <param name="undo">Takes it back: deletes the saved fact, or saves the deleted one again</param>
        public AgentMemoryChange(AgentMemoryChangeKind kind, string text, Func<Task> undo) : this(kind, text, undo, "memory")
        {
        }

        /// <summary>A change to something other than a memory.</summary>
        /// <param name="kind">What was done</param>
        /// <param name="text">The fact, the goal or the task, in words</param>
        /// <param name="undo">Takes it back</param>
        /// <param name="subject">What it is: "memory", "goal" or "scheduled task"</param>
        public AgentMemoryChange(AgentMemoryChangeKind kind, string text, Func<Task> undo, string subject)
        {
            Kind = kind;
            Text = text;
            _undo = undo;
            Subject = subject ?? "memory";
        }

        /// <summary>What it is: "memory", "goal" or "scheduled task".</summary>
        public string Subject { get; }

        /// <summary>What was done.</summary>
        public AgentMemoryChangeKind Kind { get; }

        /// <summary>The fact.</summary>
        public string Text { get; }

        /// <summary>Take the change back.</summary>
        /// <returns>A task that completes when the change is taken back; already completed when there is nothing to undo.</returns>
        public Task UndoAsync() => _undo == null ? Task.CompletedTask : _undo();
    }

    /// <summary>
    /// Memories kept in memory, e.g. for a console app or a test. Thread-safe.
    /// </summary>
    public class InMemoryAgentMemoryStore : IAgentMemoryStore
    {
        private readonly List<AgentMemory> _memories = new List<AgentMemory>();
        private int _nextId = 1;

        /// <inheritdoc />
        /// <returns>A copy of the list of memories, in the order they were added.</returns>
        public Task<IList<AgentMemory>> GetMemoriesAsync()
        {
            lock (_memories)
                return Task.FromResult<IList<AgentMemory>>(_memories.ToList());
        }

        /// <inheritdoc />
        public Task<bool> AddMemoryAsync(String text)
        {
            text = (text ?? String.Empty).Trim();
            lock (_memories)
            {
                if (text.Length == 0 || _memories.Any(m => String.Equals(m.Text, text, StringComparison.OrdinalIgnoreCase)))
                    return Task.FromResult(false);
                _memories.Add(new AgentMemory((_nextId++).ToString(System.Globalization.CultureInfo.InvariantCulture), text));
                return Task.FromResult(true);
            }
        }

        /// <inheritdoc />
        /// <returns>A completed task.</returns>
        public Task DeleteMemoryAsync(String id)
        {
            lock (_memories)
                _memories.RemoveAll(m => m.Id == id);
            return Task.FromResult(0);
        }
    }
}
