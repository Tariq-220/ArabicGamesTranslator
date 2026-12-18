// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Keep the requested OCR rate without losing alternate frames to capture timer jitter.
/// Deadlines advance from the schedule, not from each slightly late arrival. No frame is queued.</summary>
public sealed class FrameSampleGate
{
    private readonly object gate=new();
    private double nextAt;
    private long lastAt;
    private int rate;
    private bool busy;

    /// <summary>Admit the current frame only if OCR is idle and due. Busy arrivals
    /// are discarded without consuming the deadline or queuing an older frame.</summary>
    public bool TryBegin(long at,int fps)
    {
        lock(gate){
            if(busy)return false;
            if(!DueLocked(at,fps))return false;
            busy=true;
            return true;
        }
    }
    public void Complete(){lock(gate)busy=false;}
    public bool Due(long at,int fps)
    {
        lock(gate)return DueLocked(at,fps);
    }

    private bool DueLocked(long at,int fps)
    {
        fps=Math.Clamp(fps,1,60);double period=1000d/fps;
        if(rate!=fps||at<lastAt){rate=fps;nextAt=at;}
        lastAt=at;
        if(at<nextAt)return false;
        nextAt=at-nextAt>period*2?at+period:nextAt+period;
        return true;
    }
}
