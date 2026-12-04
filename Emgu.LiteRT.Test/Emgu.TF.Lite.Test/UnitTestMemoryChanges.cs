// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Emgu.LiteRT.LM.Agents;
using Microsoft.Extensions.AI;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// What the model saves can come from a page or a document it read, so the app shows each saved or deleted memory with an Undo
// (AgentTools.Memory's onChange); no model.
[TestFixture]
public class UnitTestMemoryChanges
{
    private static AIFunction Tool(IList<AIFunction> tools, string name) => tools.First(t => t.Name == name);

    private static async Task Call(AIFunction tool, string argument, string value) =>
        await tool.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object> { [argument] = value }));

    [Test]
    public async Task ASavedFactIsReportedAndCanBeUndone()
    {
        var store = new InMemoryAgentMemoryStore();
        var changes = new List<AgentMemoryChange>();
        IList<AIFunction> tools = AgentTools.Memory(store, changes.Add);

        await Call(Tool(tools, "remember"), "fact", "The user is vegetarian.");

        Assert.That(changes, Has.Count.EqualTo(1));
        Assert.That(changes[0].Kind, Is.EqualTo(AgentMemoryChangeKind.Saved));
        Assert.That(changes[0].Text, Is.EqualTo("The user is vegetarian."));
        Assert.That((await store.GetMemoriesAsync()).Count, Is.EqualTo(1));
        await changes[0].UndoAsync();
        Assert.That(await store.GetMemoriesAsync(), Is.Empty);
    }

    [Test]
    public async Task ADeletedFactIsReportedAndCanBeSavedAgain()
    {
        var store = new InMemoryAgentMemoryStore();
        await store.AddMemoryAsync("The user likes hiking in the Alps.");
        var changes = new List<AgentMemoryChange>();
        IList<AIFunction> tools = AgentTools.Memory(store, changes.Add);

        await Call(Tool(tools, "forget"), "text", "hiking");

        Assert.That(changes.Select(c => c.Kind), Is.EqualTo(new[] { AgentMemoryChangeKind.Forgotten }));
        Assert.That(await store.GetMemoriesAsync(), Is.Empty);
        await changes[0].UndoAsync();
        Assert.That((await store.GetMemoriesAsync()).Select(m => m.Text), Is.EqualTo(new[] { "The user likes hiking in the Alps." }));
    }

    [Test]
    public async Task AFactAlreadySavedOrNothingDeletedReportsNothing()
    {
        var store = new InMemoryAgentMemoryStore();
        var changes = new List<AgentMemoryChange>();
        IList<AIFunction> tools = AgentTools.Memory(store, changes.Add);

        await Call(Tool(tools, "remember"), "fact", "The user lives in Paris.");
        changes.Clear();
        await Call(Tool(tools, "remember"), "fact", "The user lives in Paris.");
        await Call(Tool(tools, "forget"), "text", "tennis");

        Assert.That(changes, Is.Empty);
    }

    [Test]
    public async Task AHandlerThatThrowsDoesNotBreakTheTool()
    {
        var store = new InMemoryAgentMemoryStore();
        IList<AIFunction> tools = AgentTools.Memory(store, _ => throw new System.InvalidOperationException("the card failed"));

        await Call(Tool(tools, "remember"), "fact", "The user is left-handed.");

        Assert.That((await store.GetMemoriesAsync()).Count, Is.EqualTo(1));
    }

    [Test]
    public async Task ASavedGoalIsReportedAndUndoDeletesIt()
    {
        var store = new InMemoryAgentGoalStore();
        var changes = new List<AgentMemoryChange>();
        AIFunction add = AgentTools.Goals(store, () => new System.DateTime(2026, 12, 4, 9, 0, 0), changes.Add).First(t => t.Name == "add_goal");

        await Call(add, "goal", "Run three times a week");

        Assert.That(changes, Has.Count.EqualTo(1));
        Assert.That(changes[0].Subject, Is.EqualTo("goal"));
        Assert.That(changes[0].Kind, Is.EqualTo(AgentMemoryChangeKind.Saved));
        Assert.That((await store.GetGoalsAsync()).Count, Is.EqualTo(1));
        await changes[0].UndoAsync();
        Assert.That(await store.GetGoalsAsync(), Is.Empty);
        // The same goal said again (it is already there) is not reported twice.
        await Call(add, "goal", "Run three times a week");
        changes.Clear();
        await Call(add, "goal", "Run three times a week");
        Assert.That(changes, Is.Empty);
    }

    [Test]
    public async Task AScheduledTaskIsReportedAndUndoRemovesItAndCancelsItsRun()
    {
        var store = new InMemoryAgentTaskStore();
        var changes = new List<AgentMemoryChange>();
        var changedIds = new List<string>();
        AIFunction schedule = AgentTools.ScheduledTasks(store, t => { changedIds.Add(t.Id); return Task.CompletedTask; },
            () => new System.DateTime(2026, 12, 4, 9, 0, 0), changes.Add).First(t => t.Name == "schedule_task");

        // Without a time the task isn't scheduled, so nothing is reported.
        await Call(schedule, "task", "Tell me the weather in Toronto");
        Assert.That(changes, Is.Empty);

        await schedule.InvokeAsync(new AIFunctionArguments(new Dictionary<string, object> { ["task"] = "Tell me the weather in Toronto", ["time"] = "7 am" }));

        Assert.That(changes, Has.Count.EqualTo(1));
        Assert.That(changes[0].Subject, Is.EqualTo("scheduled task"));
        Assert.That(changes[0].Text, Does.StartWith("Tell me the weather in Toronto"));
        Assert.That((await store.GetTasksAsync()).Count, Is.EqualTo(1));
        string id = (await store.GetTasksAsync())[0].Id;
        changedIds.Clear();
        await changes[0].UndoAsync();
        Assert.That(await store.GetTasksAsync(), Is.Empty);
        Assert.That(changedIds, Is.EqualTo(new[] { id }));
    }

    private sealed class InMemoryAgentTaskStore : IAgentTaskStore
    {
        private readonly List<ScheduledTask> _tasks = new List<ScheduledTask>();
        private int _next = 1;

        public Task<IList<ScheduledTask>> GetTasksAsync() => Task.FromResult<IList<ScheduledTask>>(_tasks.ToList());

        public Task<ScheduledTask> GetTaskAsync(string id) => Task.FromResult(_tasks.FirstOrDefault(t => t.Id == id));

        public Task<string> AddTaskAsync(ScheduledTask task)
        {
            task.Id = (_next++).ToString();
            _tasks.Add(task);
            return Task.FromResult(task.Id);
        }

        public Task UpdateTaskAsync(ScheduledTask task) => Task.CompletedTask;

        public Task DeleteTaskAsync(string id)
        {
            _tasks.RemoveAll(t => t.Id == id);
            return Task.CompletedTask;
        }
    }
}
