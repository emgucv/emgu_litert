//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Models
{
    /// <summary>
    /// Gemma 4 E4B (instruction tuned), a larger, more capable Gemma 4 model than Gemma4E2B, from
    /// https://huggingface.co/litert-community/gemma-4-E4B-it-litert-lm
    /// </summary>
    /// <remarks>
    /// See Gemma4 for what the model supports (images, audio, thinking, multi-turn conversations).
    /// </remarks>
    public class Gemma4E4B : Gemma4
    {
        /// <summary>
        /// The model file for CPU and GPU (about 3.5 GB): the file litert-community published on 2026-12-14. The repository also
        /// has GPU-only, web and NPU builds. The file it replaced is <see cref="PreviousModelFile"/>, still accepted.
        /// </summary>
        public static DownloadableFile ModelFile
        {
            get
            {
                return new DownloadableFile(
                    // Pinned to a revision: litert-community replaces the files in place (a download from main failed its
                    // SHA-256 after 2026-12-14).
                    "https://huggingface.co/litert-community/gemma-4-E4B-it-litert-lm/resolve/80a37bb066c198b9464c839124b8541c33d5463f/gemma-4-E4B-it.litertlm",
                    DefaultLocalSubfolder,
                    "5fe10535721076d52470ace26f54952b1648fbbaf5e56f707e5432a74dc5bd1d");
            }
        }

        /// <summary>
        /// The file this library pinned before 2026-12-14 (about 3.7 GB): same name on the device, another SHA-256. A copy of it
        /// still loads; <see cref="UpdateNotes"/> says what the new file changes.
        /// </summary>
        public static DownloadableFile PreviousModelFile
        {
            get
            {
                return new DownloadableFile(
                    "https://huggingface.co/litert-community/gemma-4-E4B-it-litert-lm/resolve/f254b5ba6e36f7d89cc7892e268e9877bc20f0a0/gemma-4-E4B-it.litertlm",
                    DefaultLocalSubfolder,
                    "0b2a8980ce155fd97673d8e820b4d29d9c7d99b8fa6806f425d969b145bd52e0");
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
                return "Google's update of 2026-12-14: it fixes a quality problem on the GPU, has the latest chat template and a streaming audio encoder, and is about 175 MB smaller.";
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
