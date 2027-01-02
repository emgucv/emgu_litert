//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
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
        /// The model file for CPU and GPU (about 2.5 GB): the file litert-community published on 2026-12-14. The repository also
        /// has GPU-only, web and NPU builds. The file it replaced is <see cref="PreviousModelFile"/>, still accepted.
        /// </summary>
        public static DownloadableFile ModelFile
        {
            get
            {
                return new DownloadableFile(
                    // Pinned to a revision: litert-community replaces the files in place (a download from main failed its
                    // SHA-256 after 2026-12-14).
                    "https://huggingface.co/litert-community/gemma-4-E2B-it-litert-lm/resolve/ee5aff3ceb300961612fa38b314dd4ff8dfabea0/gemma-4-E2B-it.litertlm",
                    DefaultLocalSubfolder,
                    "3bbd6af6e175fec302cf1a0ebbbf13a0dd15a446215e20abec980042d9f27415");
            }
        }

        /// <summary>
        /// The file this library pinned before 2026-12-14 (about 2.6 GB): same name on the device, another SHA-256. A copy of it
        /// still loads; <see cref="UpdateNotes"/> says what the new file changes.
        /// </summary>
        public static DownloadableFile PreviousModelFile
        {
            get
            {
                return new DownloadableFile(
                    "https://huggingface.co/litert-community/gemma-4-E2B-it-litert-lm/resolve/0cf3bf1bda4b23e529296ca85ea8ba97807e027c/gemma-4-E2B-it.litertlm",
                    DefaultLocalSubfolder,
                    "181938105e0eefd105961417e8da75903eacda102c4fce9ce90f50b97139a63c");
            }
        }

        /// <inheritdoc/>
        public override System.Collections.Generic.IReadOnlyList<DownloadableFile> PreviousModelFiles
        {
            get { return new[] { PreviousModelFile }; }
        }

        /// <inheritdoc/>
        public override String UpdateNotes
        {
            get
            {
                return "Google's update of 2026-12-14: it fixes a quality problem on the GPU, has the latest chat template and a streaming audio encoder, and is about 105 MB smaller.";
            }
        }

        /// <summary>
        /// The 2026-12-14 file answered right with 16-bit activations on the GPU on every platform it was tried on.
        /// </summary>
        /// <param name="file">The model file being loaded; may be null</param>
        /// <returns>True if the file has the SHA-256 of <see cref="ModelFile"/>; false for any other file and for null</returns>
        protected override bool Accurate16BitOnGpu(DownloadableFile file)
        {
            return file != null && file.Sha256Hash != null && String.Equals(file.Sha256Hash, ModelFile.Sha256Hash, StringComparison.OrdinalIgnoreCase);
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
