//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.IO;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Models
{
    /// <summary>
    /// Base class of Google's Gemma 4 models (Apache 2.0 license) in LiteRT-LM format: Gemma4E2B and Gemma4E4B.
    /// </summary>
    /// <remarks>
    /// The models accept images and audio as well as text: send them with Chat.Send / SendAsync as ChatAttachments
    /// (e.g. ask about an image, or to transcribe a recording). The vision and audio parts of the model are only
    /// loaded when first used. They can think before answering (EnableThinking, off by default); unlike Qwen3, they
    /// report the thinking in a separate channel, which ChatReply.Thinking exposes the same way. Their chat template
    /// supports multi-turn conversations, so Chat keeps one LiteRT-LM Conversation open across messages.
    /// On the GPU (Init(backend: "gpu"), with LiteRT's GPU accelerator available - on Android the OpenCL one from the
    /// optional Emgu.LiteRT.OpenCL.runtime.maui.android package, on macOS libLiteRtMetalAccelerator.dylib), the
    /// models use 32-bit activations: with LiteRT-LM's default 16-bit ones, Gemma 4 E2B answered wrongly after a long
    /// conversation on both a Pixel Fold and an Apple M1 (e.g. "732" for 7342), while 32-bit ones were correct at
    /// about 1.2-1.5x the time. The exception is the files of Google's update of 2026-12-14 (Gemma 4 E2B and E4B),
    /// which answered right with 16-bit activations on a Pixel Fold, a Galaxy S10, an M1 Mac, an iPad Air M4 and
    /// Windows (WebGPU), where the older files failed on all but the Mac: they use the default. An Init
    /// configureSettings callback can set EngineSettings.ActivationDataType either way.
    /// </remarks>
    public abstract class Gemma4 : LanguageModel
    {
        /// <summary>
        /// Whether new chats let the model think before answering. Thinking gives better answers to harder
        /// questions, but takes longer and uses more tokens.
        /// </summary>
        public bool EnableThinking { get; set; }

        /// <summary>
        /// Start a chat with the model, using EnableThinking.
        /// </summary>
        /// <param name="systemMessage">The system message (instructions for the model), or null for none</param>
        /// <returns>The chat</returns>
        public override Chat CreateChat(String systemMessage = null)
        {
            Chat chat = base.CreateChat(systemMessage);
            chat.EnableThinking = EnableThinking;
            return chat;
        }

        /// <summary>
        /// The backend of the vision encoder, used for images, e.g. "cpu" or "gpu"; null to not load it (images are
        /// then not supported). Set before Init.
        /// </summary>
        public String VisionBackend { get; set; } = "cpu";

        /// <summary>
        /// The backend of the audio encoder, used for audio, e.g. "cpu"; null to not load it (audio is then not
        /// supported). Set before Init.
        /// </summary>
        public String AudioBackend { get; set; } = "cpu";

        /// <summary>
        /// True unless VisionBackend is null
        /// </summary>
        public override bool SupportsImages
        {
            get { return VisionBackend != null; }
        }

        /// <summary>
        /// True unless AudioBackend is null
        /// </summary>
        public override bool SupportsAudio
        {
            get { return AudioBackend != null; }
        }

        /// <summary>
        /// True (the default) to decode with the model's MTP drafter on the "npu" backend (NVIDIA's TensorRT-RTX): it
        /// drafts several tokens that the model then checks in one step, keeping the ones it would have chosen itself. On an
        /// RTX 3070 (NVIDIA's real 1K-token prompt, 256 tokens) E2B decoded 307 tokens/s instead of 226 and E4B 234 instead
        /// of 116, 75-78% of the drafted tokens accepted; a short chat answer gained less (E4B 1.1x, E2B 0.95x). Set before Init.
        /// </summary>
        /// <remarks>
        /// The answer is not always word for word the same as without it: the batched check computes slightly differently
        /// from single steps, so a near-tie between two tokens can go the other way (E4B wrote 390 tokens instead of 383 for
        /// the same prompt). Not on the GPU: on WebGPU (RTX 3070) it made short chat answers ~20% slower (platforms/windows/README.windows-tensorrt.md).
        /// </remarks>
        public bool SpeculativeDecodingOnNpu { get; set; } = true;

        /// <summary>
        /// The folder of a model file's NVIDIA TensorRT-RTX engines (the "npu" backend on Windows and Linux): next to the model,
        /// named after it ("gemma-4-E2B-it_tensorrt_rtx"); 220 MB for E2B, 390 MB for E4B, compiled on the first NPU load.
        /// </summary>
        /// <param name="modelPath">The model file</param>
        /// <returns>The folder</returns>
        public static String TensorRtCacheFolder(String modelPath)
        {
            return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(modelPath)), Path.GetFileNameWithoutExtension(modelPath) + "_tensorrt_rtx");
        }

        /// <summary>
        /// Also deletes the TensorRT-RTX engines folder (<see cref="TensorRtCacheFolder"/>): it is named after the file only,
        /// not its identifier, so engines compiled for the replaced file could be loaded for the new one.
        /// </summary>
        /// <param name="modelPath">The model file (the new version)</param>
        /// <param name="replacedIdentifier">The identifier of the file that was replaced</param>
        /// <returns>The bytes deleted, those of the TensorRT-RTX engines folder included</returns>
        public override long DeleteCachesOfReplacedFile(String modelPath, String replacedIdentifier)
        {
            long deleted = base.DeleteCachesOfReplacedFile(modelPath, replacedIdentifier);
            try
            {
                String folder = TensorRtCacheFolder(modelPath);
                if (Directory.Exists(folder))
                {
                    foreach (String file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                        deleted += new FileInfo(file).Length;
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception e)
            {
                System.Diagnostics.Trace.WriteLine("Gemma4: could not delete " + TensorRtCacheFolder(modelPath) + ": " + e.Message);
            }
            return deleted;
        }

        /// <summary>
        /// Whether the file is known to answer right on the GPU with LiteRT-LM's default 16-bit activations (faster, and with
        /// less GPU memory, than 32-bit ones). False by default: only the files that were tried say so.
        /// </summary>
        /// <param name="file">The model file being loaded; may be null</param>
        /// <returns>True to leave the activations at the default</returns>
        protected virtual bool Accurate16BitOnGpu(DownloadableFile file)
        {
            return false;
        }

        /// <summary>
        /// Create the engine settings with the vision and audio backends, and 32-bit activations on the GPU (but for the files
        /// <see cref="Accurate16BitOnGpu"/> accepts). The "npu"
        /// backend is NVIDIA's TensorRT-RTX (<see cref="NvidiaTensorRt"/>; Windows x64 or Linux x64 with an RTX GPU): the first load
        /// compiles the model's engines, minutes, into <see cref="TensorRtCacheFolder"/>.
        /// </summary>
        /// <param name="modelPath">The local path of the model file</param>
        /// <param name="backend">The backend of the main model</param>
        /// <returns>The engine settings</returns>
        protected override EngineSettings CreateEngineSettings(String modelPath, String backend)
        {
            EngineSettings settings = new EngineSettings(modelPath, backend, VisionBackend, AudioBackend);
            // The NPU: NVIDIA's TensorRT-RTX on Windows and Linux (NvidiaTensorRt), its engines cached in a folder next to the model.
            if (String.Equals(backend, "npu", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    NvidiaTensorRt.Configure(settings, modelPath, TensorRtCacheFolder(modelPath), "gemma4");
                    if (SpeculativeDecodingOnNpu)
                        settings.SpeculativeDecoding = SpeculativeDecodingMode.On;
                }
                catch
                {
                    settings.Dispose();
                    throw;
                }
                return settings;
            }
            // 32-bit activations on the GPU (see the remarks of Gemma4), except for a file known to be right with 16-bit ones.
            if (String.Equals(backend, "gpu", StringComparison.OrdinalIgnoreCase))
            {
                if (!Accurate16BitOnGpu(LoadingModelFile))
                    settings.ActivationDataType = ActivationDataType.Float32;
                if (SmallPrefillOnly)
                {
                    try
                    {
                        settings.SelectedSignatures = new[] { "decode", "prefill_128", "verify" };
                    }
                    catch (EntryPointNotFoundException)
                    {
                        // A liblitert-lm older than LiteRT-LM v0.20.1 (C API 1.1.0): all the signatures, as without the setting.
                    }
                }
            }
            return settings;
        }

        /// <summary>
        /// On the GPU, read prompts with the model's 128-token prefill only, never its 1024-token one; set before Init. For
        /// devices with little memory: LiteRT-LM prefills any prompt of 512 tokens or more with prefill_1024, whose buffers
        /// it keeps as long as the engine, ~740 MB more for Gemma 4 E2B (measured on an iPhone 12, which allows an app
        /// ~2.2 GB: after a chat's first prompt with tools a picture no longer fit). A long prompt then takes more, smaller
        /// steps, no slower: an iPhone 12 read a 704-token prompt in 3.2 s against 3.5 s, keeping ~220 MB instead of ~1.25 GB.
        /// Needs LiteRT-LM v0.20.1 or later (C API 1.1.0, EngineSettings.SelectedSignatures; before that libomniextern set it); ignored with an older library and on the CPU.
        /// </summary>
        public bool SmallPrefillOnly { get; set; }

        /// <summary>
        /// True: LiteRT-LM parses Gemma 4's tool calls, and its chat template takes the tool responses
        /// </summary>
        public override bool SupportsToolCalling
        {
            get { return true; }
        }

        /// <summary>
        /// True: Gemma 4's chat template supports multi-turn LiteRT-LM conversations
        /// </summary>
        public override bool SupportsMultiTurnConversation
        {
            get { return true; }
        }
    }
}
