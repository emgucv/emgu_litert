// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Emgu.LiteRT.LM;
using Emgu.LiteRT.LM.Models;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// LiteRT-LM's ModelSync (C API 1.1.0, c/model_sync.h) through Emgu.LiteRT.LM: a local .litertlm brought up to date from a "remote"
// one, here another copy on disk (ModelSyncRangeFetchers.FromFile) or a counting fetcher around it. Which sections can be reused
// depends on the file: ModelSync compares the SHA-256 each section carries, and only the newest files have them (MedGemma 2 E4B's
// does; EmbeddingGemma 2, Gemma 4, Qwen3, Kokoro and the others on this Mac have none, so their plan is always a full download,
// checked on 2026-12-06). The full-download tests use EmbeddingGemma 2's 165 MB file and the reuse tests MedGemma's 4.7 GB one,
// each only when it is already downloaded (the tests don't download); the options need no file.
[TestFixture, Category("Native")]
public class UnitTestModelSync
{
    private string _folder;

    [SetUp]
    public void MakeFolder()
    {
        _folder = Path.Combine(Path.GetTempPath(), "model_sync_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void DeleteFolder()
    {
        try { Directory.Delete(_folder, true); } catch (Exception) { }
    }

    // The downloaded file, or the test is skipped.
    private static string RemoteModel()
    {
        string path = EmbeddingGemma2.ModelFile.LocalFile;
        if (!File.Exists(path) || new FileInfo(path).Length < 1000000)
            Assert.Ignore("EmbeddingGemma 2 (text, 270M) is not downloaded: " + path);
        return path;
    }

    // MedGemma 2 E4B's file: sections with hashes (4.7 GB: tests that copy it need EMGU_MODEL_SYNC_LARGE=1).
    private static string HashedModel()
    {
        string path = MedGemma2E4B.ModelFile.LocalFile;
        if (!File.Exists(path) || new FileInfo(path).Length < 1000000000)
            Assert.Ignore("MedGemma 2 E4B is not downloaded: " + path);
        return path;
    }

    private static void RequireLarge()
    {
        if (Environment.GetEnvironmentVariable("EMGU_MODEL_SYNC_LARGE") != "1")
            Assert.Ignore("Copies a 4.7 GB model: set EMGU_MODEL_SYNC_LARGE=1");
    }

    private static string Hash(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream));
    }

    // A copy of the model with a few bytes changed far into the file, where the weights are, so most sections still match.
    private string ChangedCopy(string source, int changes = 3)
    {
        string copy = Path.Combine(_folder, "changed.litertlm");
        File.Copy(source, copy);
        using (var stream = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite))
        {
            for (int i = 1; i <= changes; i++)
            {
                stream.Position = stream.Length * i / (changes + 1);
                int value = stream.ReadByte();
                stream.Position = stream.Length * i / (changes + 1);
                stream.WriteByte((byte)(value ^ 0xFF));
            }
        }
        return copy;
    }

    // Counts the bytes the sync asked for.
    private sealed class Counter
    {
        public long Bytes;
        public int Calls;
        public readonly List<string> Ranges = new List<string>();
        public ModelSyncRangeFetcher Around(ModelSyncRangeFetcher inner)
        {
            return (offset, length, writer) =>
            {
                Interlocked.Add(ref Bytes, length);
                Interlocked.Increment(ref Calls);
                lock (Ranges)
                    Ranges.Add(offset + "+" + length);
                inner(offset, length, writer);
            };
        }
    }

    [Test]
    public void OptionsTakeTheirSettingsAndRefuseABadThreshold()
    {
        using (var options = new ModelSyncOptions())
        {
            Assert.That(options.FullDownloadThreshold, Is.Null, "the C API has no getter: nothing set yet");
            options.FullDownloadThreshold = 0.5;
            options.FullDownloadThreshold = 0.0;
            options.FullDownloadThreshold = 1.0;
            options.Clean = true;
            options.CheckDiskSpace = false;
            options.AllowOfflineFallback = false;
            Assert.That(options.Clean, Is.True);
            Assert.That(options.CheckDiskSpace, Is.False);
            Assert.That(options.AllowOfflineFallback, Is.False);
            foreach (double bad in new[] { -0.1, 1.1, double.NaN })
            {
                LiteRtLmException e = Assert.Throws<LiteRtLmException>(() => options.FullDownloadThreshold = bad);
                Assert.That(e.Status, Is.EqualTo(LiteRtLmStatusCode.InvalidArgument));
            }
            Assert.That(options.FullDownloadThreshold, Is.EqualTo(1.0), "a refused value leaves the setting as it was");
            Assert.Throws<ArgumentNullException>(() => options.Clean = null);
        }
    }

    [Test]
    public void ArgumentsAreChecked()
    {
        Assert.Throws<ArgumentNullException>(() => new ModelSyncPlan(null, null));
        Assert.Throws<ArgumentException>(() => ModelSync.Update(null, "", ModelSyncRangeFetchers.FromFile("x")));
        Assert.Throws<ArgumentException>(() => ModelSync.CacheSync("", "id", ModelSyncRangeFetchers.FromFile("x")));
        Assert.Throws<ArgumentException>(() => ModelSync.CacheSync(_folder, "", ModelSyncRangeFetchers.FromFile("x")));
        Assert.Throws<ArgumentException>(() => ModelSyncRangeFetchers.FromFile(""));
    }

    [Test]
    public void ANewModelIsAllToDownload()
    {
        string remote = RemoteModel();
        using (var plan = new ModelSyncPlan(Path.Combine(_folder, "missing.litertlm"), ModelSyncRangeFetchers.FromFile(remote)))
        {
            Assert.That(plan.IsUpToDate, Is.False);
            Assert.That(plan.TotalRemoteSize, Is.EqualTo(new FileInfo(remote).Length));
            Assert.That(plan.BytesToDownload, Is.EqualTo(plan.TotalRemoteSize));
            Assert.That(plan.BytesToReuse, Is.EqualTo(0));
            Assert.That(plan.Summary, Is.Not.Empty);
            Console.WriteLine("ModelSync plan, no local file: " + plan.Summary);
        }
    }

    [Test]
    public void AnIdenticalModelIsUpToDateAndOnlyTheHeaderIsFetched()
    {
        // Hashes every local section (23 s for MedGemma's 4.7 GB on this Mac), but fetches only the remote header.
        // The same file as local and remote: no copy needed.
        string remote = HashedModel();
        var counter = new Counter();
        using (var plan = new ModelSyncPlan(remote, counter.Around(ModelSyncRangeFetchers.FromFile(remote))))
        {
            Assert.That(plan.IsUpToDate, Is.True);
            Assert.That(plan.BytesToDownload, Is.EqualTo(0));
            // The sections are reused; the header and section table around them (about 100 KB) are not counted as sections.
            Assert.That(plan.BytesToReuse, Is.GreaterThan(plan.TotalRemoteSize * 0.999));
            Assert.That(counter.Bytes, Is.LessThan(plan.TotalRemoteSize / 10), "a plan reads the remote header, not the model");
            Console.WriteLine("ModelSync plan, identical: " + plan.Summary + "; the fetcher was asked for " + counter.Bytes + " bytes in " + counter.Calls + " calls");
        }
    }

    // The files of 2026-12 and before carry no section hashes: nothing in them can be matched, so a copy that is byte for byte the
    // same is still planned as a full download. Documented here because it is what makes ModelSync useless for those models.
    [Test]
    public void AModelWithoutSectionHashesIsAlwaysAFullDownload()
    {
        string remote = RemoteModel();
        using (var plan = new ModelSyncPlan(remote, ModelSyncRangeFetchers.FromFile(remote)))
        {
            Assert.That(plan.IsUpToDate, Is.False);
            Assert.That(plan.BytesToReuse, Is.EqualTo(0));
            Assert.That(plan.BytesToDownload, Is.EqualTo(plan.TotalRemoteSize));
        }
    }

    [Test]
    public void AChangedCopyReusesWhatMatches()
    {
        RequireLarge();
        string remote = HashedModel();
        string local = ChangedCopy(remote);
        using (var options = new ModelSyncOptions { FullDownloadThreshold = 0.0 })
        using (var plan = new ModelSyncPlan(local, ModelSyncRangeFetchers.FromFile(remote), options))
        {
            Console.WriteLine("ModelSync plan, 3 bytes changed: " + plan.Summary);
            Assert.That(plan.IsUpToDate, Is.False);
            Assert.That(plan.BytesToDownload, Is.GreaterThan(0));
            Assert.That(plan.BytesToReuse, Is.GreaterThan(0));
            // The header and section table around the sections (about 100 KB) are in neither count.
            Assert.That(plan.BytesToDownload + plan.BytesToReuse, Is.GreaterThan(plan.TotalRemoteSize * 0.999));
        }
    }

    [Test]
    public void UpdateWritesTheRemoteModelAndRepairsAChangedCopyInPlace()
    {
        string remote = RemoteModel();
        string output = Path.Combine(_folder, "new.litertlm");
        ModelSync.Update(null, output, ModelSyncRangeFetchers.FromFile(remote));
        Assert.That(Hash(output), Is.EqualTo(Hash(remote)), "a download from nothing");

        string local = ChangedCopy(remote);
        Assert.That(Hash(local), Is.Not.EqualTo(Hash(remote)));
        var counter = new Counter();
        using (var options = new ModelSyncOptions { FullDownloadThreshold = 0.0 })
            ModelSync.Update(local, local, counter.Around(ModelSyncRangeFetchers.FromFile(remote)), options);
        Assert.That(Hash(local), Is.EqualTo(Hash(remote)), "the changed copy is repaired in place");
        // EmbeddingGemma 2's file has no section hashes, so the whole file is fetched again.
        Console.WriteLine("ModelSync update in place: the fetcher was asked for " + counter.Bytes + " of " + new FileInfo(remote).Length + " bytes");
    }

    [Test]
    public void AChangedCopyIsRepairedWithoutFetchingTheSectionsThatMatch()
    {
        RequireLarge();
        string remote = HashedModel();
        string local = ChangedCopy(remote);
        var counter = new Counter();
        using (var options = new ModelSyncOptions { FullDownloadThreshold = 0.0 })
            ModelSync.Update(local, local, counter.Around(ModelSyncRangeFetchers.FromFile(remote)), options);
        // 3 payload bytes changed at 25, 50 and 75% of the file, under an intact header: the plan matches sections by the hashes in the
        // headers, so it counted only the remote header (4,776 bytes) to download, but Update hashes each local section as it copies it
        // and fetched the two whole sections that held the changes (1.4 GB and 2.4 GB of 4.7 GB; sections 13 and 14 of the file).
        Console.WriteLine("RANGES " + string.Join(" ", counter.Ranges.Take(60)));
        Console.WriteLine("ModelSync differential update: the fetcher was asked for " + counter.Bytes + " of " + new FileInfo(remote).Length + " bytes in " + counter.Calls + " calls");
        Assert.That(Hash(local), Is.EqualTo(Hash(remote)), "the changed copy is repaired in place");
        Assert.That(counter.Bytes, Is.LessThan(new FileInfo(remote).Length), "sections that match are not fetched");
    }

    [Test]
    public void CacheSyncFillsTheCacheAndKeepsItsPath()
    {
        string remote = RemoteModel();
        string cache = Path.Combine(_folder, "cache");
        string first = ModelSync.CacheSync(cache, "model.litertlm", ModelSyncRangeFetchers.FromFile(remote));
        Assert.That(Path.GetFullPath(first).StartsWith(Path.GetFullPath(cache)), Is.True, first);
        Assert.That(Hash(first), Is.EqualTo(Hash(remote)));

        string second = ModelSync.CacheSync(cache, "model.litertlm", ModelSyncRangeFetchers.FromFile(remote));
        Assert.That(second, Is.EqualTo(first));
        Assert.That(Hash(second), Is.EqualTo(Hash(remote)));
    }

    [Test]
    public void CacheSyncUsesTheCachedModelWhenTheRemoteIsUnavailable()
    {
        string remote = RemoteModel();
        string cache = Path.Combine(_folder, "cache");
        string cached = ModelSync.CacheSync(cache, "model.litertlm", ModelSyncRangeFetchers.FromFile(remote));
        ModelSyncRangeFetcher offline = (offset, length, writer) =>
        {
            throw new LiteRtLmException(LiteRtLmStatusCode.Unavailable, "fetch", "no network");
        };
        Assert.That(ModelSync.CacheSync(cache, "model.litertlm", offline), Is.EqualTo(cached), "the offline fallback is on by default");
        using (var options = new ModelSyncOptions { AllowOfflineFallback = false })
        {
            LiteRtLmException e = Assert.Throws<LiteRtLmException>(() => ModelSync.CacheSync(cache, "model.litertlm", offline, options));
            Assert.That(e.Status, Is.EqualTo(LiteRtLmStatusCode.Unavailable));
        }
        // Nothing cached: nothing to fall back on.
        Assert.Throws<LiteRtLmException>(() => ModelSync.CacheSync(Path.Combine(_folder, "empty"), "model.litertlm", offline));
    }

    [Test]
    public void AFailingFetcherEndsTheSyncWithItsStatusAndMessage()
    {
        ModelSyncRangeFetcher failing = (offset, length, writer) => throw new InvalidOperationException("the server said no");
        LiteRtLmException e = Assert.Throws<LiteRtLmException>(() => new ModelSyncPlan(null, failing));
        Assert.That(e.Message, Does.Contain("the server said no"));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(e.Message, "LiteRT-LM:").Count, Is.EqualTo(1), "the prefix is not repeated: " + e.Message);
        ModelSyncRangeFetcher slow = (offset, length, writer) => throw new TimeoutException("too slow");
        e = Assert.Throws<LiteRtLmException>(() => ModelSync.Update(null, Path.Combine(_folder, "x.litertlm"), slow));
        Assert.That(e.Status, Is.EqualTo(LiteRtLmStatusCode.DeadlineExceeded));
        Assert.That(File.Exists(Path.Combine(_folder, "x.litertlm")), Is.False, "nothing is left from a failed update");
    }

    [Test]
    public void ACancelledTokenStopsTheSync()
    {
        string remote = RemoteModel();
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            Assert.Throws<OperationCanceledException>(() => new ModelSyncPlan(null, ModelSyncRangeFetchers.FromFile(remote), null, cancelled.Token));
        }
        using (var source = new CancellationTokenSource())
        {
            int calls = 0;
            ModelSyncRangeFetcher cancelling = (offset, length, writer) =>
            {
                if (Interlocked.Increment(ref calls) == 1)
                    source.Cancel();
                ModelSyncRangeFetchers.FromFile(remote)(offset, length, writer);
            };
            Assert.Throws<OperationCanceledException>(() => ModelSync.Update(null, Path.Combine(_folder, "c.litertlm"), cancelling, null, source.Token));
        }
    }

    [Test]
    public void TheWriterIsOnlyValidWhileTheFetcherRuns()
    {
        string remote = RemoteModel();
        ModelSyncRangeWriter kept = null;
        ModelSyncRangeFetcher inner = ModelSyncRangeFetchers.FromFile(remote);
        using (new ModelSyncPlan(null, (offset, length, writer) => { kept = writer; inner(offset, length, writer); }))
        {
        }
        Assert.That(kept, Is.Not.Null);
        Assert.Throws<InvalidOperationException>(() => kept.Write(new byte[1]));
        Assert.Throws<InvalidOperationException>(() => kept.SetError("late"));
    }

    [Test]
    public void FromFileRefusesARangePastTheEnd()
    {
        string file = Path.Combine(_folder, "small.bin");
        File.WriteAllBytes(file, new byte[10]);
        var fetcher = ModelSyncRangeFetchers.FromFile(file);
        LiteRtLmException e = Assert.Throws<LiteRtLmException>(() => fetcher(5, 10, null));
        Assert.That(e.Status, Is.EqualTo(LiteRtLmStatusCode.OutOfRange));
    }
}
