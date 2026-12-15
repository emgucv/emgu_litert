//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Models
{
    /// <summary>
    /// Gemma 4 E2B (instruction tuned), the smallest Gemma 4 model, from
    /// https://huggingface.co/litert-community/gemma-4-E2B-it-litert-lm
    /// </summary>
    /// <remarks>
    /// See Gemma4 for what the model supports (images, audio, thinking, multi-turn conversations).
    /// </remarks>
    public class Gemma4E2B : Gemma4
    {
        /// <summary>
        /// The model file for CPU and GPU (about 2.6 GB). The repository also has GPU-only, web and NPU builds.
        /// </summary>
        public static DownloadableFile ModelFile
        {
            get
            {
                return new DownloadableFile(
                    // Pinned to a revision: litert-community replaces the files in place (2026-12-14: a new file, with another
                    // SHA-256, so following main failed every new download); the new file isn't tested here yet.
                    "https://huggingface.co/litert-community/gemma-4-E2B-it-litert-lm/resolve/0cf3bf1bda4b23e529296ca85ea8ba97807e027c/gemma-4-E2B-it.litertlm",
                    DefaultLocalSubfolder,
                    "181938105e0eefd105961417e8da75903eacda102c4fce9ce90f50b97139a63c");
            }
        }

        /// <summary>
        /// The model file downloaded when Init is called without one: ModelFile
        /// </summary>
        public override DownloadableFile DefaultModelFile
        {
            get { return ModelFile; }
        }
    }
}
