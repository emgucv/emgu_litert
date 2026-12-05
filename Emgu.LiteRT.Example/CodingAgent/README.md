# CodingAgent

A coding agent in the console, on a model that runs on this machine. You give it a task ("fix the spelling mistake in README.md",
"change `Calc.Add` to take three numbers and update its callers"); it looks at the project, reads files, changes them, runs the build
and tells you what it did. The model is Gemma 4 (12B by default, E4B or E2B with `--model`) through LiteRT-LM; nothing leaves the machine.

It is a console sibling of the [MAUI demo](../Maui/README.md): the same models and the same `Emgu.LiteRT.LM.Extensions.AI` chat
client, with Microsoft Agent Framework's harness as the agent loop and this repo's code tools
([`Emgu.LiteRT.LM.Agents/Code/`](../../Emgu.LiteRT.LM.Agents/Code)) as what the agent can do.

## Build and run

The native libraries first (`docs/native-builds.md`), then the usual CMake step so the project's `Directory.Build.props` exists
(`cmake .` in `build/`, or the platform's `build_emgu_litert`), then:

```bash
dotnet build Emgu.LiteRT.Example/CodingAgent/CodingAgent.csproj
dotnet run --project Emgu.LiteRT.Example/CodingAgent --no-build -- --workspace ~/projects/demo --task "Fix the typo in README.md" 2>/dev/null
```

The first run downloads the model (6.9 GB for the 12B, 3.7 GB for the E4B) into the LiteRT-LM folder of the user's data folder.
LiteRT-LM prints its own log lines on the error stream; `2>/dev/null` hides them (and `--verbose` shows more of them).

Without `--task` it is interactive: type a task at the `>` prompt, `/exit` to quit, `/help` for the options; Ctrl+C stops the task
in progress (twice, or at the prompt, ends the program). The agent remembers the earlier tasks of the session.

| Option | |
|---|---|
| `--workspace <folder>` | the folder the agent works in (default: the current folder) |
| `--model 12b\|e4b\|e2b` | Gemma 4 12B (default, the strongest), E4B (about two to three times faster) or E2B (the smallest) |
| `--backend gpu\|cpu` | the GPU (default) or the CPU |
| `--task "<text>"` | do one task and exit: exit code 0 when it finished (and the check passed), 1 when not |
| `--check "<command>"` | run after each task, for example `dotnet build`; if it fails, the agent is given the output and tries again (twice at most) |
| `--yes` | do not ask before changing files or running commands |
| `--max-steps <n>` | the most tool rounds in one task (default 20) |

## What the agent can do

Six tools, all in [`CodeTools`](../../Emgu.LiteRT.LM.Agents/Code/CodeTools.cs), written for a small model (short answers that say what
to do next):

| Tool | |
|---|---|
| `read_file` | a file's lines with numbers, by line range (about 200 lines at a time) |
| `list_directory` | the files and folders in a folder |
| `search_files` | the lines of the project's files that contain some text, with file and line (skips `.git`, `bin`, `obj`, `node_modules`) |
| `edit_file` | replaces exact text with new text: it must match once (or `replace_all`), says which lines it found when it occurs several times, and names the closest lines when nothing matches. Keeps the file's line endings and byte-order mark and adds none. If the model copies `read_file`'s `6 |` line numbers into `old_text`, they are left out and it says so |
| `write_file` | creates a file, or replaces one completely |
| `run_command` | runs a command in the workspace (60 s by default, the end of the output is kept); the way it builds and tests |

## Asking first

The tools that change something - `edit_file`, `write_file`, `run_command` - ask before they run, showing what they would do (the lines
removed and added, the file, or the command):

```
  The agent wants to run edit_file:
    file: README.md
    - A tiny Calcualtor program: it adds and multiplies numbers.
    + A tiny Calculator program: it adds and multiplies numbers.
  Allow? [y]es / [n]o / [a]lways for edit_file:
```

`y` runs it, `n` tells the agent you declined (it stops or tries something else), `a` runs it and stops asking about that tool for the
rest of the session. Reading, listing and searching never ask. `--yes` approves everything - use it only in a folder you can restore
(a git checkout), for example from a script.

## Safety

- The file tools cannot leave the workspace: a path with `..`, an absolute path elsewhere, or one through a symbolic link is refused.
- **`run_command` is not sandboxed.** A command has your rights and your environment, so read it before you answer `y` (or `a`).
  The confirmation is the protection; there is no other. A timeout stops a command that runs too long.
- A model can be wrong, and it does not check its own work unless it is told to: use `--check` (or ask it to build) and read the diff
  (`git diff`) afterwards.

## How it works

- `Program.cs` loads the model (`Gemma4_12B`, `Gemma4E4B` or `Gemma4E2B`, `model.AsIChatClient()`), builds the harness agent
  (`client.AsHarnessAgent(...)`, package `Microsoft.Agents.AI.Harness`) with the code tools and `CodeTools.Instructions`, and runs
  each task as a streamed request, answering the harness' approval requests at the console.
- The window of the on-device models is 8k tokens: the harness' compaction is given that size (`MaxContextWindowTokens`).
- The harness' todo and agent-mode providers are off: they add a user message after every tool result, which made the chat client
  rebuild its conversation every other round (about 45 s with the 12B). Its file tools are not used (no `FileAccessStore`): its
  line-number edit tool damaged files in the spike, and the code tools replace it with an exact-text edit.
- The chat client needed a fix for the harness to work at all: LiteRT-LM can fail its rewind check after a finished tool-call reply,
  and the client now returns the reply instead of failing (`docs/litert-lm.md`, "A finished tool-call reply fails LiteRT-LM's
  rewind check"). The whole story, with the numbers, is in `docs/agents.md`, "A coding agent on LiteRT-LM".

## What to expect

Three small tasks in a copy of a three-file C# project (`Calc.cs`, `Program.cs`, `README.md`), on a Mac with a 16 GB GPU, one run each
(decoding is deterministic here, so repeating a run gives the same result - it is one observation, not a rate). Times are the whole run,
including loading the model (a few seconds).

| Task | Gemma 4 12B | Gemma 4 E4B |
|---|---|---|
| Explain what the program prints | right, 43 s | right, 23 s |
| Fix a spelling mistake in `README.md` (only that file may change) | right, 45 s | right, 16 s |
| Change `Calc.Add` to three parameters and update its callers | compiles and keeps the output (5, 20, 30), 147 s | compiles, 58 s; it passed 1 and 5 as the new argument, so the output changed to 6, 20, 35 - the task did not say what to pass; it ran `dotnet build` itself |

Things to know:

- Small tasks in a small project: nothing here says how it does on a large code base, a long file (it reads 200 lines at a time), or a
  change across many files.
- The first version of `read_file` showed line numbers the E4B copied into its edits, so it failed the third task (377 s, 15 retries); the tool
  now accepts that and says so, and the descriptions tell the model not to copy them. Expect other mistakes of the same kind with other prompts.
- Only tried on macOS. The Windows and Linux paths (`cmd` and `sh` for commands, the natives of `Emgu.LiteRT.Runtime/Windows` and `/Ubuntu`)
  are written but not run.
- The GPU needs memory: with the 12B loaded, close other large GPU programs (an Android emulator holds about 6 GB of a 16 GB Mac).

## Tests

The tools have model-free unit tests: `Emgu.LiteRT.Test/Emgu.TF.Lite.Test/UnitTestCodeTools.cs` (the sandbox, every tool, the command runner).

```bash
dotnet test Emgu.LiteRT.Test/Emgu.TF.Lite.Test/Emgu.TF.Lite.Test.Net/Emgu.TF.Lite.Test.Net.csproj --filter UnitTestCodeTools
```
