// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using Emgu.LiteRT.LM;
using Emgu.LiteRT.LM.Extensions.AI;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// LiteRT-LM checks, when a reply is finished, that the history it renders again still starts with what it rendered before. That
// can fail for a tool call reply after the reply was streamed completely (the harness' loop hit it every few rounds); the chat client
// then returns the reply and drops the conversation. Which errors that applies to is decided here, with no model.
[TestFixture]
public class UnitTestChatClientRewind
{
    private const string Native =
        "INTERNAL: The new rendered string does not start with the previous rendered string. \n" +
        "old_string: <|turn>user\nhello<turn|>\n<|turn>model\n<|channel>thought\n<channel|>\n\n" +
        "new_string: <|turn>user\nhello<turn|>\n<|turn>model\n<|tool_call>call:f{}<tool_call|>";

    [Test]
    public void TheNativeMismatchOfAFinishedReplyIsRecognized()
    {
        Assert.That(LiteRtLmChatClient.IsReplyRewindMismatch(new LiteRtLmException(Native)), Is.True);
    }

    [Test]
    public void TheTemplateVariantOfTheMessageIsRecognizedToo()
    {
        // conversation.cc has the same check for the preface's template, worded "rendered template string".
        Assert.That(LiteRtLmChatClient.IsReplyRewindMismatch(new LiteRtLmException(
            "INTERNAL: The new rendered template string does not start with the previous rendered template string.")), Is.True);
    }

    [TestCase("INTERNAL: The new rendered string is shorter than the previous rendered string.")]
    [TestCase("INTERNAL: context window out of bounds")]
    [TestCase("Cancelled")]
    [TestCase("")]
    public void OtherErrorsAreNotTreatedAsAFinishedReply(string message)
    {
        Assert.That(LiteRtLmChatClient.IsReplyRewindMismatch(new LiteRtLmException(message)), Is.False);
    }

    [Test]
    public void NoExceptionIsNotAMismatch()
    {
        Assert.That(LiteRtLmChatClient.IsReplyRewindMismatch(null), Is.False);
    }
}
