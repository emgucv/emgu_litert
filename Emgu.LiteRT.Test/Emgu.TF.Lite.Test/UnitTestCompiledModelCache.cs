// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.IO;
using Emgu.LiteRT.LM;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// CompiledModelCache.ClearIfRuntimeChanged with an explicit runtime stamp: files only, no native library.
[TestFixture]
public class UnitTestCompiledModelCache
{
    private string _folder;

    private static readonly string[] GpuCaches =
    {
        "flux2_dit_1793633189_4267474352_mldrift_program_cache.bin",
        "flux2_dit_1793633189_4267474352_mldrift_weight_cache.bin",
    };
    private const string CpuCache = "flux2_dit_1793633189_4267474352.xnnpack_cache";

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "emgu-compiled-model-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        foreach (string name in GpuCaches)
            File.WriteAllText(Path.Combine(_folder, name), "cache");
        File.WriteAllText(Path.Combine(_folder, CpuCache), "cache");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, true);
    }

    private bool Exists(string name) => File.Exists(Path.Combine(_folder, name));

    private string Stamp() => File.ReadAllText(Path.Combine(_folder, CompiledModelCache.StampFileName));

    [Test]
    public void CachesWithoutAStampAreDroppedAndTheStampWritten()
    {
        Assert.That(CompiledModelCache.ClearIfRuntimeChanged(_folder, "runtime A"), Is.EqualTo(2));
        foreach (string name in GpuCaches)
            Assert.That(Exists(name), Is.False, name);
        Assert.That(Exists(CpuCache), Is.True, "the XNNPACK cache is left alone");
        Assert.That(Stamp(), Is.EqualTo("runtime A"));
    }

    [Test]
    public void CachesOfTheSameRuntimeAreKept()
    {
        CompiledModelCache.ClearIfRuntimeChanged(_folder, "runtime A");
        foreach (string name in GpuCaches)
            File.WriteAllText(Path.Combine(_folder, name), "new cache");
        Assert.That(CompiledModelCache.ClearIfRuntimeChanged(_folder, "runtime A"), Is.Zero);
        foreach (string name in GpuCaches)
            Assert.That(Exists(name), Is.True, name);
    }

    [Test]
    public void CachesOfAnotherRuntimeAreDropped()
    {
        CompiledModelCache.ClearIfRuntimeChanged(_folder, "runtime A");
        foreach (string name in GpuCaches)
            File.WriteAllText(Path.Combine(_folder, name), "cache of A");
        Assert.That(CompiledModelCache.ClearIfRuntimeChanged(_folder, "runtime B"), Is.EqualTo(2));
        foreach (string name in GpuCaches)
            Assert.That(Exists(name), Is.False, name);
        Assert.That(Stamp(), Is.EqualTo("runtime B"));
    }

    [Test]
    public void AMissingFolderIsCreatedWithItsStamp()
    {
        string folder = Path.Combine(_folder, "bonsai-flux2-cache");
        Assert.That(CompiledModelCache.ClearIfRuntimeChanged(folder, "runtime A"), Is.Zero);
        Assert.That(File.ReadAllText(Path.Combine(folder, CompiledModelCache.StampFileName)), Is.EqualTo("runtime A"));
    }

    [Test]
    public void NothingToDoForNoFolder()
    {
        Assert.That(CompiledModelCache.ClearIfRuntimeChanged(null, "runtime A"), Is.Zero);
        Assert.That(CompiledModelCache.ClearIfRuntimeChanged("", "runtime A"), Is.Zero);
    }

    [TestCase(@"C:\models\flux2-klein-4b.litertlm", @"C:\caches\flux2-klein-cache", @"C:\caches\flux2-klein-cache")]
    [TestCase("flux2-klein-4b.litertlm", null, ".")]
    [TestCase(null, null, null)]
    [TestCase(@"C:\models\gemma-4-E2B-it.litertlm", ":memory", null)]
    [TestCase(@"C:\models\gemma-4-E2B-it.litertlm", ":nocache", null)]
    public void CacheFolderIsTheGivenOneOrTheModelsFolder(string modelPath, string cacheDir, string expected)
    {
        Assert.That(CompiledModelCache.CacheFolder(modelPath, cacheDir), Is.EqualTo(expected));
    }

    [Test]
    public void CacheFolderDefaultsToTheModelFilesFolder()
    {
        string model = Path.Combine(_folder, "flux2-klein-4b.litertlm");
        Assert.That(CompiledModelCache.CacheFolder(model, null), Is.EqualTo(_folder));
    }
}
