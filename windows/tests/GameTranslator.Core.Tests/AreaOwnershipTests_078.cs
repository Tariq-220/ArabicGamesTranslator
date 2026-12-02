using System.Collections.Concurrent;
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class AreaOwnershipTests_078
{
 static async Task Wait(Func<bool> ready){for(int i=0;i<200&&!ready();i++)await Task.Delay(10);Assert.True(ready());}
 static Frame Flat(byte color=235){var f=Frame.Blank(1000,800);Fill(f,0,0,1000,800,color);return f;}
 static void Fill(Frame f,int x,int y,int w,int h,byte v){for(int yy=y;yy<Math.Min(f.Height,y+h);yy++)for(int xx=x;xx<Math.Min(f.Width,x+w);xx++){int i=yy*f.Stride+xx*4;f.Pixels[i]=f.Pixels[i+1]=f.Pixels[i+2]=v;f.Pixels[i+3]=255;}}
 static Reading Chat(int count=2)=>new(new[]{new TextLine("Jason",new(.3,.03,.7,.08))}.Concat(Enumerable.Range(0,count).Select(i=>new TextLine("Come and meet me at home "+i+".",new(.12,.2+i*.1,.88,.25+i*.1)))));
 static Reading Map()=>new([new("Venture Apartments",new(.1,.1,.9,.18)),new("A residential building with parking nearby.",new(.1,.3,.9,.4))]);
 sealed class Reader(Func<Reading> read):ITextReader{public int Calls;public string Read(Frame f)=>ReadSpatial(f).Text;public Reading ReadSpatial(Frame f){Calls++;return read();}}
 sealed class Engine:ITextTranslator{public TaskCompletionSource<string>? Pending;public readonly ConcurrentQueue<string> Sources=new();public Task<string> TranslateAsync(string source,CancellationToken token=default){Sources.Enqueue(source);return Pending?.Task.WaitAsync(token)??Task.FromResult("سألتقي بك عند المنزل.");}}
 static void Fast(ReadingAreaSession s)=>s.SetTiming(new ReadingTiming(SettleMs:0));
 [Fact]public async Task ReenabledAndRecreatedCardsKeepRevisionsAboveTheLastClear()
 {
  long at=0;var area=ReadingArea.Phone() with{Id="bike",Variant="bike",AutoDetect=false,Source=new(.1,.9,.55,.95),IntervalMs=16};var captions=new ConcurrentQueue<AreaCaption>();var frame=Flat();
  using(var s=new ReadingAreaSession([area],()=>new Reader(()=>Chat()),new Engine(),()=>at)){Fast(s);s.Caption+=captions.Enqueue;await s.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear));s.UpdateAreas([]);var clear=captions.Last();Assert.True(clear.Clear);s.UpdateAreas([area]);at=500;await s.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear&&c.Revision>clear.Revision));}
  long last=captions.Max(c=>c.Revision);using(var next=new ReadingAreaSession([area],()=>new Reader(()=>Chat()),new Engine(),()=>at)){Fast(next);next.Caption+=captions.Enqueue;at=1000;await next.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear&&c.Revision>last));}
  Assert.All(captions,c=>Assert.InRange(c.Revision,1_000_000_000_000_000,9_007_199_254_740_991));Assert.Equal(captions.Count,captions.Select(c=>c.Revision).Distinct().Count());Assert.Equal(captions.OrderBy(c=>c.Revision).Select(c=>c.Revision),captions.Select(c=>c.Revision));
 }
 [Theory][InlineData(false)][InlineData(true)]public async Task BikeCardDoesNotOcrPaleSceneryWhileAVerifiedHandsetIsOnTheRight(bool translating)
 {
  long at=0;var normal=ReadingArea.Phone() with{Source=new(.1,.95,.55,.98),IntervalMs=16};var bike=ReadingArea.BikePhone() with{Enabled=true,IntervalMs=16};var first=new Reader(()=>Chat());var second=new Reader(()=>Chat());var readers=new Queue<ITextReader>([first,second]);var captions=new ConcurrentQueue<AreaCaption>();var frame=Flat(30);Fill(frame,650,140,270,570,235);Fill(frame,50,130,220,560,235);
  var engine=new Engine{Pending=translating?new(TaskCreationOptions.RunContinuationsAsynchronously):null};using var s=new ReadingAreaSession([normal,bike],()=>readers.Dequeue(),engine,()=>at);Fast(s);s.Caption+=captions.Enqueue;await s.ProcessAsync(frame);if(!translating)await Wait(()=>captions.Any(c=>c.Id==normal.Id&&!c.Clear));at=300;await s.ProcessAsync(frame);Assert.Equal(0,second.Calls);Assert.DoesNotContain(captions,c=>c.Id==bike.Id&&!c.Clear);
 }
 [Fact]public async Task SmallOcrCompletenessChangesDoNotKeepSwitchingTheActivePhoneCard()
 {
  long at=0;int otherCount=3;var normal=ReadingArea.Phone() with{AutoDetect=false,Source=new(.1,.9,.6,.9),IntervalMs=16};var bike=ReadingArea.BikePhone() with{Enabled=true,AutoDetect=false,Source=new(.1,.9,.05,.4),IntervalMs=16};var readers=new Queue<ITextReader>([new Reader(()=>Chat(5)),new Reader(()=>Chat(otherCount))]);var active=new ConcurrentDictionary<string,AreaCaption>();using var s=new ReadingAreaSession([normal,bike],()=>readers.Dequeue(),new Engine(),()=>at);Fast(s);s.Caption+=c=>{if(c.Clear)active.TryRemove(c.Id,out _);else active[c.Id]=c;};var frame=Flat();await s.ProcessAsync(frame);await Wait(()=>active.ContainsKey(normal.Id));at=300;await s.ProcessAsync(frame);otherCount=6;at=1000;await s.ProcessAsync(frame);at=1100;await s.ProcessAsync(frame);await Task.Delay(30);Assert.Single(active);Assert.True(active.ContainsKey(normal.Id));
 }
 [Fact]public async Task LeavingAConfirmedMapClearsItEvenWhenTheCropStillReadsPlausibleProse()
 {
  long at=0;bool open=true;var readers=new Queue<ITextReader>([new Reader(Map),new Reader(()=>open?Reading.FromText("MAP BRIEF PROGRESS"):Reading.Empty)]);var events=new ConcurrentQueue<AreaCaption>();var area=ReadingArea.MapCard() with{IntervalMs=16};using var s=new ReadingAreaSession([area],()=>readers.Dequeue(),new Engine(),()=>at,game:"GTA6");Fast(s);s.Caption+=events.Enqueue;var frame=Flat(40);Fill(frame,300,0,350,100,235);await s.ProcessAsync(frame);await Wait(()=>events.Any(c=>!c.Clear));open=false;at=500;Fill(frame,300,0,350,100,90);await s.ProcessAsync(frame);Assert.True(events.Last().Clear);at=1000;await s.ProcessAsync(frame);Assert.True(events.Last().Clear);
 }
 [Fact]public async Task AContactAndOneMessageCannotAppearAsAMapDescriptionBeforePhoneConfirmation()
 {
  long at=0;var reader=new Reader(()=>new([new("Randy",new(.2,.05,.6,.1)),new("I will come and meet you.",new(.1,.3,.9,.5))]));var events=new ConcurrentQueue<AreaCaption>();using var s=new ReadingAreaSession([ReadingArea.MapCard() with{IntervalMs=16}],()=>reader,new Engine(),()=>at,game:"GTA6");Fast(s);s.Caption+=events.Enqueue;await s.ProcessAsync(Flat(40));at=500;await s.ProcessAsync(Flat(40));await Task.Delay(30);Assert.DoesNotContain(events,c=>!c.Clear);
 }
 sealed class SlowHeading:ITextTranslator
 {
  public readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);public readonly TaskCompletionSource<string> Result=new(TaskCreationOptions.RunContinuationsAsynchronously);
  public Task<string> TranslateAsync(string source,CancellationToken token=default){if(source=="Nebulous"){Started.TrySetResult();return Result.Task.WaitAsync(token);}return Task.FromResult("سألتقي بك عند المنزل.");}
 }
 [Fact]public async Task NotificationBodyShowsBeforeASlowUnknownSenderAndContainsNoRoadImage()
 {
  long at=0;var area=ReadingArea.Notification() with{AutoDetect=false,IntervalMs=16};var reader=new Reader(()=>new([new("Nebulous",new(.2,.04,.6,.10)),new("Come and meet me at home.",new(.1,.3,.9,.5))]));var engine=new SlowHeading();var events=new ConcurrentQueue<AreaCaption>();using var s=new ReadingAreaSession([area],()=>reader,engine,()=>at);Fast(s);s.Caption+=events.Enqueue;try{await s.ProcessAsync(Flat());await Wait(()=>events.Any(c=>!c.Clear));Assert.False(engine.Started.Task.IsCompleted);var caption=events.Last(c=>!c.Clear);Assert.Contains("سألتقي",caption.Text);Assert.Null(caption.Panel!.Image);Assert.True(caption.Panel.Height<272);}finally{engine.Result.TrySetResult("اسم المرسل");}
 }
 [Fact]public void NotificationTrimPreservesMeasuredColorsAndLineHeightWithoutChangingPhones()
 {
  var cell=new PanelCell("A message.","رسالة",new(.2,.3,.8,.6),"#DFECFA","#182030",.1,true);var panel=new PanelLayout(400,300,"notification","road-image",[cell]);var cropped=SpatialText.TrimNotification(panel);Assert.Null(cropped.Image);Assert.True(cropped.Width<400);Assert.True(cropped.Height<300);Assert.Equal(cell.Background,cropped.Cells[0].Background);Assert.Equal(cell.Foreground,cropped.Cells[0].Foreground);Assert.Equal(cell.LineHeight*300,cropped.Cells[0].LineHeight*cropped.Height,5);var phone=panel with{Kind="phone"};Assert.Same(phone,SpatialText.TrimNotification(phone));
 }
}
