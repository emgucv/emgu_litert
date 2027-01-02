//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Models
{
    /// <summary>
    /// Qwen4-35B-A3B (a mixture of experts: 35B parameters, ~3B active per token) in LiteRT-LM's 2-bit file, the one for
    /// computers with 16 GB of memory. Needs LiteRT-LM 0.21.0 (its Qwen4 data processor). A desktop model: the file is 20.5 GiB
    /// and the GPU holds ~10 GiB of it (the rest, a ~10 GiB per-layer embedding table, is read from the disk as needed).
    /// </summary>
    /// <remarks>
    /// Checked (2026-12-21, LiteRT-LM v0.21.0, a 16 GB M1 Mac, the Metal GPU, one run each): with a context window of 4,096 and
    /// of 16,384 tokens it kept a secret code in the history and answered "plus one" right; the first load took ~170 s
    /// (hashing the file and building the GPU cache, ~10.5 GB next to the file), later ones ~110 s; reading a 15k-token history
    /// took 84 s, and the free memory fell to 8% with 2 GB of swap. Not checked: the CPU, windows over 16,384 tokens, tool
    /// calls, pictures, and the 3-bit and 4-bit files (<see cref="ModelFileQ3"/>, <see cref="ModelFileQ4"/>).
    /// </remarks>
    public class Qwen4_35B_A3B : LanguageModel
    {
        /// <summary>
        /// The 2-bit file (20.5 GiB; ~2.4 bits per weight on average): for 16 GB Macs and 16 GB NVIDIA GPUs
        /// </summary>
        public static DownloadableFile ModelFile
        {
            get
            {
                return new DownloadableFile(
                    // Pinned to a revision: litert-community replaces the files in place.
                    "https://huggingface.co/litert-community/Qwen4-35B-A3B/resolve/ea07e48a981f3ae0cc70a1e9117094fe9583276a/qwen4-35b-a3b-q2.litertlm",
                    DefaultLocalSubfolder,
                    "d3fe1ebdecf0c0c317bb3044d8df3db90b491957f538f251a5eb436513f5153e");
            }
        }

        /// <summary>
        /// The 3-bit file (24.9 GiB, ~14 GiB on the GPU): for 24 GB computers. Not tried here.
        /// </summary>
        public static DownloadableFile ModelFileQ3
        {
            get
            {
                return new DownloadableFile(
                    "https://huggingface.co/litert-community/Qwen4-35B-A3B/resolve/ea07e48a981f3ae0cc70a1e9117094fe9583276a/qwen4-35b-a3b-q3.litertlm",
                    DefaultLocalSubfolder,
                    "ed6b2aef49b0e546fb302340f5e456ea6b00421c5b3de255b9995f74d41f72bc");
            }
        }

        /// <summary>
        /// The 4-bit file (27.4 GiB, ~17 GiB on the GPU): for 32 GB computers. Not tried here.
        /// </summary>
        public static DownloadableFile ModelFileQ4
        {
            get
            {
                return new DownloadableFile(
                    "https://huggingface.co/litert-community/Qwen4-35B-A3B/resolve/ea07e48a981f3ae0cc70a1e9117094fe9583276a/qwen4-35b-a3b.litertlm",
                    DefaultLocalSubfolder,
                    "48c14c7ed34af31dad12f683ed4231dbd2018e60471e3298e41312c3772d6c81");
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
        /// Let the model think before it answers (off by default; its template decides how)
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
    }
}
