// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.IO;
using System.Linq;
using Emgu.LiteRT.LM.Models;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// ModelCaches: the caches of an older copy of a model file, named the way LiteRT-LM names them, are found and deleted;
// the current file's caches, another model's and other files are left. Model-free: the files are small stand-ins.
[TestFixture]
public class UnitTestModelCaches
{
    private string _folder;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "ModelCachesTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, true);
    }

    private string Touch(string name, int length = 1)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    private string Model(string name, DateTime writeTimeUtc, int length)
    {
        string path = Touch(name, length);
        File.SetLastWriteTimeUtc(path, writeTimeUtc);
        return path;
    }

    [Test]
    public void TheIdentifierIsTheFilesTimeAndSize()
    {
        string model = Model("model.litertlm", new DateTime(2026, 11, 19, 4, 41, 19, DateTimeKind.Utc), 1234);
        Assert.That(ModelCaches.CacheIdentifier(model), Is.EqualTo("1795063279_1234"));
    }

    [Test]
    public void OldCachesOfEveryBackendAreDeleted()
    {
        string model = Model("gemma-4-E4B-it.litertlm", new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc), 100);
        string id = ModelCaches.CacheIdentifier(model);
        string[] current =
        {
            Touch("gemma-4-E4B-it.litertlm_" + id + ".xnnpack_cache"),
        };
        string[] old =
        {
            // The CPU, GPU and vision-encoder caches of the copy downloaded before.
            Touch("gemma-4-E4B-it.litertlm_1795063279_3659530240.xnnpack_cache", 10),
            Touch("gemma-4-E4B-it.litertlm_1795063279_3659530240_mldrift_program_cache.bin", 20),
            Touch("gemma-4-E4B-it.litertlm_1795063279_3659530240_mldrift_weight_cache.bin", 30),
            Touch("gemma-4-E4B-it.litertlm.vision_encoder_1795063279_3659530240_mldrift_weight_cache.bin", 40),
            Touch("gemma-4-E4B-it.litertlm_1795063279_3659530240.audio_adapter.xnnpack_cache", 50),
        };
        string[] others =
        {
            Touch("gemma-4-E4B-it.litertlm.sha256ok"),
            Touch("gemma-4-E2B-it.litertlm_1796054568_2588147712_mldrift_weight_cache.bin"),
            Touch("Qwen3-0.6B_dynamic_wi4b32_afp32.litertlm_1795062236_343490560.xnnpack_cache"),
        };

        Assert.That(ModelCaches.FindStale(model, _folder, Path.GetFileName(model)).OrderBy(p => p), Is.EqualTo(old.OrderBy(p => p)));
        Assert.That(ModelCaches.DeleteStale(model, _folder, Path.GetFileName(model)), Is.EqualTo(150));
        Assert.That(old.Where(File.Exists), Is.Empty);
        Assert.That(current.Concat(others).Concat(new[] { model }).All(File.Exists), Is.True);
    }

    [Test]
    public void NothingIsDeletedWithoutACacheOfTheCurrentFile()
    {
        // A name or a time read differently from LiteRT-LM would make every cache look old: then nothing goes.
        string model = Model("model.litertlm", new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc), 100);
        string old = Touch("model.litertlm_1795063279_3659530240.xnnpack_cache");
        Assert.That(ModelCaches.FindStale(model, _folder, "model.litertlm"), Is.Empty);
        Assert.That(ModelCaches.DeleteStale(model, _folder, "model.litertlm"), Is.EqualTo(0));
        Assert.That(File.Exists(old), Is.True);
    }

    [Test]
    public void AFolderOfItsOwnAndAModelNamePrefix()
    {
        // Bonsai's and Kokoro's caches are in a folder of their own, named after their graphs.
        string model = Model("bonsai-flux2-4b-512.litertlm", new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc), 100);
        string id = ModelCaches.CacheIdentifier(model);
        string cache = Path.Combine(_folder, "bonsai-flux2-512-cache");
        Directory.CreateDirectory(cache);
        File.WriteAllBytes(Path.Combine(cache, "flux2_dit_" + id + ".xnnpack_cache"), new byte[1]);
        string old = Path.Combine(cache, "flux2_dit_1795492592_4267950124_mldrift_weight_cache.bin");
        File.WriteAllBytes(old, new byte[1]);
        Assert.That(ModelCaches.DeleteStale(model, cache, ""), Is.EqualTo(1));
        Assert.That(File.Exists(old), Is.False);

        // Parakeet's are next to the model file, named after the model, not the file.
        string parakeet = Model("parakeet_tdt_0.6b_v3_5s_i8_stateful.litertlm", new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc), 100);
        Touch("parakeet-tdt-0.6b-v3_" + ModelCaches.CacheIdentifier(parakeet) + ".xnnpack_cache");
        string oldParakeet = Touch("parakeet-tdt-0.6b-v3_1795058038_614588752.xnnpack_cache");
        Assert.That(ModelCaches.FindStale(parakeet, _folder, "parakeet-tdt-0.6b-v3_"), Is.EqualTo(new[] { oldParakeet }));
    }
}
