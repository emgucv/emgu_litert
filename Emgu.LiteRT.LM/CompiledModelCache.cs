//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Emgu.LiteRT.LM
{
    /// <summary>
    /// Drops the GPU (ML Drift) compiled-model caches in a folder when the LiteRT-LM runtime changed since they were
    /// written. LiteRT-LM names them "&lt;graph&gt;_&lt;model file time&gt;_&lt;model file size&gt;_mldrift_program_cache.bin" and
    /// "..._mldrift_weight_cache.bin" (omni/base/model_cache.cc) and deletes them only for another model file, not for
    /// another runtime, and ML Drift loads them without checking which version wrote them. After the move to
    /// LiteRT-LM v0.20.1 the caches v0.19.0 wrote made Bonsai Image 4B draw a black picture on Windows' GPU and
    /// FLUX.2-klein 4B one unlike its CPU picture, quickly and with no error (2026-12-05); without them both matched the
    /// CPU as before. So the folder keeps a stamp of the runtime that wrote its caches (<see cref="StampFileName"/>), and
    /// the caches are deleted when it differs: the first load after an update compiles them again. The XNNPACK
    /// (".xnnpack_cache") files are left alone. The language models' and embedding models' caches (Engine,
    /// EmbeddingEngine) have names of the same kind and are checked the same way.
    /// </summary>
    public static class CompiledModelCache
    {
        /// <summary>The stamp's file name in a cache folder.</summary>
        public const String StampFileName = "litert-lm-runtime.txt";

        private static readonly String[] GpuCachePatterns = { "*_mldrift_program_cache.bin", "*_mldrift_weight_cache.bin" };

        private static readonly object _lock = new object();
        private static String _runtimeStamp;

        /// <summary>
        /// Identifies the LiteRT-LM runtime in use: this assembly's version (the packages are versioned per build and
        /// carry the natives built with them) and the C API version, and on Windows the size and time of the
        /// liblitert-lm.dll that was loaded (a native build without a managed one).
        /// </summary>
        public static String RuntimeStamp
        {
            get
            {
                lock (_lock)
                {
                    if (_runtimeStamp == null)
                    {
                        String stamp = "Emgu.LiteRT.LM " + typeof(CompiledModelCache).Assembly.GetName().Version
                            + "; C API " + (LiteRtLmInvoke.ApiVersion?.ToString() ?? "unknown");
                        String native = LiteRtLmNativeLoader.LoadedLiteRtLmPath;
                        if (native != null)
                        {
                            try
                            {
                                FileInfo file = new FileInfo(native);
                                stamp += "; " + file.Name + " " + file.Length + " " + file.LastWriteTimeUtc.Ticks;
                            }
                            catch (Exception e)
                            {
                                Trace.WriteLine("CompiledModelCache: " + e.Message);
                            }
                        }
                        _runtimeStamp = stamp;
                    }
                    return _runtimeStamp;
                }
            }
        }

        /// <summary>
        /// Deletes the GPU compiled-model caches in <paramref name="folder"/> if they were written by another runtime than
        /// <see cref="RuntimeStamp"/>, or by an unknown one (no stamp), and records the current runtime. Never throws: a
        /// cache that can't be checked is left to LiteRT-LM.
        /// </summary>
        /// <param name="folder">The cache folder, as passed to LiteRT-LM (null or empty does nothing)</param>
        /// <returns>The number of files deleted</returns>
        public static int ClearIfRuntimeChanged(String folder)
        {
            return ClearIfRuntimeChanged(folder, RuntimeStamp);
        }

        /// <summary>
        /// Deletes the GPU compiled-model caches in <paramref name="folder"/> unless its stamp is
        /// <paramref name="runtimeStamp"/>, and writes that stamp. Never throws.
        /// </summary>
        /// <param name="folder">The cache folder, created if missing (null or empty does nothing)</param>
        /// <param name="runtimeStamp">The runtime the caches must come from</param>
        /// <returns>The number of files deleted</returns>
        public static int ClearIfRuntimeChanged(String folder, String runtimeStamp)
        {
            if (String.IsNullOrEmpty(folder) || String.IsNullOrEmpty(runtimeStamp))
                return 0;
            lock (_lock)
            {
                try
                {
                    // A new folder gets its stamp now, before LiteRT-LM writes the first caches into it (it creates an
                    // explicit cache folder itself): unstamped, they would be taken for another runtime's next time.
                    Directory.CreateDirectory(folder);
                    String stampPath = Path.Combine(folder, StampFileName);
                    String written = File.Exists(stampPath) ? File.ReadAllText(stampPath).Trim() : null;
                    if (written == runtimeStamp.Trim())
                        return 0;
                    int deleted = 0;
                    bool allDeleted = true;
                    foreach (String pattern in GpuCachePatterns)
                    {
                        foreach (String cache in Directory.GetFiles(folder, pattern))
                        {
                            try
                            {
                                File.Delete(cache);
                                deleted++;
                            }
                            catch (Exception e)
                            {
                                // E.g. in use by another process. The stamp is then not written, so the next load tries again.
                                allDeleted = false;
                                Trace.WriteLine("CompiledModelCache: could not delete " + cache + ": " + e.Message);
                            }
                        }
                    }
                    if (allDeleted)
                        File.WriteAllText(stampPath, runtimeStamp.Trim());
                    if (deleted > 0)
                        Trace.WriteLine("CompiledModelCache: deleted " + deleted + " GPU caches of another LiteRT-LM runtime in " + folder);
                    return deleted;
                }
                catch (Exception e)
                {
                    Trace.WriteLine("CompiledModelCache: " + folder + ": " + e.Message);
                    return 0;
                }
            }
        }

        /// <summary>
        /// The folder LiteRT-LM keeps a model's caches in: <paramref name="cacheDir"/>, or the model file's folder when
        /// it is null or empty; null for LiteRT-LM's special values (":memory", ":nocache") and a model with no path
        /// (read from a file descriptor).
        /// </summary>
        /// <param name="modelPath">The path of the model file; null or empty for a model with no path</param>
        /// <param name="cacheDir">The cache folder LiteRT-LM was given, or one of its special values; null or empty for the model file's folder</param>
        /// <returns>The folder ("." for a model path with no folder in it), or null when there is none</returns>
        public static String CacheFolder(String modelPath, String cacheDir)
        {
            if (!String.IsNullOrEmpty(cacheDir))
                return cacheDir.StartsWith(":", StringComparison.Ordinal) ? null : cacheDir;
            if (String.IsNullOrEmpty(modelPath))
                return null;
            String folder = Path.GetDirectoryName(modelPath);
            return String.IsNullOrEmpty(folder) ? "." : folder;
        }
    }
}
