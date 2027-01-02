//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Models
{
    /// <summary>
    /// MedGemma 2 E4B (instruction tuned), Google's health-tuned Gemma 4 E4B, from
    /// https://huggingface.co/litert-community/medgemma-2-e4b-it-litert-lm
    /// </summary>
    /// <remarks>
    /// <para>
    /// A Gemma 4 E4B fine-tuned on medical data, with the same architecture (text, images and audio, thinking, tool calls), so
    /// everything Gemma4 documents applies. Needs LiteRT-LM v0.20.1 or later (C API 1.1.0), which this library is built against.
    /// Google's page for it: https://developers.google.com/edge/litert-lm/models/medgemma-2
    /// </para>
    /// <para>
    /// <b>Gated download.</b> The files are under Google's Health AI Developer Foundations (HAI-DEF) terms: someone has to sign in
    /// to Hugging Face and accept the terms on the repository's page, and the download needs an access token of that account
    /// (huggingface.co/settings/tokens, read access): set <see cref="HuggingFace.AccessToken"/> once (every Hugging Face file uses it), or <see cref="DownloadableFile.AccessToken"/> on the file before Init
    /// (<c>var file = MedGemma2E4B.ModelFile; file.AccessToken = token; await model.Init(file);</c>), or set the HF_TOKEN
    /// environment variable, which a huggingface.co download uses when the file has none. The token goes to huggingface.co only
    /// (not to the content network it redirects to) and over https. Without one the download stops with a
    /// <see cref="FileDownloadManager.DownloadNotAuthorizedException"/> that says what to do. The file can also be fetched with the
    /// Hugging Face tools (<c>hf auth login</c>, then <c>hf download litert-community/medgemma-2-e4b-it-litert-lm
    /// medgemma-2-e4b-it.litertlm</c>) and copied to <see cref="DownloadableFile.LocalFile"/> of <see cref="ModelFile"/> (the
    /// LiteRT-LM folder of the user's data folder, the same place the other models are): Init then uses it as it is.
    /// </para>
    /// <para>
    /// The SHA256 of <see cref="ModelFile"/> was computed from the file downloaded at the pinned revision (4,692,606,976 bytes, the
    /// size the repository lists): Hugging Face hides a gated repository's hashes until the terms are accepted, so it could not be
    /// compared with a published one.
    /// </para>
    /// <para>
    /// <b>Not for clinical use.</b> Google states that the model is a starting point for developers, not for diagnosis, treatment
    /// decisions or other direct clinical use, that its outputs are preliminary and need independent verification, and that it
    /// must be validated and adapted for an application. An app that offers it should say so.
    /// </para>
    /// <para>
    /// Google's notes for LiteRT-LM: tool calls need thinking mode (set <see cref="Gemma4.EnableThinking"/>; its examples allow
    /// 4096 thinking tokens in an 8192-token context, so raise <see cref="LanguageModel.MaxNumTokens"/> for them, up to 32768);
    /// the audio encoder of this build runs on the CPU (the default <see cref="Gemma4.AudioBackend"/>); a picture is read as
    /// 280, 560 or up to 1120 soft tokens. None of this has been checked with this library yet.
    /// </para>
    /// </remarks>
    public class MedGemma2E4B : Gemma4
    {
        /// <summary>
        /// The model file for CPU and GPU (4.7 GB), at the repository's revision of 2026-12-03 (litert-community replaces files in
        /// place, so the revision is pinned). The repository also has a build for the Google Tensor G6 (Pixel 11) TPU, which is
        /// not wrapped.
        /// </summary>
        public static DownloadableFile ModelFile
        {
            get
            {
                return new DownloadableFile(
                    "https://huggingface.co/litert-community/medgemma-2-e4b-it-litert-lm/resolve/077ef7b1dcf9f25bc846966d45fbe7f9264a3ddc/medgemma-2-e4b-it.litertlm",
                    DefaultLocalSubfolder,
                    "559f7104cf562b26d201019879ab3f122b5566817915bdb3b86099c3e6f4d793");
            }
        }

        /// <summary>
        /// The file of <see cref="ModelFile"/> answered right with 16-bit activations on the GPU on a Mac, an iPad Air M4, a Pixel
        /// Fold and a Galaxy S10 (window 4096 and 8192; on the S10 at 8192 32-bit activations did not even load), so the GPU uses
        /// LiteRT-LM's default. Only that file, found by its SHA-256. Not tried: Windows (WebGPU), the iPhone (the model does not fit).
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
