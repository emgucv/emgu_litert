// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System.Linq;
using Emgu.LiteRT.LM.Chat;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// The chat's settings are folded into groups; this is the sorting, with no UI.
[TestFixture]
public class UnitTestSettingsLayout
{
    private static string[] Names(System.Collections.Generic.IReadOnlyList<SettingsLayout.Group<(string Title, string Group)>> groups) =>
        groups.Select(g => g.Name).ToArray();

    [Test]
    public void GroupsComeInTheFixedOrderWhateverTheRegistrationOrder()
    {
        var sections = new[]
        {
            ("Storage", SettingsGroups.DataAndAdvanced), ("Claude", SettingsGroups.ModelsAndServers), ("Memories", SettingsGroups.AboutYou),
            ("Voice", SettingsGroups.Voice), ("Threads", SettingsGroups.General)
        };

        var groups = SettingsLayout.Sort(sections, s => s.Item2);

        Assert.That(groups.Select(g => g.Name), Is.EqualTo(new[]
        {
            SettingsGroups.General, SettingsGroups.Voice, SettingsGroups.AboutYou, SettingsGroups.ModelsAndServers, SettingsGroups.DataAndAdvanced
        }));
    }

    [Test]
    public void SectionsKeepTheirOrderInsideAGroup()
    {
        var sections = new[]
        {
            ("Web search", SettingsGroups.SearchAndTools), ("Memories", SettingsGroups.AboutYou), ("Places", SettingsGroups.SearchAndTools),
            ("Goals", SettingsGroups.AboutYou), ("MCP", SettingsGroups.SearchAndTools)
        };

        var groups = SettingsLayout.Sort(sections, s => s.Item2);

        Assert.That(groups.First(g => g.Name == SettingsGroups.SearchAndTools).Items.Select(i => i.Item1), Is.EqualTo(new[] { "Web search", "Places", "MCP" }));
        Assert.That(groups.First(g => g.Name == SettingsGroups.AboutYou).Items.Select(i => i.Item1), Is.EqualTo(new[] { "Memories", "Goals" }));
    }

    [Test]
    public void EmptyGroupsAreLeftOut()
    {
        var groups = SettingsLayout.Sort(new[] { ("Threads", SettingsGroups.General) }, s => s.Item2);

        Assert.That(groups, Has.Count.EqualTo(1));
        Assert.That(groups[0].Name, Is.EqualTo(SettingsGroups.General));
    }

    [Test]
    public void ASectionWithNoKnownGroupGoesToOtherLast()
    {
        var sections = new (string, string)[] { ("Mine", null), ("Odd", "Not a group"), ("Storage", SettingsGroups.DataAndAdvanced), ("Threads", SettingsGroups.General) };

        var groups = SettingsLayout.Sort(sections, s => s.Item2);

        Assert.That(groups.Last().Name, Is.EqualTo(SettingsGroups.Other));
        Assert.That(groups.Last().Items.Select(i => i.Item1), Is.EqualTo(new[] { "Mine", "Odd" }));
    }

    [Test]
    public void NothingIsLostOrRepeated()
    {
        var sections = Enumerable.Range(0, 40).Select(i => ("S" + i, i % 3 == 0 ? null : SettingsGroups.Order[i % SettingsGroups.Order.Count])).ToArray();

        var groups = SettingsLayout.Sort(sections, s => s.Item2);

        Assert.That(groups.SelectMany(g => g.Items).Select(i => i.Item1), Is.EquivalentTo(sections.Select(s => s.Item1)));
    }

    [Test]
    public void OnlyGeneralStartsOpen()
    {
        Assert.That(SettingsGroups.Order.Where(SettingsGroups.OpenAtFirst), Is.EqualTo(new[] { SettingsGroups.General }));
    }
}
