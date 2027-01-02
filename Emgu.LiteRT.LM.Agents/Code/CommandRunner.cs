//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Emgu.LiteRT.LM.Agents.Code
{
    /// <summary>What a command did.</summary>
    public sealed class CommandResult
    {
        /// <summary>The exit code, or -1 when the command was killed or could not start.</summary>
        public int ExitCode { get; set; }

        /// <summary>Whether it ran past its time limit and was killed.</summary>
        public bool TimedOut { get; set; }

        /// <summary>Whether the output was cut to its last part.</summary>
        public bool OutputCut { get; set; }

        /// <summary>What it wrote (standard output and error together, in order); the last part when it was long.</summary>
        public string Output { get; set; } = string.Empty;

        /// <summary>Why it did not start, or null.</summary>
        public string StartError { get; set; }

        /// <summary>The result as the model reads it: how it ended, then the output.</summary>
        /// <returns>The text: why the command could not start, or its exit code (or that it ran too long) followed by its output.</returns>
        public override string ToString()
        {
            var text = new StringBuilder();
            if (StartError != null)
                return "The command could not be started: " + StartError;
            if (TimedOut)
                text.Append("The command ran too long and was stopped. ");
            else
                text.Append("Exit code ").Append(ExitCode).Append(ExitCode == 0 ? " (success). " : " (failed). ");
            if (OutputCut)
                text.Append("Only the end of the output is shown.\n");
            else
                text.Append('\n');
            text.Append(Output.Length == 0 ? "(no output)" : Output.TrimEnd());
            return text.ToString();
        }
    }

    /// <summary>
    /// Runs one shell command in a folder, with a time limit and a cap on the output it hands back. It is not a sandbox: the command
    /// has the user's rights and environment, so an app should ask before running what a model wrote.
    /// Not available where a process cannot be started (iOS, and Android apps in general): <see cref="CommandResult.StartError"/> says so.
    /// </summary>
    public sealed class CommandRunner
    {
        /// <summary>The most characters of output kept (the end of it).</summary>
        public const int MaxOutputCharacters = 8192;

        /// <summary>The default time limit, in seconds.</summary>
        public const int DefaultTimeoutSeconds = 60;

        /// <summary>The longest time limit a caller may ask for, in seconds.</summary>
        public const int MaxTimeoutSeconds = 600;

        /// <summary>
        /// Run a command through the platform's shell (<c>/bin/sh</c>, or <c>cmd.exe</c> on Windows), from a small script file so that
        /// quoting needs no escaping.
        /// </summary>
        /// <param name="command">The command line</param>
        /// <param name="workingDirectory">The folder to run it in</param>
        /// <param name="timeoutSeconds">The time limit; the default when 0 or less, at most <see cref="MaxTimeoutSeconds"/></param>
        /// <param name="cancellationToken">Stops the command</param>
        /// <returns>How the command ended and what it wrote; a result with a start error when no command was given or it could not be started.</returns>
        public CommandResult Run(string command, string workingDirectory, int timeoutSeconds = 0, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(command))
                return new CommandResult { ExitCode = -1, StartError = "No command was given." };
            if (timeoutSeconds <= 0)
                timeoutSeconds = DefaultTimeoutSeconds;
            if (timeoutSeconds > MaxTimeoutSeconds)
                timeoutSeconds = MaxTimeoutSeconds;

            bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            string script = Path.Combine(Path.GetTempPath(), "litert_cmd_" + Guid.NewGuid().ToString("N") + (windows ? ".cmd" : ".sh"));
            try
            {
                File.WriteAllText(script, windows ? "@echo off\r\n" + command + "\r\n" : command + "\n", new UTF8Encoding(false));
                var info = new ProcessStartInfo
                {
                    FileName = windows ? "cmd.exe" : "/bin/sh",
                    Arguments = windows ? "/c \"\"" + script + "\"\"" : "\"" + script + "\"",
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = true,
                    CreateNoWindow = true,
                };
                return RunProcess(info, timeoutSeconds, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return new CommandResult { ExitCode = -1, StartError = ex.Message };
            }
            finally
            {
                try { File.Delete(script); } catch (Exception) { }
            }
        }

        private static CommandResult RunProcess(ProcessStartInfo info, int timeoutSeconds, CancellationToken cancellationToken)
        {
            var output = new StringBuilder();
            bool cut = false;
            object gate = new object();
            DataReceivedEventHandler handler = (s, e) =>
            {
                if (e.Data == null)
                    return;
                lock (gate)
                {
                    output.Append(e.Data).Append('\n');
                    // Keep the end: drop the front when it is well past the limit (cheap, and the last lines are the useful ones).
                    if (output.Length > MaxOutputCharacters * 2)
                    {
                        output.Remove(0, output.Length - MaxOutputCharacters);
                        cut = true;
                    }
                }
            };

            Process process;
            try
            {
                process = new Process { StartInfo = info };
                process.OutputDataReceived += handler;
                process.ErrorDataReceived += handler;
                if (!process.Start())
                    return new CommandResult { ExitCode = -1, StartError = "The process did not start." };
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException || ex is PlatformNotSupportedException || ex is NotSupportedException)
            {
                return new CommandResult { ExitCode = -1, StartError = ex.Message };
            }

            using (process)
            {
                try { process.StandardInput.Close(); } catch (Exception) { }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                bool timedOut = false;
                DateTime deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
                while (!process.WaitForExit(200))
                {
                    if (cancellationToken.IsCancellationRequested || DateTime.UtcNow >= deadline)
                    {
                        timedOut = !cancellationToken.IsCancellationRequested;
                        Kill(process);
                        break;
                    }
                }
                // Let the readers finish what is already written. WaitForExit(int) can return before the redirected output has been handed to
                // the handlers (the documentation says to call the overload without a parameter after it returns true), so a short command's
                // output was sometimes empty on a slow machine (CI, 2026-12-06). That overload also waits for the pipes to close, which a
                // child left running in the background holds open: so it runs on its own task, bounded like the first wait.
                int drainMilliseconds = timedOut || cancellationToken.IsCancellationRequested ? 2000 : 10000;
                if (process.WaitForExit(drainMilliseconds))
                {
                    try { Task.Run(() => process.WaitForExit()).Wait(drainMilliseconds); }
                    catch (AggregateException) { }
                }

                var result = new CommandResult { TimedOut = timedOut };
                try { result.ExitCode = process.HasExited ? process.ExitCode : -1; } catch (InvalidOperationException) { result.ExitCode = -1; }
                lock (gate)
                {
                    string text = output.ToString();
                    if (text.Length > MaxOutputCharacters)
                    {
                        text = text.Substring(text.Length - MaxOutputCharacters);
                        cut = true;
                    }
                    result.Output = text;
                    result.OutputCut = cut;
                }
                cancellationToken.ThrowIfCancellationRequested();
                return result;
            }
        }

        // The whole tree where the platform allows it: a build tool the shell started would otherwise keep running.
        private static void Kill(Process process)
        {
            try
            {
#if NET8_0_OR_GREATER
                process.Kill(true);
#else
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    try
                    {
                        using (Process.Start(new ProcessStartInfo { FileName = "/usr/bin/pkill", Arguments = "-KILL -P " + process.Id, UseShellExecute = false, CreateNoWindow = true }))
                        {
                        }
                    }
                    catch (Exception) { }
                }
                process.Kill();
#endif
            }
            catch (Exception)
            {
                // Already gone.
            }
        }
    }
}
