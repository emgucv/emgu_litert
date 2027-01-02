// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace Emgu.LiteRT.LM.Agents;

// Task mode (TODO item 23): a request is first broken into a short numbered plan, shown as a checklist, then each step runs
// on its own, with the plan and the earlier steps' short results - not their tool output - so a small model's window isn't
// filled. Research mode is the same with research prompts: the question becomes sub-questions, each one is searched and a
// page read, its notes kept with the pages' addresses (numbered sources), and the answer is written from the notes, citing
// them, with the sources listed after it. No MAUI types: linked into the tests.
/// <summary>A request broken into a short numbered plan (task mode) or into research sub-questions (research mode), with each step's state and result.</summary>
public sealed class TaskPlan
{
    /// <summary>At most this many steps in a plan.</summary>
    public const int MaxSteps = 8;
    // Research: at most this many sub-questions, and at most this many tool calls (searches and page reads) in one.
    /// <summary>Research: at most this many sub-questions.</summary>
    public const int MaxResearchSteps = 6;
    /// <summary>Research: at most this many tool calls (searches and page reads) in one.</summary>
    public const int MaxResearchToolCalls = 6;
    // A Tavily search at "advanced" depth costs 2 credits, a page read about 0.4: two of each per sub-question, at most.
    /// <summary>The search credits one sub-question may spend: two searches and two page reads at most.</summary>
    public const int ResearchCreditsPerStep = 5;
    // What of a step's reply is kept for the later steps and the final answer (research notes keep more).
    /// <summary>How many characters of a step's reply are kept for the later steps and the final answer.</summary>
    public const int ResultLength = 700;
    /// <summary>How many characters of a research step's notes are kept.</summary>
    public const int ResearchNotesLength = 1200;

    /// <summary>Where a step is.</summary>
    public enum State
    {
        /// <summary>Not started.</summary>
        Pending,
        /// <summary>Running now.</summary>
        Running,
        /// <summary>Finished.</summary>
        Done,
        /// <summary>Skipped by the user.</summary>
        Skipped,
        /// <summary>Ended with an error.</summary>
        Failed
    }

    /// <summary>One step of the plan.</summary>
    public sealed class Step
    {
        /// <summary>What the step does.</summary>
        public string Text;
        /// <summary>Where the step is.</summary>
        public State State;
        /// <summary>The step's reply, cut to <see cref="ResultLength"/>; null before it ran.</summary>
        public string Result;
    }

    /// <summary>The steps, in order.</summary>
    public List<Step> Steps { get; } = new List<Step>();

    /// <summary>Research mode (the prompts, the notes' length, the sources).</summary>
    public bool Research { get; }

    /// <summary>The request came with attachments (pictures, a page...), given again with every step and the final answer.</summary>
    public bool WithAttachments { get; set; }

    /// <summary>Offered by the app for a request that looks like a task (<see cref="LooksLikeATask"/>), not asked for with the Plan chip: the card says so, and "Just answer" answers it as usual.</summary>
    public bool Proposed { get; set; }

    // A request that looks like a task with steps, to offer a plan for without the Plan chip: at least ProposeMinWords
    // words (at most ProposeMaxWords: longer is pasted text) and a list of two or more items, or two sequencing words
    // ("first find ..., then compare ..., and after that write ..."). Not "next" or "first" alone: "next week", "the first time".
    /// <summary>A request needs at least this many words to be offered a plan.</summary>
    public const int ProposeMinWords = 20;
    /// <summary>A request of more words than this is pasted text, not offered a plan.</summary>
    public const int ProposeMaxWords = 300;
    private static readonly Regex SequenceWord = new Regex(@"\b(then|after that|afterwards|finally|lastly|and also|once that'?s done)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether a request looks like a task with several steps (see <see cref="ProposeMinWords"/>).</summary>
    /// <param name="request">The user's message</param>
    /// <returns>True when the request has two or more list lines or sequence words and a number of words in range; false otherwise, and for an empty request.</returns>
    public static bool LooksLikeATask(string request)
    {
        if (string.IsNullOrWhiteSpace(request))
            return false;
        int words = Regex.Matches(request, @"\S+").Count;
        if (words < ProposeMinWords || words > ProposeMaxWords)
            return false;
        int items = request.Replace("\r", "").Split('\n').Count(l => ListLine.IsMatch(l));
        return items >= 2 || SequenceWord.Matches(request).Count >= 2;
    }

    /// <summary>The chat before the request (<see cref="EarlierChatText"/>), or null: given to every step and the final answer, since a request can refer to it ("plan the same trip but cheaper").</summary>
    public string EarlierChat { get; set; }

    // How much of the chat before a request the plan and its steps are given: the latest messages, each cut to
    // EarlierMessageLength characters, at most EarlierChatLength in all (about 400 tokens: a phone's 8k window holds the
    // step prompts, 1-1.5k tokens with the tool definitions, and this).
    /// <summary>How many of the latest messages the earlier chat holds.</summary>
    public const int EarlierMessages = 6;
    /// <summary>Each earlier message is cut to this many characters.</summary>
    public const int EarlierMessageLength = 400;
    /// <summary>The earlier chat is at most this many characters in all.</summary>
    public const int EarlierChatLength = 1600;

    /// <summary>
    /// The chat before the request, as "User: ..." and "Assistant: ..." lines, from the messages a request is sent with
    /// (an earlier summary, the earlier messages, then the request itself, which is left out): only their text - not tool
    /// calls, results or thinking - the latest <see cref="EarlierMessages"/>, each cut to <see cref="EarlierMessageLength"/>
    /// characters and at most <see cref="EarlierChatLength"/> in all. Null when there is nothing before the request.
    /// </summary>
    /// <param name="messages">The messages, the request last</param>
    /// <returns>The lines, oldest first; null when there is nothing before the request.</returns>
    public static string EarlierChatText(IEnumerable<ChatMessage> messages)
    {
        List<ChatMessage> all = (messages ?? Enumerable.Empty<ChatMessage>()).ToList();
        if (all.Count > 0 && all[all.Count - 1].Role == ChatRole.User)
            all.RemoveAt(all.Count - 1);
        var lines = new List<string>();
        int length = 0;
        for (int i = all.Count - 1; i >= 0 && lines.Count < EarlierMessages; i--)
        {
            ChatMessage message = all[i];
            if (message.Role != ChatRole.User && message.Role != ChatRole.Assistant)
                continue;
            string text = string.Concat(message.Contents.OfType<TextContent>().Select(t => t.Text));
            text = Regex.Replace(Regex.Replace(text, @"<think>.*?(</think>|$)", " ", RegexOptions.Singleline), @"\s+", " ").Trim();
            if (text.Length == 0 || text == "…")
                continue;
            if (text.Length > EarlierMessageLength)
                text = text.Substring(0, EarlierMessageLength - 1).TrimEnd() + "…";
            string line = (message.Role == ChatRole.User ? "User: " : "Assistant: ") + text;
            if (lines.Count > 0 && length + line.Length > EarlierChatLength)
                break;
            lines.Insert(0, line);
            length += line.Length;
        }
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    // The earlier chat in a prompt: before the request, with what to make of it.
    private static string EarlierChatSection(string earlierChat, string what) =>
        string.IsNullOrEmpty(earlierChat) ? string.Empty
            : "The chat before the " + what + " (the " + what + " may refer to it - \"the same trip\", \"that list\"):\n" + earlierChat + "\n\n";

    /// <summary>A page the research drew on.</summary>
    public sealed class Source
    {
        /// <summary>The page's title.</summary>
        public string Title;
        /// <summary>The page's address.</summary>
        public string Url;
    }

    /// <summary>The pages the research drew on, numbered from 1 in the order first used.</summary>
    public List<Source> Sources { get; } = new List<Source>();
    private readonly Dictionary<Step, List<int>> _stepSources = new Dictionary<Step, List<int>>();

    /// <summary>A plan of the given steps, all pending.</summary>
    /// <param name="steps">The steps' text</param>
    /// <param name="research">Whether this is research mode</param>
    public TaskPlan(IEnumerable<string> steps, bool research = false)
    {
        Research = research;
        foreach (string text in steps)
            Steps.Add(new Step { Text = text });
    }

    /// <summary>Record pages a step drew on; each address gets a number (the same one if an earlier step used it).</summary>
    /// <param name="step">The step that drew on the pages</param>
    /// <param name="pages">The pages' titles and addresses; one without an address is left out</param>
    public void AddSources(Step step, IEnumerable<(string Title, string Url)> pages)
    {
        if (!_stepSources.TryGetValue(step, out List<int> numbers))
            _stepSources[step] = numbers = new List<int>();
        foreach (var page in pages)
        {
            if (string.IsNullOrWhiteSpace(page.Url))
                continue;
            int index = Sources.FindIndex(s => string.Equals(s.Url, page.Url, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                Sources.Add(new Source { Title = string.IsNullOrWhiteSpace(page.Title) ? HostOf(page.Url) : page.Title.Trim(), Url = page.Url });
                index = Sources.Count - 1;
            }
            else if (!string.IsNullOrWhiteSpace(page.Title) && Sources[index].Title == HostOf(page.Url))
                Sources[index].Title = page.Title.Trim();
            if (!numbers.Contains(index + 1))
                numbers.Add(index + 1);
        }
    }

    /// <summary>The numbers (from 1) of the sources a step drew on.</summary>
    /// <param name="step">The step</param>
    /// <returns>The numbers; empty for a step with no sources recorded.</returns>
    public IReadOnlyList<int> SourcesOf(Step step) => _stepSources.TryGetValue(step, out List<int> numbers) ? numbers : new List<int>();

    private static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ? uri.Host.Replace("www.", string.Empty) : url;

    private static readonly Regex SearchResultPage = new Regex(@"^Page: (?<title>.*) \((?<url>https?://[^\s)]+)\)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    /// <summary>
    /// The source a tool that isn't a web page answered from, for the sources list: Twelve Data for the stock tools,
    /// Open-Meteo for the weather, Frankfurter for exchange rates; null for others.
    /// </summary>
    /// <param name="tool">The tool's name, e.g. "get_weather"</param>
    /// <returns>The source's title and address, or null for a tool that has none.</returns>
    public static (string Title, string Url)? ToolSource(string tool)
    {
        switch (tool)
        {
            case "get_stock_quote":
            case "get_stock_history":
                return ("Twelve Data (stock prices)", "https://twelvedata.com");
            case "get_weather":
                return ("Open-Meteo (weather)", "https://open-meteo.com");
            case "convert_currency":
                return ("Frankfurter (exchange rates)", "https://www.frankfurter.app");
            default:
                return null;
        }
    }

    /// <summary>The pages a search_web result lists ("Page: title (address)" lines), in its order.</summary>
    /// <param name="result">The text search_web returned; null counts as empty</param>
    /// <returns>Each page's title and address; empty when the result lists none.</returns>
    public static List<(string Title, string Url)> SearchResultPages(string result) =>
        SearchResultPage.Matches(result ?? string.Empty).Cast<Match>().Select(m => (m.Groups["title"].Value, m.Groups["url"].Value)).ToList();

    /// <summary>The names of the tools the research's requests have (set from the message's options), for the prompts' hints.</summary>
    public IReadOnlyCollection<string> ToolNames { get; set; } = new string[0];

    private bool Has(string tool) => ToolNames.Contains(tool);

    /// <summary>What the model is asked to break a question into sub-questions to research.</summary>
    /// <param name="question">The user's question</param>
    /// <param name="toolNames">The tools the research will have, or null</param>
    /// <param name="earlierChat">The chat before the question (<see cref="EarlierChatText"/>), or null</param>
    /// <returns>The prompt's text.</returns>
    public static string ResearchPlanPrompt(string question, IEnumerable<string> toolNames = null, string earlierChat = null)
    {
        var tools = new HashSet<string>(toolNames ?? Enumerable.Empty<string>());
        string direct = tools.Contains("get_stock_quote")
            ? " Stock prices - today's or a past day's - come straight from a stock tool: one sub-question per stock is enough for them."
            : string.Empty;
        return "You plan web research. Break the question below into the facts to find - each sub-question asks for the fact " +
            "itself (\"What was Intel's closing price yesterday?\"), never how or where to find it - from 1 to " + MaxResearchSteps +
            ": 1 or 2 for a simple question (one price, one date, one fact), about 4 for a comparison (each item's " +
            "specifications, then price and availability, then what reviews say)." + direct + " Write them in the language of " +
            "the question. " + (string.IsNullOrEmpty(earlierChat) ? string.Empty
                : "Name in each sub-question what it is about, so it makes sense without the chat. ") +
            "Reply with only the numbered list, one line per sub-question, nothing else.\n\n" +
            EarlierChatSection(earlierChat, "question") + "Question: " + question;
    }

    private static readonly Regex ListLine = new Regex(@"^\s*(?:\d{1,2}\s*[.)]|[-*•])\s+(?<text>\S.*)$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The steps of a plan the model wrote: its numbered (or bulleted) lines, without Markdown emphasis; other lines - an
    /// introduction, "Here is the plan:" - are left out, and a line that continues the one before it joins it. At most
    /// <see cref="MaxSteps"/>, each at most 200 characters. Empty if the text has no list.
    /// </summary>
    /// <param name="text">The model's reply to parse</param>
    /// <returns>The steps found, in order; empty when the reply has no list.</returns>
    public static List<string> Parse(string text) => Parse(text, MaxSteps);

    /// <summary>The steps of a plan, at most <paramref name="max"/> (see <see cref="Parse(string)"/>).</summary>
    /// <param name="text">The model's reply to parse</param>
    /// <param name="max">The most steps to return</param>
    /// <returns>The steps found, in order; empty when the reply has no list.</returns>
    public static List<string> Parse(string text, int max)
    {
        var steps = new List<string>();
        foreach (string raw in (text ?? string.Empty).Replace("\r", "").Split('\n'))
        {
            Match match = ListLine.Match(raw);
            if (match.Success)
            {
                string step = Clean(match.Groups["text"].Value);
                if (step.Length > 0)
                    steps.Add(step);
            }
            else if (steps.Count > 0 && raw.Length > 0 && char.IsWhiteSpace(raw[0]) && raw.Trim().Length > 0)
                steps[steps.Count - 1] = Clean(steps[steps.Count - 1] + " " + raw.Trim()); // an indented continuation line
        }
        return steps.Select(s => s.Length > 200 ? s.Substring(0, 199).TrimEnd() + "…" : s).Take(max).ToList();
    }

    private static string Clean(string step) =>
        Regex.Replace(Regex.Replace(step, @"\*\*|__|`", string.Empty), @"\s+", " ").Trim().TrimEnd(':');

    /// <summary>The steps as the lines of the editor: one per line.</summary>
    /// <param name="steps">The steps, in order</param>
    /// <returns>The steps joined by line breaks.</returns>
    public static string ToLines(IEnumerable<string> steps) => string.Join("\n", steps);

    /// <summary>The steps of an edited list - one per line, numbers and bullets allowed.</summary>
    /// <param name="lines">The edited text; null counts as empty</param>
    /// <returns>The steps, in order, without empty lines; at most <see cref="MaxSteps"/>.</returns>
    public static List<string> FromLines(string lines) =>
        (lines ?? string.Empty).Replace("\r", "").Split('\n')
            .Select(l => Clean(Regex.Replace(l, @"^\s*(?:\d{1,2}\s*[.)]|[-*•])\s*", string.Empty)))
            .Where(l => l.Length > 0).Take(MaxSteps).ToList();

    /// <summary>
    /// What the model is asked to write the plan: the tools it will have, then the request. Each step does something
    /// different, as few as the request needs: asked for 3 to 7 with "research and checks first", Gemma 4 E2B searched for
    /// the same prices twice and added a step to "calculate the savings" (2026-11-05). With attachments (sent with
    /// this prompt), a page of numbered questions becomes a step per question: a step's result is short, so steps by
    /// process ("read the page", "calculate") lost questions - a 12B model planning a five-question worksheet that way
    /// answered three.
    /// </summary>
    /// <param name="request">The request</param>
    /// <param name="tools">The tools the steps will have, in words</param>
    /// <param name="attachments">Whether the request came with attachments (sent with the prompt)</param>
    /// <param name="earlierChat">The chat before the request (<see cref="EarlierChatText"/>), or null: a step names what it
    /// is about, so "the same trip" becomes the trip</param>
    /// <returns>The prompt's text.</returns>
    public static string PlanPrompt(string request, string tools, bool attachments = false, string earlierChat = null) =>
        "You plan tasks for an assistant. Break the request below into 2 to 7 short steps - as few as it needs - each one " +
        "concrete action the assistant can do with its tools (" + tools + ") or by writing, whose result the next steps or the " +
        "answer need. Use a tool only where the request needs it. Every step does something different: never search for the " +
        "same thing twice, and no step only to review, check or summarize the others, or to calculate when nothing needs " +
        "calculating. A question with one answer takes 2 steps (look it up, then answer). Put research first, and last the step " +
        "that produces what the user asked for (the document, the list, the recommendation). " +
        (attachments
            ? "The request comes with the attachments above, and every step will see them. If they hold several numbered " +
              "questions or exercises, make each step one of them, in their order (\"Solve question 10\"), up to " + MaxSteps +
              " steps, and nothing else. "
            : string.Empty) +
        (string.IsNullOrEmpty(earlierChat) ? string.Empty
            : "Name in each step what it is about (the trip, the dates, the budget...), so it makes sense without the chat. ") +
        "Write the steps in the language of the request. Reply with only the numbered list, one line per " +
        "step, nothing else.\n\n" + EarlierChatSection(earlierChat, "request") + "Request: " + request;

    /// <summary>The message for the step at this index (0-based): the task, the plan, the results so far and the step.</summary>
    /// <param name="request">The user's request</param>
    /// <param name="index">The step's index, from 0</param>
    /// <returns>The prompt's text.</returns>
    public string StepPrompt(string request, int index)
    {
        if (Research)
            return ResearchStepPrompt(request, index);
        var text = new StringBuilder();
        text.AppendLine("You are carrying out a task one step at a time.");
        text.Append(EarlierChatSection(EarlierChat, "task"));
        text.AppendLine("Task: " + request);
        text.AppendLine("Plan:");
        for (int i = 0; i < Steps.Count; i++)
            text.AppendLine((i + 1) + ". " + Steps[i].Text + (Steps[i].State == State.Skipped ? " (skipped)" : string.Empty));
        List<Step> before = Steps.Take(index).Where(s => s.State == State.Done && !string.IsNullOrWhiteSpace(s.Result)).ToList();
        if (before.Count > 0)
        {
            text.AppendLine("Results of the earlier steps:");
            for (int i = 0; i < index; i++)
                if (Steps[i].State == State.Done && !string.IsNullOrWhiteSpace(Steps[i].Result))
                    text.AppendLine("Step " + (i + 1) + ": " + Steps[i].Result);
        }
        if (WithAttachments)
            text.AppendLine("The user's attachments are above: look at them for what this step needs.");
        text.AppendLine("Now do step " + (index + 1) + ": " + Steps[index].Text);
        text.Append("Use your tools when they help. Then reply with only the result of this step - the facts, numbers or names " +
            "the next steps need - in at most 5 short sentences, in the language of the task. If the step is to create a " +
            "document, create it with the tool and say what it contains.");
        return text.ToString();
    }

    // A sub-question's message: the question, the sub-questions, the notes so far (short), and how to research this one.
    private string ResearchStepPrompt(string question, int index)
    {
        var text = new StringBuilder();
        text.AppendLine("You are researching a question on the web, one part at a time.");
        text.Append(EarlierChatSection(EarlierChat, "question"));
        text.AppendLine("Question: " + question);
        text.AppendLine("Parts:");
        for (int i = 0; i < Steps.Count; i++)
            text.AppendLine((i + 1) + ". " + Steps[i].Text + (Steps[i].State == State.Skipped ? " (skipped)" : string.Empty));
        text.AppendLine("Now research part " + (index + 1) + ": " + Steps[index].Text);
        // Gemma 4 E2B on the Fold, asked to compare Intel's and AMD's closes, fetched AMD's prices in Intel's part too, and
        // again in AMD's own: a second chart and a second request.
        if (Steps.Count(s => s.State != State.Skipped) > 1)
            text.AppendLine("Research only this part: the other parts are researched separately, so don't look them up now.");
        // Tools that answer some parts directly, better than a web page.
        if (Has("get_stock_quote"))
            text.AppendLine("For a stock's price use get_stock_quote (today) or get_stock_history (a past day or period: for " +
                "yesterday's close, period \"1 week\" and take that day's close) instead of searching the web.");
        if (Has("get_weather"))
            text.AppendLine("For the weather use get_weather instead of searching the web.");
        if (Has("convert_currency"))
            text.AppendLine("For exchange rates use convert_currency instead of searching the web.");
        text.Append("Otherwise search the web with search_web (add \"specs\", \"review\" or \"price\" where it fits), then read " +
            "the most relevant page with read_web_page, saying in lookFor what you need. Use at most 2 searches and 2 page reads. " +
            "Then reply with only your notes for this part: the facts, numbers, dates and names you found, in at most 8 short " +
            "sentences, in the language of the question. Write \"not found\" for what the tools don't give; never guess.");
        return text.ToString();
    }

    /// <summary>The message that writes the final answer from the results.</summary>
    /// <param name="request">The user's request</param>
    /// <returns>The prompt's text.</returns>
    public string FinalPrompt(string request)
    {
        if (Research)
            return ResearchFinalPrompt(request);
        var text = new StringBuilder();
        text.Append(EarlierChatSection(EarlierChat, "request"));
        text.AppendLine("The user asked: " + request);
        text.AppendLine("These steps were carried out, with their results:");
        for (int i = 0; i < Steps.Count; i++)
        {
            Step step = Steps[i];
            string result = step.State == State.Done ? (string.IsNullOrWhiteSpace(step.Result) ? "(done)" : step.Result)
                : step.State == State.Skipped ? "(skipped by the user)" : "(failed: " + (step.Result ?? "no result") + ")";
            text.AppendLine((i + 1) + ". " + step.Text + " - " + result);
        }
        text.Append("Now write the final answer for the user: complete and well organised, in the language of the request. " +
            (WithAttachments ? "Use only these results and the user's attachments above" : "Use only these results") +
            ", and say so where a step was skipped or failed. Don't call tools unless something essential is missing.");
        return text.ToString();
    }

    // The answer from the notes: each part's notes with its sources' numbers; cite [n]; the list itself is added after it.
    private string ResearchFinalPrompt(string question)
    {
        var text = new StringBuilder();
        text.Append(EarlierChatSection(EarlierChat, "question"));
        text.AppendLine("The user asked: " + question);
        text.AppendLine("Notes from web research, part by part, with the numbers of the pages they came from:");
        for (int i = 0; i < Steps.Count; i++)
        {
            Step step = Steps[i];
            IReadOnlyList<int> sources = SourcesOf(step);
            string from = sources.Count > 0 ? " [sources " + string.Join(", ", sources) + "]" : string.Empty;
            string notes = step.State == State.Done ? (string.IsNullOrWhiteSpace(step.Result) ? "(nothing found)" : step.Result)
                : step.State == State.Skipped ? "(skipped by the user)" : "(failed: " + (step.Result ?? "no result") + ")";
            text.AppendLine((i + 1) + ". " + step.Text + from + ": " + notes);
        }
        text.Append("Now write the answer for the user, in the language of the question: a two-sentence summary first, then the " +
            "details - as a Markdown table when comparing things. Use only these notes. After a fact, cite its page as [n], using " +
            "only the numbers above. Write \"not found\" where the notes have nothing, and don't add facts they don't give. " +
            "Don't list the sources at the end - they are added after your answer. Don't call tools.");
        return text.ToString();
    }

    /// <summary>The sources, as a Markdown list to put after the answer (a blank line, "**Sources**", then "1. [title](address)"); empty without sources.</summary>
    /// <returns>The Markdown, or an empty string without sources.</returns>
    public string SourcesMarkdown()
    {
        if (Sources.Count == 0)
            return string.Empty;
        var text = new StringBuilder("\n\n**Sources**\n");
        for (int i = 0; i < Sources.Count; i++)
            text.Append(i + 1).Append(". [").Append(Sources[i].Title.Replace("[", "(").Replace("]", ")")).Append("](").Append(Sources[i].Url).Append(")\n");
        return text.ToString().TrimEnd();
    }

    private static readonly Regex SourcesHeading = new Regex(@"^\s*(#{1,6}\s*)?(\*\*|__)?\s*(sources|references)\s*:?\s*(\*\*|__)?\s*:?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether a line of the report starts a sources section the model wrote itself ("Sources:", "**References**", "## Sources")
    /// although it was told not to: the real list (<see cref="SourcesMarkdown"/>) follows the answer, so it and the rest are
    /// dropped - Gemma 4 E2B wrote "Sources:" and bare "[1]" lines above it.
    /// </summary>
    /// <param name="line">A line of the report</param>
    /// <returns>True for such a heading; false otherwise, and for null.</returns>
    public static bool IsSourcesHeading(string line) => line != null && SourcesHeading.IsMatch(line);

    private static readonly Regex CitationsLine = new Regex(@"^\s*(\*\*|__)?\s*(sources|references)\s*:?\s*(\*\*|__)?\s*:?\s*(\[\d+\]\s*,?\s*(and\s+)?)+\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether a line of the report only lists the sources by number ("Sources: [1], [2]"), which the model adds though told
    /// not to: dropped, the report going on after it (the numbered list follows from <see cref="SourcesMarkdown"/>).
    /// </summary>
    /// <param name="line">A line of the report</param>
    /// <returns>True for such a line; false otherwise, and for null.</returns>
    public static bool IsCitationsLine(string line) => line != null && CitationsLine.IsMatch(line);

    /// <summary>A step's reply kept short for the later steps (research notes longer).</summary>
    /// <param name="reply">The step's reply; null counts as empty</param>
    /// <returns>The reply on one line, cut with an ellipsis when it is longer than this plan's results may be.</returns>
    public string ShortResultFor(string reply) => Shorten(reply, Research ? ResearchNotesLength : ResultLength);

    /// <summary>A step's reply kept short for the later steps.</summary>
    /// <param name="reply">The step's reply; null counts as empty</param>
    /// <returns>The reply on one line, cut with an ellipsis when it is longer than <see cref="ResultLength"/> characters.</returns>
    public static string ShortResult(string reply) => Shorten(reply, ResultLength);

    private static string Shorten(string reply, int length)
    {
        string text = Regex.Replace(reply ?? string.Empty, @"\s+", " ").Trim();
        return text.Length <= length ? text : text.Substring(0, length - 1).TrimEnd() + "…";
    }

    /// <summary>What the user is told when they stop the task: how far it got, without calling the model again.</summary>
    /// <returns>The text: the steps that were finished with their results (and for research the sources), or that none was.</returns>
    public string StoppedSummary()
    {
        var text = new StringBuilder(Research ? "I stopped the research here. " : "I stopped the task here. ");
        List<Step> done = Steps.Where(s => s.State == State.Done).ToList();
        if (done.Count == 0)
            return text.Append("No step was finished.").ToString();
        text.AppendLine("What was done so far:").AppendLine();
        foreach (Step step in done)
            text.AppendLine("- " + step.Text + (string.IsNullOrWhiteSpace(step.Result) ? string.Empty : ": " + step.Result));
        return text.ToString().TrimEnd() + (Research ? SourcesMarkdown() : string.Empty);
    }
}
