// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Emgu.LiteRT.LM.Chat;
using Emgu.LiteRT.LM.Chat.Sqlite;
using Emgu.LiteRT.LM.Models;
using Emgu.LiteRT.Util;
using NUnit.Framework;
using SQLite;

namespace Emgu.TF.Lite.Test;

// A new version of a model's file (Gemma 4's of 2026-12-14): the old file on the device keeps working
// (LanguageModel.PreviousModelFiles, ModelLoadState.UpdateFile), UpdateAsync replaces it and the caches made for the old file
// go (LanguageModel.DeleteCachesOfReplacedFile, ModelCaches.DeleteForIdentifier), and saved chats name the model, not its file.
// No model is loaded: the files are small ones made here.
[TestFixture]
public class UnitTestModelUpdate
{
    private string _folder;

    [SetUp]
    public void Setup()
    {
        _folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, "model-update-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void Cleanup()
    {
        SQLiteAsyncConnection.ResetPool();
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, true);
    }

    private static string Sha256(string content)
    {
        using (SHA256 sha = SHA256.Create())
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(content)).Select(b => b.ToString("X2")));
    }

    // A model whose file has two versions (the same file name, another content).
    private sealed class TwoVersions : LanguageModel
    {
        private readonly string _path;
        private readonly string _oldContent;
        private readonly string _newContent;

        public TwoVersions(string path, string oldContent, string newContent)
        {
            _path = path;
            _oldContent = oldContent;
            _newContent = newContent;
        }

        private DownloadableFile File(string content) =>
            new DownloadableFile("https://example.invalid/model.litertlm", null, Sha256(content)) { LocalFile = _path };

        public override DownloadableFile DefaultModelFile => File(_newContent);
        public override IReadOnlyList<DownloadableFile> PreviousModelFiles => new[] { File(_oldContent) };
        public override string UpdateNotes => "It is better.";
    }

    private (TwoVersions model, string path) MakeModel(string installed)
    {
        string path = Path.Combine(_folder, "model.litertlm");
        var model = new TwoVersions(path, "old version", "new version");
        if (installed != null)
        {
            File.WriteAllText(path, installed);
            // A load verifies the file and writes the marker that makes later checks cheap.
            Assert.That(model.DefaultModelFile.IsLocalFileValid || model.PreviousModelFiles[0].IsLocalFileValid, Is.True);
        }
        return (model, path);
    }

    [Test]
    public void AnOlderFileOnTheDeviceLoadsAsItIsAndTheNewOneIsAnUpdate()
    {
        var (model, path) = MakeModel("old version");
        using (model)
        {
            var state = new ModelLoadState(model);
            Assert.That(state.IsUpdateAvailable, Is.True);
            Assert.That(state.ModelFile.Sha256Hash, Is.EqualTo(Sha256("old version")));
            Assert.That(state.UpdateFile.Sha256Hash, Is.EqualTo(Sha256("new version")));
            Assert.That(state.IsDownloaded, Is.True, "The old file needs no download to load.");
        }
    }

    [Test]
    public void TheNewFileOnTheDeviceIsNoUpdateAndNoFileIsAFullDownload()
    {
        var (current, currentPath) = MakeModel("new version");
        using (current)
        {
            var state = new ModelLoadState(current);
            Assert.That(state.IsUpdateAvailable, Is.False);
            Assert.That(state.ModelFile.Sha256Hash, Is.EqualTo(Sha256("new version")));
        }
        // Both models use the same file name in this folder: take the first one's file away.
        File.Delete(currentPath);
        File.Delete(currentPath + ".sha256ok");
        var (none, _) = MakeModel(null);
        using (none)
        {
            var state = new ModelLoadState(none);
            Assert.That(state.IsUpdateAvailable, Is.False, "Nothing on the device to update: it downloads the new version.");
            Assert.That(state.ModelFile.Sha256Hash, Is.EqualTo(Sha256("new version")));
            Assert.That(state.IsDownloaded, Is.False);
        }
    }

    [Test]
    public async Task ACancelledUpdateGoesBackToTheOldFileWhichStaysOnTheDevice()
    {
        var (model, path) = MakeModel("old version");
        using (model)
        {
            var state = new ModelLoadState(model);
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string downloaded = null;
            state.Downloader = async (file, name, progress, token) =>
            {
                downloaded = file.Sha256Hash;
                started.TrySetResult(true);
                await Task.Delay(Timeout.Infinite, token);
            };
            Task<bool> update = state.UpdateAsync();
            await started.Task;
            Assert.That(downloaded, Is.EqualTo(Sha256("new version")), "The update downloads the new version.");
            Assert.That(state.IsUpdateAvailable, Is.False);
            state.Cancel();
            Assert.That(await update, Is.False);
            Assert.That(state.IsUpdateAvailable, Is.True, "Cancelled: the update is still on offer.");
            Assert.That(state.ModelFile.Sha256Hash, Is.EqualTo(Sha256("old version")));
            Assert.That(state.IsDownloaded, Is.True);
            Assert.That(File.ReadAllText(path), Is.EqualTo("old version"), "The old file is untouched until the new one is complete.");
        }
    }

    [Test]
    public void WithNoUpdateOnOfferUpdateAsyncDoesNothing()
    {
        var (model, _) = MakeModel("old version");
        using (model)
        {
            // A state made for one file (no versions to choose from) has no update.
            var state = new ModelLoadState(model, model.DefaultModelFile);
            Assert.That(state.IsUpdateAvailable, Is.False);
            Assert.That(state.UpdateAsync().Result, Is.False);
        }
    }

    [Test]
    public void TheCachesOfTheReplacedFileGoWhateverTheBackendAndNothingElse()
    {
        string name = "gemma-4-E4B-it.litertlm";
        string[] old =
        {
            name + "_1700000000_3659530240.xnnpack_cache",
            name + "_1700000000_3659530240_mldrift_weight_cache.bin",
            name + "_1700000000_3659530240.mtp_drafter_mldrift_program_cache.bin",
        };
        string[] keep =
        {
            name + "_1800000000_3486040064.xnnpack_cache",
            "other-model.litertlm_1700000000_3659530240.xnnpack_cache",
            name,
            name + ".sha256ok",
        };
        foreach (string file in old.Concat(keep))
            File.WriteAllText(Path.Combine(_folder, file), "x");
        long deleted = ModelCaches.DeleteForIdentifier(_folder, name, "1700000000_3659530240");
        Assert.That(deleted, Is.EqualTo(old.Length));
        foreach (string file in old)
            Assert.That(File.Exists(Path.Combine(_folder, file)), Is.False, file);
        foreach (string file in keep)
            Assert.That(File.Exists(Path.Combine(_folder, file)), Is.True, file);
    }

    [Test]
    public void Gemma4AlsoDeletesTheTensorRtEngineFolderWhichIsNamedAfterTheFileOnly()
    {
        string path = Path.Combine(_folder, "gemma-4-E4B-it.litertlm");
        File.WriteAllText(path, "x");
        string engines = Gemma4.TensorRtCacheFolder(path);
        Directory.CreateDirectory(Path.Combine(engines, "aot"));
        File.WriteAllText(Path.Combine(engines, "aot", "engine.plan"), "12345");
        File.WriteAllText(path + "_1700000000_10.xnnpack_cache", "x");
        using (var model = new Gemma4E4B())
        {
            long deleted = model.DeleteCachesOfReplacedFile(path, "1700000000_10");
            Assert.That(deleted, Is.EqualTo(1 + 5));
        }
        Assert.That(Directory.Exists(engines), Is.False);
        Assert.That(File.Exists(path), Is.True);
    }

    [TestCase(typeof(Gemma4E2B))]
    [TestCase(typeof(Gemma4E4B))]
    public void TheGemma4PinsAreTheNewFilesAndTheOldOnesStillAccepted(Type type)
    {
        using (var model = (LanguageModel)Activator.CreateInstance(type))
        {
            DownloadableFile latest = model.DefaultModelFile;
            DownloadableFile previous = model.PreviousModelFiles.Single();
            // The same file on the device: its name, so settings, caches and the storage page keep finding it.
            Assert.That(Path.GetFileName(previous.LocalFile), Is.EqualTo(Path.GetFileName(latest.LocalFile)));
            Assert.That(previous.Sha256Hash, Is.Not.EqualTo(latest.Sha256Hash));
            // Both pinned to a revision (40 hex digits), not main.
            foreach (DownloadableFile file in new[] { latest, previous })
                Assert.That(file.Url, Does.Match("/resolve/[0-9a-f]{40}/"));
            Assert.That(previous.Url, Is.Not.EqualTo(latest.Url));
            Assert.That(model.UpdateNotes, Is.Not.Empty);
        }
    }

    [Test]
    public async Task ASavedChatNamesTheModelNotItsFileSoItOpensAfterTheFileChanged()
    {
        var store = new ChatHistoryStore(Path.Combine(_folder, "history"));
        try
        {
            int e4b = await store.CreateChatAsync("About France", "Gemma4E4B");
            int e2b = await store.CreateChatAsync("About Spain", "Gemma4E2B");
            foreach (ChatPlatform platform in new[] { ChatPlatform.Android, ChatPlatform.iOS, ChatPlatform.MacCatalyst, ChatPlatform.Windows })
            {
                IList<ChatModelOption> models = ChatModelCatalog.For(platform);
                foreach (int id in new[] { e4b, e2b })
                {
                    ChatRecord chat = await store.GetChatAsync(id);
                    // What the page does to open a chat (PrepareForChat): the option with the chat's model id.
                    ChatModelOption option = models.FirstOrDefault(m => m.Id == chat.Model);
                    Assert.That(option, Is.Not.Null, chat.Model + " on " + platform);
                    // The option's file is the new pin; the chat holds no hash, so the old file's chats name the same model.
                    Assert.That(Path.GetFileName(option.ModelFile.LocalFile), Does.StartWith("gemma-4-"));
                }
            }
        }
        finally
        {
            await store.CloseAsync();
        }
    }

    private sealed class E2BProbe : Gemma4E2B { public bool Accurate(DownloadableFile f) => Accurate16BitOnGpu(f); }
    private sealed class E4BProbe : Gemma4E4B { public bool Accurate(DownloadableFile f) => Accurate16BitOnGpu(f); }
    private sealed class MedGemmaProbe : MedGemma2E4B { public bool Accurate(DownloadableFile f) => Accurate16BitOnGpu(f); }
    private sealed class TwelveBProbe : Gemma4_12B { public bool Accurate(DownloadableFile f) => Accurate16BitOnGpu(f); }

    [Test]
    public void OnlyTheFilesOfThe20261214UpdateUse16BitActivationsOnTheGpu()
    {
        using var e2b = new E2BProbe();
        using var e4b = new E4BProbe();
        Assert.That(e2b.Accurate(Gemma4E2B.ModelFile), Is.True);
        Assert.That(e2b.Accurate(Gemma4E2B.PreviousModelFile), Is.False, "the old file failed with 16-bit on the phones and the iPad");
        Assert.That(e2b.Accurate(null), Is.False);
        Assert.That(e2b.Accurate(new DownloadableFile("https://example.com/x.litertlm", "x")), Is.False, "a file without a hash is not known");
        Assert.That(e2b.Accurate(Gemma4E4B.ModelFile), Is.False, "the other model's file is not E2B's");
        Assert.That(e4b.Accurate(Gemma4E4B.ModelFile), Is.True);
        Assert.That(e4b.Accurate(Gemma4E4B.PreviousModelFile), Is.False);
        using var med = new MedGemmaProbe();
        Assert.That(med.Accurate(MedGemma2E4B.ModelFile), Is.True, "MedGemma was right with 16-bit on the Mac, the iPad, the Fold and the S10");
        Assert.That(med.Accurate(null), Is.False);
        Assert.That(med.Accurate(Gemma4E4B.ModelFile), Is.False, "the Gemma 4 E4B file is not MedGemma's");
        using var twelve = new TwelveBProbe();
        Assert.That(twelve.Accurate(Gemma4E2B.ModelFile), Is.False, "12B was not tried with 16-bit");
    }
}
