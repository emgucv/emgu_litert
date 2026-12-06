//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Emgu.LiteRT.LM
{
    /// <summary>
    /// Fetches the bytes <c>[offset, offset + length)</c> of the remote model and hands them to <paramref name="writer"/> (one
    /// <see cref="ModelSyncRangeWriter.Write(byte[], int, int)"/> or several, in order). It is called by ModelSync while a plan is
    /// computed or an update runs, on the thread that made the call or on a LiteRT-LM thread, one range at a time: don't
    /// assume which. An exception ends the sync with an error: a <see cref="LiteRtLmException"/> gives its
    /// <see cref="LiteRtLmException.Status"/> (throw one with <see cref="LiteRtLmStatusCode.Unavailable"/> or
    /// <see cref="LiteRtLmStatusCode.DeadlineExceeded"/> for a network that can't be reached, so
    /// <see cref="ModelSyncOptions.AllowOfflineFallback"/> can use the cached model), any other exception
    /// <see cref="LiteRtLmStatusCode.Unknown"/> (<see cref="OperationCanceledException"/>: <see cref="LiteRtLmStatusCode.Cancelled"/>).
    /// </summary>
    /// <param name="offset">The first byte wanted</param>
    /// <param name="length">The number of bytes wanted</param>
    /// <param name="writer">Where the bytes go; valid only during the call</param>
    public delegate void ModelSyncRangeFetcher(long offset, long length, ModelSyncRangeWriter writer);

    /// <summary>
    /// Takes the bytes a <see cref="ModelSyncRangeFetcher"/> fetched (LiteRtLmModelSyncRangeWriter). It is valid only while the
    /// fetcher runs: using it afterwards throws.
    /// </summary>
    public sealed class ModelSyncRangeWriter
    {
        private IntPtr _ptr;

        internal ModelSyncRangeWriter(IntPtr ptr)
        {
            _ptr = ptr;
        }

        internal void Invalidate()
        {
            _ptr = IntPtr.Zero;
        }

        /// <summary>Write bytes into the sync.</summary>
        /// <param name="buffer">The bytes</param>
        public void Write(byte[] buffer)
        {
            if (buffer == null)
                throw new ArgumentNullException("buffer");
            Write(buffer, 0, buffer.Length);
        }

        /// <summary>Write bytes into the sync.</summary>
        /// <param name="buffer">The bytes</param>
        /// <param name="offset">The index of the first byte to write</param>
        /// <param name="count">The number of bytes to write</param>
        public void Write(byte[] buffer, int offset, int count)
        {
            if (buffer == null)
                throw new ArgumentNullException("buffer");
            if (offset < 0 || count < 0 || offset > buffer.Length - count)
                throw new ArgumentOutOfRangeException("count", "The range is outside the buffer.");
            IntPtr writer = CheckValid();
            if (count == 0)
                return;
            GCHandle handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                IntPtr data = new IntPtr(handle.AddrOfPinnedObject().ToInt64() + offset);
                LiteRtLmInvoke.CheckError(
                    LiteRtLmInvoke.litert_lm_model_sync_range_writer_write(writer, data, new UIntPtr((uint)count)),
                    "litert_lm_model_sync_range_writer_write");
            }
            finally
            {
                handle.Free();
            }
        }

        /// <summary>
        /// Record a message for the sync's error. It doesn't fail the fetch: throw an exception from the fetcher as well. Null
        /// clears a message set earlier. (An exception's message is recorded this way for you.)
        /// </summary>
        /// <param name="message">The message, or null</param>
        public void SetError(String message)
        {
            IntPtr writer = CheckValid();
            LiteRtLmInvoke.CheckError(
                LiteRtLmInvoke.litert_lm_model_sync_range_writer_set_error(writer, LiteRtLmInvoke.ToUtf8(message)),
                "litert_lm_model_sync_range_writer_set_error");
        }

        private IntPtr CheckValid()
        {
            if (_ptr == IntPtr.Zero)
                throw new InvalidOperationException("The writer is valid only while the fetcher runs.");
            return _ptr;
        }
    }

    /// <summary>
    /// Settings of a ModelSync (LiteRtLmModelSyncOptions): <see cref="ModelSyncPlan"/>, <see cref="ModelSync.Update"/> and
    /// <see cref="ModelSync.CacheSync"/> take one, or null for the defaults. The C API has no getters: each property returns
    /// the value last set through this object, or null when it was not set (the engine's default).
    /// </summary>
    public class ModelSyncOptions : Emgu.LiteRT.Util.UnmanagedObject
    {
        private double? _fullDownloadThreshold;
        private bool? _clean;
        private bool? _checkDiskSpace;
        private bool? _allowOfflineFallback;

        /// <summary>Create options with the engine's defaults.</summary>
        public ModelSyncOptions()
        {
            LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_options_create(out _ptr), "litert_lm_model_sync_options_create");
        }

        /// <summary>
        /// The share of the model, 0 to 1, that may change before a full download replaces the differential update (the engine's
        /// default is 0.80); 0 turns the fallback off. A value outside [0, 1] or NaN throws.
        /// </summary>
        public double? FullDownloadThreshold
        {
            get { return _fullDownloadThreshold; }
            set
            {
                if (value == null)
                    throw new ArgumentNullException("value", "The value can't be unset; create new options instead.");
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_options_set_full_download_threshold(_ptr, value.Value), "litert_lm_model_sync_options_set_full_download_threshold");
                _fullDownloadThreshold = value;
            }
        }

        /// <summary>Whether to delete the local model before downloading when disk space is short (false by default).</summary>
        public bool? Clean
        {
            get { return _clean; }
            set
            {
                if (value == null)
                    throw new ArgumentNullException("value", "The value can't be unset; create new options instead.");
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_options_set_clean(_ptr, value.Value), "litert_lm_model_sync_options_set_clean");
                _clean = value;
            }
        }

        /// <summary>Whether to check that the disk has room before staging a download (true by default).</summary>
        public bool? CheckDiskSpace
        {
            get { return _checkDiskSpace; }
            set
            {
                if (value == null)
                    throw new ArgumentNullException("value", "The value can't be unset; create new options instead.");
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_options_set_check_disk_space(_ptr, value.Value), "litert_lm_model_sync_options_set_check_disk_space");
                _checkDiskSpace = value;
            }
        }

        /// <summary>
        /// Whether <see cref="ModelSync.CacheSync"/> uses the model already in the cache when the fetcher fails with
        /// <see cref="LiteRtLmStatusCode.Unavailable"/> or <see cref="LiteRtLmStatusCode.DeadlineExceeded"/> (true by default).
        /// </summary>
        public bool? AllowOfflineFallback
        {
            get { return _allowOfflineFallback; }
            set
            {
                if (value == null)
                    throw new ArgumentNullException("value", "The value can't be unset; create new options instead.");
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_options_set_allow_offline_fallback(_ptr, value.Value), "litert_lm_model_sync_options_set_allow_offline_fallback");
                _allowOfflineFallback = value;
            }
        }

        /// <summary>Release the unmanaged options</summary>
        protected override void DisposeObject()
        {
            if (_ptr != IntPtr.Zero)
            {
                LiteRtLmInvoke.litert_lm_model_sync_options_delete(_ptr);
                _ptr = IntPtr.Zero;
            }
        }

        internal static IntPtr PtrOf(ModelSyncOptions options)
        {
            return options == null ? IntPtr.Zero : options._ptr;
        }
    }

    /// <summary>
    /// What it would take to bring a local <c>.litertlm</c> file up to date with a remote one, computed without downloading
    /// the model (LiteRtLmModelSyncPlan): only the remote file's header and section table are fetched. A local file that is
    /// missing, unreadable or has no valid header counts as empty, so everything is to download.
    /// </summary>
    public class ModelSyncPlan : Emgu.LiteRT.Util.UnmanagedObject
    {
        /// <summary>Compute a plan.</summary>
        /// <param name="localModelPath">The local .litertlm file, or null or empty for none</param>
        /// <param name="remoteFetcher">Fetches ranges of the remote file; it is called during this constructor only</param>
        /// <param name="options">The settings, or null for the defaults</param>
        /// <param name="cancellationToken">Stops the plan: the next range isn't fetched, and an <see cref="OperationCanceledException"/> is thrown</param>
        public ModelSyncPlan(String localModelPath, ModelSyncRangeFetcher remoteFetcher, ModelSyncOptions options = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            IntPtr optionsPtr = ModelSyncOptions.PtrOf(options);
            IntPtr plan = IntPtr.Zero;
            ModelSync.Run(remoteFetcher, cancellationToken, "litert_lm_model_sync_plan_create_from_file",
                (callback, userData) =>
                    LiteRtLmInvoke.litert_lm_model_sync_plan_create_from_file(LiteRtLmInvoke.ToUtf8(localModelPath ?? String.Empty), callback, userData, optionsPtr, out plan));
            _ptr = plan;
            GC.KeepAlive(options);
        }

        /// <summary>Whether the local model already matches the remote one: nothing to download.</summary>
        public bool IsUpToDate
        {
            get
            {
                bool value;
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_plan_is_up_to_date(_ptr, out value), "litert_lm_model_sync_plan_is_up_to_date");
                return value;
            }
        }

        /// <summary>The number of bytes to download.</summary>
        public long BytesToDownload
        {
            get
            {
                ulong value;
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_plan_get_bytes_to_download(_ptr, out value), "litert_lm_model_sync_plan_get_bytes_to_download");
                return checked((long)value);
            }
        }

        /// <summary>The number of bytes of the local model that are reused.</summary>
        public long BytesToReuse
        {
            get
            {
                ulong value;
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_plan_get_bytes_to_reuse(_ptr, out value), "litert_lm_model_sync_plan_get_bytes_to_reuse");
                return checked((long)value);
            }
        }

        /// <summary>The size of the remote model in bytes.</summary>
        public long TotalRemoteSize
        {
            get
            {
                ulong value;
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_plan_get_total_remote_size(_ptr, out value), "litert_lm_model_sync_plan_get_total_remote_size");
                return checked((long)value);
            }
        }

        /// <summary>A readable summary of the plan.</summary>
        public String Summary
        {
            get
            {
                IntPtr text;
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_plan_format(_ptr, out text), "litert_lm_model_sync_plan_format");
                return LiteRtLmInvoke.PtrToStringUtf8(text);
            }
        }

        /// <summary>Release the unmanaged plan</summary>
        protected override void DisposeObject()
        {
            if (_ptr != IntPtr.Zero)
            {
                LiteRtLmInvoke.litert_lm_model_sync_plan_delete(_ptr);
                _ptr = IntPtr.Zero;
            }
        }
    }

    /// <summary>
    /// Updates a local <c>.litertlm</c> model from a remote copy by fetching only the sections that changed (LiteRT-LM's
    /// ModelSync, C API 1.1.0). The remote side is a <see cref="ModelSyncRangeFetcher"/>, a function that returns a byte range
    /// (an HTTP range request, a file, a bucket): LiteRT-LM does no networking itself. A library older than C API 1.1.0
    /// throws <see cref="EntryPointNotFoundException"/>.
    /// <code>
    /// ModelSync.Update(localPath, localPath, ModelSyncRangeFetchers.FromFile(otherCopyPath));
    /// </code>
    /// </summary>
    public static class ModelSync
    {
        /// <summary>
        /// Write the remote model to <paramref name="outputModelPath"/>, reusing the unchanged sections of the local one. When the
        /// two paths are the same the file is replaced in place, atomically.
        /// </summary>
        /// <param name="localModelPath">The local .litertlm file to reuse sections of, or null or empty for none</param>
        /// <param name="outputModelPath">Where the synchronized model is written</param>
        /// <param name="remoteFetcher">Fetches ranges of the remote file</param>
        /// <param name="options">The settings, or null for the defaults</param>
        /// <param name="cancellationToken">Stops the update: the next range isn't fetched, and an <see cref="OperationCanceledException"/> is thrown</param>
        public static void Update(String localModelPath, String outputModelPath, ModelSyncRangeFetcher remoteFetcher, ModelSyncOptions options = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (String.IsNullOrEmpty(outputModelPath))
                throw new ArgumentException("An output path is needed", "outputModelPath");
            IntPtr optionsPtr = ModelSyncOptions.PtrOf(options);
            Run(remoteFetcher, cancellationToken, "litert_lm_model_sync_update",
                (callback, userData) =>
                    LiteRtLmInvoke.litert_lm_model_sync_update(LiteRtLmInvoke.ToUtf8(localModelPath ?? String.Empty), LiteRtLmInvoke.ToUtf8(outputModelPath), callback, userData, optionsPtr));
            GC.KeepAlive(options);
        }

        /// <summary>
        /// Bring the cached copy of a model up to date: the file <paramref name="modelId"/> in <paramref name="cacheDirectory"/> is
        /// updated from the remote one (created when it isn't there). When the fetcher can't reach the remote file
        /// (<see cref="LiteRtLmStatusCode.Unavailable"/> or <see cref="LiteRtLmStatusCode.DeadlineExceeded"/>) and
        /// <see cref="ModelSyncOptions.AllowOfflineFallback"/> is on, an existing cached file with a valid header is returned.
        /// A disk without room throws <see cref="LiteRtLmStatusCode.ResourceExhausted"/> unless <see cref="ModelSyncOptions.CheckDiskSpace"/> is off.
        /// </summary>
        /// <param name="cacheDirectory">The folder that holds the cached models; created if missing</param>
        /// <param name="modelId">The model's name in that folder</param>
        /// <param name="remoteFetcher">Fetches ranges of the remote file</param>
        /// <param name="options">The settings, or null for the defaults</param>
        /// <param name="cancellationToken">Stops the sync: the next range isn't fetched, and an <see cref="OperationCanceledException"/> is thrown</param>
        /// <returns>The path of the cached model file</returns>
        public static String CacheSync(String cacheDirectory, String modelId, ModelSyncRangeFetcher remoteFetcher, ModelSyncOptions options = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (String.IsNullOrEmpty(cacheDirectory))
                throw new ArgumentException("A cache folder is needed", "cacheDirectory");
            if (String.IsNullOrEmpty(modelId))
                throw new ArgumentException("A model id is needed", "modelId");
            IntPtr optionsPtr = ModelSyncOptions.PtrOf(options);
            IntPtr result = IntPtr.Zero;
            Run(remoteFetcher, cancellationToken, "litert_lm_model_sync_cache_sync",
                (callback, userData) =>
                    LiteRtLmInvoke.litert_lm_model_sync_cache_sync(LiteRtLmInvoke.ToUtf8(cacheDirectory), LiteRtLmInvoke.ToUtf8(modelId), callback, userData, optionsPtr, out result));
            GC.KeepAlive(options);
            try
            {
                IntPtr path;
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_model_sync_result_get_cached_path(result, out path), "litert_lm_model_sync_result_get_cached_path");
                return LiteRtLmInvoke.PtrToStringUtf8(path);
            }
            finally
            {
                LiteRtLmInvoke.litert_lm_model_sync_result_delete(result);
            }
        }

        // What a native call needs to reach the managed fetcher: kept alive by a GCHandle for the length of the call.
        private sealed class FetchContext
        {
            public ModelSyncRangeFetcher Fetcher;
            public CancellationToken Token;
            public Exception Error;
        }

        // A single delegate instance, kept alive by this static field so the garbage collector can't free it while native code
        // holds the function pointer.
        private static readonly LiteRtLmInvoke.LiteRtLmModelSyncRangeFetcherCallback NativeFetcher = OnNativeFetch;

#if __IOS__
        [ObjCRuntime.MonoPInvokeCallback(typeof(LiteRtLmInvoke.LiteRtLmModelSyncRangeFetcherCallback))]
#elif UNITY_ANDROID || UNITY_IOS || UNITY_EDITOR || UNITY_STANDALONE
        [AOT.MonoPInvokeCallback(typeof(LiteRtLmInvoke.LiteRtLmModelSyncRangeFetcherCallback))]
#endif
        private static LiteRtLmStatusCode OnNativeFetch(ulong offset, ulong length, IntPtr writerPtr, IntPtr userData)
        {
            // An exception must never propagate back into LiteRT-LM's native frames.
            try
            {
                FetchContext context = GCHandle.FromIntPtr(userData).Target as FetchContext;
                if (context == null)
                    return LiteRtLmStatusCode.Internal;
                if (context.Token.IsCancellationRequested)
                {
                    context.Error = new OperationCanceledException(context.Token);
                    return LiteRtLmStatusCode.Cancelled;
                }
                var writer = new ModelSyncRangeWriter(writerPtr);
                try
                {
                    context.Fetcher(checked((long)offset), checked((long)length), writer);
                    return LiteRtLmStatusCode.Ok;
                }
                catch (Exception e)
                {
                    context.Error = e;
                    try { writer.SetError(e.Message); } catch (Exception) { }
                    return StatusOf(e);
                }
                finally
                {
                    writer.Invalidate();
                }
            }
            catch (Exception)
            {
                return LiteRtLmStatusCode.Unknown;
            }
        }

        private static LiteRtLmStatusCode StatusOf(Exception e)
        {
            LiteRtLmException lm = e as LiteRtLmException;
            if (lm != null && lm.Status != LiteRtLmStatusCode.Ok)
                return lm.Status;
            if (e is OperationCanceledException)
                return LiteRtLmStatusCode.Cancelled;
            if (e is TimeoutException)
                return LiteRtLmStatusCode.DeadlineExceeded;
            return LiteRtLmStatusCode.Unknown;
        }

        // Make the managed fetcher reachable from native code for the length of `call`, then turn a failure into an exception
        // (the fetcher's own failure says so; a cancellation is an OperationCanceledException).
        internal static void Run(ModelSyncRangeFetcher fetcher, CancellationToken cancellationToken, String functionName,
            Func<LiteRtLmInvoke.LiteRtLmModelSyncRangeFetcherCallback, IntPtr, LiteRtLmStatusCode> call)
        {
            if (fetcher == null)
                throw new ArgumentNullException("fetcher");
            cancellationToken.ThrowIfCancellationRequested();
            var context = new FetchContext { Fetcher = fetcher, Token = cancellationToken };
            GCHandle handle = GCHandle.Alloc(context);
            LiteRtLmStatusCode status;
            try
            {
                status = call(NativeFetcher, GCHandle.ToIntPtr(handle));
                if (status != LiteRtLmStatusCode.Ok)
                {
                    // Right after the call, on this thread: the message LiteRT-LM recorded is thread-local.
                    try
                    {
                        LiteRtLmInvoke.CheckError(status, functionName);
                    }
                    catch (LiteRtLmException e)
                    {
                        if (context.Error is OperationCanceledException && cancellationToken.IsCancellationRequested)
                            throw new OperationCanceledException(cancellationToken);
                        if (context.Error != null)
                            throw new LiteRtLmException(e.Status, functionName, e.ErrorMessage + " (the fetcher failed: " + context.Error.GetType().Name + ": " + context.Error.Message + ")");
                        throw;
                    }
                }
            }
            finally
            {
                handle.Free();
            }
        }
    }

    /// <summary>Ready-made <see cref="ModelSyncRangeFetcher"/>s.</summary>
    public static class ModelSyncRangeFetchers
    {
        /// <summary>
        /// Reads the ranges from a local file: the "remote" model is another copy on disk (a mounted share, a downloaded file).
        /// Also what tests use. A range past the end of the file fails with <see cref="LiteRtLmStatusCode.OutOfRange"/>.
        /// </summary>
        /// <param name="path">The file</param>
        public static ModelSyncRangeFetcher FromFile(String path)
        {
            if (String.IsNullOrEmpty(path))
                throw new ArgumentException("A path is needed", "path");
            return (offset, length, writer) =>
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (offset < 0 || length < 0 || offset > stream.Length - length)
                        throw new LiteRtLmException(LiteRtLmStatusCode.OutOfRange, "ModelSyncRangeFetchers.FromFile",
                            "The range [" + offset + ", " + (offset + length) + ") is past the end of " + stream.Length + " bytes.");
                    stream.Seek(offset, SeekOrigin.Begin);
                    byte[] buffer = new byte[(int)Math.Min(length, 1 << 20)];
                    long remaining = length;
                    while (remaining > 0)
                    {
                        int read = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                        if (read <= 0)
                            throw new LiteRtLmException(LiteRtLmStatusCode.DataLoss, "ModelSyncRangeFetchers.FromFile", "The file ended early.");
                        writer.Write(buffer, 0, read);
                        remaining -= read;
                    }
                }
            };
        }
    }

    public static partial class LiteRtLmInvoke
    {
        [UnmanagedFunctionPointer(LiteRtLmCallingConvention)]
        internal delegate LiteRtLmStatusCode LiteRtLmModelSyncRangeFetcherCallback(ulong offset, ulong length, IntPtr writer, IntPtr userData);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_range_writer_write(IntPtr writer, IntPtr data, UIntPtr size);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_range_writer_set_error(IntPtr writer, byte[] message);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_options_create(out IntPtr options);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern void litert_lm_model_sync_options_delete(IntPtr options);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_options_set_full_download_threshold(IntPtr options, double threshold);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_options_set_clean(IntPtr options, [MarshalAs(BoolMarshalType)] bool clean);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_options_set_check_disk_space(IntPtr options, [MarshalAs(BoolMarshalType)] bool checkDiskSpace);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_options_set_allow_offline_fallback(IntPtr options, [MarshalAs(BoolMarshalType)] bool allowOfflineFallback);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_plan_create_from_file(
            byte[] localModelPath, LiteRtLmModelSyncRangeFetcherCallback remoteFetcher, IntPtr userData, IntPtr options, out IntPtr plan);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern void litert_lm_model_sync_plan_delete(IntPtr plan);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_plan_is_up_to_date(IntPtr plan, [MarshalAs(BoolMarshalType)] out bool isUpToDate);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_plan_get_bytes_to_download(IntPtr plan, out ulong bytes);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_plan_get_bytes_to_reuse(IntPtr plan, out ulong bytes);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_plan_get_total_remote_size(IntPtr plan, out ulong bytes);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_plan_format(IntPtr plan, out IntPtr formattedString);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_update(
            byte[] localModelPath, byte[] outputModelPath, LiteRtLmModelSyncRangeFetcherCallback remoteFetcher, IntPtr userData, IntPtr options);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_cache_sync(
            byte[] cacheDir, byte[] modelId, LiteRtLmModelSyncRangeFetcherCallback remoteFetcher, IntPtr userData, IntPtr options, out IntPtr result);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern void litert_lm_model_sync_result_delete(IntPtr result);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_model_sync_result_get_cached_path(IntPtr result, out IntPtr cachedPath);
    }
}
