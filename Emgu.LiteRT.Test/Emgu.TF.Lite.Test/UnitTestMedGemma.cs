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

    // Every ModelFile is a new DownloadableFile, so an app's token is the shared HuggingFace.AccessToken.
    [Test]
    public void TheSharedHuggingFaceTokenReachesEveryModelFile()
    {
        string before = Emgu.LiteRT.Util.HuggingFace.AccessToken;
        try
        {
            Emgu.LiteRT.Util.HuggingFace.AccessToken = " hf_test_token ";
            Assert.That(Emgu.LiteRT.LM.Models.MedGemma2E4B.ModelFile.EffectiveAccessToken, Is.EqualTo("hf_test_token"));
            Assert.That(new Emgu.LiteRT.LM.Models.MedGemma2E4B().DefaultModelFile.EffectiveAccessToken, Is.EqualTo("hf_test_token"));
            Assert.That(new Emgu.LiteRT.LM.Models.Gemma4E2B().DefaultModelFile.EffectiveAccessToken, Is.EqualTo("hf_test_token"), "any huggingface.co file");
            var own = Emgu.LiteRT.LM.Models.MedGemma2E4B.ModelFile;
            own.AccessToken = "own";
            Assert.That(own.EffectiveAccessToken, Is.EqualTo("own"), "a file's own token comes first");
        }
        finally
        {
            Emgu.LiteRT.Util.HuggingFace.AccessToken = before;
        }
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
