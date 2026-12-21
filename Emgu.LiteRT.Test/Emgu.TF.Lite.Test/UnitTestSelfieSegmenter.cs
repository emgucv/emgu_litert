// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using System.IO;
using System.Threading.Tasks;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.LiteRT.Models;
using Emgu.LiteRT.Util;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// MediaPipe's Selfie Segmenter (downloads 250 KB on the first run).
[TestFixture, Category("Native")]
public class UnitTestSelfieSegmenter
{
    private static async Task<string> ModelPathAsync()
    {
        DownloadableFile file = SelfieSegmenter.ModelFile;
        if (!file.IsLocalFileValid)
        {
            var manager = new FileDownloadManager();
            manager.AddFile(file);
            await manager.Download();
        }
        Assert.That(file.IsLocalFileValid, Is.True, "the file's SHA-256");
        return file.LocalFile;
    }

    private static Mat Load(string name) => CvInvoke.Imread(Path.Combine(AppContext.BaseDirectory, name), ImreadModes.ColorBgr);

    private static float Mean(Mat mask, System.Drawing.Rectangle area)
    {
        using var part = new Mat(mask, area);
        return (float)CvInvoke.Mean(part).V0;
    }

    [Test]
    public async Task ThePersonIsFoundAndTheBackgroundIsNot()
    {
        using var segmenter = new SelfieSegmenter(await ModelPathAsync(), 4);
        using Mat pose = Load("pose_standing.jpg");
        using Mat mask = segmenter.SegmentPerson(pose);
        Assert.That(mask.Size, Is.EqualTo(pose.Size));
        Assert.That(mask.Depth, Is.EqualTo(DepthType.Cv32F));
        int w = pose.Cols, h = pose.Rows;
        // The standing person's torso is just right of the middle (x 46-54%, y 48-62% of the picture); the sides are sky, sea and sand.
        float person = Mean(mask, new System.Drawing.Rectangle(w * 46 / 100, h * 48 / 100, w * 8 / 100, h * 14 / 100));
        float left = Mean(mask, new System.Drawing.Rectangle(0, h / 4, w / 8, h / 2));
        float right = Mean(mask, new System.Drawing.Rectangle(w * 7 / 8, h / 4, w / 8, h / 2));
        TestContext.Progress.WriteLine($"selfie mask: person {person:F2}, left {left:F2}, right {right:F2}");
        Assert.That(person, Is.GreaterThan(0.7f));
        Assert.That(left, Is.LessThan(0.3f));
        Assert.That(right, Is.LessThan(0.3f));
    }

    [Test]
    public async Task TheMaskIsCleanForAPhotoWithoutAPerson()
    {
        using var segmenter = new SelfieSegmenter(await ModelPathAsync(), 4);
        using var blank = new Mat(300, 400, DepthType.Cv8U, 3);
        blank.SetTo(new Emgu.CV.Structure.MCvScalar(200, 180, 160));
        using Mat mask = segmenter.SegmentPerson(blank);
        Assert.That(Mean(mask, new System.Drawing.Rectangle(0, 0, 400, 300)), Is.LessThan(0.2f));
    }

    [Test]
    public async Task BadInputIsRefused()
    {
        string path = await ModelPathAsync();
        using var segmenter = new SelfieSegmenter(path, 2);
        Assert.Throws<ArgumentException>(() => segmenter.SegmentPerson(new Mat()));
        Assert.Throws<ArgumentException>(() => segmenter.SegmentPerson(new Mat(10, 10, DepthType.Cv8U, 1)));
        Assert.Throws<ArgumentNullException>(() => SelfieSegmenterExtensions.SegmentPerson(null, new Mat(10, 10, DepthType.Cv8U, 3)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SelfieSegmenter(path, 0));
        segmenter.Dispose();
        Assert.Throws<ObjectDisposedException>(() => segmenter.Run());
    }
}
