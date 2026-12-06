// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using Emgu.LiteRT.LM;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// What C API 1.1.0 (LiteRT-LM v0.20.1) added to Emgu.LiteRT.LM, as far as it can be tried without a model: the setters and what they refuse.
[TestFixture, Category("Native")]
public class UnitTestLiteRtLmApi11
{
    [Test]
    public void TheLibraryHasC_API_1_1()
    {
        Assert.That(LiteRtLmInvoke.ApiVersion, Is.Not.Null);
        Assert.That(LiteRtLmInvoke.ApiVersion >= new Version(1, 1, 0), Is.True, "liblitert-lm of LiteRT-LM v0.20.1 or later, C API " + LiteRtLmInvoke.ApiVersion);
    }

    [Test]
    public void LenienceMustBeBetweenZeroAndOne()
    {
        using (var config = new SpeculativeDecodingConfig(SpeculativeDecodingMode.Adaptive))
        {
            config.Lenience = 0.5f;
            Assert.That(config.Lenience, Is.EqualTo(0.5f));
            config.Lenience = 0f;
            config.Lenience = 1f;
            foreach (float bad in new[] { -0.1f, 1.5f, float.NaN })
            {
                LiteRtLmException e = Assert.Throws<LiteRtLmException>(() => config.Lenience = bad);
                Assert.That(e.Status, Is.EqualTo(LiteRtLmStatusCode.InvalidArgument));
            }
            // An invalid value leaves the config as it was.
            Assert.That(config.Lenience, Is.EqualTo(1f));
        }
    }

    [Test]
    public void ALenienceReachesTheSettingsAndTheSessionConfigThroughTheirConfig()
    {
        using (var config = new SpeculativeDecodingConfig(SpeculativeDecodingMode.Adaptive) { Lenience = 0.2f })
        using (var session = new SessionConfig())
        using (var settings = new EngineSettings(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-model.litertlm")))
        {
            session.SetSpeculativeDecoding(config);
            settings.SetSpeculativeDecoding(config);
            Assert.That(session.SpeculativeDecoding, Is.EqualTo(SpeculativeDecodingMode.Adaptive));
            Assert.That(settings.SpeculativeDecoding, Is.EqualTo(SpeculativeDecodingMode.Adaptive));
        }
    }

    [Test]
    public void ToolChoiceIsCheckedAndCanBeCleared()
    {
        using (var args = new ConversationOptionalArgs())
        {
            args.ToolChoice = "\"auto\"";
            args.ToolChoice = "{\"type\": \"function\", \"function\": {\"name\": \"get_weather\"}}";
            LiteRtLmException e = Assert.Throws<LiteRtLmException>(() => args.ToolChoice = "not json");
            Assert.That(e.Status, Is.EqualTo(LiteRtLmStatusCode.InvalidArgument));
            args.ToolChoice = null;
            Assert.That(args.ToolChoice, Is.Null);
        }
    }

    [Test]
    public void EngineSettingsTakeTheDebuggerSwitchAndTheSignatures()
    {
        string model = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "no-such-model.litertlm");
        using (var settings = new EngineSettings(model))
        {
            settings.EnableDebugger = true;
            settings.EnableDebugger = false;
            // No call for an empty list; the C API has no way to clear a list that was set.
            settings.SelectedSignatures = new string[0];
            settings.SelectedSignatures = new[] { "decode", "prefill_128" };
            Assert.Throws<InvalidOperationException>(() => settings.SelectedSignatures = new string[0]);
        }
    }
}
