//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Extensions.AI;

namespace Emgu.LiteRT.LM.Agents.Code
{
    /// <summary>
    /// The tools of a coding agent over one workspace folder (<see cref="WorkspaceSandbox"/>): read a file by line range, list a folder,
    /// search the files, change a file by replacing exact text, write a file, run a command. Written for a small on-device model:
    /// answers are short and say what to do next, an edit that does not match names the nearest lines instead of just failing,
    /// and files keep their line endings and byte-order mark (an edit never adds one).
    /// The read tools only look; <see cref="ChangingToolNames"/> are the ones an app should ask the user about first.
    /// </summary>
    public static class CodeTools
    {
        /// <summary>The names of the tools that only read: <c>read_file</c>, <c>list_directory</c>, <c>search_files</c>.</summary>
        public static readonly IReadOnlyList<string> ReadOnlyToolNames = new[] { "read_file", "list_directory", "search_files" };

        /// <summary>The names of the tools that change something and need the user's say-so: <c>write_file</c>, <c>edit_file</c>, <c>run_command</c>.</summary>
        public static readonly IReadOnlyList<string> ChangingToolNames = new[] { "write_file", "edit_file", "run_command" };

        /// <summary>The most lines <c>read_file</c> returns at once.</summary>
        public const int MaxReadLines = 200;

        /// <summary>The most characters <c>read_file</c> returns at once.</summary>
        public const int MaxReadCharacters = 12000;

        /// <summary>The most matches <c>search_files</c> returns.</summary>
        public const int MaxSearchMatches = 50;

        /// <summary>
        /// The most files one <c>search_files</c> looks at. A search of a large tree (a repository with its build output, Bazel's
        /// cache and its submodules) otherwise runs for hours with the model waiting; past this it stops and says so.
        /// </summary>
        public const int MaxSearchFiles = 20000;

        /// <summary>The longest one <c>search_files</c> runs before it stops and returns what it found.</summary>
        public static readonly TimeSpan MaxSearchTime = TimeSpan.FromSeconds(20);

        /// <summary>The most entries <c>list_directory</c> returns.</summary>
        public const int MaxListEntries = 200;

        // Folders that are never searched or walked into by search_files: not the user's source.
        private static readonly HashSet<string> SkippedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".git", "bin", "obj", "node_modules", ".vs", ".idea"
        };

        /// <summary>
        /// Instructions for the model that go with these tools: the order of work (look, read, change, check) and what a small model
        /// tends to get wrong. An app adds its own line about the task.
        /// </summary>
        public const string Instructions =
            "You are a coding agent working in one project folder, using tools. Paths are relative to that folder.\n" +
            "Work like this: look with list_directory or search_files; read the file with read_file before you change it; " +
            "change it with edit_file, copying old_text exactly from what read_file showed (all its spaces and line breaks); " +
            "then check your work with run_command (build or run the tests) and read the result.\n" +
            "Make the smallest change that does the task and change nothing else. " +
            "If edit_file says there was no match, read the file again and copy the text exactly. " +
            "If a command fails, read its output and fix the cause. " +
            "Do not say a task is done until you have checked it; finish with a short summary of what you changed.";

        /// <summary>
        /// The tools over a workspace.
        /// </summary>
        /// <param name="sandbox">The workspace; every path a tool is given is resolved against it</param>
        /// <param name="runner">Runs commands, or null for a default <see cref="CommandRunner"/></param>
        /// <returns>The tools: read_file, list_directory, search_files, edit_file, write_file and run_command.</returns>
        public static IList<AIFunction> Create(WorkspaceSandbox sandbox, CommandRunner runner = null)
        {
            if (sandbox == null)
                throw new ArgumentNullException(nameof(sandbox));
            CommandRunner commands = runner ?? new CommandRunner();
            return new List<AIFunction>
            {
                AIFunctionFactory.Create(
                    ([Description("The file, relative to the project folder, e.g. \"src/Program.cs\"")] string path,
                     [Description("The first line to show, from 1; 1 if not given")] int start_line = 1,
                     [Description("The last line to show; 0 for as many as fit (about 200 lines)")] int end_line = 0) => ReadFile(sandbox, path, start_line, end_line),
                    "read_file",
                    "Shows a file's lines, each as \"number | text\". The numbers are only for finding places: do not copy them or the \"|\" into edit_file. Use it before changing a file, and again after to check the change."),
                AIFunctionFactory.Create(
                    ([Description("The folder, relative to the project folder; empty for the project folder itself")] string path = "") => ListDirectory(sandbox, path),
                    "list_directory",
                    "Lists the files and folders in a folder (folders end with /)."),
                AIFunctionFactory.Create(
                    ([Description("The text to look for (not a pattern; capital letters do not matter)")] string text,
                     [Description("The folder to search in, relative to the project folder; empty for all of it")] string path = "",
                     [Description("Only files whose name matches, e.g. \"*.cs\"; empty for all files")] string file_pattern = "") => SearchFiles(sandbox, text, path, file_pattern),
                    "search_files",
                    "Finds the lines that contain some text in the project's files and says where (file and line number)."),
                AIFunctionFactory.Create(
                    ([Description("The file, relative to the project folder")] string path,
                     [Description("The exact text to replace, copied from the text after the \"|\" in read_file (not the line numbers): all its spaces and line breaks. Include a line or two around it so it is unique in the file")] string old_text,
                     [Description("The text to put in its place")] string new_text,
                     [Description("true to replace every occurrence; false (the default) needs old_text to occur once")] bool replace_all = false) => EditFile(sandbox, path, old_text, new_text, replace_all),
                    "edit_file",
                    "Changes a file by replacing exact text with new text. The way to change an existing file: it leaves everything else as it was."),
                AIFunctionFactory.Create(
                    ([Description("The file, relative to the project folder; its folders are created if needed")] string path,
                     [Description("The whole content of the file")] string content) => WriteFile(sandbox, path, content),
                    "write_file",
                    "Creates a file with the given content, or replaces a file completely. To change part of an existing file use edit_file."),
                AIFunctionFactory.Create(
                    ([Description("The command line, run in the project folder, e.g. \"dotnet build\" or \"dotnet test\"")] string command,
                     [Description("How long it may run, in seconds; 60 if not given")] int timeout_seconds = 0,
                     CancellationToken cancellationToken = default(CancellationToken)) => RunCommand(sandbox, commands, command, timeout_seconds, cancellationToken),
                    "run_command",
                    "Runs a command in the project folder and returns how it ended and the end of what it printed. Use it to build the project and run its tests."),
            };
        }

        // ---------- read_file ----------

        /// <summary>A file's lines with numbers (see <c>read_file</c>).</summary>
        /// <param name="sandbox">The workspace</param>
        /// <param name="path">The file</param>
        /// <param name="startLine">The first line, from 1</param>
        /// <param name="endLine">The last line, or 0 for as many as fit</param>
        /// <returns>The text for the model: the lines, each as "number | text", or why the file can't be shown.</returns>
        public static string ReadFile(WorkspaceSandbox sandbox, string path, int startLine = 1, int endLine = 0)
        {
            try
            {
                string full = sandbox.Resolve(path);
                if (Directory.Exists(full))
                    return "'" + sandbox.Relative(full) + "' is a folder. Use list_directory to see what is in it.";
                if (!File.Exists(full))
                    return "There is no file '" + (path ?? string.Empty).Trim() + "'." + NearbyHint(sandbox, full);
                if (LooksBinary(full))
                    return "'" + sandbox.Relative(full) + "' is not a text file.";
                string[] lines = SplitLines(File.ReadAllText(full));
                if (startLine < 1)
                    startLine = 1;
                if (startLine > lines.Length && lines.Length > 0)
                    return "The file has only " + lines.Length + " lines; start_line " + startLine + " is past its end.";
                int last = endLine > 0 ? Math.Min(endLine, lines.Length) : lines.Length;
                if (last < startLine && lines.Length > 0)
                    return "end_line " + endLine + " is before start_line " + startLine + ".";
                var text = new StringBuilder();
                text.Append(sandbox.Relative(full)).Append(" (").Append(lines.Length).Append(lines.Length == 1 ? " line)" : " lines)").Append('\n');
                int shown = 0;
                int width = Math.Max(3, last.ToString(CultureInfo.InvariantCulture).Length);
                int next = startLine;
                for (; next <= last && shown < MaxReadLines && text.Length < MaxReadCharacters; next++, shown++)
                    text.Append(next.ToString(CultureInfo.InvariantCulture).PadLeft(width)).Append(" | ").Append(lines[next - 1]).Append('\n');
                if (lines.Length == 0)
                    text.Append("(the file is empty)\n");
                if (next <= last)
                    text.Append("... more lines follow: call read_file again with start_line=").Append(next).Append('\n');
                return text.ToString().TrimEnd('\n');
            }
            catch (WorkspacePathException ex)
            {
                return ex.Message;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return "The file could not be read: " + ex.Message;
            }
        }

        // ---------- list_directory ----------

        /// <summary>The entries of a folder (see <c>list_directory</c>).</summary>
        /// <param name="sandbox">The workspace</param>
        /// <param name="path">The folder, empty for the workspace</param>
        /// <returns>The text for the model: the entries, folders first with a "/" after their names, or why they can't be listed.</returns>
        public static string ListDirectory(WorkspaceSandbox sandbox, string path = "")
        {
            try
            {
                string full = sandbox.Resolve(path);
                if (File.Exists(full))
                    return "'" + sandbox.Relative(full) + "' is a file. Use read_file to see its lines.";
                if (!Directory.Exists(full))
                    return "There is no folder '" + (path ?? string.Empty).Trim() + "'." + NearbyHint(sandbox, full);
                var entries = new List<string>();
                foreach (string dir in Directory.GetDirectories(full).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    entries.Add(Path.GetFileName(dir) + "/");
                foreach (string file in Directory.GetFiles(full).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    entries.Add(Path.GetFileName(file));
                if (entries.Count == 0)
                    return sandbox.Relative(full) + " is empty.";
                var text = new StringBuilder();
                text.Append(sandbox.Relative(full)).Append(" (").Append(entries.Count).Append(entries.Count == 1 ? " entry)" : " entries)").Append('\n');
                foreach (string entry in entries.Take(MaxListEntries))
                    text.Append(entry).Append('\n');
                if (entries.Count > MaxListEntries)
                    text.Append("... and ").Append(entries.Count - MaxListEntries).Append(" more. Use search_files or a deeper folder.\n");
                return text.ToString().TrimEnd('\n');
            }
            catch (WorkspacePathException ex)
            {
                return ex.Message;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return "The folder could not be listed: " + ex.Message;
            }
        }

        // ---------- search_files ----------

        /// <summary>The lines of the files that contain some text (see <c>search_files</c>).</summary>
        /// <param name="sandbox">The workspace</param>
        /// <param name="text">The text, matched without regard to case</param>
        /// <param name="path">The folder to search, empty for the workspace</param>
        /// <param name="filePattern">A file name pattern such as <c>*.cs</c>, or empty</param>
        /// <param name="maxFiles">The most files to look at (<see cref="MaxSearchFiles"/>)</param>
        /// <param name="maxTime">The longest to search (<see cref="MaxSearchTime"/>)</param>
        /// <returns>The text for the model: the matching lines with their files, or why there are none.</returns>
        public static string SearchFiles(WorkspaceSandbox sandbox, string text, string path = "", string filePattern = "",
            int maxFiles = MaxSearchFiles, TimeSpan? maxTime = null)
        {
            if (string.IsNullOrEmpty(text))
                return "Give the text to look for.";
            try
            {
                string start = sandbox.Resolve(path);
                if (File.Exists(start))
                    return "'" + sandbox.Relative(start) + "' is a file; give a folder, or leave the path empty.";
                if (!Directory.Exists(start))
                    return "There is no folder '" + (path ?? string.Empty).Trim() + "'." + NearbyHint(sandbox, start);
                Regex name = string.IsNullOrWhiteSpace(filePattern) ? null : GlobToRegex(filePattern.Trim());
                var matches = new List<string>();
                int total = 0, filesRead = 0, filesSeen = 0;
                bool stopped = false;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                TimeSpan limit = maxTime ?? MaxSearchTime;
                foreach (string file in EnumerateFiles(start))
                {
                    // Counted before the pattern, so a narrow pattern in a huge tree stops too.
                    if (++filesSeen > maxFiles || clock.Elapsed > limit)
                    {
                        stopped = true;
                        break;
                    }
                    if (name != null && !name.IsMatch(Path.GetFileName(file)))
                        continue;
                    FileInfo info = new FileInfo(file);
                    if (info.Length > 1_000_000 || LooksBinary(file))
                        continue;
                    filesRead++;
                    string[] lines;
                    try { lines = SplitLines(File.ReadAllText(file)); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (lines[i].IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        total++;
                        if (matches.Count < MaxSearchMatches)
                            matches.Add(sandbox.Relative(file) + ":" + (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + Shorten(lines[i].Trim(), 160));
                    }
                }
                string stoppedNote = "The search stopped after " + (filesSeen - 1) + " files: the folder is too large. " +
                    "Search a smaller folder (path) or give a file_pattern such as \"*.cs\".";
                if (total == 0)
                    return stopped
                        ? "No line contains \"" + text + "\" so far. " + stoppedNote
                        : "No line contains \"" + text + "\" (" + filesRead + " files searched). Try a shorter or different word.";
                string result = string.Join("\n", matches);
                if (total > matches.Count)
                    result += "\n... " + (total - matches.Count) + " more matches. Narrow it with a folder or file_pattern.";
                if (stopped)
                    result += "\n" + stoppedNote;
                return result;
            }
            catch (WorkspacePathException ex)
            {
                return ex.Message;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return "The search failed: " + ex.Message;
            }
        }

        // ---------- edit_file ----------

        /// <summary>
        /// Replace exact text in a file (see <c>edit_file</c>). The match is exact, but line endings follow the file: a file that uses
        /// CRLF is matched with the model's LF text and written back with CRLF; a byte-order mark stays and is never added.
        /// </summary>
        /// <param name="sandbox">The workspace</param>
        /// <param name="path">The file</param>
        /// <param name="oldText">The text to replace</param>
        /// <param name="newText">What to put there</param>
        /// <param name="replaceAll">Whether to replace every occurrence</param>
        /// <returns>The text for the model: what was changed, or why nothing was.</returns>
        public static string EditFile(WorkspaceSandbox sandbox, string path, string oldText, string newText, bool replaceAll = false)
        {
            if (string.IsNullOrEmpty(oldText))
                return "old_text is empty. To make a new file use write_file; to change a file give the exact text to replace.";
            newText = newText ?? string.Empty;
            try
            {
                string full = sandbox.Resolve(path);
                if (Directory.Exists(full))
                    return "'" + sandbox.Relative(full) + "' is a folder, not a file.";
                if (!File.Exists(full))
                    return "There is no file '" + (path ?? string.Empty).Trim() + "'. To make a new file use write_file." + NearbyHint(sandbox, full);
                byte[] bytes = File.ReadAllBytes(full);
                if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
                    return "'" + sandbox.Relative(full) + "' is UTF-16 text, which edit_file does not change.";
                bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                string raw;
                try { raw = new UTF8Encoding(false, true).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)); }
                catch (DecoderFallbackException) { return "'" + sandbox.Relative(full) + "' is not UTF-8 text, which edit_file does not change."; }

                // A file that uses CRLF throughout is edited as LF text and written back with CRLF; one that mixes endings is edited as it is.
                bool crlf = raw.Contains("\r\n") && raw.Replace("\r\n", string.Empty).IndexOf('\n') < 0;
                string text = crlf ? raw.Replace("\r\n", "\n") : raw;
                string oldLf = crlf ? oldText.Replace("\r\n", "\n") : oldText;
                string newLf = crlf ? newText.Replace("\r\n", "\n") : newText;

                var positions = new List<int>();
                for (int at = text.IndexOf(oldLf, StringComparison.Ordinal); at >= 0; at = text.IndexOf(oldLf, at + oldLf.Length, StringComparison.Ordinal))
                    positions.Add(at);
                // A model often copies read_file's "  6 | " gutter along with the text. When the exact text is not in the file but is with the
                // gutter taken off, the model's meaning is clear: use that (and take the gutter off new_text too), and say so.
                string note = string.Empty;
                if (positions.Count == 0 && HasGutter(oldLf))
                {
                    string strippedOld = StripGutter(oldLf);
                    var strippedPositions = new List<int>();
                    for (int at = strippedOld.Length == 0 ? -1 : text.IndexOf(strippedOld, StringComparison.Ordinal); at >= 0; at = text.IndexOf(strippedOld, at + strippedOld.Length, StringComparison.Ordinal))
                        strippedPositions.Add(at);
                    if (strippedPositions.Count > 0)
                    {
                        oldLf = strippedOld;
                        newLf = HasGutter(newLf) ? StripGutter(newLf) : newLf;
                        positions = strippedPositions;
                        note = " (The line numbers and \"|\" you copied from read_file were left out: they are not in the file.)";
                    }
                }
                if (positions.Count == 0)
                    return "old_text was not found in '" + sandbox.Relative(full) + "'. It must match the file exactly, spaces and line breaks included." +
                           (HasGutter(oldLf) ? " old_text has line numbers and \"|\" from read_file: they are not part of the file, copy only the text after \"| \"." : string.Empty) +
                           ClosestLines(text, StripGutter(oldLf));
                if (positions.Count > 1 && !replaceAll)
                    return "old_text occurs " + positions.Count + " times in '" + sandbox.Relative(full) + "' (lines " +
                           string.Join(", ", positions.Take(8).Select(p => LineOf(text, p).ToString(CultureInfo.InvariantCulture))) +
                           "). Include more lines around it to make it unique, or set replace_all to true to change every one.";
                if (oldLf == newLf)
                    return "old_text and new_text are the same; nothing was changed.";

                int firstLine = LineOf(text, positions[0]);
                string edited = replaceAll ? text.Replace(oldLf, newLf) : text.Substring(0, positions[0]) + newLf + text.Substring(positions[0] + oldLf.Length);
                string output = crlf ? edited.Replace("\n", "\r\n") : edited;
                WriteBytes(full, output, bom);

                int newLineCount = SplitLines(newLf).Length;
                var summary = new StringBuilder();
                summary.Append("Edited ").Append(sandbox.Relative(full)).Append(": replaced ").Append(positions.Count == 1 || !replaceAll ? "1 occurrence" : positions.Count + " occurrences")
                       .Append(" at line ").Append(firstLine).Append(".\n");
                summary.Append(note.TrimStart()).Append(note.Length > 0 ? "\n" : string.Empty);
                summary.Append(ShowLines(SplitLines(edited), Math.Max(1, firstLine - 1), firstLine + newLineCount));
                return summary.ToString().TrimEnd('\n');
            }
            catch (WorkspacePathException ex)
            {
                return ex.Message;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return "The file could not be changed: " + ex.Message;
            }
        }

        // ---------- write_file ----------

        /// <summary>Create or replace a file (see <c>write_file</c>); a file that had a byte-order mark keeps it, a new one gets none.</summary>
        /// <param name="sandbox">The workspace</param>
        /// <param name="path">The file</param>
        /// <param name="content">The whole content</param>
        /// <returns>The text for the model: what was written, or why nothing was.</returns>
        public static string WriteFile(WorkspaceSandbox sandbox, string path, string content)
        {
            try
            {
                string full = sandbox.Resolve(path);
                if (Directory.Exists(full))
                    return "'" + sandbox.Relative(full) + "' is a folder, not a file.";
                if (string.Equals(full, sandbox.Root, StringComparison.Ordinal))
                    return "Give the file's path.";
                bool existed = File.Exists(full);
                bool bom = false;
                if (existed)
                {
                    byte[] head = new byte[3];
                    using (FileStream stream = File.OpenRead(full))
                        bom = stream.Read(head, 0, 3) == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                content = content ?? string.Empty;
                WriteBytes(full, content, bom);
                int lines = content.Length == 0 ? 0 : SplitLines(content).Length;
                return (existed ? "Replaced " : "Created ") + sandbox.Relative(full) + " (" + lines + (lines == 1 ? " line)." : " lines).");
            }
            catch (WorkspacePathException ex)
            {
                return ex.Message;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return "The file could not be written: " + ex.Message;
            }
        }

        // ---------- run_command ----------

        /// <summary>Run a command in the workspace (see <c>run_command</c>).</summary>
        /// <param name="sandbox">The workspace; the command runs in its folder</param>
        /// <param name="runner">Runs the command</param>
        /// <param name="command">The command line</param>
        /// <param name="timeoutSeconds">The time limit, 0 for the default</param>
        /// <param name="cancellationToken">Stops the command</param>
        /// <returns>The text for the model: how the command ended, then its output.</returns>
        public static string RunCommand(WorkspaceSandbox sandbox, CommandRunner runner, string command, int timeoutSeconds = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            return runner.Run(command, sandbox.Root, timeoutSeconds, cancellationToken).ToString();
        }

        // ---------- helpers ----------

        private static void WriteBytes(string full, string text, bool bom)
        {
            byte[] body = new UTF8Encoding(false).GetBytes(text);
            byte[] bytes;
            if (bom)
            {
                bytes = new byte[body.Length + 3];
                bytes[0] = 0xEF; bytes[1] = 0xBB; bytes[2] = 0xBF;
                Buffer.BlockCopy(body, 0, bytes, 3, body.Length);
            }
            else
                bytes = body;
            File.WriteAllBytes(full, bytes);
        }

        // Lines split on LF or CRLF; a final line break does not make an extra empty line.
        private static string[] SplitLines(string text)
        {
            if (text.Length == 0)
                return new string[0];
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            if (lines.Length > 0 && lines[lines.Length - 1].Length == 0)
                return lines.Take(lines.Length - 1).ToArray();
            return lines;
        }

        private static int LineOf(string text, int index)
        {
            int line = 1;
            for (int i = 0; i < index && i < text.Length; i++)
                if (text[i] == '\n')
                    line++;
            return line;
        }

        private static string ShowLines(string[] lines, int from, int to)
        {
            var text = new StringBuilder();
            text.Append("Now:\n");
            int last = Math.Min(Math.Min(to, lines.Length), from + 11);
            int width = Math.Max(3, last.ToString(CultureInfo.InvariantCulture).Length);
            for (int n = from; n <= last; n++)
                text.Append(n.ToString(CultureInfo.InvariantCulture).PadLeft(width)).Append(" | ").Append(Shorten(lines[n - 1], 200)).Append('\n');
            return text.ToString();
        }

        // read_file shows "  6 | text". A line of that shape in a model's old_text is the gutter, not the file's text.
        private static readonly Regex Gutter = new Regex(@"^[ \t]*\d+ \|( |$)", RegexOptions.CultureInvariant);

        private static bool HasGutter(string text) => text.Split('\n').Any(l => Gutter.IsMatch(l));

        // Takes the gutter off the lines that have one (a model often leaves it off the first line).
        private static string StripGutter(string text) =>
            string.Join("\n", text.Split('\n').Select(l => Gutter.IsMatch(l) ? Gutter.Replace(l, string.Empty, 1) : l));

        private static bool LooksBinary(string full)
        {
            byte[] buffer = new byte[4096];
            int read;
            using (FileStream stream = File.OpenRead(full))
                read = stream.Read(buffer, 0, buffer.Length);
            for (int i = 0; i < read; i++)
                if (buffer[i] == 0)
                    return true;
            return false;
        }

        private static string Shorten(string text, int length) => text.Length <= length ? text : text.Substring(0, length) + "...";

        private static IEnumerable<string> EnumerateFiles(string folder)
        {
            var pending = new Stack<string>();
            pending.Push(folder);
            while (pending.Count > 0)
            {
                string current = pending.Pop();
                string[] files, dirs;
                try
                {
                    files = Directory.GetFiles(current);
                    dirs = Directory.GetDirectories(current);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    continue;
                }
                foreach (string file in files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
                        yield return file;
                foreach (string dir in dirs.OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
                    if (!SkippedFolders.Contains(Path.GetFileName(dir)) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0)
                        pending.Push(dir);
            }
        }

        private static Regex GlobToRegex(string glob) =>
            new Regex("^" + Regex.Escape(glob).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // When a path is not found, the entries of its folder that are named alike are the likely typo.
        private static string NearbyHint(WorkspaceSandbox sandbox, string full)
        {
            try
            {
                string folder = Path.GetDirectoryName(full);
                if (folder == null || !Directory.Exists(folder))
                    return string.Empty;
                string wanted = Path.GetFileName(full);
                var close = Directory.GetFileSystemEntries(folder)
                    .Select(Path.GetFileName)
                    .Where(n => Similarity(n.ToLowerInvariant(), wanted.ToLowerInvariant()) >= 0.5)
                    .Take(3)
                    .ToList();
                return close.Count == 0 ? " Use list_directory to see what is there." : " Did you mean " + string.Join(" or ", close.Select(c => "'" + c + "'")) + "?";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        // The lines of the file most like the first line of the text that did not match: what a model needs to copy it right.
        private static string ClosestLines(string text, string wanted)
        {
            string target = wanted.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? wanted.Trim();
            string[] lines = text.Split('\n');
            var best = new List<KeyValuePair<double, int>>();
            for (int i = 0; i < lines.Length && i < 20000; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                    continue;
                double score = Similarity(line.ToLowerInvariant(), target.ToLowerInvariant());
                if (score >= 0.4)
                    best.Add(new KeyValuePair<double, int>(score, i));
            }
            if (best.Count == 0)
                return " No line of the file is close to it: read the file with read_file and copy the lines you want to change.";
            var shown = best.OrderByDescending(b => b.Key).Take(3).OrderBy(b => b.Value);
            return " The closest lines in the file are:\n" +
                   string.Join("\n", shown.Select(b => "  " + (b.Value + 1).ToString(CultureInfo.InvariantCulture) + " | " + Shorten(lines[b.Value].TrimEnd('\r'), 160))) +
                   "\nCopy the text exactly from read_file.";
        }

        // Dice coefficient over character pairs: cheap, and good enough to find the line a model meant.
        private static double Similarity(string a, string b)
        {
            if (a == b)
                return 1;
            if (a.Length < 2 || b.Length < 2)
                return 0;
            var pairs = new Dictionary<string, int>();
            for (int i = 0; i < a.Length - 1; i++)
            {
                string pair = a.Substring(i, 2);
                pairs[pair] = pairs.TryGetValue(pair, out int n) ? n + 1 : 1;
            }
            int common = 0;
            for (int i = 0; i < b.Length - 1; i++)
            {
                string pair = b.Substring(i, 2);
                if (pairs.TryGetValue(pair, out int n) && n > 0)
                {
                    pairs[pair] = n - 1;
                    common++;
                }
            }
            return 2.0 * common / (a.Length + b.Length - 2);
        }
    }
}
