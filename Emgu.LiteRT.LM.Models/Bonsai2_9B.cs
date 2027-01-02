//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Models
{
    /// <summary>
    /// Prism ML's Ternary-Bonsai-2-9B (a Qwen3.5 9B model with ternary, INT2, weights) in LiteRT-LM's file for the GPU: 4.3 GB,
    /// text and pictures. GPU only: its INT2 weights (block size 128) fail on the CPU ("unsupported datatype (INT2)" with
    /// LiteRT-LM v0.20.1, "allow_blockwise was not true" with v0.21.0), so Init needs <c>backend: "gpu"</c>.
    /// </summary>
    /// <remarks>
    /// Checked (2026-12-21, LiteRT-LM v0.21.0, a 16 GB M1 Mac's GPU, thinking off, one run each): the secret-code recall at windows of
    /// 2,048 and 4,096 tokens was right (a 3.4k-token history read in 24 s); a picture of two apples in a bowl was described right
    /// (7 s); six short prompts were answered right except the bat-and-ball puzzle ($0.10; Bonsai 8B said $0.05), in 1-7 s each.
    /// Not checked: thinking (the file's template turns it off; Prism ML's card says it needs 3,000+ tokens, most of the 4,096-token
    /// window), tool calls (the file doesn't declare them), phones, and longer chats. The card says later turns of a chat can differ
    /// from the float32 reference with thinking off.
    /// </remarks>
    public class Bonsai2_9B : LanguageModel
    {
        /// <summary>
        /// The 4,096-token window the file supports (it is fixed)
        /// </summary>
        public override int MaxSupportedContextTokens
        {
            get { return 4096; }
        }

        /// <summary>
        /// The model file: litert-community's Ternary-Bonsai-2-9B_int2_gpu.litertlm, pinned to a Hugging Face revision
        /// </summary>
        public static DownloadableFile ModelFile
        {
            get
            {
                return new DownloadableFile(
                    // Pinned to a revision: litert-community replaces the files in place.
                    "https://huggingface.co/litert-community/Ternary-Bonsai-2-9B/resolve/1df0914be13f249797fb76d05caf7471477d94a3/Ternary-Bonsai-2-9B_int2_gpu.litertlm",
                    DefaultLocalSubfolder,
                    "a586a89d52486dc8ea081d39370d1ecf0d4caf722c269c21d0103d3a4536ba15");
            }
        }

        /// <summary>
        /// The model file downloaded when Init is called without one: <see cref="ModelFile"/>
        /// </summary>
        public override DownloadableFile DefaultModelFile
        {
            get { return ModelFile; }
        }

        /// <summary>
        /// True: a chat keeps one LiteRT-LM conversation open across its messages
        /// </summary>
        public override bool SupportsMultiTurnConversation
        {
            get { return true; }
        }

        /// <summary>
        /// The backend of the vision encoder: "gpu" (the default, as the file's own card), or null for text only
        /// </summary>
        public String VisionBackend { get; set; } = "gpu";

        /// <summary>
        /// True if chat messages may include images: when <see cref="VisionBackend"/> is not null
        /// </summary>
        public override bool SupportsImages
        {
            get { return VisionBackend != null; }
        }

        /// <summary>
        /// Create the engine settings with the vision encoder on <see cref="VisionBackend"/> and no audio backend.
        /// </summary>
        /// <param name="modelPath">The local path of the model file</param>
        /// <param name="backend">The backend of the main model</param>
        /// <returns>The engine settings</returns>
        protected override EngineSettings CreateEngineSettings(String modelPath, String backend)
        {
            return new EngineSettings(modelPath, backend, VisionBackend, null);
        }
    }
}
