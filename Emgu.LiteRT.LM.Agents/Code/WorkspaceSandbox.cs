//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Emgu.LiteRT.LM.Agents.Code
{
    /// <summary>
    /// A path a code tool was given is outside its workspace (or goes through a link that could lead out of it).
    /// The message is written for the model: it says what to do instead.
    /// </summary>
    public sealed class WorkspacePathException : Exception
    {
        /// <summary>Create the exception.</summary>
        /// <param name="message">What was wrong, and what to do instead</param>
        public WorkspacePathException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// The folder a coding agent works in. Every path a tool is given is resolved against it, and a path that leaves it
    /// (<c>..</c>, an absolute path elsewhere, another drive) or passes through a symbolic link or reparse point is refused,
    /// so a model that was told something wrong - or by a file it read - cannot reach the rest of the disk through the tools.
    /// This guards the file tools only: a command run by <see cref="CommandRunner"/> can do what the user can, which is why
    /// the app asks before running one.
    /// </summary>
    public sealed class WorkspaceSandbox
    {
        private static readonly StringComparison PathComparison = CaseInsensitiveFileSystem()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        /// <summary>A sandbox over a folder.</summary>
        /// <param name="root">The folder; it must exist</param>
        /// <exception cref="DirectoryNotFoundException">The folder does not exist</exception>
        public WorkspaceSandbox(string root)
        {
            if (string.IsNullOrWhiteSpace(root))
                throw new ArgumentException("A workspace folder is needed.", nameof(root));
            string full = Path.GetFullPath(root);
            if (!Directory.Exists(full))
                throw new DirectoryNotFoundException("The workspace folder does not exist: " + full);
            Root = TrimSeparator(full);
        }

        /// <summary>The workspace folder, with no trailing separator.</summary>
        public string Root { get; }

        /// <summary>
        /// The full path of a path given relative to the workspace (or as an absolute path inside it). An empty path is the
        /// workspace itself.
        /// </summary>
        /// <param name="path">The path the model gave</param>
        /// <exception cref="WorkspacePathException">The path leaves the workspace or passes through a link</exception>
        /// <returns>The full path; the workspace's root for an empty path or ".".</returns>
        public string Resolve(string path)
        {
            string given = (path ?? string.Empty).Trim();
            if (given.Length == 0 || given == ".")
                return Root;
            if (given.IndexOf('\0') >= 0)
                throw new WorkspacePathException("The path has an invalid character.");
            string full;
            try
            {
                full = TrimSeparator(Path.GetFullPath(Path.Combine(Root, given)));
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                throw new WorkspacePathException("'" + given + "' is not a valid path.");
            }
            if (!IsInside(full))
                throw new WorkspacePathException("'" + given + "' is outside the workspace. Use a path relative to the workspace folder, for example 'src/Program.cs'.");
            RejectLinks(full);
            return full;
        }

        /// <summary>The path of a full path inside the workspace, relative to it and with '/' separators ("." for the workspace).</summary>
        /// <param name="fullPath">A full path inside the workspace</param>
        /// <returns>The relative path; "." for the workspace itself, and the full path unchanged when it is outside the workspace.</returns>
        public string Relative(string fullPath)
        {
            string full = TrimSeparator(fullPath);
            if (string.Equals(full, Root, PathComparison))
                return ".";
            if (!IsInside(full))
                return full;
            return full.Substring(Root.Length + 1).Replace('\\', '/');
        }

        private bool IsInside(string full) =>
            string.Equals(full, Root, PathComparison)
            || full.StartsWith(Root + Path.DirectorySeparatorChar, PathComparison);

        // A link inside the workspace could point anywhere: refuse every existing component under the root that is one.
        private void RejectLinks(string full)
        {
            if (string.Equals(full, Root, PathComparison))
                return;
            string[] parts = full.Substring(Root.Length + 1).Split(Path.DirectorySeparatorChar);
            string current = Root;
            foreach (string part in parts)
            {
                current = Path.Combine(current, part);
                FileAttributes attributes;
                try
                {
                    if (!File.Exists(current) && !Directory.Exists(current))
                        return;   // the rest does not exist yet (a file about to be written)
                    attributes = File.GetAttributes(current);
                }
                catch (IOException)
                {
                    return;
                }
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new WorkspacePathException("'" + Relative(current) + "' is a link, which the tools do not follow. Use a real path inside the workspace.");
            }
        }

        private static string TrimSeparator(string path)
        {
            string trimmed = path;
            while (trimmed.Length > 1 && (trimmed[trimmed.Length - 1] == Path.DirectorySeparatorChar || trimmed[trimmed.Length - 1] == Path.AltDirectorySeparatorChar)
                   && !(trimmed.Length == 3 && trimmed[1] == ':'))
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            return trimmed;
        }

        // Windows and macOS file systems ignore case by default, Linux's do not.
        private static bool CaseInsensitiveFileSystem() =>
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
    }
}
