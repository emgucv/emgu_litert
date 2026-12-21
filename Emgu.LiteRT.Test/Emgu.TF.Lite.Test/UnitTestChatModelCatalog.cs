// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.Collections.Generic;
using System.Linq;
using Emgu.LiteRT.LM.Chat;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// Emgu.LiteRT.LM.Chat's ChatModelCatalog: the models a chat offers per platform, as ChatModelOptions. No model is loaded.
[TestFixture]
public class UnitTestChatModelCatalog
{
    // The icon beside a model's name: on this device, or remote (its messages are sent to a server).
    [Test]
    public void ModelsRunOnTheDeviceUnlessTheyAreRemote()
    {
        foreach (ChatPlatform platform in Enum.GetValues(typeof(ChatPlatform)))
            Assert.That(ChatModelCatalog.For(platform).All(m => m.RunsOnDevice), Is.True, "every catalog model has a factory: " + platform);
        var server = new ChatModelOption("Server", "Your own server");
        Assert.That(server.IsRemote && !server.RunsOnDevice, Is.True, "a server's model is remote");
        Assert.That(server.IsCloud, Is.False, "a model is not a cloud service unless its feature says so");
        // Apple's on-device model has no model of ours to load, so its option is remote-style: it says it runs on the device.
        var apple = new ChatModelOption("Apple", "Apple Intelligence") { RunsOnDevice = true };
        Assert.That(apple.IsRemote && apple.RunsOnDevice, Is.True);
    }

    [Test]
    public void EveryPlatformHasTheSmallModelsAndGemma4()
    {
        foreach (ChatPlatform platform in Enum.GetValues(typeof(ChatPlatform)))
        {
            IList<ChatModelOption> models = ChatModelCatalog.For(platform);
            Assert.That(models.Take(6).Select(m => m.Id), Is.EqualTo(new[] { "Qwen3", "Qwen35_0_8B_VL", "Qwen35_2B", "Qwen35_4B", "Gemma4E2B", "Gemma4E4B" }), platform.ToString());
            Assert.That(models.All(m => !m.IsRemote), Is.True, "the server isn't in the catalog");
        }
    }

    [Test]
    public void Qwen4IsOnlyOfferedOnAMacWithAGpu()
    {
        foreach (ChatPlatform platform in new[] { ChatPlatform.Android, ChatPlatform.iOS, ChatPlatform.Windows })
            Assert.That(ChatModelCatalog.For(platform).Any(m => m.Id == "Qwen4_35B_A3B"), Is.False, platform.ToString());
        Assert.That(ChatModelCatalog.For(ChatPlatform.iOS, highMemory: true).Any(m => m.Id == "Qwen4_35B_A3B"), Is.False);
        Assert.That(ChatModelCatalog.For(ChatPlatform.MacCatalyst, gpuAvailable: false).Any(m => m.Id == "Qwen4_35B_A3B"), Is.False);
        ChatModelOption mac = ChatModelCatalog.For(ChatPlatform.MacCatalyst).Single(m => m.Id == "Qwen4_35B_A3B");
        Assert.That(mac.Backends, Is.EqualTo(new[] { "gpu" }));
        Assert.That(mac.ContextWindow, Is.EqualTo(8192));
        Assert.That(mac.MaxContextWindow, Is.EqualTo(16384));
        Assert.That(mac.DownloadSize, Is.EqualTo(20974L << 20));
        Assert.That(mac.ModelFile.Sha256Hash, Is.EqualTo("d3fe1ebdecf0c0c317bb3044d8df3db90b491957f538f251a5eb436513f5153e").IgnoreCase);
        Assert.That(ChatModelCatalog.For(ChatPlatform.MacCatalyst).Take(6).Select(m => m.Id), Does.Not.Contain("Qwen4_35B_A3B"));
    }

    [Test]
    public void Bonsai2IsOnlyOfferedOnAMacWithAGpu()
    {
        foreach (ChatPlatform platform in new[] { ChatPlatform.Android, ChatPlatform.iOS, ChatPlatform.Windows })
            Assert.That(ChatModelCatalog.For(platform).Any(m => m.Id == "Bonsai2_9B"), Is.False, platform.ToString());
        Assert.That(ChatModelCatalog.For(ChatPlatform.MacCatalyst, gpuAvailable: false).Any(m => m.Id == "Bonsai2_9B"), Is.False);
        ChatModelOption mac = ChatModelCatalog.For(ChatPlatform.MacCatalyst).Single(m => m.Id == "Bonsai2_9B");
        Assert.That(mac.Backends, Is.EqualTo(new[] { "gpu" }), "the CPU fails on its INT2 weights");
        Assert.That(mac.AcceptsImages, Is.True);
        Assert.That(mac.CanThink, Is.False);
        Assert.That(mac.ModelFile.Sha256Hash, Is.EqualTo("a586a89d52486dc8ea081d39370d1ecf0d4caf722c269c21d0103d3a4536ba15").IgnoreCase);
        Assert.That(new Emgu.LiteRT.LM.Models.Bonsai2_9B().MaxSupportedContextTokens, Is.EqualTo(4096));
        Assert.That(new Emgu.LiteRT.LM.Models.Bonsai2_9B().SupportsImages, Is.True);
        Assert.That(new Emgu.LiteRT.LM.Models.Bonsai2_9B { VisionBackend = null }.SupportsImages, Is.False);
    }

    [Test]
    public void Gemma4_12BIsOnlyOfferedOnDesktops()
    {
        Assert.That(ChatModelCatalog.For(ChatPlatform.Android).Any(m => m.Id == "Gemma4_12B"), Is.False);
        Assert.That(ChatModelCatalog.For(ChatPlatform.iOS).Any(m => m.Id == "Gemma4_12B"), Is.False);
        ChatModelOption mac = ChatModelCatalog.For(ChatPlatform.MacCatalyst).Single(m => m.Id == "Gemma4_12B");
        ChatModelOption windows = ChatModelCatalog.For(ChatPlatform.Windows).Single(m => m.Id == "Gemma4_12B");
        Assert.That(mac.Detail, Does.Contain("Mac"));
        Assert.That(windows.Detail, Does.Contain("CPU only on Windows"));
        Assert.That(mac.Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        Assert.That(windows.Backends, Is.EqualTo(new[] { "cpu" }));
    }

    [Test]
    public void TheNpuIsOfferedForGemma4OnWindowsOnly()
    {
        // NVIDIA TensorRT-RTX: E2B, E4B and 12B (NVIDIA's partition policy is Gemma 4's), after the CPU and the GPU; not
        // MedGemma (the policy splits its prefill) nor the Qwen models (theirs splits them in dozens of pieces).
        IList<ChatModelOption> windows = ChatModelCatalog.For(ChatPlatform.Windows, npuAvailable: true);
        Assert.That(windows.Where(m => m.Backends.Contains("npu")).Select(m => m.Id), Is.EqualTo(new[] { "Gemma4E2B", "Gemma4E4B", "Gemma4_12B" }));
        Assert.That(windows.Single(m => m.Id == "Gemma4_12B").Backends, Is.EqualTo(new[] { "cpu", "npu" }), "12B: no GPU on Windows (its pictures), the NPU instead");
        Assert.That(windows.Single(m => m.Id == "Gemma4E2B").Backends, Is.EqualTo(new[] { "cpu", "gpu", "npu" }));
        Assert.That(ChatModelCatalog.For(ChatPlatform.Windows, gpuAvailable: false, npuAvailable: true).Single(m => m.Id == "Gemma4E2B").Backends,
            Is.EqualTo(new[] { "cpu", "npu" }));
        Assert.That(ChatModelCatalog.For(ChatPlatform.Windows).Any(m => m.Backends.Contains("npu")), Is.False, "not unless TensorRT-RTX was found");
        foreach (ChatPlatform platform in new[] { ChatPlatform.Android, ChatPlatform.iOS, ChatPlatform.MacCatalyst })
            Assert.That(ChatModelCatalog.For(platform, npuAvailable: true).Any(m => m.Backends.Contains("npu")), Is.False, platform.ToString());
    }

    [Test]
    public void ALowMemoryDeviceGetsOnlyWhatFitsAnIPhone12()
    {
        IList<ChatModelOption> small = ChatModelCatalog.For(ChatPlatform.iOS, lowMemory: true);
        Assert.That(small.Select(m => m.Id), Is.EqualTo(new[] { "Qwen3", "Qwen35_0_8B_VL", "Qwen35_2B", "Gemma4E2B", "Gemma4E4B" }));
        Assert.That(small.Single(m => m.Id == "Gemma4E4B").Backends, Is.EqualTo(new[] { "gpu" }), "E4B's CPU ran out of memory for a picture");
        Assert.That(small.Single(m => m.Id == "Gemma4E2B").Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        Assert.That(((Emgu.LiteRT.LM.Models.Gemma4)small.Single(m => m.Id == "Gemma4E2B").Create()).SmallPrefillOnly, Is.True);
        IList<ChatModelOption> large = ChatModelCatalog.For(ChatPlatform.iOS);
        Assert.That(large.Any(m => m.Id == "Qwen35_4B"), Is.True);
        Assert.That(large.Any(m => m.Id == "Bonsai8B"), Is.True);
        Assert.That(small.Any(m => m.Id == "Bonsai8B"), Is.False);
        Assert.That(large.Single(m => m.Id == "Gemma4E4B").Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        Assert.That(((Emgu.LiteRT.LM.Models.Gemma4)large.Single(m => m.Id == "Gemma4E4B").Create()).SmallPrefillOnly, Is.False);
    }

    // A gated download: it needs the Hugging Face token the settings keep; the GPU on a Mac, Android and iOS (each tried), the CPU on Windows (not tried); not on a device
    // with little memory (4.7 GB, like E4B, which is kept there only on the GPU).
    [Test]
    public void MedGemmaIsOfferedWithItsTokenNote()
    {
        foreach (ChatPlatform platform in Enum.GetValues(typeof(ChatPlatform)))
        {
            ChatModelOption medGemma = ChatModelCatalog.For(platform).Single(m => m.Id == "MedGemma2E4B");
            Assert.That(medGemma.Create(), Is.InstanceOf<Emgu.LiteRT.LM.Models.MedGemma2E4B>(), platform.ToString());
            Assert.That(medGemma.ModelFile.Url, Does.Contain("medgemma-2-e4b-it"), platform.ToString());
            Assert.That(medGemma.Detail, Does.Contain("token"), platform.ToString());
            Assert.That(medGemma.CanUseTools && medGemma.AcceptsImages && medGemma.AcceptsAudio, Is.True, platform.ToString());
            // The GPU everywhere (Windows since 2026-12-07); never the NPU, even where TensorRT-RTX runs.
            Assert.That(medGemma.Backends, Is.EqualTo(new[] { "cpu", "gpu" }), platform.ToString());
        }
        Assert.That(ChatModelCatalog.For(ChatPlatform.iOS, lowMemory: true).Any(m => m.Id == "MedGemma2E4B"), Is.False);
        Assert.That(ChatModelCatalog.For(ChatPlatform.MacCatalyst, gpuAvailable: false).Single(m => m.Id == "MedGemma2E4B").Backends, Is.EqualTo(new[] { "cpu" }));
        Assert.That(ChatModelCatalog.For(ChatPlatform.Windows, npuAvailable: true).Single(m => m.Id == "MedGemma2E4B").Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
    }

    // Once its file is on the device, MedGemma's line stops telling the user to accept the terms and add a token.
    [Test]
    public void MedGemmaDropsTheDownloadInstructionsOnceItIsOnTheDevice()
    {
        ChatModelOption medGemma = ChatModelCatalog.For(ChatPlatform.Android).Single(m => m.Id == "MedGemma2E4B");
        Assert.That(medGemma.DetailWhenDownloaded, Is.Not.Null);
        Assert.That(medGemma.DetailWhenDownloaded, Does.Not.Contain("token"));
        Assert.That(medGemma.DetailWhenDownloaded, Does.Contain("not for clinical use"));
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "catalog_detail_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            string file = System.IO.Path.Combine(folder, "medgemma.litertlm");
            medGemma.ModelFile.LocalFile = file;
            Assert.That(medGemma.CurrentDetail, Is.EqualTo(medGemma.Detail), "no file yet");
            System.IO.File.WriteAllBytes(file, new byte[16]);
            Assert.That(medGemma.CurrentDetail, Is.EqualTo(medGemma.DetailWhenDownloaded), "the file is there");
            // An empty file is not a download.
            System.IO.File.WriteAllBytes(file, new byte[0]);
            Assert.That(medGemma.CurrentDetail, Is.EqualTo(medGemma.Detail));
        }
        finally
        {
            try { System.IO.Directory.Delete(folder, true); } catch (Exception) { }
        }
        // A model with no line of its own always shows Detail.
        var plain = new ChatModelOption("X", "X", () => null) { Detail = "line" };
        Assert.That(plain.CurrentDetail, Is.EqualTo("line"));
    }

    [Test]
    public void An12GBIPadAlsoGetsGemma12B()
    {
        Assert.That(ChatModelCatalog.For(ChatPlatform.iOS).Any(m => m.Id == "Gemma4_12B"), Is.False);
        ChatModelOption ipad = ChatModelCatalog.For(ChatPlatform.iOS, highMemory: true).Single(m => m.Id == "Gemma4_12B");
        Assert.That(ipad.Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        Assert.That(ipad.Detail, Does.Contain("iPad"));
        Assert.That(ChatModelCatalog.For(ChatPlatform.Android, highMemory: true).Any(m => m.Id == "Gemma4_12B"), Is.False);
    }

    [Test]
    public void TheFlagsMatchWhatTheModelsCanDo()
    {
        foreach (ChatModelOption option in ChatModelCatalog.For(ChatPlatform.MacCatalyst))
        {
            Assert.That(option.ModelFile, Is.Not.Null, option.DisplayName);
            bool gemma = option.Id.StartsWith("Gemma4", StringComparison.Ordinal) || option.Id == "MedGemma2E4B";
            Assert.That(option.CanUseTools, Is.EqualTo(gemma), option.DisplayName + " tools");
            // Gemma's windows go up to ~32k, Qwen4 35B-A3B's (a file with no fixed size) to 16k, the most tried; the Qwen files are fixed.
            Assert.That(option.MaxContextWindow > 0, Is.EqualTo(gemma || option.Id == "Qwen4_35B_A3B"), option.DisplayName + " context window choice");
            Assert.That(option.Create().GetType().Name, Is.EqualTo(option.Id), option.DisplayName + " instance");
        }
    }

    [Test]
    public void TheGpuIsOfferedWhereItWasVerified()
    {
        IList<ChatModelOption> android = ChatModelCatalog.For(ChatPlatform.Android);
        IList<ChatModelOption> mac = ChatModelCatalog.For(ChatPlatform.MacCatalyst);
        ChatModelOption gemma = android.Single(o => o.Id == "Gemma4E2B");
        Assert.That(gemma.DisplayName, Is.EqualTo("Gemma 4 E2B"));
        Assert.That(gemma.Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        Assert.That(android.Single(o => o.Id == "Gemma4E4B").Backends, Is.EqualTo(new[] { "cpu", "gpu" }), "E4B on Android's GPU too");
        Assert.That(android.Single(o => o.Id == "Qwen3").Backends, Is.EqualTo(new[] { "cpu" }));
        Assert.That(mac.Single(o => o.Id == "Gemma4E4B").Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        // iOS: the Gemma 4 models on the GPU (Metal) too, the others on the CPU.
        IList<ChatModelOption> ios = ChatModelCatalog.For(ChatPlatform.iOS);
        Assert.That(ios.Where(o => o.Id.StartsWith("Gemma4", StringComparison.Ordinal)).All(o => o.Backends.SequenceEqual(new[] { "cpu", "gpu" })), Is.True);
        Assert.That(ios.Where(o => o.Id.StartsWith("Qwen", StringComparison.Ordinal)).All(o => o.Backends.SequenceEqual(new[] { "cpu" })), Is.True);
        Assert.That(gemma.CanUseTools && gemma.AcceptsImages && gemma.AcceptsAudio && gemma.CanSummarize, Is.True);
        Assert.That(gemma.ContextWindow, Is.EqualTo(8192));
        Assert.That(gemma.MaxContextWindow, Is.EqualTo(32000));
        Assert.That(gemma.DownloadSize, Is.EqualTo(2367L << 20));
        Assert.That(android.Single(o => o.Id == "Qwen35_0_8B_VL").CanThink, Is.False);
        Assert.That(android.Single(o => o.Id == "Qwen35_2B").CanThink, Is.False);
        // Qwen3.5 2B on the GPU on Windows only (an RTX 3070's WebGPU: TestQwen35_2BChatGpu); a Galaxy S10's GPU was slower than its CPU.
        Assert.That(ChatModelCatalog.For(ChatPlatform.Windows).Single(o => o.Id == "Qwen35_2B").Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        Assert.That(ChatModelCatalog.For(ChatPlatform.Windows, gpuAvailable: false).Single(o => o.Id == "Qwen35_2B").Backends, Is.EqualTo(new[] { "cpu" }));
        foreach (ChatPlatform platform in new[] { ChatPlatform.Android, ChatPlatform.iOS, ChatPlatform.MacCatalyst })
            Assert.That(ChatModelCatalog.For(platform).Single(o => o.Id == "Qwen35_2B").Backends, Is.EqualTo(new[] { "cpu" }), platform.ToString());
        Assert.That(ChatModelCatalog.For(ChatPlatform.Android), Is.Not.SameAs(android), "each call makes new options");
    }

    [Test]
    public void WithoutAGpuAcceleratorEveryModelIsOnTheCpu()
    {
        // A Windows build without the WebGPU bundle: GPU entries could only fail to load.
        IList<ChatModelOption> windows = ChatModelCatalog.For(ChatPlatform.Windows, gpuAvailable: false);
        Assert.That(windows.Select(m => m.Id), Is.EqualTo(ChatModelCatalog.For(ChatPlatform.Windows).Select(m => m.Id)), "the same models");
        Assert.That(windows.All(m => m.Backends.SequenceEqual(new[] { "cpu" })), Is.True);
        Assert.That(ChatModelCatalog.For(ChatPlatform.Windows).Single(m => m.Id == "Gemma4E4B").Backends, Is.EqualTo(new[] { "cpu", "gpu" }));
        // A small iPhone without one keeps E4B on the CPU rather than offering it nowhere.
        Assert.That(ChatModelCatalog.For(ChatPlatform.iOS, lowMemory: true, gpuAvailable: false).Single(m => m.Id == "Gemma4E4B").Backends,
            Is.EqualTo(new[] { "cpu" }));
    }
}
