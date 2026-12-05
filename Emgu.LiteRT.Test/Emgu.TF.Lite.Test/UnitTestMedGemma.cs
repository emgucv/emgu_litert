// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System.IO;
using Emgu.LiteRT.LM.Models;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// MedGemma2E4B: its model file's address and place, and that it is a Gemma 4. No model, no network (the real file is gated).
[TestFixture]
public class UnitTestMedGemma
{
    [Test]
    public void IsAGemma4WithItsOwnPinnedFile()
    {
        Assert.That(typeof(Gemma4).IsAssignableFrom(typeof(MedGemma2E4B)));
        var file = MedGemma2E4B.ModelFile;
        Assert.That(file.Url, Does.StartWith("https://huggingface.co/litert-community/medgemma-2-e4b-it-litert-lm/resolve/"));
        Assert.That(file.Url, Does.EndWith("/medgemma-2-e4b-it.litertlm"));
        // Pinned to a commit (litert-community replaces files in place), not to "main".
        Assert.That(file.Url, Does.Match("/resolve/[0-9a-f]{40}/"));
        Assert.That(file.Url, Does.Not.Contain("/resolve/main/"));
        Assert.That(new MedGemma2E4B().DefaultModelFile.Url, Is.EqualTo(file.Url));
    }

    [Test]
    public void WaitsInTheLiteRtLmFolderForAFileTheUserCopiedIn()
    {
        var file = MedGemma2E4B.ModelFile;
        Assert.That(Path.GetFileName(file.LocalFile), Is.EqualTo("medgemma-2-e4b-it.litertlm"));
        Assert.That(Path.GetFileName(Path.GetDirectoryName(file.LocalFile)), Is.EqualTo(LanguageModel.DefaultLocalSubfolder));
        // The hash was computed from the file downloaded at the pinned revision (the gated repository hides the published one).
        Assert.That(file.Sha256Hash, Does.Match("^[0-9A-F]{64}$"));
    }
}
