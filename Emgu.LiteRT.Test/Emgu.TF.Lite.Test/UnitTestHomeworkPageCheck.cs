// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System.Linq;
using Emgu.LiteRT.LM.Agents;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// The whole-page check of the "Check homework" chip, cut into one item per question or part and one section per top-level
// question, so each section can show its region of the page.
[TestFixture]
public class UnitTestHomeworkPageCheck
{
    private const string Read =
        "1. Question: Between 5.63 and 5.68 | Student's answer: 5.67\n" +
        "2a. Question: Round 3.1 | Student's answer: 3\n" +
        "2b. Question: Round 4.6 | Student's answer: [blank]\n" +
        "**3.** Question: 3 pens for $2.88 or 5 for $4.65 | Student's answer: 3 pens for $2.88";
    private const string Solved = "1. 5.65\n2a. 3\n2b. 5\n3. 5 pens for $4.65";
    private const string Check =
        "1. ✅ Correct\n" +
        "2a. ✅ Correct\n" +
        "2b. ❓ Not answered\n" +
        "3. ❌ Not the same: the student wrote 3 pens for $2.88, the answer is 5 pens for $4.65 (compare the unit prices)";

    [Test]
    public void ReadsOneItemPerQuestionAndPart()
    {
        var items = HomeworkPageCheck.Parse(Read, Solved, Check);
        Assert.That(items.Select(i => i.Label), Is.EqualTo(new[] { "1", "2a", "2b", "3" }));
        Assert.That(items[0].QuestionText, Is.EqualTo("Between 5.63 and 5.68"));
        Assert.That(items[0].StudentAnswer, Is.EqualTo("5.67"));
        Assert.That(items[0].MyAnswer, Is.EqualTo("5.65"));
        Assert.That(items[0].Verdict, Is.EqualTo(HomeworkVerdict.Correct));
        Assert.That(items[1].Question, Is.EqualTo("2"));
        Assert.That(items[1].Part, Is.EqualTo("a"));
        Assert.That(items[2].StudentAnswer, Is.EqualTo("[blank]"));
        Assert.That(items[2].Verdict, Is.EqualTo(HomeworkVerdict.NotAnswered));
        Assert.That(items[3].Verdict, Is.EqualTo(HomeworkVerdict.Wrong));
        Assert.That(items[3].Detail, Does.StartWith("the student wrote 3 pens"));
        Assert.That(items[3].Detail, Does.Contain("compare the unit prices"));
    }

    [Test]
    public void ToleratesBulletsPartLettersOnTheirOwnAndMissingLines()
    {
        var items = HomeworkPageCheck.Parse(
            "- 4. Question: Find the area | Student's answer: 25\n  a) Question: Left | Student's answer: 1\n  b) Question: Right | Student's answer: (blank)",
            "4a. 1",
            "4a. ❌ Not the same: wrote 1, the answer is 2");
        Assert.That(items.Select(i => i.Label), Is.EqualTo(new[] { "4", "4a", "4b" }));
        Assert.That(items[2].StudentAnswer, Is.EqualTo("[blank]"));
        Assert.That(items[1].Verdict, Is.EqualTo(HomeworkVerdict.Wrong));
        Assert.That(items[0].Verdict, Is.EqualTo(HomeworkVerdict.Unclear), "the comparison did not list it");
        Assert.That(items[2].Verdict, Is.EqualTo(HomeworkVerdict.NotAnswered), "blank and not listed");
    }

    [Test]
    public void ADecimalAtTheStartOfALineIsNotALabelAndACheckLineWithNoReadLineIsKept()
    {
        var items = HomeworkPageCheck.Parse("1. Question: x | Student's answer: 1.5 cm\n1.5 is not a label", string.Empty, "9. ✅ Correct");
        Assert.That(items.Select(i => i.Label), Is.EqualTo(new[] { "1", "9" }));
        Assert.That(items[0].StudentAnswer, Is.EqualTo("1.5 cm"));
        Assert.That(items[1].Verdict, Is.EqualTo(HomeworkVerdict.Correct));
    }

    [Test]
    public void PartsAreOneSectionWithOneMark()
    {
        var sections = HomeworkPageCheck.Group(HomeworkPageCheck.Parse(Read, Solved, Check), new[] { "1", "2", "3" });
        Assert.That(sections.Select(s => s.Question), Is.EqualTo(new[] { "1", "2", "3" }));
        Assert.That(sections[1].Items.Count, Is.EqualTo(2), "2a and 2b together");
        Assert.That(sections[0].Verdict, Is.EqualTo(HomeworkVerdict.Correct));
        Assert.That(sections[1].Verdict, Is.EqualTo(HomeworkVerdict.Unclear), "a part correct and a part not answered");
        Assert.That(sections[2].Verdict, Is.EqualTo(HomeworkVerdict.Wrong));
        Assert.That(sections.All(s => s.HasRegion));
    }

    [Test]
    public void AnyWrongPartMakesTheQuestionWrongAndAllBlankMakesItNotAnswered()
    {
        var wrong = HomeworkPageCheck.Group(HomeworkPageCheck.Parse(
            "1a. Question: a | Student's answer: 1\n1b. Question: b | Student's answer: 2", string.Empty,
            "1a. ✅ Correct\n1b. ❌ Not the same: wrote 2, the answer is 3"), new[] { "1" });
        Assert.That(wrong.Single().Verdict, Is.EqualTo(HomeworkVerdict.Wrong));
        var blank = HomeworkPageCheck.Group(HomeworkPageCheck.Parse(
            "7a. Question: a | Student's answer: [blank]\n7b. Question: b | Student's answer: [blank]", string.Empty, "7a. ❓ Not answered\n7b. ❓ Not answered"), new[] { "7" });
        Assert.That(blank.Single().Verdict, Is.EqualTo(HomeworkVerdict.NotAnswered));
    }

    [Test]
    public void ARegionTheCheckDidNotListAndAnItemWithNoRegionAreBothKept()
    {
        var sections = HomeworkPageCheck.Group(HomeworkPageCheck.Parse("2. Question: x | Student's answer: 1", string.Empty, "2. ✅ Correct"), new[] { "1", "3" });
        Assert.That(sections.Select(s => s.Question), Is.EqualTo(new[] { "1", "3", "2" }), "regions first, then the unmatched item");
        Assert.That(sections[0].HasRegion && sections[0].Items.Count == 0);
        Assert.That(sections[0].Verdict, Is.EqualTo(HomeworkVerdict.Unclear));
        Assert.That(sections[2].HasRegion, Is.False);
        Assert.That(sections[2].Verdict, Is.EqualTo(HomeworkVerdict.Correct));
    }

    [Test]
    public void TheScoreCountsOneMarkPerSection()
    {
        var sections = HomeworkPageCheck.Group(HomeworkPageCheck.Parse(Read, Solved, Check), new[] { "1", "2", "3" });
        Assert.That(HomeworkCheck.Summary(new[] { HomeworkPageCheck.Marks(sections) }), Is.EqualTo("**Score: 1 of 3 correct, 1 not the same, 1 not answered or can't tell**"));
    }

    [Test]
    public void AStemLineWithNoAnswerIsNotAPartToMark()
    {
        var sections = HomeworkPageCheck.Group(HomeworkPageCheck.Parse(
            "1. Question: Order these numbers\n1a. Question: a | Student's answer: 5.67\n1b. Question: b | Student's answer: 2.71",
            string.Empty, "1a. ✅ Correct\n1b. ✅ Correct"), new[] { "1" });
        Assert.That(sections.Single().Items.Select(i => i.Label), Is.EqualTo(new[] { "1a", "1b" }));
        Assert.That(sections.Single().Verdict, Is.EqualTo(HomeworkVerdict.Correct));
    }

    [Test]
    public void AStemMarkedBlankIsNotAPartEither()
    {
        var sections = HomeworkPageCheck.Group(HomeworkPageCheck.Parse(
            "1. Question: Write a decimal for each description. | Student's answer: [blank]\n1a. Question: a | Student's answer: 5.67",
            string.Empty, "1. ❓ Not answered\n1a. ✅ Correct"), new[] { "1" });
        Assert.That(sections.Single().Items.Select(i => i.Label), Is.EqualTo(new[] { "1a" }));
        Assert.That(sections.Single().Verdict, Is.EqualTo(HomeworkVerdict.Correct));
    }

    [Test]
    public void AStemTheModelSolvedAndCalledCantTellIsNotAPartEither()
    {
        var sections = HomeworkPageCheck.Group(HomeworkPageCheck.Parse(
            "1. Question: Write a decimal for each description. | Student's answer: [blank]\n1a. Question: a | Student's answer: 5.67",
            "1. a decimal for each description\n1a. 5.65", "1. ❓ Can't tell: no answer\n1a. ✅ Correct"), new[] { "1" });
        Assert.That(sections.Single().Items.Select(i => i.Label), Is.EqualTo(new[] { "1a" }));
        Assert.That(sections.Single().Verdict, Is.EqualTo(HomeworkVerdict.Correct));
    }

    // An answer written in the gap above the next question (the model read the question above as blank and gave the gap's value to
    // the question below): the question above is read again from its own picture, and so is the one that held its value.
    private const string GapRead =
        "4c. Question: 3.7 x 4 | Student's answer: 14.8\n" +
        "4d. Question: 3 x 33.58 | Student's answer: [blank]\n" +
        "5. Question: Divide 43.5 into 3 equal parts | Student's answer: 100.74 (on top), 43.5 (below)\n" +
        "6. Question: 2.5 + 2.5 | Student's answer: 5";

    [Test]
    public void ABlankAnswerWithHandwritingInItsRegionIsReadAgain()
    {
        var items = HomeworkPageCheck.Parse(GapRead, "4c. 14.8\n4d. 100.74\n5. 14.5\n6. 5", "4c. ✅ Correct\n4d. ❓ Not answered\n5. ❌ Not the same\n6. ✅ Correct");
        // 4d's region has a line the recognizer was unsure of (handwriting); the printed regions have none.
        var handwriting = new System.Collections.Generic.Dictionary<string, bool> { ["4d"] = true, ["6"] = false };
        var again = HomeworkPageCheck.RereadCandidates(items, i => handwriting.TryGetValue(i.Label, out bool yes) && yes);
        Assert.That(again.Select(i => i.Label), Is.EqualTo(new[] { "4d" }));
        // A blank answer with no handwriting (the student left it empty) is not read again.
        Assert.That(HomeworkPageCheck.RereadCandidates(items, i => false), Is.Empty);
    }

    [Test]
    public void AQuestionWithPartsHasNoStemToReadAgain()
    {
        var items = HomeworkPageCheck.Parse("1. Question: Write a decimal | Student's answer: [blank]\n1a. Question: a | Student's answer: [blank]", string.Empty, string.Empty);
        Assert.That(HomeworkPageCheck.RereadCandidates(items, i => true).Select(i => i.Label), Is.EqualTo(new[] { "1a" }));
    }

    [Test]
    public void HandwritingIsALineTheRecognizerWasUnsureOf()
    {
        Assert.That(HomeworkPageCheck.HasHandwriting(new[] { "4d. Multiply 3 x 33.58", "100.74 [unsure]" }), Is.True);
        Assert.That(HomeworkPageCheck.HasHandwriting(new[] { "4d. Multiply 3 x 33.58" }), Is.False);
        Assert.That(HomeworkPageCheck.HasHandwriting(null), Is.False);
    }

    [Test]
    public void ANumberTheQuestionDoesNotContainIsWhatTheStudentWrote()
    {
        // 4d: the recognizer read the handwritten 100.74 in the gap confidently (no [unsure]), but the printed question has no such number.
        var d = new HomeworkPageItem { Label = "4d", Question = "4", Part = "d", StudentAnswer = "[blank]", QuestionText = "About how long would 3 blue whales be if they swam head to tail?" };
        Assert.That(HomeworkPageCheck.HasWrittenAnswer(d, new[] { "Ocean Sunfish // 2.95", "d) About how long would 3 blue whales be if they swam head to tail?", "100.74" }.SelectMany(t => t.Split(new[] { " // " }, System.StringSplitOptions.None))), Is.True);
        // 7: left blank; every number in its region (and the label's own "7") is the printed question's.
        var seven = new HomeworkPageItem { Label = "7", Question = "7", StudentAnswer = "[blank]", QuestionText = "Encke's Comet appears every 3.3 years, first seen in 1786. When was the last time before 1800 (the 1700s)?" };
        Assert.That(HomeworkPageCheck.HasWrittenAnswer(seven, new[] { "Encke's Comet appears in our sky every 3.3 years. It was first seen in 1786.", "7.", "When was the last time the comet was seen in the 1700s (that is, before 1800)?", "Show your work." }), Is.False);
        // An unsure line counts whatever the numbers say.
        Assert.That(HomeworkPageCheck.HasWrittenAnswer(seven, new[] { "7.", "x [unsure]" }), Is.True);
        Assert.That(HomeworkPageCheck.HasWrittenAnswer(seven, null), Is.False);
    }

    [Test]
    public void ANumberInsideASentenceIsThePrintedQuestionsNotTheStudents()
    {
        // 8a: the model shortened the question and left its numbers out; they are still inside printed sentences.
        var a = new HomeworkPageItem { Label = "8a", Question = "8", Part = "a", StudentAnswer = "[blank]", QuestionText = "How much less is this than the Canadian average?" };
        Assert.That(HomeworkPageCheck.HasWrittenAnswer(a, new[] { "a) In Canada, the average ecological footprint is 7.25 hectares of land per person.", "In Sudbury, the ecological footprint is 6.87 hectares per person. How much less" }), Is.False);
        // A line that is only a number the question lacks is an answer ("100.74"), with a unit or a full stop after it too.
        Assert.That(HomeworkPageCheck.HasWrittenAnswer(a, new[] { "a) In Canada", "0.38 hectares." }), Is.False);
        Assert.That(HomeworkPageCheck.HasWrittenAnswer(a, new[] { "a) In Canada", "0.38" }), Is.True);
    }

    [Test]
    public void OnlyAnItemWithoutAnAnswerOfItsOwnTakesTheSolvedOne()
    {
        var items = HomeworkPageCheck.Parse(GapRead, "4c. 14.8\n6. 5", string.Empty).ToList();
        HomeworkPageItem c = items.Single(i => i.Label == "4c"), d = items.Single(i => i.Label == "4d");
        HomeworkPageCheck.ApplySolved(new[] { c, d }, "4c. 15\n4d. 100.74");
        Assert.That((c.MyAnswer, d.MyAnswer), Is.EqualTo(("14.8", "100.74")));
    }

    [Test]
    public void ABareNumberEqualToTheModelsAnswerIsNotWrongForALeftOutUnit()
    {
        HomeworkPageItem Wrong(string student, string mine) => new HomeworkPageItem { Label = "4d", Question = "4", Part = "d", StudentAnswer = student, MyAnswer = mine, Verdict = HomeworkVerdict.Wrong, Detail = "the student wrote " + student };
        var same = Wrong("100.74", "100.74 m");
        var thousands = Wrong("1,200", "1200 km");
        var different = Wrong("100.79", "100.74 m");
        var withUnit = Wrong("100.74 cm", "100.74 m");
        var severalNumbers = Wrong("3", "3 pens for 2.88");
        var correct = Wrong("5", "5");
        correct.Verdict = HomeworkVerdict.Correct;
        HomeworkPageCheck.AcceptSameNumber(new[] { same, thousands, different, withUnit, severalNumbers, correct });
        Assert.That(same.Verdict, Is.EqualTo(HomeworkVerdict.Correct));
        Assert.That(same.Detail, Is.Empty);
        Assert.That(thousands.Verdict, Is.EqualTo(HomeworkVerdict.Correct));
        Assert.That(different.Verdict, Is.EqualTo(HomeworkVerdict.Wrong));
        Assert.That(withUnit.Verdict, Is.EqualTo(HomeworkVerdict.Wrong));
        Assert.That(severalNumbers.Verdict, Is.EqualTo(HomeworkVerdict.Wrong));
        Assert.That(correct.Verdict, Is.EqualTo(HomeworkVerdict.Correct));
    }

    [Test]
    public void ASecondLookDisagreeingTurnsARightMarkIntoCantTell()
    {
        // Page one's 2: the page's solve gave 24.49; the question's own picture says to use the square root of 6 = 2.45, which gives 24.5.
        var items = HomeworkPageCheck.Parse(
            "1. Question: Area of the square | Student's answer: 15.7 cm²\n2. Question: Find the length using sqrt 6 = 2.45 | Student's answer: 24.49\n3. Question: Blank one | Student's answer: [blank]\n4a. Question: p | Student's answer: 5\n4. Question: stem | Student's answer: [blank]\n5. Question: Wrong one | Student's answer: 9",
            "1. 15.7 cm²\n2. 24.49\n4a. 5\n5. 7", "1. ✅ Correct\n2. ✅ Correct\n3. ❓ Not answered\n4a. ✅ Correct\n5. ❌ Not the same");
        var candidates = HomeworkPageCheck.SecondLookCandidates(items);
        Assert.That(candidates.Select(i => i.Label), Is.EqualTo(new[] { "1", "2", "4a" }));
        var second = candidates.Select(HomeworkPageCheck.ForSecondLook).ToList();
        Assert.That(second.All(i => i.MyAnswer.Length == 0 && i.Verdict == HomeworkVerdict.Pending));
        HomeworkPageCheck.ApplySolved(second, "1. 15.7 cm²\n2. 24.5\n4a. 5");
        HomeworkPageCheck.ApplyCheck(second, "1. ✅ Correct\n2. ❌ Not the same: the student wrote 24.49, the answer is 24.5\n4a. ✅ Correct");
        HomeworkPageCheck.ApplySecondLook(items, second);
        // Items in the read's order: 1, 2, 3, 4a, 4 (the stem), 5. Only 2 changed.
        Assert.That(items.Select(i => i.Label), Is.EqualTo(new[] { "1", "2", "3", "4a", "4", "5" }));
        Assert.That(items.Select(i => i.Verdict), Is.EqualTo(new[]
        {
            HomeworkVerdict.Correct, HomeworkVerdict.Unclear, HomeworkVerdict.NotAnswered, HomeworkVerdict.Correct, HomeworkVerdict.NotAnswered, HomeworkVerdict.Wrong
        }));
        HomeworkPageItem two = items.Single(i => i.Label == "2");
        Assert.That(two.Detail, Does.Contain("24.5").And.Contain("24.49").And.Contain("check it yourself"));
        // A stray ". " before the second look's answer is not shown.
        var stray = new[] { HomeworkPageCheck.ForSecondLook(items.Single(i => i.Label == "1")) };
        stray[0].MyAnswer = ". 24.5 cm";
        stray[0].Verdict = HomeworkVerdict.Wrong;
        HomeworkPageCheck.ApplySecondLook(items.Where(i => i.Label == "1"), stray);
        Assert.That(items.Single(i => i.Label == "1").Detail, Does.Contain("gets 24.5 cm, but"));
        // A second look with no answer of its own changes nothing.
        var other = HomeworkPageCheck.Parse("7. Question: q | Student's answer: 3", "7. 3", "7. ✅ Correct");
        var none = new[] { HomeworkPageCheck.ForSecondLook(other[0]) };
        none[0].Verdict = HomeworkVerdict.Wrong;
        HomeworkPageCheck.ApplySecondLook(other, none);
        Assert.That(other[0].Verdict, Is.EqualTo(HomeworkVerdict.Correct));
    }

    [Test]
    public void TheQuestionThatHeldTheGapsAnswerIsReadAgainToo()
    {
        var items = HomeworkPageCheck.Parse(GapRead, string.Empty, string.Empty);
        HomeworkPageItem d = items.Single(i => i.Label == "4d");
        d.StudentAnswer = "100.74";
        Assert.That(HomeworkPageCheck.Rivals(items, d).Select(i => i.Label), Is.EqualTo(new[] { "5" }));
        // A number that only contains the answer's digits is not the same answer: 3 in 3.5 or 33.58, 5 in 5.5.
        HomeworkPageItem c = items.Single(i => i.Label == "4c");
        c.StudentAnswer = "3";
        Assert.That(HomeworkPageCheck.Rivals(items, c), Is.Empty);
        c.StudentAnswer = "14.8";
        Assert.That(HomeworkPageCheck.Rivals(items, c), Is.Empty);
        // A blank answer has no rivals.
        d.StudentAnswer = "[blank]";
        Assert.That(HomeworkPageCheck.Rivals(items, d), Is.Empty);
    }

    [Test]
    public void ANewComparisonMarksTheItemsWhoseAnswerChanged()
    {
        var items = HomeworkPageCheck.Parse(GapRead, "4d. 100.74\n5. 14.5", "4d. ❓ Not answered\n5. ❌ Not the same");
        HomeworkPageItem d = items.Single(i => i.Label == "4d"), five = items.Single(i => i.Label == "5");
        d.StudentAnswer = "100.74";
        five.StudentAnswer = "[blank]";
        var changed = new[] { d, five };
        Assert.That(HomeworkPageCheck.ReadList(changed), Does.StartWith("4d. Question: 3 x 33.58 | Student's answer: 100.74\n5. Question: Divide 43.5"));
        Assert.That(HomeworkPageCheck.SolvedList(changed), Is.EqualTo("4d. 100.74\n5. 14.5"));
        HomeworkPageCheck.ApplyCheck(changed, "4d. ✅ Correct");
        Assert.That(d.Verdict, Is.EqualTo(HomeworkVerdict.Correct));
        // The comparison doesn't list a blank answer: it is "not answered".
        Assert.That(five.Verdict, Is.EqualTo(HomeworkVerdict.NotAnswered));
        d.StudentAnswer = "100.7";
        HomeworkPageCheck.ApplyCheck(new[] { d }, "4d. ❌ Not the same: the student wrote 100.7, the answer is 100.74");
        Assert.That((d.Verdict, d.Detail), Is.EqualTo((HomeworkVerdict.Wrong, "the student wrote 100.7, the answer is 100.74")));
    }

    [Test]
    public void ARereadsReplyIsJustTheAnswer()
    {
        Assert.That(HomeworkCheck.RereadAnswer("100.74"), Is.EqualTo("100.74"));
        Assert.That(HomeworkCheck.RereadAnswer("**Answer:** \"100.74\""), Is.EqualTo("100.74"));
        Assert.That(HomeworkCheck.RereadAnswer("The student's answer is 3, 4, 2, 1"), Is.EqualTo("3, 4, 2, 1"));
        Assert.That(HomeworkCheck.RereadAnswer("[blank]"), Is.EqualTo("[blank]"));
        Assert.That(HomeworkCheck.RereadAnswer("Nothing."), Is.EqualTo("[blank]"));
        Assert.That(HomeworkCheck.RereadAnswer("  "), Is.EqualTo("[blank]"));
        Assert.That(HomeworkCheck.RereadPrompt("3 x 33.58"), Does.Contain("3 x 33.58").And.Contain("[blank]"));
    }
}
