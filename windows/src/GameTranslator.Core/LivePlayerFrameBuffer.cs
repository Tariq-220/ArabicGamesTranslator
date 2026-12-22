// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Single-slot handoff from the decoded native stream to the live player.
/// It owns no renderer and performs no OCR, scaling, copying, or buffering.</summary>
public sealed class LivePlayerFrameBuffer
{
    private Frame? pending;
    private volatile bool closed;
    public void Offer(Frame frame)
    {
        if(closed||!IsValid(frame))return;
        Interlocked.Exchange(ref pending,frame);
        if(closed)Clear();
    }
    public Frame? Take()=>Interlocked.Exchange(ref pending,null);
    public void Clear()=>Take();
    public void Close(){closed=true;Clear();}
    public static bool IsValid(Frame frame)=>frame.Width>0&&frame.Height>0&&
        4L*frame.Width<=frame.Stride&&(long)frame.Stride*frame.Height<=frame.Pixels.LongLength;
}
