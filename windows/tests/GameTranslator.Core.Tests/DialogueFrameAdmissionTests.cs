// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class DialogueFrameAdmissionTests
{
    [Fact]
    public void BusyCaptureDoesNotSpendTheNextDialogueDeadlineOrBlockAreaCadence()
    {
        var dialogue=new FrameSampleGate();
        var areas=new FrameSampleGate();
        Assert.True(dialogue.TryBegin(0,12));
        Assert.True(areas.Due(0,12));

        // The previous OCR finishes just after a due frame. That old frame
        // is still dropped, but the next fresh capture can use the open slot.
        Assert.True(areas.Due(90,12));
        Assert.False(dialogue.TryBegin(90,12));
        dialogue.Complete();
        Assert.True(dialogue.TryBegin(120,12));
        Assert.False(areas.Due(120,12));
        dialogue.Complete();
        Assert.False(dialogue.TryBegin(150,12));
        Assert.True(dialogue.TryBegin(170,12));
        Assert.True(areas.Due(170,12));
    }

    [Fact]
    public void NormalJitterKeepsItsConfiguredRateAndNoConcurrentAdmissions()
    {
        var dialogue=new FrameSampleGate();
        foreach(var at in new long[]{0,51,100,151,200,251,300})
        {
            Assert.True(dialogue.TryBegin(at,20));
            Assert.False(dialogue.TryBegin(at+1,20));
            dialogue.Complete();
            Assert.False(dialogue.TryBegin(at+2,20));
        }
    }
}
