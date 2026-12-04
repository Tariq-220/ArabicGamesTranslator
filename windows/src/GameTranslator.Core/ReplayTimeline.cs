// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;
/// <summary>Device-frame precision is retained across packets; only the common clock origin uses milliseconds.</summary>
public sealed record ReplayAudioBlock(long OriginMs,long FramePosition,byte[] Pcm);
public static class ReplayTimeline
{
 public static byte[] Audio(IEnumerable<ReplayAudioBlock> blocks,long startMs,TimeSpan duration,int rate,int channels){int align=checked(channels*2);var result=new byte[checked((int)Math.Round(duration.TotalSeconds*rate)*align)];foreach(var block in blocks){long frame=(long)Math.Round((block.OriginMs-startMs)*rate/1000d)+block.FramePosition;long offset=frame*align;int skip=(int)Math.Min(block.Pcm.Length,Math.Max(0,-offset));int at=(int)Math.Min(result.Length,Math.Max(0,offset));int count=Math.Min(block.Pcm.Length-skip,result.Length-at);count-=count%align;if(count>0)Array.Copy(block.Pcm,skip,result,at,count);}return result;}
 public static (double X,double Y,double Width,double Height) Fit(int sourceWidth,int sourceHeight,int width,int height){double s=Math.Min(width/(double)Math.Max(1,sourceWidth),height/(double)Math.Max(1,sourceHeight));double w=sourceWidth*s,h=sourceHeight*s;return((width-w)/2,(height-h)/2,w,h);}
 public static int[] Frames(IReadOnlyList<TimeSpan> at,TimeSpan duration,int fps=30){if(at.Count==0)return [];int count=Math.Max(1,(int)Math.Ceiling(duration.TotalSeconds*fps));var result=new int[count];int index=0;for(int n=0;n<count;n++){double t=n*1000d/fps;while(index+1<at.Count&&at[index+1].TotalMilliseconds<=t+2)index++;result[n]=index;}return result;}
}
