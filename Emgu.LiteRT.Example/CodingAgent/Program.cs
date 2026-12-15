//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Emgu.LiteRT.LM;
using Emgu.LiteRT.LM.Agents.Code;
using Emgu.LiteRT.LM.Extensions.AI;
using Emgu.LiteRT.LM.Models;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using AIChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace CodingAgent
{
    /// <summary>
    /// A coding agent in the console, on a model that runs on this machine: Gemma 4 through LiteRT-LM, driven by Microsoft Agent
    /// Framework's harness (the loop, tool approval and context compaction) with this repo's code tools (Emgu.LiteRT.LM.Agents.Code:
    /// read, search, edit, write, run a command - all confined to one workspace folder). It asks before it changes a file or runs
    /// a command. See README.md.
    /// </summary>
    internal static class Program
    {
        private const string Usage =
            "CodingAgent: a coding agent on a model that runs on this machine.\n\n" +
            "  CodingAgent [--workspace <folder>] [--model 12b|e4b|e2b] [--backend npu|gpu|cpu]\n" +
            "              [--task \"<what to do>\"] [--check \"<command>\"] [--yes] [--max-steps <n>] [--context <tokens>]\n" +
            "              [--verbose]\n\n" +
            "  --workspace  the folder the agent works in (default: the current folder); it cannot read or change anything outside it\n" +
            "  --model      Gemma 4 12B (strongest), E4B (about three times faster) or E2B (smallest); the default is E4B on the\n" +
            "               NPU, 12B on the GPU or CPU\n" +
            "  --backend    npu (NVIDIA's TensorRT-RTX on Windows or Linux with an RTX GPU; the default where it is available), gpu (the\n" +
            "               default elsewhere) or cpu\n" +
            "  --task       do one task and exit (exit code 0 when done and the check passed); without it, type tasks at a prompt\n" +
            "  --check      a command (for example \"dotnet build\") run after each task; if it fails, the agent gets its output and tries again\n" +
            "  --yes        do not ask before changing files or running commands (use only in a folder you can restore)\n" +
            "  --max-steps  the most tool rounds in one task (default 20)\n" +
            "  --context    the context window in tokens, 4096 to 32000 (default 32000 on the NPU, 8192 on the GPU or CPU)\n" +
            "  --verbose    show the native model logs on the error stream\n";

        private sealed class Settings
        {
            // Null until chosen: ChooseDefaults picks them from what this machine has.
            public string Model;
            public string Backend;
            public string Workspace;
            public string Task;
            public string Check;
            public bool Yes;
            public int MaxSteps = 20;
            // The context window in tokens (LanguageModel.MaxNumTokens); 0 until ChooseDefaults picks it.
            public int Context;
            public bool Verbose;
            public bool Help;
        }

        // The run being worked on, so that Ctrl+C can stop it (a second Ctrl+C, or one at the prompt, ends the program).
        private static CancellationTokenSource _run;
        private static readonly object RunGate = new object();

        private static async Task<int> Main(string[] args)
        {
            Settings settings;
            try
            {
                settings = Parse(args);
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine(ex.Message);
                Console.Error.WriteLine();
                Console.Error.WriteLine(Usage);
                return 2;
            }
            if (settings.Help)
            {
                Console.WriteLine(Usage);
                return 0;
            }

            WorkspaceSandbox sandbox;
            try
            {
                sandbox = new WorkspaceSandbox(settings.Workspace ?? Directory.GetCurrentDirectory());
            }
            catch (DirectoryNotFoundException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }

            LiteRtLmInvoke.SetMinLogLevel(settings.Verbose ? LogSeverity.Info : LogSeverity.Error);
            if (!ChooseDefaults(settings))
                return 2;
            Console.CancelKeyPress += (s, e) =>
            {
                lock (RunGate)
                {
                    if (_run != null && !_run.IsCancellationRequested)
                    {
                        e.Cancel = true;
                        _run.Cancel();
                        Console.WriteLine("\n(stopping; press Ctrl+C again to exit)");
                    }
                }
            };

            using (LanguageModel model = CreateModel(settings.Model))
            {
                model.MaxNumTokens = settings.Context;
                await LoadModelAsync(model, settings).ConfigureAwait(false);
                using (IChatClient client = model.AsIChatClient())
                {
                    var runner = new CommandRunner();
                    HarnessAgent agent = CreateAgent(client, sandbox, runner, settings);
                    AgentSession session = await agent.CreateSessionAsync().ConfigureAwait(false);

                    if (settings.Task != null)
                        return await DoTaskAsync(agent, session, sandbox, runner, settings, settings.Task).ConfigureAwait(false) ? 0 : 1;

                    Console.WriteLine("Workspace: " + sandbox.Root);
                    Console.WriteLine("Type a task and press Enter. /exit to quit, Ctrl+C to stop a task.");
                    while (true)
                    {
                        Console.Write("\n> ");
                        string line = Console.ReadLine();
                        if (line == null)
                            break;
                        line = line.Trim();
                        if (line.Length == 0)
                            continue;
                        if (line == "/exit" || line == "/quit")
                            break;
                        if (line == "/help")
                        {
                            Console.WriteLine(Usage);
                            continue;
                        }
                        await DoTaskAsync(agent, session, sandbox, runner, settings, line).ConfigureAwait(false);
                    }
                }
            }
            return 0;
        }

        // ---------- setup ----------

        private static Settings Parse(string[] args)
        {
            var settings = new Settings();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                string Value()
                {
                    if (i + 1 >= args.Length)
                        throw new ArgumentException(arg + " needs a value.");
                    return args[++i];
                }
                switch (arg)
                {
                    case "--workspace": settings.Workspace = Value(); break;
                    case "--model":
                        settings.Model = Value().ToLowerInvariant();
                        if (settings.Model != "12b" && settings.Model != "e4b" && settings.Model != "e2b")
                            throw new ArgumentException("--model is 12b, e4b or e2b.");
                        break;
                    case "--backend":
                        settings.Backend = Value().ToLowerInvariant();
                        if (settings.Backend != "npu" && settings.Backend != "gpu" && settings.Backend != "cpu")
                            throw new ArgumentException("--backend is npu, gpu or cpu.");
                        break;
                    case "--task": settings.Task = Value(); break;
                    case "--check": settings.Check = Value(); break;
                    case "--context":
                        if (!int.TryParse(Value(), out settings.Context) || settings.Context < 4096 || settings.Context > 32000)
                            throw new ArgumentException("--context is a number of tokens from 4096 to 32000.");
                        break;
                    case "--max-steps":
                        if (!int.TryParse(Value(), out settings.MaxSteps) || settings.MaxSteps < 1)
                            throw new ArgumentException("--max-steps needs a number of 1 or more.");
                        break;
                    case "--yes": case "-y": settings.Yes = true; break;
                    case "--verbose": settings.Verbose = true; break;
                    case "--help": case "-h": case "/?": settings.Help = true; break;
                    default: throw new ArgumentException("Unknown option " + arg + ".");
                }
            }
            return settings;
        }

        // The backend: the NPU (NVIDIA's TensorRT-RTX) where it runs, else the GPU; the model: E4B on the NPU (12B decodes at
        // only 7.5 tokens/s there on an 8 GB RTX 3070), 12B elsewhere. False, after saying why, when the NPU was asked for and
        // can't run.
        private static bool ChooseDefaults(Settings settings)
        {
            if (settings.Backend == null || settings.Backend == "npu")
            {
                NvidiaTensorRt.Installation npu = NvidiaTensorRt.Find();
                if (settings.Backend == "npu" && !npu.IsAvailable)
                {
                    Console.Error.WriteLine("The NPU can't run here: " + npu.Problem + ".");
                    return false;
                }
                if (settings.Backend == null)
                {
                    settings.Backend = npu.IsAvailable ? "npu" : "gpu";
                    if (!npu.IsAvailable && settings.Verbose)
                        Console.Error.WriteLine("Not on the NPU: " + npu.Problem + ".");
                }
            }
            if (settings.Model == null)
                settings.Model = settings.Backend == "npu" ? "e4b" : "12b";
            // The window: 32k on the NPU, where a task's own tool results - which the harness doesn't compact - can then fill
            // 25k tokens (an 8 GB RTX 3070: 0.6 GB more GPU memory than 8k, as fast once its engines are compiled; each window
            // size compiles its own the first time, minutes); 8k elsewhere, where larger ones weren't measured.
            if (settings.Context == 0)
                settings.Context = settings.Backend == "npu" ? 32000 : 8192;
            return true;
        }

        private static LanguageModel CreateModel(string name)
        {
            switch (name)
            {
                case "e2b": return new Gemma4E2B();
                case "e4b": return new Gemma4E4B();
                default: return new Gemma4_12B();
            }
        }

        private static async Task LoadModelAsync(LanguageModel model, Settings settings)
        {
            model.OnDownloadProgressChanged += (total, received, percent) =>
            {
                if (total.HasValue && total > 0)
                    Console.Write("\rDownloading the model: " + (percent ?? 0).ToString("F0") + "%   ");
            };
            model.LoadStageChanged += (s, stage) => Console.Error.WriteLine("Model: " + stage);
            Console.WriteLine("Loading " + model.GetType().Name + " (" + settings.Backend + ")...");
            // Benchmark info on: the chat client reads it after each reply (the decoded token count), and without it LiteRT-LM
            // prints an error line for every reply.
            await model.Init(backend: settings.Backend, configureSettings: engine => engine.EnableBenchmark()).ConfigureAwait(false);
            Console.WriteLine("Model ready.");
        }

        private static HarnessAgent CreateAgent(IChatClient client, WorkspaceSandbox sandbox, CommandRunner runner, Settings settings)
        {
            // The tools that change something ask first: the harness returns an approval request instead of running them.
            List<AITool> tools = CodeTools.Create(sandbox, runner)
                .Select(t => CodeTools.ChangingToolNames.Contains(t.Name) ? (AITool)new ApprovalRequiredAIFunction(t) : t)
                .ToList();

            var options = new HarnessAgentOptions
            {
                Name = "coding-agent",
                ChatOptions = new ChatOptions
                {
                    Instructions = CodeTools.Instructions + "\nThe project folder is called '" + Path.GetFileName(sandbox.Root) + "'.",
                    Tools = tools,
                    // Thinking costs a rebuild of the model's conversation here and the small models do fine without.
                    Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None },
                },
                // The model's window (--context): the harness compacts the tool results and the old turns to fit it.
                MaxContextWindowTokens = settings.Context,
                MaxOutputTokens = 2048,
                MaximumIterationsPerRequest = settings.MaxSteps,
                // What the spike found: the todo and mode providers add a user message after every tool result, which makes the
                // chat client rebuild its conversation every other round (about 45 s with the 12B). The harness' own file tools
                // are left out (no FileAccessStore): CodeTools replace them, with an exact-match edit and line-range reads.
                DisableTodoProvider = true,
                DisableAgentModeProvider = true,
                DisableFileMemory = true,
                DisableWebSearch = true,
                DisableAgentSkillsProvider = true,
                DisableOpenTelemetry = true,
            };
            return client.AsHarnessAgent(options);
        }

        // ---------- a task ----------

        // One task, then the check command (if there is one) with up to two more rounds for what it finds. True when it all went through.
        private static async Task<bool> DoTaskAsync(HarnessAgent agent, AgentSession session, WorkspaceSandbox sandbox, CommandRunner runner, Settings settings, string task)
        {
            using (var cts = new CancellationTokenSource())
            {
                lock (RunGate)
                    _run = cts;
                try
                {
                    await RunTurnAsync(agent, session, task, settings, cts.Token).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(settings.Check))
                        return true;
                    for (int attempt = 1; ; attempt++)
                    {
                        Console.WriteLine("\n[check] " + settings.Check);
                        CommandResult result = runner.Run(settings.Check, sandbox.Root, 300, cts.Token);
                        if (result.ExitCode == 0 && !result.TimedOut && result.StartError == null)
                        {
                            Console.WriteLine("[check] passed");
                            return true;
                        }
                        Console.WriteLine("[check] failed:\n" + Indent(result.ToString(), 12));
                        if (attempt > 2)
                            return false;
                        await RunTurnAsync(agent, session,
                            "I ran `" + settings.Check + "` and it failed:\n" + result + "\nFix the cause with your tools. Change only what is needed, then stop.",
                            settings, cts.Token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("\n(stopped)");
                    return false;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("\nThe task failed: " + ex.Message);
                    return false;
                }
                finally
                {
                    lock (RunGate)
                        _run = null;
                }
            }
        }

        // One request to the agent, with the approval questions it raises answered in turn until it has nothing more to ask.
        private static async Task RunTurnAsync(HarnessAgent agent, AgentSession session, string text, Settings settings, CancellationToken cancellationToken)
        {
            AIChatMessage input = new AIChatMessage(ChatRole.User, text);
            while (true)
            {
                var approvals = new List<ToolApprovalRequestContent>();
                bool wroteText = false;
                await foreach (AgentResponseUpdate update in agent.RunStreamingAsync(input, session, null, cancellationToken).ConfigureAwait(false))
                {
                    foreach (AIContent content in update.Contents)
                    {
                        switch (content)
                        {
                            case TextContent t when !string.IsNullOrEmpty(t.Text):
                                Console.Write(t.Text);
                                wroteText = true;
                                break;
                            case FunctionCallContent call:
                                if (wroteText) { Console.WriteLine(); wroteText = false; }
                                Console.WriteLine("  * " + call.Name + "(" + Brief(call) + ")");
                                break;
                            case FunctionResultContent result:
                                Console.ForegroundColor = ConsoleColor.DarkGray;
                                Console.WriteLine("      " + FirstLine(result.Result?.ToString(), 110));
                                Console.ResetColor();
                                break;
                            case ToolApprovalRequestContent request:
                                approvals.Add(request);
                                break;
                        }
                    }
                }
                if (wroteText)
                    Console.WriteLine();
                if (approvals.Count == 0)
                    return;

                var answers = new List<AIContent>();
                foreach (ToolApprovalRequestContent request in approvals)
                    answers.Add(Ask(request, settings));
                input = new AIChatMessage(ChatRole.User, answers);
            }
        }

        // ---------- approvals ----------

        // Show what a tool is about to do and ask: yes, no, or yes and don't ask again for this tool.
        private static AIContent Ask(ToolApprovalRequestContent request, Settings settings)
        {
            var call = request.ToolCall as FunctionCallContent;
            string name = call?.Name ?? "a tool";
            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("  The agent wants to run " + name + ":");
            Console.ResetColor();
            Describe(call);
            if (settings.Yes)
            {
                Console.WriteLine("  (approved: --yes)");
                return request.CreateResponse(true);
            }
            while (true)
            {
                Console.Write("  Allow? [y]es / [n]o / [a]lways for " + name + ": ");
                string answer = Console.ReadLine();
                if (answer == null)
                    return request.CreateResponse(false, "No one was there to approve it.");
                switch (answer.Trim().ToLowerInvariant())
                {
                    case "y": case "yes": return request.CreateResponse(true);
                    case "a": case "always": return request.CreateAlwaysApproveToolResponse();
                    case "n": case "no": return request.CreateResponse(false, "The user declined this action.");
                }
            }
        }

        // What an edit, a write or a command would do, in a few lines.
        private static void Describe(FunctionCallContent call)
        {
            if (call == null)
                return;
            string Arg(string key) => call.Arguments != null && call.Arguments.TryGetValue(key, out object v) ? v?.ToString() ?? string.Empty : string.Empty;
            switch (call.Name)
            {
                case "edit_file":
                    Console.WriteLine("    file: " + Arg("path") + (Arg("replace_all").Equals("true", StringComparison.OrdinalIgnoreCase) ? "  (every occurrence)" : string.Empty));
                    foreach (string line in Lines(Arg("old_text"), 8))
                    {
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.WriteLine("    - " + line);
                    }
                    foreach (string line in Lines(Arg("new_text"), 8))
                    {
                        Console.ForegroundColor = ConsoleColor.Green;
                        Console.WriteLine("    + " + line);
                    }
                    Console.ResetColor();
                    break;
                case "write_file":
                    string content = Arg("content");
                    Console.WriteLine("    file: " + Arg("path") + "  (" + content.Length + " characters)");
                    foreach (string line in Lines(content, 6))
                        Console.WriteLine("    | " + line);
                    break;
                case "run_command":
                    Console.WriteLine("    $ " + Arg("command"));
                    break;
                default:
                    Console.WriteLine("    " + Brief(call));
                    break;
            }
        }

        // ---------- small helpers ----------

        private static IEnumerable<string> Lines(string text, int max)
        {
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            foreach (string line in lines.Take(max))
                yield return line.Length > 150 ? line.Substring(0, 150) + "..." : line;
            if (lines.Length > max)
                yield return "... (" + (lines.Length - max) + " more lines)";
        }

        private static string Brief(FunctionCallContent call)
        {
            if (call.Arguments == null)
                return string.Empty;
            return string.Join(", ", call.Arguments.Select(a => a.Key + "=" + FirstLine(a.Value?.ToString(), 50)));
        }

        private static string FirstLine(string text, int length)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            int end = text.IndexOfAny(new[] { '\r', '\n' });
            string line = end < 0 ? text : text.Substring(0, end) + " ...";
            return line.Length > length ? line.Substring(0, length) + "..." : line;
        }

        private static string Indent(string text, int spaces) =>
            string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Select(l => new string(' ', spaces) + l));
    }
}
