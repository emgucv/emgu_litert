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
}
