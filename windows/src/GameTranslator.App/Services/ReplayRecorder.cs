// SPDX-License-Identifier: AGPL-3.0-only
using System.IO;
using System.Buffers;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using GameTranslator.Core;
namespace GameTranslator.App.Services;
/// <summary>Opt-in source-video replay. Frames never wait for the encoder; export uses Windows' MP4 encoder.</summary>
public sealed class ReplayRecorder:IDisposable
{
 public sealed record Picture(string Path,int Width,int Height);
 private readonly object gate=new();private readonly ReplayBuffer<Picture> video=new();private readonly ReplayBuffer<byte[]> sound=new(maxBytes:96L*1024*1024);
 private readonly HashSet<string> pinned=new(),retired=new();private string? folder;private int encoding,generation,audioRate=48000,audioChannels=2;private long lastFrame=long.MinValue/2;private bool active,disposed,exporting;private LoopbackAudio? audio;
 public int CaptureMaxDimension{get;set;}=1920;public string? CaptureError{get;private set;}public string? AudioError{get;private set;}public bool Active{get{lock(gate)return active;}}public double BufferedSeconds{get{lock(gate)return video.Seconds(lastFrame);}}
 public ReplayRecorder(){video.Evicted+=picture=>{if(pinned.Contains(picture.Path))retired.Add(picture.Path);else Delete(picture.Path);};}
 public void Start(bool withSound){lock(gate){if(disposed)throw new ObjectDisposedException(nameof(ReplayRecorder));if(active)return;video.Clear();sound.Clear();generation++;folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGames","Replay",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);active=true;AudioError=null;CaptureError=null;lastFrame=long.MinValue/2;if(withSound){int session=generation;audio=new LoopbackAudio((time,pcm,rate,channels)=>{lock(gate)if(active&&session==generation){audioRate=rate;audioChannels=channels;sound.Add(time,pcm.Length,pcm);}},error=>AudioError=error);audio.Start();}}}
 public void Stop(){LoopbackAudio? old;lock(gate){active=false;old=audio;audio=null;}old?.Dispose();}
 public void Push(Frame frame){int session;long at=Environment.TickCount64;if(!Monitor.TryEnter(gate))return;try{if(!active||disposed||at-lastFrame<33||Interlocked.Exchange(ref encoding,1)!=0)return;lastFrame=at;session=generation;}finally{Monitor.Exit(gate);}
  // Copy only one in-flight frame. A slow JPEG encoder drops input, not dialogue work.
  var owned=ArrayPool<byte>.Shared.Rent(frame.Stride*frame.Height);Buffer.BlockCopy(frame.Pixels,0,owned,0,frame.Stride*frame.Height);var copy=new Frame(owned,frame.Width,frame.Height,frame.Stride);_=Task.Run(()=>{string? path=null;try{string directory;lock(gate){if(!active||disposed||generation!=session)return;directory=folder!;}path=Path.Combine(directory,Guid.NewGuid().ToString("N")+".jpg");var bmp=BitmapSource.Create(copy.Width,copy.Height,96,96,PixelFormats.Bgr32,null,copy.Pixels,copy.Stride);bmp.Freeze();double ratio=Math.Min(1,CaptureMaxDimension/(double)Math.Max(bmp.PixelWidth,bmp.PixelHeight));if(ratio<1){bmp=new TransformedBitmap(bmp,new ScaleTransform(ratio,ratio));bmp.Freeze();}var encoder=new JpegBitmapEncoder{QualityLevel=78};encoder.Frames.Add(BitmapFrame.Create(bmp));using(var file=File.Create(path))encoder.Save(file);lock(gate){if(!active||disposed||generation!=session){Delete(path);return;}video.Add(at,checked((int)new FileInfo(path).Length),new(path,bmp.PixelWidth,bmp.PixelHeight));}}catch(Exception error){CaptureError="تعذر تجهيز إطار التسجيل: "+error.Message;if(path is not null)Delete(path);}finally{ArrayPool<byte>.Shared.Return(owned);Volatile.Write(ref encoding,0);}});
 }
 public async Task<double> SaveAsync(string destination,int seconds,bool uhd,CancellationToken token=default){ReplayEntry<Picture>[] frames;ReplayEntry<byte[]>[] samples;int rate,channels;lock(gate){if(exporting)throw new InvalidOperationException("يجري حفظ مقطع آخر.");frames=video.Snapshot(lastFrame,seconds);if(frames.Length<2)throw new InvalidOperationException("فعّل التسجيل وانتظر وصول بضع ثوانٍ من البث أولًا.");exporting=true;foreach(var f in frames)pinned.Add(f.Value.Path);samples=sound.Snapshot(lastFrame,seconds);rate=audioRate;channels=audioChannels;}
  string temporary=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination))!,"."+Guid.NewGuid().ToString("N")+".mp4");
  try{using(File.Create(temporary)){}var start=frames[0].At;var duration=TimeSpan.FromMilliseconds(Math.Max(100,frames[^1].At-start+33));var pcm=new byte[samples.Length==0?0:checked((int)(duration.TotalSeconds*rate*channels*2))];foreach(var block in samples){int offset=(int)((block.At-start)*rate*channels*2/1000);offset-=offset%(channels*2);int skip=Math.Max(0,-offset),at=Math.Max(0,offset),count=Math.Min(block.Value.Length-skip,pcm.Length-at);if(count>0)Array.Copy(block.Value,skip,pcm,at,count);}
   await EncodeAsync(frames.Select((f,i)=>new VideoSample(f.Value.Path,TimeSpan.FromMilliseconds(f.At-start),TimeSpan.FromMilliseconds(i+1<frames.Length?Math.Max(1,frames[i+1].At-f.At):33))).ToArray(),pcm,rate,channels,temporary,uhd,token).ConfigureAwait(false);File.Move(temporary,destination,true);return duration.TotalSeconds;
  }finally{Delete(temporary);lock(gate){pinned.Clear();foreach(var path in retired)Delete(path);retired.Clear();exporting=false;}}
 }
 internal sealed record VideoSample(string Path,TimeSpan At,TimeSpan Duration);
 internal static async Task EncodeAsync(VideoSample[] frames,byte[] pcm,int rate,int channels,string destination,bool uhd,CancellationToken token){
  var first=Load(frames[0].Path);int w=first.PixelWidth,h=first.PixelHeight;var properties=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,(uint)w,(uint)h);properties.Properties[new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6")]=(uint)(w*4);properties.FrameRate.Numerator=30;properties.FrameRate.Denominator=1;properties.PixelAspectRatio.Numerator=properties.PixelAspectRatio.Denominator=1;var video=new VideoStreamDescriptor(properties);var audio=new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm((uint)rate,(uint)channels,16));var source=pcm.Length>0?new MediaStreamSource(video,audio):new MediaStreamSource(video);source.BufferTime=TimeSpan.Zero;source.CanSeek=false;source.Duration=frames[^1].At+frames[^1].Duration;source.Starting+=(_,e)=>e.Request.SetActualStartPosition(TimeSpan.Zero);int index=0,audioIndex=0;
  source.SampleRequested+=(_,e)=>{try{token.ThrowIfCancellationRequested();if(e.Request.StreamDescriptor is VideoStreamDescriptor){int n=Interlocked.Increment(ref index)-1;if(n>=frames.Length){e.Request.Sample=null;return;}var bitmap=Load(frames[n].Path);if(bitmap.PixelWidth!=w||bitmap.PixelHeight!=h)bitmap=new TransformedBitmap(bitmap,new ScaleTransform(w/(double)bitmap.PixelWidth,h/(double)bitmap.PixelHeight));var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);var pixels=new byte[w*h*4];converted.CopyPixels(pixels,w*4,0);
    // WPF pixels are top-down. MF_MT_DEFAULT_STRIDE above explicitly declares
    // that positive row order; leaving the attribute unset can invert RGB in H264.
    // https://learn.microsoft.com/windows/win32/medfound/mf-mt-default-stride-attribute
    var sample=MediaStreamSample.CreateFromBuffer(pixels.AsBuffer(),frames[n].At);sample.Duration=frames[n].Duration;e.Request.Sample=sample;}else{int count=Math.Min(rate*channels*2/10,pcm.Length-audioIndex);count-=count%(channels*2);if(count<=0){e.Request.Sample=null;return;}var bytes=new byte[count];Array.Copy(pcm,audioIndex,bytes,0,count);var sample=MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(),TimeSpan.FromSeconds(audioIndex/(double)(rate*channels*2)));sample.Duration=TimeSpan.FromSeconds(count/(double)(rate*channels*2));audioIndex+=count;e.Request.Sample=sample;}}catch{e.Request.Sample=null;source.NotifyError(MediaStreamSourceErrorStatus.Other);}};
  var file=await StorageFile.GetFileFromPathAsync(Path.GetFullPath(destination));using var output=await file.OpenAsync(FileAccessMode.ReadWrite);var profile=MediaEncodingProfile.CreateMp4(uhd?VideoEncodingQuality.Uhd2160p:VideoEncodingQuality.HD1080p);profile.Video.FrameRate.Numerator=30;profile.Video.FrameRate.Denominator=1;profile.Video.Bitrate=uhd?24000000u:8000000u;var transcoder=new MediaTranscoder{HardwareAccelerationEnabled=true};var prepared=await transcoder.PrepareMediaStreamSourceTranscodeAsync(source,output,profile);if(!prepared.CanTranscode)throw new InvalidOperationException("تعذر ترميز الفيديو على الجهاز: "+prepared.FailureReason);await prepared.TranscodeAsync().AsTask(token).ConfigureAwait(false);
 }
 private static BitmapSource Load(string path){using var input=File.OpenRead(path);var b=BitmapDecoder.Create(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];b.Freeze();return b;}
 private static void Delete(string path){try{File.Delete(path);}catch{}}
 public void Dispose(){Stop();lock(gate){disposed=true;video.Clear();sound.Clear();if(folder is {} root&&!exporting)try{Directory.Delete(root,true);}catch{}}}
}
