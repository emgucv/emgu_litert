//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Runtime.InteropServices;

namespace Emgu.LiteRT.LM
{
    /// <summary>
    /// The settings an Engine is created from (LiteRtLmEngineSettings): the model file, the backends and the
    /// runtime options.
    /// </summary>
    /// <remarks>The C API has no getters, so the properties return the values last set through this object
    /// (the type's default value before that, not LiteRT-LM's own default).</remarks>
    public class EngineSettings : Emgu.LiteRT.Util.UnmanagedObject
    {
        private int _maxNumTokens;
        private int _numThreads;
        private int _audioNumThreads;
        private bool _parallelFileSectionLoading;
        private int _maxNumImages;
        private int _maxVisionTokensPerImage;
        private String _cacheDir;
        private String _litertDispatchLibDir;
        private String _litertCompilerLibDir;
        private ActivationDataType _activationDataType;
        private int _prefillChunkSize;
        private bool _enableYnnpack;
        private bool _benchmarkEnabled;
        private int _numPrefillTokens;
        private int _numDecodeTokens;
        private bool _enableSpeculativeDecoding;
        private int _gpuDecodeStepsPerSync;
        private bool _gpuWaitForWeightUploads;
        private bool _useRingbuffersLocalAttention;
        private int _loraRank;
        private int[] _supportedLoraRanks;
        private int _audioLoraRank;
        private int[] _supportedAudioLoraRanks;
        private bool _gpuEnableMetalResidencySet;
        private String[] _selectedSignatures;
        private bool _enableDebugger;
        private bool _singleThreadedExecution;
        private SpeculativeDecodingMode? _speculativeDecoding;

        /// <summary>
        /// Create the engine settings for a model file.
        /// </summary>
        /// <param name="modelPath">The path of the .litertlm model file</param>
        /// <param name="backend">The main backend, e.g. "cpu", "gpu" or "npu"</param>
        /// <param name="visionBackend">The vision backend, or null if not used</param>
        /// <param name="audioBackend">The audio backend, or null if not used</param>
        public EngineSettings(String modelPath, String backend = "cpu", String visionBackend = null, String audioBackend = null)
        {
            if (modelPath == null)
                throw new ArgumentNullException("modelPath");
            ModelPath = modelPath;
            Backend = backend;
            VisionBackend = visionBackend;
            AudioBackend = audioBackend;
            LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_create(LiteRtLmInvoke.ToUtf8(modelPath),
                    LiteRtLmInvoke.ToUtf8(backend),
                    LiteRtLmInvoke.ToUtf8(visionBackend),
                    LiteRtLmInvoke.ToUtf8(audioBackend), out _ptr), "litert_lm_engine_settings_create");
        }

        private EngineSettings(String modelPath, String backend, String visionBackend, String audioBackend, IntPtr ptr)
        {
            ModelPath = modelPath;
            Backend = backend;
            VisionBackend = visionBackend;
            AudioBackend = audioBackend;
            _ptr = ptr;
        }

        /// <summary>
        /// Create the engine settings for a model read from an open file descriptor, e.g. one an Android content
        /// URI or ParcelFileDescriptor gives (ParcelFileDescriptor.DetachFd). LiteRT-LM takes ownership of the
        /// descriptor and closes it when done: don't close it yourself, even if this throws after the call was made.
        /// </summary>
        /// <param name="fd">The file descriptor of the .litertlm model, open for reading</param>
        /// <param name="backend">The main backend, e.g. "cpu", "gpu" or "npu"</param>
        /// <param name="visionBackend">The vision backend, or null if not used</param>
        /// <param name="audioBackend">The audio backend, or null if not used</param>
        /// <returns>The settings (ModelPath is null)</returns>
        public static EngineSettings FromFileDescriptor(int fd, String backend = "cpu", String visionBackend = null, String audioBackend = null)
        {
            if (fd < 0)
                throw new ArgumentOutOfRangeException("fd");
            IntPtr ptr;
            LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_create_from_raw_file_descriptor(fd,
                LiteRtLmInvoke.ToUtf8(backend), LiteRtLmInvoke.ToUtf8(visionBackend), LiteRtLmInvoke.ToUtf8(audioBackend), out ptr),
                "litert_lm_engine_settings_create_from_raw_file_descriptor");
            return new EngineSettings(null, backend, visionBackend, audioBackend, ptr);
        }

        /// <summary>
        /// The path of the model file
        /// </summary>
        public String ModelPath { get; }

        /// <summary>
        /// The main backend
        /// </summary>
        public String Backend { get; }

        /// <summary>
        /// The vision backend, or null if not used
        /// </summary>
        public String VisionBackend { get; }

        /// <summary>
        /// The audio backend, or null if not used
        /// </summary>
        public String AudioBackend { get; }

        /// <summary>
        /// The maximum number of tokens (the context size)
        /// </summary>
        public int MaxNumTokens
        {
            get { return _maxNumTokens; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_max_num_tokens(_ptr, value), "litert_lm_engine_settings_set_max_num_tokens"); _maxNumTokens = value; }
        }

        /// <summary>
        /// The number of CPU threads
        /// </summary>
        public int NumThreads
        {
            get { return _numThreads; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_num_threads(_ptr, value), "litert_lm_engine_settings_set_num_threads"); _numThreads = value; }
        }

        /// <summary>
        /// The number of CPU threads of the audio executor
        /// </summary>
        public int AudioNumThreads
        {
            get { return _audioNumThreads; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_audio_num_threads(_ptr, value), "litert_lm_engine_settings_set_audio_num_threads"); _audioNumThreads = value; }
        }

        /// <summary>
        /// Whether to load the sections of the model file in parallel
        /// </summary>
        public bool ParallelFileSectionLoading
        {
            get { return _parallelFileSectionLoading; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_parallel_file_section_loading(_ptr, value), "litert_lm_engine_settings_set_parallel_file_section_loading"); _parallelFileSectionLoading = value; }
        }

        /// <summary>
        /// The maximum number of images per prompt
        /// </summary>
        public int MaxNumImages
        {
            get { return _maxNumImages; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_max_num_images(_ptr, value), "litert_lm_engine_settings_set_max_num_images"); _maxNumImages = value; }
        }

        /// <summary>
        /// The maximum number of vision tokens per image
        /// </summary>
        public int MaxVisionTokensPerImage
        {
            get { return _maxVisionTokensPerImage; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_max_vision_tokens_per_image(_ptr, value), "litert_lm_engine_settings_set_max_vision_tokens_per_image"); _maxVisionTokensPerImage = value; }
        }

        /// <summary>
        /// The folder where compiled model caches are stored
        /// </summary>
        public String CacheDir
        {
            get { return _cacheDir; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_cache_dir(_ptr, LiteRtLmInvoke.ToUtf8(value)), "litert_lm_engine_settings_set_cache_dir"); _cacheDir = value; }
        }

        /// <summary>
        /// The folder of the LiteRT dispatch (NPU) libraries
        /// </summary>
        public String LitertDispatchLibDir
        {
            get { return _litertDispatchLibDir; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_litert_dispatch_lib_dir(_ptr, LiteRtLmInvoke.ToUtf8(value)), "litert_lm_engine_settings_set_litert_dispatch_lib_dir"); _litertDispatchLibDir = value; }
        }

        /// <summary>
        /// The folder of the LiteRT compiler plugins, for the NPU backend: LiteRT compiles a model that carries no
        /// ahead-of-time NPU code for the NPU with the plugin it finds there (e.g. NVIDIA's TensorRT-RTX plugin,
        /// <see cref="NvidiaTensorRt"/>); without it such a model runs on the CPU.
        /// </summary>
        /// <remarks>
        /// Not in LiteRT-LM's C API: the Windows and Ubuntu builds add it (platforms/windows/litert_lm_patches/compiler-lib-dir.patch).
        /// Setting it with another liblitert-lm throws NotSupportedException; <see cref="LiteRtLmInvoke.SupportsCompilerLibDir"/>
        /// tells beforehand.
        /// </remarks>
        public String LitertCompilerLibDir
        {
            get { return _litertCompilerLibDir; }
            set
            {
                if (!LiteRtLmInvoke.SupportsCompilerLibDir)
                    throw new NotSupportedException("This liblitert-lm can't set the compiler plugin folder: only Emgu's Windows and Ubuntu builds add that to LiteRT-LM's C API (platforms/windows/litert_lm_patches/compiler-lib-dir.patch).");
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_litert_compiler_lib_dir(_ptr, LiteRtLmInvoke.ToUtf8(value)), "litert_lm_engine_settings_set_litert_compiler_lib_dir");
                _litertCompilerLibDir = value;
            }
        }

        /// <summary>
        /// The activation data type
        /// </summary>
        public ActivationDataType ActivationDataType
        {
            get { return _activationDataType; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_activation_data_type(_ptr, value), "litert_lm_engine_settings_set_activation_data_type"); _activationDataType = value; }
        }

        /// <summary>
        /// The number of tokens prefilled in one chunk
        /// </summary>
        public int PrefillChunkSize
        {
            get { return _prefillChunkSize; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_prefill_chunk_size(_ptr, value), "litert_lm_engine_settings_set_prefill_chunk_size"); _prefillChunkSize = value; }
        }

        /// <summary>
        /// Whether to use the YNNPACK CPU backend
        /// </summary>
        public bool EnableYnnpack
        {
            get { return _enableYnnpack; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_enable_ynnpack(_ptr, value), "litert_lm_engine_settings_set_enable_ynnpack"); _enableYnnpack = value; }
        }

        /// <summary>
        /// Whether benchmarking is enabled (see Session.GetBenchmarkInfo)
        /// </summary>
        public bool BenchmarkEnabled
        {
            get { return _benchmarkEnabled; }
        }

        /// <summary>
        /// Enable benchmarking, so Session.GetBenchmarkInfo and Conversation.GetBenchmarkInfo return timings.
        /// </summary>
        public void EnableBenchmark()
        {
            LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_enable_benchmark(_ptr), "litert_lm_engine_settings_enable_benchmark");
            _benchmarkEnabled = true;
        }

        /// <summary>
        /// The number of prefill tokens used when benchmarking
        /// </summary>
        public int NumPrefillTokens
        {
            get { return _numPrefillTokens; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_num_prefill_tokens(_ptr, value), "litert_lm_engine_settings_set_num_prefill_tokens"); _numPrefillTokens = value; }
        }

        /// <summary>
        /// The number of decode tokens used when benchmarking
        /// </summary>
        public int NumDecodeTokens
        {
            get { return _numDecodeTokens; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_num_decode_tokens(_ptr, value), "litert_lm_engine_settings_set_num_decode_tokens"); _numDecodeTokens = value; }
        }

        /// <summary>
        /// Whether to use speculative decoding, if the model supports it
        /// </summary>
        [Obsolete("Use SpeculativeDecoding (litert_lm_engine_settings_set_enable_speculative_decoding is deprecated in LiteRT-LM's C API 1.0.0).")]
        public bool EnableSpeculativeDecoding
        {
            get { return _enableSpeculativeDecoding; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_enable_speculative_decoding(_ptr, value), "litert_lm_engine_settings_set_enable_speculative_decoding"); _enableSpeculativeDecoding = value; }
        }

        /// <summary>
        /// How every session of the engine uses speculative decoding (e.g. MTP), if the model supports it
        /// (LoadedFile.HasSpeculativeDecodingSupport); null until set (the engine's default). A SessionConfig can
        /// override it for one session.
        /// </summary>
        public SpeculativeDecodingMode? SpeculativeDecoding
        {
            get { return _speculativeDecoding; }
            set
            {
                if (value == null)
                    throw new ArgumentNullException("value", "Speculative decoding can't be unset; create new settings instead.");
                using (SpeculativeDecodingConfig config = new SpeculativeDecodingConfig(value.Value))
                    LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_speculative_decoding_config(_ptr, config), "litert_lm_engine_settings_set_speculative_decoding_config");
                _speculativeDecoding = value;
            }
        }

        /// <summary>
        /// Set how every session of the engine uses speculative decoding from a whole config: its mode and, since LiteRT-LM v0.20.1 (C API
        /// 1.1.0), its <see cref="SpeculativeDecodingConfig.Lenience"/>. The config is copied, so it can be disposed afterwards;
        /// <see cref="SpeculativeDecoding"/> then returns its mode. Without a mode in the config only the other fields are set.
        /// </summary>
        /// <param name="config">The config</param>
        public void SetSpeculativeDecoding(SpeculativeDecodingConfig config)
        {
            if (config == null)
                throw new ArgumentNullException("config");
            LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_speculative_decoding_config(_ptr, config), "litert_lm_engine_settings_set_speculative_decoding_config");
            if (config.Mode.HasValue)
                _speculativeDecoding = config.Mode;
        }

        /// <summary>
        /// Whether the engine runs its work only while a caller drives it, on that caller's thread, instead of on its
        /// own threads. Conversation streaming then completes inside SendMessageStreamAsync (which calls
        /// Conversation.WaitUntilDone).
        /// </summary>
        public bool SingleThreadedExecution
        {
            get { return _singleThreadedExecution; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_single_threaded_execution(_ptr, value), "litert_lm_engine_settings_set_single_threaded_execution"); _singleThreadedExecution = value; }
        }

        /// <summary>
        /// The number of GPU decode steps between synchronizations
        /// </summary>
        public int GpuDecodeStepsPerSync
        {
            get { return _gpuDecodeStepsPerSync; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_gpu_decode_steps_per_sync(_ptr, value), "litert_lm_engine_settings_set_gpu_decode_steps_per_sync"); _gpuDecodeStepsPerSync = value; }
        }

        /// <summary>
        /// Whether to wait for the GPU weight uploads to finish when creating the engine
        /// </summary>
        public bool GpuWaitForWeightUploads
        {
            get { return _gpuWaitForWeightUploads; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_gpu_wait_for_weight_uploads(_ptr, value), "litert_lm_engine_settings_set_gpu_wait_for_weight_uploads"); _gpuWaitForWeightUploads = value; }
        }

        /// <summary>
        /// Whether to use ring buffers for local attention
        /// </summary>
        public bool UseRingbuffersLocalAttention
        {
            get { return _useRingbuffersLocalAttention; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_use_ringbuffers_local_attention(_ptr, value), "litert_lm_engine_settings_set_use_ringbuffers_local_attention"); _useRingbuffersLocalAttention = value; }
        }

        /// <summary>
        /// The LoRA rank
        /// </summary>
        public int LoraRank
        {
            get { return _loraRank; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_lora_rank(_ptr, value), "litert_lm_engine_settings_set_lora_rank"); _loraRank = value; }
        }

        /// <summary>
        /// The supported LoRA ranks
        /// </summary>
        public int[] SupportedLoraRanks
        {
            get { return _supportedLoraRanks; }
            set
            {
                int[] ranks = value ?? new int[0];
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_supported_lora_ranks(_ptr, ranks, new UIntPtr((uint)ranks.Length)),
                    "litert_lm_engine_settings_set_supported_lora_ranks");
                _supportedLoraRanks = value;
            }
        }

        /// <summary>
        /// The audio LoRA rank
        /// </summary>
        public int AudioLoraRank
        {
            get { return _audioLoraRank; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_audio_lora_rank(_ptr, value), "litert_lm_engine_settings_set_audio_lora_rank"); _audioLoraRank = value; }
        }

        /// <summary>
        /// The supported audio LoRA ranks
        /// </summary>
        public int[] SupportedAudioLoraRanks
        {
            get { return _supportedAudioLoraRanks; }
            set
            {
                int[] ranks = value ?? new int[0];
                LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_supported_audio_lora_ranks(_ptr, ranks, new UIntPtr((uint)ranks.Length)),
                    "litert_lm_engine_settings_set_supported_audio_lora_ranks");
                _supportedAudioLoraRanks = value;
            }
        }

        /// <summary>
        /// Whether to use a Metal residency set for the GPU weights (Apple platforms)
        /// </summary>
        public bool GpuEnableMetalResidencySet
        {
            get { return _gpuEnableMetalResidencySet; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_gpu_enable_metal_residency_set(_ptr, value), "litert_lm_engine_settings_set_gpu_enable_metal_residency_set"); _gpuEnableMetalResidencySet = value; }
        }

        /// <summary>
        /// The main model's signatures the engine may use (e.g. "decode" and "prefill_128"), or null for all of them (the
        /// default): LiteRT-LM's --selected_signatures, in its C API since v0.20.1 (1.1.0; before that it was set through
        /// omniextern). It must include "decode" and a prefill signature (and "verify" when speculative decoding is used),
        /// or the engine fails to load. A long prompt is then prefilled in more, smaller pieces, but only the smaller
        /// signature's buffers are kept: Gemma 4 E2B on the GPU keeps ~740 MB more once any prompt of 512 tokens or more has
        /// taken its prefill_1024. The selection can't be cleared once set: LiteRT-LM rejects an empty list.
        /// </summary>
        public String[] SelectedSignatures
        {
            get { return _selectedSignatures; }
            set
            {
                String[] names = value ?? new String[0];
                if (names.Length == 0)
                {
                    if (_selectedSignatures != null && _selectedSignatures.Length > 0)
                        throw new InvalidOperationException("LiteRT-LM can't clear the selected signatures; create new settings instead.");
                    _selectedSignatures = value;
                    return;
                }
                IntPtr[] utf8 = new IntPtr[names.Length];
                try
                {
                    for (int i = 0; i < names.Length; i++)
                    {
                        byte[] bytes = LiteRtLmInvoke.ToUtf8(names[i]);
                        utf8[i] = Marshal.AllocHGlobal(bytes.Length);
                        Marshal.Copy(bytes, 0, utf8[i], bytes.Length);
                    }
                    LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_engine_settings_set_selected_signatures(_ptr, utf8, new UIntPtr((uint)names.Length)),
                        "litert_lm_engine_settings_set_selected_signatures");
                }
                finally
                {
                    foreach (IntPtr name in utf8)
                        if (name != IntPtr.Zero)
                            Marshal.FreeHGlobal(name);
                }
                _selectedSignatures = value;
            }
        }

        /// <summary>
        /// Whether the engine writes the debugger's captures (per-token traces and, on the CPU and GPU, intermediate
        /// activations) under cache_dir/litert_lm_debugger/&lt;session id&gt; (LiteRT-LM v0.20.1, C API 1.1.0; off by
        /// default). A cache folder must be set (not ":memory" or ":nocache") or engine creation fails. WARNING: the
        /// captures hold the decoded text and activations computed from the prompt, unencrypted, and the engine never
        /// deletes them: use it for development only, and delete the folder.
        /// </summary>
        public bool EnableDebugger
        {
            get { return _enableDebugger; }
            set { LiteRtLmInvoke.CheckError(LiteRtLmInvoke.litert_lm_experimental_engine_settings_set_enable_debugger(_ptr, value), "litert_lm_experimental_engine_settings_set_enable_debugger"); _enableDebugger = value; }
        }

        /// <summary>
        /// Release the unmanaged engine settings
        /// </summary>
        protected override void DisposeObject()
        {
            if (_ptr != IntPtr.Zero)
            {
                LiteRtLmInvoke.litert_lm_engine_settings_delete(_ptr);
                _ptr = IntPtr.Zero;
            }
        }
    }

    public static partial class LiteRtLmInvoke
    {
        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_create(byte[] modelPath, byte[] backend, byte[] visionBackend, byte[] audioBackend, out IntPtr outResult);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern void litert_lm_engine_settings_delete(IntPtr settings);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_max_num_tokens(IntPtr settings, int maxNumTokens);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_num_threads(IntPtr settings, int numThreads);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_audio_num_threads(IntPtr settings, int numThreads);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_parallel_file_section_loading(
            IntPtr settings,
            [MarshalAs(BoolMarshalType)] bool parallelFileSectionLoading);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_max_num_images(IntPtr settings, int maxNumImages);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_max_vision_tokens_per_image(IntPtr settings, int maxVisionTokensPerImage);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_cache_dir(IntPtr settings, byte[] cacheDir);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_litert_dispatch_lib_dir(IntPtr settings, byte[] libDir);

        // Emgu's Windows and Ubuntu builds only (platforms/windows/litert_lm_patches/compiler-lib-dir.patch): see SupportsCompilerLibDir.
        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_litert_compiler_lib_dir(IntPtr settings, byte[] libDir);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_activation_data_type(IntPtr settings, ActivationDataType activationDataType);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_prefill_chunk_size(IntPtr settings, int prefillChunkSize);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_enable_ynnpack(
            IntPtr settings,
            [MarshalAs(BoolMarshalType)] bool enableYnnpack);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_enable_benchmark(IntPtr settings);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_num_prefill_tokens(IntPtr settings, int numPrefillTokens);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_num_decode_tokens(IntPtr settings, int numDecodeTokens);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_enable_speculative_decoding(
            IntPtr settings,
            [MarshalAs(BoolMarshalType)] bool enableSpeculativeDecoding);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_gpu_decode_steps_per_sync(IntPtr settings, int numDecodeStepsPerSync);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_gpu_wait_for_weight_uploads(
            IntPtr settings,
            [MarshalAs(BoolMarshalType)] bool waitForWeightUploads);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_use_ringbuffers_local_attention(
            IntPtr settings,
            [MarshalAs(BoolMarshalType)] bool useRingbuffersLocalAttention);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_lora_rank(IntPtr settings, int loraRank);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_supported_lora_ranks(IntPtr settings, int[] loraRanks, UIntPtr numRanks);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_audio_lora_rank(IntPtr settings, int loraRank);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_supported_audio_lora_ranks(IntPtr settings, int[] loraRanks, UIntPtr numRanks);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_gpu_enable_metal_residency_set(
            IntPtr settings,
            [MarshalAs(BoolMarshalType)] bool enableMetalResidencySet);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_engine_settings_set_selected_signatures(
            IntPtr settings, IntPtr[] signatures, UIntPtr numSignatures);

        [DllImport(LiteRtLmLibrary, CallingConvention = LiteRtLmCallingConvention)]
        internal static extern LiteRtLmStatusCode litert_lm_experimental_engine_settings_set_enable_debugger(
            IntPtr settings,
            [MarshalAs(BoolMarshalType)] bool enableDebugger);
    }
}
