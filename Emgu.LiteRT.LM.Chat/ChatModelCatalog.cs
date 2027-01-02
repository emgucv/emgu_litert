//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using Emgu.LiteRT.LM;
using Emgu.LiteRT.LM.Models;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Chat
{
    /// <summary>The platform a chat runs on, for what <see cref="ChatModelCatalog"/> offers there.</summary>
    public enum ChatPlatform
    {
        /// <summary>Android.</summary>
        Android,
        /// <summary>iOS (a phone or tablet).</summary>
        iOS,
        /// <summary>Mac Catalyst (a Mac).</summary>
        MacCatalyst,
        /// <summary>Windows.</summary>
        Windows
    }

    /// <summary>
    /// The Emgu.LiteRT.LM.Models language models as a chat offers them, per platform: what each can do (images, audio,
    /// tools, thinking, summaries), its download size and file, the context window to load it with and the largest its
    /// file allows, and the GPU where it was verified (Gemma 4 E2B with OpenCL on Android; the Gemma 4 models with Metal
    /// on a Mac and on iOS; all but Gemma 4 12B on Windows). Gemma 4 12B is offered on desktops only. Each call makes new options;
    /// an app takes the ones it wants by <see cref="ChatModelOption.Id"/> ("Qwen3", "Qwen35_0_8B_VL", "Qwen35_2B", "Qwen35_4B",
    /// "Gemma4E2B", "Gemma4E4B", "Bonsai8B", "MedGemma2E4B", "Gemma4_12B", "Qwen4_35B_A3B", "Bonsai2_9B" - lasting, since saved chats and settings keep them).
    /// <code>
    /// foreach (ChatModelOption model in ChatModelCatalog.For(ChatDevicePlatform.Current))
    ///     options.Models.Add(model);
    /// </code>
    /// </summary>
    public static class ChatModelCatalog
    {
        // Gemma 4's files allow up to ~32k, but the model re-reads the whole conversation when a saved chat is opened or
        // after compacting, which grows with the window: a full 4k chat took 2 minutes on a Pixel Fold's CPU (8k: almost
        // 6, with 1.5 GB of its RAM left; on its GPU 8 s at 4k), 8k 27 s (E2B) / 61 s (E4B) on an Apple Silicon Mac.
        // Phones use 8k too: the agent's instructions and tool definitions alone grew to ~4k tokens (every model since 2026-11-04).
        private const int GemmaContextWindow = 8192;
        private const int GemmaMaxContextWindow = 32000;

        /// <summary>The models a chat offers on a platform, smallest first.</summary>
        /// <param name="platform">The platform</param>
        /// <param name="lowMemory">True on a device that allows an app little memory (a 4 GB iPhone: ~2.2 GB): Gemma 4 on the
        /// GPU then prefills with its 128-token signature only (<see cref="Gemma4.SmallPrefillOnly"/>), keeping ~740 MB
        /// that the chat's first prompt would otherwise hold, so a picture still fits after it; Qwen3.5 4B is left out
        /// and Gemma 4 E4B is offered on the GPU only (measured on an iPhone 12)</param>
        /// <param name="highMemory">True on an iPad with 12 GB or more: Gemma 4 12B (6.9 GB) is offered there too (FEATURES.md, "Check homework and Gemma 4 12B on the iPad")</param>
        /// <param name="gpuAvailable">False when the app has no GPU accelerator (a Windows build without the WebGPU bundle,
        /// <c>ChatDevicePlatform.GpuAvailable</c>): no model is offered on the GPU, where it could only fail to load</param>
        /// <param name="npuAvailable">True on Windows when NVIDIA's TensorRT-RTX can run (<see cref="NvidiaTensorRt.Find"/>:
        /// the plugins, NVIDIA's DLLs, an NVIDIA driver; <c>ChatDevicePlatform.NpuAvailable</c>): Gemma 4 E2B and E4B are
        /// offered on the "npu" backend too (Gemma4's TensorRT-RTX set-up; NVIDIA's partition policy is for Gemma 4)</param>
        /// <returns>The models offered, smallest first</returns>
        public static IList<ChatModelOption> For(ChatPlatform platform, bool lowMemory = false, bool highMemory = false, bool gpuAvailable = true,
            bool npuAvailable = false)
        {
            bool android = platform == ChatPlatform.Android, ios = platform == ChatPlatform.iOS, mac = platform == ChatPlatform.MacCatalyst,
                windows = platform == ChatPlatform.Windows;
            var models = new List<ChatModelOption>
            {
                Model("Qwen3", "Qwen3 0.6B", () => new Qwen3(), Qwen3.ModelFile, 350,
                    "~350 MB download. Fast, and can think before answering.", gpu: windows),
                Model("Qwen35_0_8B_VL", "Qwen3.5 0.8B", () => new Qwen35_0_8B_VL(), Qwen35_0_8B_VL.ModelFile, 1300,
                    "~1.3 GB download. Newer and still fast; understands images.", gpu: windows, images: true, canThink: false),
                // The GPU on Windows only: on an RTX 3070 (WebGPU, 2026-12-07) it wrote 50 tokens/s against 8.4 on the CPU, and
                // a three-turn chat was right with the default 16-bit activations (TestQwen35_2BChatGpu; Qwen3.5 4B needs 32-bit
                // there). Elsewhere the CPU: on a Galaxy S10's GPU it took 250 s to load and 6 GB, and wrote slower (5.8-6.5
                // tokens/s against 7.2 on its CPU); its card verifies the GPU on Macs, iPhones and one Adreno phone, not Mali.
                Model("Qwen35_2B", "Qwen3.5 2B", () => new Qwen35_2B(), Qwen35_2B.ModelFile, 2100,
                    "~2.1 GB download. Between 0.8B and 4B: better answers than 0.8B and faster than 4B. Text only.", gpu: windows, canThink: false),
                // Its file can call tools since 2026-11-03 (Qwen35_4B.SupportsToolCalling), but not the chat's: the file is
                // fixed at 4096 tokens, and the chat's instructions and tool groups take ~1.1-2.5k of them.
                Model("Qwen35_4B", "Qwen3.5 4B", () => new Qwen35_4B(), Qwen35_4B.ModelFile, 2800,
                    "~2.8 GB download. Much more capable and can think before answering, but slow on the CPU.", gpu: windows, summarize: true),
                Gemma("Gemma4E2B", "Gemma 4 E2B", () => new Gemma4E2B { SmallPrefillOnly = lowMemory }, Gemma4E2B.ModelFile, 2367,
                    "~2.5 GB download. Understands images and speech, and can think before answering.", gpu: android || ios || mac || windows),
                // E4B on Android's GPU (the OpenCL plugin, as E2B): first tried on a Pixel Fold on 2026-10-27; a failed GPU
                // load offers the CPU. On iOS (LiteRT's Metal accelerator, 2026-11-04) an iPad Air M4 wrote E2B at 55 tokens/s
                // on the GPU against 29 on its CPU, E4B at 30 against 13.
                Gemma("Gemma4E4B", "Gemma 4 E4B", () => new Gemma4E4B { SmallPrefillOnly = lowMemory }, Gemma4E4B.ModelFile, 3325,
                    "~3.5 GB download. More capable than E2B, but slower and needs more memory.", gpu: android || ios || mac || windows),
            };
            // A ternary (INT2) Qwen3-8B-class model in 2.6 GB: text only, no thinking (its template ignores it), CPU only (the GPU
            // isn't tried). Its file is fixed at 4096 tokens. After the Gemma models so the first six stay as they were.
            models.Add(Model("Bonsai8B", "Bonsai 8B", () => new Bonsai8B(), Bonsai8B.ModelFile, 2600,
                "~2.6 GB download. An 8B-class model squeezed into the size of a 4B (ternary weights). Text only.", gpu: false, canThink: false));
            // Google's medical fine-tune of Gemma 4 E4B (4.7 GB): a gated Hugging Face download, so it needs the user's token
            // (HuggingFaceTokenFeature) and acceptance of Google's HAI-DEF terms, and it is not for clinical use. Tried on a Mac (CPU
            // and GPU, thinking, a tool call, a picture, sound): the GPU is offered there, on Android (a Pixel Fold,
            // 2026-12-06: it loaded in about a minute through the OpenCL plugin and answered, with web search and thinking on), on
            // iOS (an iPad Air M4, 2026-12-06: Metal, loaded in 8 s and answered two questions) and on Windows (an RTX 3070's
            // WebGPU, 2026-12-07: TestMedGemma2E4BImageWithTheVisionEncoderOnTheGpu, and the chat page answered). Not the NPU:
            // NVIDIA's Gemma 4 policy splits MedGemma's prefill and most of it ran on the CPU (README.windows-tensorrt.md).
            models.Add(Gemma("MedGemma2E4B", "MedGemma 2 E4B", () => new MedGemma2E4B(), MedGemma2E4B.ModelFile, 4475,
                "~4.5 GB download, from Hugging Face: accept Google's terms for it there and add your token in Settings. Gemma 4 E4B tuned for medical text and images - not for clinical use.",
                gpu: mac || android || ios || windows));
            // Once the file is on the device the download instructions are out of date.
            models[models.Count - 1].DetailWhenDownloaded = "~4.5 GB. Gemma 4 E4B tuned for medical text and images - not for clinical use.";
            // A large desktop model; on Windows its GPU image inference failed compatibility testing.
            if (mac || windows || (ios && highMemory))
                models.Add(Gemma("Gemma4_12B", "Gemma 4 12B", () => new Gemma4_12B(), Gemma4_12B.ModelFile, 6900,
                    ios ? "~6.9 GB download. The most capable, on an iPad with 12 GB of memory: slow to load, and the system may close the app if other apps use memory."
                    : windows ? "~6.9 GB download. Large desktop model for code and harder questions. CPU only on Windows: GPU image inference failed compatibility testing. Needs substantial system memory."
                        : "~6.9 GB download. The most capable - best for code and harder questions. Needs a Mac with 16 GB of memory.",
                    gpu: mac || ios));
            // Prism ML's ternary Qwen3.5 9B (4.3 GB) with pictures, GPU only (its INT2 weights fail on the CPU): Mac only for now (a 16 GB
            // M1, 2026-12-21: recall at 4,096 tokens, a picture and six prompts, 1-7 s each; not tried on phones or Windows). Its file is
            // fixed at 4,096 tokens and its template has thinking off, so no thinking.
            if (mac && gpuAvailable)
            {
                ChatModelOption bonsai2 = Model("Bonsai2_9B", "Bonsai 2 9B", () => new Bonsai2_9B(), Bonsai2_9B.ModelFile, 4098,
                    "~4.3 GB download. A 9B-class model squeezed into 4 GB (ternary weights), faster than Bonsai 8B on the GPU and understands images. GPU only.",
                    gpu: true, images: true, canThink: false);
                bonsai2.Backends.Remove("cpu");
                models.Add(bonsai2);
            }
            // A 35B mixture-of-experts model in 20.5 GiB (its 2-bit file), for Macs with 16 GB of memory: Mac only, and only with a GPU
            // (the CPU isn't tried). On a 16 GB M1 (2026-12-21, LiteRT-LM v0.21.0) it recalled a secret code at 4,096 and 16,384
            // tokens, but a 15k-token history took 84 s to read and the free memory fell to 8% with 2 GB of swap, so the window is
            // 8,192 by default and 16,384 at most. Its GPU cache adds ~10.5 GB next to the file.
            if (mac && gpuAvailable)
            {
                ChatModelOption qwen4 = Model("Qwen4_35B_A3B", "Qwen4 35B-A3B", () => new Qwen4_35B_A3B(), Qwen4_35B_A3B.ModelFile, 20974,
                    "~21 GB download, plus ~10 GB of GPU cache. The most capable, for a Mac with 16 GB of memory or more: slow to load (minutes the first time) and to read long chats. Text only.",
                    gpu: true, summarize: true);
                qwen4.Backends.Remove("cpu");
                qwen4.ContextWindow = 8192;
                qwen4.MaxContextWindow = 16384;
                models.Add(qwen4);
            }
            // Before the low-memory choice below, which keeps E4B's CPU when there is no GPU.
            if (!gpuAvailable)
                foreach (ChatModelOption model in models)
                    model.Backends.Remove("gpu");
            // NVIDIA's TensorRT-RTX (platforms/windows/README.windows-tensorrt.md): on an RTX 3070 E2B decoded 3.5-4x faster than
            // on WebGPU. The first load compiles the model's engines, minutes; then they load in seconds.
            // Gemma 4 12B too (2026-12-07): on an RTX 3070 (8 GB) it decoded 7.5 tokens/s on the NPU against 2.5 on the CPU and
            // 0.6 on WebGPU, and described a picture right where WebGPU wrote special tokens; it fills the card's memory (7.9 GB),
            // so a card with less may fail to load it (the chat then offers the CPU).
            if (windows && npuAvailable)
                foreach (ChatModelOption model in models)
                    if (model.Id == "Gemma4E2B" || model.Id == "Gemma4E4B" || model.Id == "Gemma4_12B")
                        model.Backends.Add("npu");
            // Little memory (an iPhone 12: 4 GB, ~2.2 GB for the app; 2026-11-09, a ~1500-token first prompt): Qwen3.5 4B on the
            // CPU loaded with 811 MB left and was killed reading the prompt; Gemma 4 E4B on the CPU read it (335 MB left) but
            // was killed encoding a picture, while on the GPU with SmallPrefillOnly it read it in 21 s (1431 MB left) and
            // described the picture (767 MB left). Qwen3.5 2B read it on the CPU in 34 s with 356 MB left.
            if (lowMemory)
            {
                models.RemoveAll(m => m.Id == "Qwen35_4B" || m.Id == "Bonsai8B" || m.Id == "MedGemma2E4B");
                ChatModelOption e4b = models.Find(m => m.Id == "Gemma4E4B");
                if (e4b != null && e4b.Backends.Contains("gpu"))
                {
                    e4b.Backends.Remove("cpu");
                    e4b.Detail = "~3.5 GB download. More capable than E2B, but slower and needs more memory. On the GPU only on this device: its CPU runs out of memory for pictures.";
                }
            }
            return models;
        }

        private static ChatModelOption Model(string id, string name, Func<LanguageModel> create, DownloadableFile file,
            long megabytes, string detail, bool gpu, bool images = false, bool canThink = true, bool summarize = false)
        {
            var option = new ChatModelOption(id, name, create)
            {
                Detail = detail,
                DownloadSize = megabytes << 20,
                ModelFile = file,
                AcceptsImages = images,
                CanThink = canThink,
                CanSummarize = summarize
            };
            if (gpu)
                option.Backends.Add("gpu");
            return option;
        }

        private static ChatModelOption Gemma(string id, string name, Func<LanguageModel> create, DownloadableFile file,
            long megabytes, string detail, bool gpu)
        {
            ChatModelOption option = Model(id, name, create, file, megabytes, detail, gpu, images: true, summarize: true);
            option.AcceptsAudio = true;
            option.CanUseTools = true;
            option.ContextWindow = GemmaContextWindow;
            option.MaxContextWindow = GemmaMaxContextWindow;
            return option;
        }
    }
}
