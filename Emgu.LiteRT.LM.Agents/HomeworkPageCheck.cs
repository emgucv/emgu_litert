// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Emgu.LiteRT.LM.Agents;

/// <summary>How one question's answer was marked.</summary>
public enum HomeworkVerdict
{
    /// <summary>Not checked yet.</summary>
    Pending,
    /// <summary>The student's answer is right.</summary>
    Correct,
    /// <summary>The student's answer is not.</summary>
    Wrong,
    /// <summary>It can't be told (an unreadable answer, a question the model couldn't solve).</summary>
    Unclear,
    /// <summary>The student left it blank.</summary>
    NotAnswered
}

/// <summary>One question or part of a page check: what the model read, solved and marked for it.</summary>
public sealed class HomeworkPageItem
{
    /// <summary>"3" or "2a".</summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>The top-level question's number: "3" for "3", "2" for "2a".</summary>
    public string Question { get; set; } = string.Empty;
    /// <summary>The part's letter ("a"), or empty for a question without parts.</summary>
    public string Part { get; set; } = string.Empty;
    /// <summary>The printed question as read.</summary>
    public string QuestionText { get; set; } = string.Empty;
    /// <summary>What the student wrote ("[blank]" when nothing).</summary>
    public string StudentAnswer { get; set; } = string.Empty;
    /// <summary>The model's own answer.</summary>
    public string MyAnswer { get; set; } = string.Empty;
    /// <summary>The mark.</summary>
    public HomeworkVerdict Verdict { get; set; }
    /// <summary>The comparison's words after the mark: for a wrong answer what the student wrote, the answer and a hint; for ❓ the reason.</summary>
    public string Detail { get; set; } = string.Empty;
}

/// <summary>A top-level question of a page check: its parts together (Q2 with a, b and c is one section) and one mark for all.</summary>
public sealed class HomeworkSection
{
    /// <summary>The top-level number: "2".</summary>
    public string Question { get; set; } = string.Empty;
    /// <summary>The parts' items in page order (one item for a question without parts; none for a region the check did not list).</summary>
    public List<HomeworkPageItem> Items { get; } = new List<HomeworkPageItem>();
    /// <summary>Whether a region of the page (a crop) has this number.</summary>
    public bool HasRegion { get; set; }

    /// <summary>
    /// One mark for the question: wrong when any part is, correct when every part is, not answered when every part is blank, and
    /// can't tell otherwise (including a question the check did not list).
    /// </summary>
    public HomeworkVerdict Verdict
    {
        get
        {
            if (Items.Count == 0)
                return HomeworkVerdict.Unclear;
            if (Items.Any(i => i.Verdict == HomeworkVerdict.Wrong))
                return HomeworkVerdict.Wrong;
            if (Items.All(i => i.Verdict == HomeworkVerdict.Correct))
                return HomeworkVerdict.Correct;
            if (Items.All(i => i.Verdict == HomeworkVerdict.NotAnswered))
                return HomeworkVerdict.NotAnswered;
            return HomeworkVerdict.Unclear;
        }
    }
}

/// <summary>
/// Turns the three texts of the whole-page check (<see cref="HomeworkCheck"/>: the read list, the model's own answers and the
/// comparison) into one item per question or part, and the items into one section per top-level question, so each section can be
/// shown with the picture of its region of the page.
/// </summary>
public static class HomeworkPageCheck
{
    // "1. ...", "2a. ...", "Question 3: ...", "**4b)** ..."; a number before a decimal ("1.5") is not a label.
    private static readonly Regex Numbered = new Regex(@"^(?:question\s+)?(\d{1,2})\s*([a-h])?\s*[.):](?!\d)\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // "a) ..." under a "1." line.
    private static readonly Regex PartOnly = new Regex(@"^\(?([a-h])[.)]\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Mark = new Regex(@"^(✅|❌|❓)\s*(correct|not the same|not right|incorrect|can'?t tell|not answered)?\s*[:\-–—]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The items of a page check, in the order of the read list (a question only the solve or the comparison lists comes after).
    /// </summary>
    /// <param name="read">The read list: "1. Question: ... | Student's answer: ..."</param>
    /// <param name="solved">The model's own answers: "1. ..."</param>
    /// <param name="check">The tidied comparison (<see cref="HomeworkCheck.TidyCheck"/>): "1. ✅ Correct"</param>
    /// <returns>The items; empty when the lists have no labeled line.</returns>
    public static IReadOnlyList<HomeworkPageItem> Parse(string read, string solved, string check)
    {
        var items = new List<HomeworkPageItem>();
        var byLabel = new Dictionary<string, HomeworkPageItem>();
        HomeworkPageItem Get(string label, string question, string part)
        {
            if (!byLabel.TryGetValue(label, out HomeworkPageItem item))
            {
                item = new HomeworkPageItem { Label = label, Question = question, Part = part };
                byLabel[label] = item;
                items.Add(item);
            }
            return item;
        }

        foreach ((string label, string question, string part, string rest) in Lines(read))
        {
            HomeworkPageItem item = Get(label, question, part);
            int answer = rest.IndexOf("Student's answer", StringComparison.OrdinalIgnoreCase);
            string text = answer >= 0 ? rest.Substring(0, answer) : rest;
            item.QuestionText = Regex.Replace(text.Trim().TrimEnd('|', '-', '–', ' '), @"^Question:\s*", string.Empty, RegexOptions.IgnoreCase).Trim();
            if (answer >= 0)
            {
                string given = rest.Substring(answer + "Student's answer".Length).TrimStart(':', ' ', '\t').Trim();
                item.StudentAnswer = Regex.IsMatch(given, @"^\W*\[?\(?blank\)?\]?\W*$", RegexOptions.IgnoreCase) ? "[blank]" : given;
            }
        }
        foreach ((string label, string question, string part, string rest) in Lines(solved))
            Get(label, question, part).MyAnswer = rest;
        foreach ((string label, string question, string part, string rest) in Lines(check))
        {
            HomeworkPageItem item = Get(label, question, part);
            Match mark = Mark.Match(rest);
            if (!mark.Success)
                continue;
            string detail = rest.Substring(mark.Length).Trim();
            string word = mark.Groups[2].Value;
            item.Detail = detail;
            if (mark.Groups[1].Value == "✅")
                item.Verdict = HomeworkVerdict.Correct;
            else if (mark.Groups[1].Value == "❌")
                item.Verdict = HomeworkVerdict.Wrong;
            else
                item.Verdict = word.StartsWith("not answered", StringComparison.OrdinalIgnoreCase) ? HomeworkVerdict.NotAnswered : HomeworkVerdict.Unclear;
        }
        foreach (HomeworkPageItem item in items)
            if (item.Verdict == HomeworkVerdict.Pending)
                item.Verdict = item.StudentAnswer == "[blank]" ? HomeworkVerdict.NotAnswered : HomeworkVerdict.Unclear;
        return items;
    }

    /// <summary>Whether a region's text (<c>HomeworkPageUnit.Text</c>) has a line the recognizer was unsure of: handwriting, which printed text isn't.</summary>
    /// <param name="regionText">What the recognizer read on each line of the region</param>
    /// <returns>True when a line is marked "[unsure]"; false otherwise, and for no text.</returns>
    public static bool HasHandwriting(IEnumerable<string> regionText) =>
        (regionText ?? Enumerable.Empty<string>()).Any(t => t != null && t.IndexOf("[unsure]", StringComparison.OrdinalIgnoreCase) >= 0);

    /// <summary>
    /// Whether a region seems to hold what the student wrote for an item: a line the recognizer was unsure of (<see cref="HasHandwriting"/>),
    /// or a line that is only a number the question does not contain. The recognizer reads digits confidently even in handwriting, and
    /// an answer stands on a line of its own, while the numbers of the printed question are inside its sentences.
    /// </summary>
    /// <param name="item">The item, with the question as the page read gave it</param>
    /// <param name="regionText">What the recognizer read on each line of the item's region</param>
    /// <returns>True when the region has such a line; false otherwise, and for no text.</returns>
    public static bool HasWrittenAnswer(HomeworkPageItem item, IEnumerable<string> regionText)
    {
        if (HasHandwriting(regionText))
            return true;
        string question = item.QuestionText ?? string.Empty;
        foreach (string line in regionText ?? Enumerable.Empty<string>())
        {
            Match only = Regex.Match(line ?? string.Empty, @"^\W*(\d+(?:[.,]\d+)*)\W*$");
            if (only.Success && only.Groups[1].Value != item.Question && question.IndexOf(only.Groups[1].Value, StringComparison.Ordinal) < 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The items to read again from their own picture: the page read left them blank, yet the region has handwriting. That is an
    /// answer written in the gap between two questions, which the page read gave to the question below (or to none).
    /// </summary>
    /// <param name="items">The page check's items</param>
    /// <param name="regionHasHandwriting">Whether an item's region has handwriting (<see cref="HasHandwriting"/>; false when it has no region)</param>
    /// <returns>The items to read again; empty when there are none.</returns>
    public static IReadOnlyList<HomeworkPageItem> RereadCandidates(IEnumerable<HomeworkPageItem> items, Func<HomeworkPageItem, bool> regionHasHandwriting) =>
        (items ?? Enumerable.Empty<HomeworkPageItem>())
            .Where(i => (i.StudentAnswer.Length == 0 || i.StudentAnswer == "[blank]") && !IsStem(items, i) && regionHasHandwriting(i))
            .ToList();

    /// <summary>
    /// The other items whose read answer contains the answer just found for <paramref name="changed"/> (the question below, which the
    /// page read gave the gap's answer to): they are read again from their own pictures too.
    /// </summary>
    /// <param name="items">The page check's items</param>
    /// <param name="changed">The item whose answer was read again, with its new answer</param>
    /// <returns>Those items; empty when there are none or the new answer is blank.</returns>
    public static IReadOnlyList<HomeworkPageItem> Rivals(IEnumerable<HomeworkPageItem> items, HomeworkPageItem changed)
    {
        string answer = changed.StudentAnswer.Trim();
        if (answer.Length == 0 || answer == "[blank]")
            return new List<HomeworkPageItem>();
        var token = new Regex(@"(?<![\w.])" + Regex.Escape(answer) + @"(?![\w]|\.\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return (items ?? Enumerable.Empty<HomeworkPageItem>()).Where(i => i != changed && token.IsMatch(i.StudentAnswer)).ToList();
    }

    /// <summary>The read list of some items, in the form of the first request: "4d. Question: ... | Student's answer: ...".</summary>
    /// <param name="items">The items</param>
    /// <returns>The list, one item a line.</returns>
    public static string ReadList(IEnumerable<HomeworkPageItem> items) =>
        string.Join("\n", items.Select(i => i.Label + ". Question: " + i.QuestionText + " | Student's answer: " + i.StudentAnswer));

    /// <summary>The model's own answers of some items, in the form of the second request: "4d. 100.74".</summary>
    /// <param name="items">The items</param>
    /// <returns>The list, one item a line.</returns>
    public static string SolvedList(IEnumerable<HomeworkPageItem> items) =>
        string.Join("\n", items.Select(i => i.Label + ". " + i.MyAnswer));

    /// <summary>
    /// Mark the items from a new comparison (<see cref="HomeworkCheck.TidyCheck"/>), after their answers were read again: the mark and
    /// its words are replaced; an item the comparison does not list, or a blank answer, keeps the "not answered" or "can't tell" mark.
    /// </summary>
    /// <param name="items">The items whose answer changed</param>
    /// <param name="check">The tidied comparison of those items</param>
    public static void ApplyCheck(IReadOnlyList<HomeworkPageItem> items, string check)
    {
        IReadOnlyList<HomeworkPageItem> marked = Parse(ReadList(items), SolvedList(items), check);
        foreach (HomeworkPageItem item in items)
        {
            HomeworkPageItem found = marked.FirstOrDefault(m => m.Label == item.Label);
            item.Verdict = found != null ? found.Verdict : (item.StudentAnswer == "[blank]" ? HomeworkVerdict.NotAnswered : HomeworkVerdict.Unclear);
            item.Detail = found?.Detail ?? string.Empty;
        }
    }

    /// <summary>The model's own answers for some items, from a solve request's reply ("4d. 100.74"): only an item without one takes it.</summary>
    /// <param name="items">The items</param>
    /// <param name="solved">The reply to <see cref="HomeworkCheck.SolvePrompt"/> for those items</param>
    public static void ApplySolved(IReadOnlyList<HomeworkPageItem> items, string solved)
    {
        IReadOnlyList<HomeworkPageItem> found = Parse(string.Empty, solved, string.Empty);
        foreach (HomeworkPageItem item in items)
            if (string.IsNullOrWhiteSpace(item.MyAnswer))
                item.MyAnswer = found.FirstOrDefault(f => f.Label == item.Label)?.MyAnswer ?? string.Empty;
    }

    /// <summary>
    /// A wrong mark is taken back when the student's answer is just the number the model's own answer has ("100.74" against "100.74 m"):
    /// the comparison counts a unit the student left out as a difference, which a number written alone is not.
    /// </summary>
    /// <param name="items">The page check's items</param>
    public static void AcceptSameNumber(IEnumerable<HomeworkPageItem> items)
    {
        foreach (HomeworkPageItem item in items ?? Enumerable.Empty<HomeworkPageItem>())
        {
            if (item.Verdict != HomeworkVerdict.Wrong)
                continue;
            Match student = Regex.Match(item.StudentAnswer ?? string.Empty, @"^\W*(\d+(?:[.,]\d+)*)\W*$");
            if (!student.Success)
                continue;
            // The model's answer: one number, with a unit or a few words around it.
            MatchCollection mine = Regex.Matches(item.MyAnswer ?? string.Empty, @"\d+(?:[.,]\d+)*");
            if (mine.Count == 1 && Number(mine[0].Value) == Number(student.Groups[1].Value) && Regex.IsMatch(item.MyAnswer, @"^\W*\d+(?:[.,]\d+)*[^\d]{0,12}$"))
            {
                item.Verdict = HomeworkVerdict.Correct;
                item.Detail = string.Empty;
            }
        }
    }

    private static decimal? Number(string text) =>
        decimal.TryParse(text.Replace(",", string.Empty), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out decimal value) ? value : (decimal?)null;

    /// <summary>
    /// The items a second look is worth taking at: the first check marked them right. Blank answers, and a question's own line when it has
    /// parts, are left out.
    /// </summary>
    /// <param name="items">The page check's items</param>
    /// <returns>The items to look at again; empty when there are none.</returns>
    public static IReadOnlyList<HomeworkPageItem> SecondLookCandidates(IEnumerable<HomeworkPageItem> items)
    {
        List<HomeworkPageItem> all = (items ?? Enumerable.Empty<HomeworkPageItem>()).ToList();
        return all.Where(i => i.Verdict == HomeworkVerdict.Correct && !IsStem(all, i) && i.StudentAnswer.Length > 0 && i.StudentAnswer != "[blank]").ToList();
    }

    /// <summary>
    /// A copy of an item with no answer of the model's own, to be solved again from the question's own picture.
    /// </summary>
    /// <param name="item">The item the first check marked right</param>
    /// <returns>The copy: the same label, question and student's answer, without the model's answer and the verdict.</returns>
    public static HomeworkPageItem ForSecondLook(HomeworkPageItem item) => new HomeworkPageItem
    {
        Label = item.Label,
        Question = item.Question,
        Part = item.Part,
        QuestionText = item.QuestionText,
        StudentAnswer = item.StudentAnswer
    };

    /// <summary>
    /// The first check said right; a second look (the question solved again from its own picture and compared again, so the question's
    /// own instructions and hints are in view) may not agree. The mark then becomes "can't tell", with both answers: the second look
    /// is the same small model, so a disagreement asks the parent to check, it does not condemn the student.
    /// </summary>
    /// <param name="items">The page check's items</param>
    /// <param name="second">The copies (<see cref="ForSecondLook"/>) after the second solve and comparison; one without an answer of its own is ignored</param>
    public static void ApplySecondLook(IEnumerable<HomeworkPageItem> items, IEnumerable<HomeworkPageItem> second)
    {
        List<HomeworkPageItem> looks = (second ?? Enumerable.Empty<HomeworkPageItem>()).ToList();
        foreach (HomeworkPageItem item in items ?? Enumerable.Empty<HomeworkPageItem>())
        {
            HomeworkPageItem look = looks.FirstOrDefault(l => l.Label == item.Label);
            if (look == null || look.Verdict == HomeworkVerdict.Correct || string.IsNullOrWhiteSpace(look.MyAnswer) || item.Verdict != HomeworkVerdict.Correct)
                continue;
            item.Verdict = HomeworkVerdict.Unclear;
            item.Detail = "a second look at the question's own picture gets " + look.MyAnswer.Trim().TrimStart('.', ':', '-', ' ') + ", but the student wrote " + item.StudentAnswer.Trim() +
                          ", which the first check accepted: check it yourself";
        }
    }

    // A question's own line when it has parts ("2." beside "2a.", "2b."): no answer of its own.
    private static bool IsStem(IEnumerable<HomeworkPageItem> items, HomeworkPageItem item) =>
        item.Part.Length == 0 && items.Any(i => i.Question == item.Question && i.Part.Length > 0);

    /// <summary>
    /// One section per top-level question: those with a region of the page first, in the page's order, then the questions the check
    /// listed that no region has.
    /// </summary>
    /// <param name="items">The page check's items (<see cref="Parse"/>)</param>
    /// <param name="regionQuestions">The top-level numbers of the page's regions (crops), in page order</param>
    /// <returns>The sections, in that order.</returns>
    public static IReadOnlyList<HomeworkSection> Group(IEnumerable<HomeworkPageItem> items, IEnumerable<string> regionQuestions)
    {
        var sections = new List<HomeworkSection>();
        var byQuestion = new Dictionary<string, HomeworkSection>();
        HomeworkSection Get(string question)
        {
            if (!byQuestion.TryGetValue(question, out HomeworkSection section))
            {
                section = new HomeworkSection { Question = question };
                byQuestion[question] = section;
                sections.Add(section);
            }
            return section;
        }
        foreach (string question in regionQuestions ?? Enumerable.Empty<string>())
            Get(question).HasRegion = true;
        foreach (HomeworkPageItem item in items ?? Enumerable.Empty<HomeworkPageItem>())
            Get(item.Question).Items.Add(item);
        // A question with parts is listed by the model once for its stem ("2. Question: ...") and once for each part: the stem
        // line has no answer of its own (none, or the model's "[blank]") and is no part to mark, whatever the solve and the
        // comparison said about it (the model gives a stem an answer and a "can't tell" too).
        foreach (HomeworkSection section in sections)
            if (section.Items.Any(i => i.Part.Length > 0))
                section.Items.RemoveAll(i => i.Part.Length == 0 && (i.StudentAnswer.Length == 0 || i.StudentAnswer == "[blank]"));
        return sections;
    }

    /// <summary>
    /// The line of a section's verdict for the score: a mark for each section, as <see cref="HomeworkCheck.Summary"/> counts them.
    /// </summary>
    /// <param name="sections">The sections of every page</param>
    /// <returns>The marks, one a line, in the sections' order.</returns>
    public static string Marks(IEnumerable<HomeworkSection> sections) =>
        string.Join("\n", sections.Select(s => s.Verdict == HomeworkVerdict.Correct ? "✅" : s.Verdict == HomeworkVerdict.Wrong ? "❌" : "❓"));

    // The labeled lines of a list: the label, the top-level number, the part letter and the rest of the line.
    private static IEnumerable<(string Label, string Question, string Part, string Text)> Lines(string text)
    {
        string lastQuestion = null;
        foreach (string raw in (text ?? string.Empty).Split('\n'))
        {
            string line = raw.Replace("**", string.Empty).Trim().TrimStart('-', '*', '•', '#', ' ', '\t');
            if (line.Length == 0)
                continue;
            Match numbered = Numbered.Match(line);
            if (numbered.Success)
            {
                string question = numbered.Groups[1].Value, part = numbered.Groups[2].Value.ToLowerInvariant();
                lastQuestion = question;
                yield return (question + part, question, part, numbered.Groups[3].Value.Trim());
                continue;
            }
            Match partOnly = PartOnly.Match(line);
            if (partOnly.Success && lastQuestion != null)
            {
                string part = partOnly.Groups[1].Value.ToLowerInvariant();
                yield return (lastQuestion + part, lastQuestion, part, partOnly.Groups[2].Value.Trim());
            }
        }
    }
}
