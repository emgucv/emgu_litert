// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using Emgu.LiteRT.LM.Extensions.AI;
using Microsoft.Extensions.AI;
using NUnit.Framework;

namespace Emgu.TF.Lite.Test;

// ChatOptions.ToolMode as LiteRT-LM's tool_choice JSON (C API 1.1.0). No model.
[TestFixture]
public class UnitTestToolChoice
{
    [Test]
    public void OnlyRequiredModesBecomeAToolChoice()
    {
        Assert.That(LiteRtLmChatClient.GetToolChoiceJson(null), Is.Null);
        Assert.That(LiteRtLmChatClient.GetToolChoiceJson(new ChatOptions()), Is.Null);
        Assert.That(LiteRtLmChatClient.GetToolChoiceJson(new ChatOptions { ToolMode = ChatToolMode.Auto }), Is.Null);
        // None leaves the tools out of the request altogether, so it needs no tool choice.
        Assert.That(LiteRtLmChatClient.GetToolChoiceJson(new ChatOptions { ToolMode = ChatToolMode.None }), Is.Null);
        Assert.That(LiteRtLmChatClient.GetToolChoiceJson(new ChatOptions { ToolMode = ChatToolMode.RequireAny }), Is.EqualTo("\"required\""));
    }

    [Test]
    public void ANamedFunctionIsForcedWithItsNameEscaped()
    {
        Assert.That(LiteRtLmChatClient.GetToolChoiceJson(new ChatOptions { ToolMode = ChatToolMode.RequireSpecific("get_weather") }),
            Is.EqualTo("{\"type\":\"function\",\"function\":{\"name\":\"get_weather\"}}"));
        Assert.That(LiteRtLmChatClient.GetToolChoiceJson(new ChatOptions { ToolMode = ChatToolMode.RequireSpecific("a\"b") }),
            Is.EqualTo("{\"type\":\"function\",\"function\":{\"name\":\"a\\u0022b\"}}"));
    }
}
