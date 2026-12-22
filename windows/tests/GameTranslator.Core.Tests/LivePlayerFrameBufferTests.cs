// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class LivePlayerFrameBufferTests
{
    [Fact]
    public void SlowRendererGetsLatestFrameOnlyByReference()
    {
        var buffer=new LivePlayerFrameBuffer();
        var first=Frame.Blank(3,3);var newest=Frame.Blank(4,4);
        buffer.Offer(first);buffer.Offer(newest);
        Assert.Same(newest,buffer.Take());
        Assert.Null(buffer.Take());
    }
    [Fact]
    public void InvalidFrameCannotReplaceValidFrameOrReachUnsafeRenderer()
    {
        var buffer=new LivePlayerFrameBuffer();
        var valid=new Frame(new byte[48],2,3,16);
        buffer.Offer(valid);
        buffer.Offer(new Frame(new byte[4],2,3,8));
        buffer.Offer(new Frame(new byte[24],2,3,4));
        buffer.Offer(new Frame(new byte[24],0,3,8));
        buffer.Offer(new Frame(new byte[24],int.MaxValue,3,int.MaxValue));
        Assert.Same(valid,buffer.Take());
    }
    [Fact]
    public void SourceChangeDropsPendingAndClosePreventsLateFrames()
    {
        var buffer=new LivePlayerFrameBuffer();var frame=Frame.Blank(1,1);
        buffer.Offer(frame);buffer.Clear();Assert.Null(buffer.Take());
        buffer.Offer(frame);buffer.Close();Assert.Null(buffer.Take());
        buffer.Offer(frame);Assert.Null(buffer.Take());
    }
}
