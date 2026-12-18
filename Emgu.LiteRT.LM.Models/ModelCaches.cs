//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace Emgu.LiteRT.LM.Models
{
    /// <summary>
    /// The compiled-model caches LiteRT-LM writes for a model file (XNNPACK weights for the CPU, ML Drift programs and
    /// weights for the GPU). Their names carry the model file's identifier, "&lt;modification time in Unix
    /// seconds&gt;_&lt;size&gt;" (LiteRT-LM's GetFileCacheIdentifier): "gemma-4-E4B-it.litertlm_1795063279_3659530240.xnnpack_cache",
    /// "flux2_dit_1795492592_4267950124_mldrift_weight_cache.bin". When the model is downloaded again it gets a new
    /// identifier, and LiteRT-LM deletes the old caches of the backend it loads, but not those of another backend (a
    /// model re-downloaded and then run only on the CPU keeps its old GPU caches: 4.4 GB for Gemma 4 E4B).
    /// </summary>
    public static class ModelCaches
    {
        // "_<seconds>_<size>" followed by a '.' or '_' (the cache's suffix), seconds with at least 9 digits.
        private static readonly Regex Identifier = new Regex(@"_(\d{9,})_(\d+)(?=[._])", RegexOptions.CultureInvariant);

        /// <summary>
        /// The identifier LiteRT-LM puts in the names of a model file's caches: its modification time in Unix seconds and
        /// its size, "&lt;seconds&gt;_&lt;size&gt;".
        /// </summary>
        /// <param name="modelPath">The model file</param>
        /// <returns>The identifier</returns>
        public static String CacheIdentifier(String modelPath)
        {
            FileInfo info = new FileInfo(modelPath);
            long seconds = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeSeconds();
            return seconds + "_" + info.Length;
        }

        /// <summary>
        /// The caches in a folder, among the files whose names start with the prefix, made for an older copy of the model
        /// file: their identifier isn't the file's. Empty unless a cache of the current file is there too, so a name or
        /// a time read differently from LiteRT-LM never makes every cache look old.
        /// </summary>
        /// <param name="modelPath">The model file</param>
        /// <param name="folder">The folder of its caches</param>
        /// <param name="prefix">The start of its caches' names ("" for a folder of its own)</param>
        /// <returns>The paths of the old caches</returns>
        public static IList<String> FindStale(String modelPath, String folder, String prefix)
        {
            List<String> stale = new List<String>();
            if (String.IsNullOrEmpty(modelPath) || !File.Exists(modelPath) || String.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                return stale;
            String current = CacheIdentifier(modelPath);
            bool hasCurrent = false;
            prefix = prefix ?? String.Empty;
            foreach (String path in Directory.GetFiles(folder))
            {
                String name = Path.GetFileName(path);
                if (!name.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                // From the prefix's last character: a prefix may end with the identifier's '_' ("parakeet-tdt-0.6b-v3_").
                Match match = Identifier.Match(name, Math.Max(0, prefix.Length - 1));
                if (!match.Success)
                    continue;
                if (match.Groups[1].Value + "_" + match.Groups[2].Value == current)
                    hasCurrent = true;
                else
                    stale.Add(path);
            }
            if (!hasCurrent)
                stale.Clear();
            return stale;
        }

        /// <summary>
        /// Delete the caches of one version of a model file, found by the identifier in their names (the file itself is
        /// gone or replaced, so its identifier is read before: <see cref="CacheIdentifier"/>). Unlike
        /// <see cref="DeleteStale"/> it needs no cache of the current file, and it deletes the caches of every backend.
        /// </summary>
        /// <param name="folder">The folder of the caches</param>
        /// <param name="prefix">The start of their names (the model file's name)</param>
        /// <param name="identifier">The identifier to delete ("&lt;seconds&gt;_&lt;size&gt;")</param>
        /// <returns>The bytes deleted</returns>
        public static long DeleteForIdentifier(String folder, String prefix, String identifier)
        {
            long deleted = 0;
            if (String.IsNullOrEmpty(folder) || String.IsNullOrEmpty(identifier) || !Directory.Exists(folder))
                return 0;
            try
            {
                prefix = prefix ?? String.Empty;
                foreach (String path in Directory.GetFiles(folder))
                {
                    String name = Path.GetFileName(path);
                    if (!name.StartsWith(prefix, StringComparison.Ordinal))
                        continue;
                    Match match = Identifier.Match(name, Math.Max(0, prefix.Length - 1));
                    if (!match.Success || match.Groups[1].Value + "_" + match.Groups[2].Value != identifier)
                        continue;
                    try
                    {
                        long length = new FileInfo(path).Length;
                        File.Delete(path);
                        deleted += length;
                    }
                    catch (IOException e)
                    {
                        Trace.WriteLine("ModelCaches: could not delete " + path + ": " + e.Message);
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        Trace.WriteLine("ModelCaches: could not delete " + path + ": " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                Trace.WriteLine("ModelCaches: " + e.Message);
            }
            if (deleted > 0)
                Trace.WriteLine(String.Format("ModelCaches: deleted {0:N0} bytes of the caches of the replaced {1}", deleted, prefix));
            return deleted;
        }

        /// <summary>
        /// Delete the caches of older copies of the model file (<see cref="FindStale"/>), after an engine has loaded it
        /// (so the current file's caches are there). A file that can't be deleted (in use) is left.
        /// </summary>
        /// <param name="modelPath">The model file</param>
        /// <param name="folder">The folder of its caches</param>
        /// <param name="prefix">The start of its caches' names ("" for a folder of its own)</param>
        /// <returns>The bytes deleted</returns>
        public static long DeleteStale(String modelPath, String folder, String prefix)
        {
            long deleted = 0;
            try
            {
                foreach (String path in FindStale(modelPath, folder, prefix))
                {
                    try
                    {
                        long length = new FileInfo(path).Length;
                        File.Delete(path);
                        deleted += length;
                    }
                    catch (IOException e)
                    {
                        Trace.WriteLine("ModelCaches: could not delete " + path + ": " + e.Message);
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        Trace.WriteLine("ModelCaches: could not delete " + path + ": " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                Trace.WriteLine("ModelCaches: " + e.Message);
            }
            if (deleted > 0)
                Trace.WriteLine(String.Format("ModelCaches: deleted {0:N0} bytes of old caches of {1}", deleted, Path.GetFileName(modelPath)));
            return deleted;
        }
    }
}
