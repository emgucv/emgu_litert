//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Emgu.LiteRT.LM
{
    /// <summary>
    /// NVIDIA's TensorRT-RTX through LiteRT-LM's NPU backend, on Windows x64 with an NVIDIA RTX GPU: LiteRT's NVIDIA compiler
    /// plugin compiles the model into TensorRT-RTX engines on its first load (minutes; cached), and its dispatch library runs
    /// them. On an RTX 3070 Gemma 4 E2B decoded 3.5-4x faster than on WebGPU (platforms/windows/README.windows-tensorrt.md).
    /// </summary>
    /// <remarks>
    /// Needs, all found by <see cref="Find"/>:
    /// <list type="bullet">
    /// <item>the two plugins (<see cref="CompilerPluginFile"/>, <see cref="DispatchLibraryFile"/>; LiteRT on Windows only finds
    /// them with the .so extension), which platforms/windows/bazel_build_litert.ps1 builds into lib\runtimes\win-x64\nvidia;</item>
    /// <item>NVIDIA's tensorrt_rtx_1_7.dll (the TensorRT-RTX 1.7 SDK) and cudart64_12.dll (CUDA 12), next to the plugins or the
    /// app, or in the SDKs' folders (TENSORRT_RTX_ROOT, CUDA_PATH_V12_9): they are loaded from there by their full paths, so the
    /// plugins' own loads of them find them;</item>
    /// <item>a liblitert-lm that can set the compiler plugin folder (<see cref="LiteRtLmInvoke.SupportsCompilerLibDir"/>: Emgu's
    /// Windows build).</item>
    /// </list>
    /// The plugins read their settings with the C runtime's getenv, which doesn't see variables .NET sets after the process
    /// started: <see cref="Configure"/> sets them through the C runtime (ucrtbase's _putenv_s; the plugins use that shared
    /// runtime). They are process-wide: one TensorRT-RTX engine at a time.
    /// </remarks>
    public static class NvidiaTensorRt
    {
        /// <summary>LiteRT's NVIDIA compiler plugin</summary>
        public const String CompilerPluginFile = "libLiteRtCompilerPlugin_Nvidia.so";

        /// <summary>LiteRT's NVIDIA dispatch library</summary>
        public const String DispatchLibraryFile = "libLiteRtDispatch_Nvidia.so";

        /// <summary>NVIDIA's TensorRT-RTX runtime (the TensorRT-RTX 1.7 SDK's bin)</summary>
        public const String TensorRtLibraryFile = "tensorrt_rtx_1_7.dll";

        /// <summary>The CUDA 12 runtime (CUDA 12.9's bin)</summary>
        public const String CudaRuntimeFile = "cudart64_12.dll";

        /// <summary>
        /// What <see cref="Find"/> found: the plugins' folder and NVIDIA's two DLLs, or why TensorRT-RTX can't run.
        /// </summary>
        public sealed class Installation
        {
            /// <summary>The folder of the two plugins, for EngineSettings.LitertDispatchLibDir and LitertCompilerLibDir; null if not found</summary>
            public String PluginFolder { get; internal set; }

            /// <summary>The full path of tensorrt_rtx_1_7.dll; null if not found</summary>
            public String TensorRtLibrary { get; internal set; }

            /// <summary>The full path of cudart64_12.dll; null if not found</summary>
            public String CudaRuntime { get; internal set; }

            /// <summary>Why TensorRT-RTX can't run here, or null if everything was found</summary>
            public String Problem { get; internal set; }

            /// <summary>True if everything was found</summary>
            public bool IsAvailable { get { return Problem == null; } }
        }

        private static Installation _found;

        /// <summary>
        /// Find the plugins and NVIDIA's DLLs (cached after the first call), and check that liblitert-lm can use them.
        /// </summary>
        /// <param name="extraFolders">More folders to look in first, e.g. the app's own plugin folder</param>
        /// <returns>What was found; Installation.Problem says what is missing</returns>
        public static Installation Find(params String[] extraFolders)
        {
            if (_found != null && (extraFolders == null || extraFolders.Length == 0))
                return _found;
            Installation result = new Installation();
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            {
                result.Problem = "NVIDIA TensorRT-RTX runs on Windows x64 only";
                return Remember(result, extraFolders);
            }
            List<String> folders = new List<String>();
            if (extraFolders != null)
                folders.AddRange(extraFolders);
            String app = AppContext.BaseDirectory;
            folders.Add(app);
            folders.Add(Path.Combine(app, "nvidia"));
            folders.Add(Path.Combine(app, "runtimes", "win-x64", "native"));
            folders.Add(Path.Combine(app, "runtimes", "win-x64", "nvidia"));
            foreach (String folder in folders)
            {
                if (!String.IsNullOrEmpty(folder) && File.Exists(Path.Combine(folder, CompilerPluginFile)) && File.Exists(Path.Combine(folder, DispatchLibraryFile)))
                {
                    result.PluginFolder = Path.GetFullPath(folder);
                    break;
                }
            }
            if (result.PluginFolder == null)
            {
                result.Problem = String.Format("the NVIDIA plugins ({0}, {1}) aren't in the app", CompilerPluginFile, DispatchLibraryFile);
                return Remember(result, extraFolders);
            }
            List<String> dllFolders = new List<String> { result.PluginFolder, app };
            String trtRoot = Environment.GetEnvironmentVariable("TENSORRT_RTX_ROOT");
            if (!String.IsNullOrEmpty(trtRoot))
                dllFolders.Add(Path.Combine(trtRoot, "bin"));
            // CUDA 12.9's installer sets CUDA_PATH_V12_9 (a process started before it doesn't see it: its default folder too).
            String cudaRoot = Environment.GetEnvironmentVariable("CUDA_PATH_V12_9");
            if (!String.IsNullOrEmpty(cudaRoot))
                dllFolders.Add(Path.Combine(cudaRoot, "bin"));
            dllFolders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA GPU Computing Toolkit", "CUDA", "v12.9", "bin"));
            result.TensorRtLibrary = FirstExisting(dllFolders, TensorRtLibraryFile);
            result.CudaRuntime = FirstExisting(dllFolders, CudaRuntimeFile);
            if (result.TensorRtLibrary == null)
                result.Problem = String.Format("{0} (NVIDIA's TensorRT-RTX 1.7 SDK) wasn't found next to the app or in TENSORRT_RTX_ROOT", TensorRtLibraryFile);
            else if (result.CudaRuntime == null)
                result.Problem = String.Format("{0} (CUDA 12) wasn't found next to the app, in CUDA_PATH_V12_9 or in CUDA 12.9's default folder", CudaRuntimeFile);
            else if (!LiteRtLmInvoke.SupportsCompilerLibDir)
                result.Problem = "this liblitert-lm can't set the compiler plugin folder (Emgu's Windows build adds it)";
            // CUDA's driver API, installed with NVIDIA's display driver only (cudart64_12.dll loads without it).
            else if (LoadLibraryW("nvcuda.dll") == IntPtr.Zero)
                result.Problem = "no NVIDIA driver (nvcuda.dll): TensorRT-RTX needs an NVIDIA RTX GPU";
            else if (LoadLibraryW(result.CudaRuntime) == IntPtr.Zero)
                result.Problem = String.Format("{0} doesn't load (error {1})", result.CudaRuntime, Marshal.GetLastWin32Error());
            else if (LoadLibraryW(result.TensorRtLibrary) == IntPtr.Zero)
                result.Problem = String.Format("{0} doesn't load (error {1})", result.TensorRtLibrary, Marshal.GetLastWin32Error());
            // Both stay loaded (never freed): the plugins' loads by name find them.
            return Remember(result, extraFolders);
        }

        private static Installation Remember(Installation result, String[] extraFolders)
        {
            if (extraFolders == null || extraFolders.Length == 0)
                _found = result;
            return result;
        }

        private static String FirstExisting(IEnumerable<String> folders, String file)
        {
            foreach (String folder in folders)
            {
                String path = Path.Combine(folder, file);
                if (File.Exists(path))
                    return Path.GetFullPath(path);
            }
            return null;
        }

        /// <summary>
        /// Set up engine settings with the NPU backend for TensorRT-RTX: the plugin folders, and NVIDIA's settings (as their own
        /// benchmark, litert/vendors/nvidia/benchmark: bf16 activations, the shared weight store) with the engine caches in
        /// <paramref name="cacheFolder"/> (one per model: 220 MB for Gemma 4 E2B, 390 MB for E4B; the first load compiles
        /// the engines, minutes). The first reply on a machine is slow too (65-69 s for E4B on an RTX 3070, then 4-8 s): CUDA
        /// translates NVIDIA's kernels for the GPU, kept in NVIDIA's cache for every later start.
        /// </summary>
        /// <remarks>
        /// Release the engine (dispose the model) before the app exits: TensorRT-RTX saves its runtime cache then, and only
        /// then. Without it Gemma 4 E4B took ~105 s to load at every start, with it 9 s (Emgu.LiteRT.LM.Maui's ChatPage
        /// releases an idle model when its window closes).
        /// </remarks>
        /// <remarks>
        /// CUDA's own kernel cache stays where NVIDIA's driver keeps it (%APPDATA%\NVIDIA\ComputeCache, shared by every CUDA
        /// program): CUDA reads CUDA_CACHE_PATH once per process, so a folder per model would have held every model's kernels
        /// after a switch.
        /// </remarks>
        /// <param name="settings">Engine settings created with the "npu" backend</param>
        /// <param name="modelPath">The model file (the plugin's cache lookup is keyed by it)</param>
        /// <param name="cacheFolder">The folder for this model's TensorRT-RTX engines and runtime cache; created if missing</param>
        /// <param name="partitionPolicy">NVIDIA's partition policy for the model: "gemma4" for Gemma 4</param>
        /// <exception cref="NotSupportedException">If <see cref="Find"/> found something missing</exception>
        public static void Configure(EngineSettings settings, String modelPath, String cacheFolder, String partitionPolicy = "gemma4")
        {
            Installation found = Find();
            if (!found.IsAvailable)
                throw new NotSupportedException("NVIDIA TensorRT-RTX isn't available: " + found.Problem);
            String aot = Path.Combine(cacheFolder, "aot");
            String runtime = Path.Combine(cacheFolder, "runtime");
            Directory.CreateDirectory(aot);
            Directory.CreateDirectory(runtime);
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_PARTITION_POLICY", partitionPolicy);
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_FP16_ACTIVATIONS", "bf16");
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_PREDEQUANTIZE_FC_WEIGHTS", "cuda_gemv");
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_SHARED_WEIGHTS", "1");
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_WEIGHT_STORE", "1");
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_JIT_HANDLE", "0");
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_AOT_MODEL_PATH", Path.GetFullPath(modelPath));
            SetNativeEnvironment("LITERT_NVIDIA_TENSORRT_AOT_CACHE_DIR", aot);
            SetNativeEnvironment("LITERT_NVIDIA_DISPATCH_RUNTIME_CACHE_DIR", runtime);
            SetNativeEnvironment("LITERT_NVIDIA_DISPATCH_SHARED_WEIGHT_SEGMENTS", "1");
            SetNativeEnvironment("LITERT_NVIDIA_DISPATCH_LAZY_AOT_ENGINES", "0");
            SetNativeEnvironment("LITERT_NVIDIA_MEMORY_PROFILE", "0");
            settings.LitertDispatchLibDir = found.PluginFolder;
            settings.LitertCompilerLibDir = found.PluginFolder;
        }

        // Both copies of the environment: Windows' (SetEnvironmentVariable, what .NET and LoadLibrary see) and the C runtime's
        // (_wputenv_s: what getenv, i.e. the plugins, see).
        private static void SetNativeEnvironment(String name, String value)
        {
            Environment.SetEnvironmentVariable(name, value);
            int error = _wputenv_s(name, value);
            if (error != 0)
                throw new InvalidOperationException(String.Format("_wputenv_s({0}) failed: {1}", name, error));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(String fileName);

        // The wide form: paths may have any characters; the C runtime updates its narrow copy (getenv's) too.
        [DllImport("ucrtbase.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern int _wputenv_s(String name, String value);
    }
}
