// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class CaptionPresentationTests
{
 [Fact] public void InvalidAppearanceIsBoundedWithoutTouchingTranslation(){var a=new CaptionAppearance(Font:"remote-font",Backdrop:"html",SpeakerColor:"javascript:",FadeMs:900).Validate();Assert.Equal("noto",a.Font);Assert.Equal("game",a.Backdrop);Assert.Equal("auto",a.SpeakerColor);Assert.Equal(300,a.FadeMs);}
 [Fact] public void SpeakerNameHasItsOwnColourAndBodyIsUnchanged(){var t="لوسيا: افتح الباب.";var (name,body)=CaptionAppearance.SplitSpeaker(t);Assert.Equal("لوسيا:",name);Assert.Equal("افتح الباب.",body);Assert.Equal("#F39ABA",CaptionAppearance.SpeakerAccent(t,new()));Assert.Equal("#FFFFFF",CaptionAppearance.SpeakerAccent(t,new(SpeakerColors:false)));}
 [Fact] public void LayoutRoundTripIncludesNumbersAndStylesButNoAccountSettings(){var a=ReadingArea.Phone() with {Appearance=new(Font:"tajawal",Backdrop:"rounded")};var json=new ReadingLayout(1,[new("dialogue","الحوار",ReadingAreaKind.Dialogue,new(),new()),a]).Export();var layout=ReadingLayout.Import(json);Assert.Equal(a.Source,layout.Areas[1].Source);Assert.Equal("tajawal",layout.Areas[1].Appearance!.Font);Assert.DoesNotContain("api",json,StringComparison.OrdinalIgnoreCase);Assert.Throws<ArgumentException>(()=>ReadingLayout.Import(new ReadingLayout(9,layout.Areas).Export()));}
 [Fact] public void SeparateMessagesRetainGeometryAndBlueVersusWhite(){var f=Frame.Blank(300,600);Fill(f,0,0,300,600,240,240,240);Fill(f,80,350,200,110,40,90,230);var reading=new Reading([new("Kenton",new(.35,.02,.65,.06)),new("Dropped off scuba to your boat",new(.1,.2,.9,.24)),new("man. Happy hunting!",new(.1,.245,.8,.285)),new("Yeah, I'm on it man.",new(.32,.6,.9,.65))]);var panel=SpatialText.Build(f,reading,ReadingAreaKind.Phone);Assert.Equal(3,panel.Cells.Count);Assert.Contains("Happy hunting",panel.Cells[1].Source);Assert.NotEqual(panel.Cells[1].Background,panel.Cells[2].Background);Assert.True(panel.Cells[2].Bubble);Assert.Equal("#FFFFFF",panel.Cells[2].Foreground);Assert.Null(panel.Image);}
 [Fact] public void MenuEntriesAreNotJoinedAcrossRowsOrColumns(){var f=Frame.Blank(500,500);var r=new Reading([new("Map",new(.1,.1,.2,.14)),new("Game",new(.1,.17,.2,.21)),new("Different panel",new(.6,.1,.9,.14))]);var p=SpatialText.Build(f,r,ReadingAreaKind.Menu);Assert.Equal(3,p.Cells.Count);Assert.Null(p.Image);}
 [Fact] public void PhoneDetectionRejectsBlankSceneryAndFindsPhoneInsideRoi(){var f=Frame.Blank(400,600);Assert.Null(SpatialText.FindPhone(f));Fill(f,120,80,150,450,220,220,220);var box=SpatialText.FindPhone(f);Assert.NotNull(box);Assert.InRange(box!.Left,.27,.33);Assert.InRange(box.Top,.1,.16);}
 [Fact] public void ColouredLabelIsJoinedToItsBodyAndIsNotAnUtteranceOnItsOwn(){
  var r=new Reading([new("Tourist:",new(.1,.2,.3,.25)),new("You two go tweak in the woods or something,",new(.31,.2,.9,.25)),new("not out here.",new(.3,.26,.65,.31))]);
  var merged=SpeakerMerge.AttachStandaloneLabels(r);Assert.Equal(2,merged.Lines.Count);Assert.StartsWith("Tourist: You two",merged.Text);
  Assert.Empty(SpeakerMerge.AttachStandaloneLabels(new Reading([new("Jason:",new(.1,.2,.2,.3))])).Lines);
  Assert.True(SpeakerMerge.HasBody(r));Assert.False(SpeakerMerge.HasBody(new Reading([new("Tourist:")])));
 }
 [Fact] public void EarlyCoverIsExplicitAndCannotTurnOnForTransparentAboveMode(){
  using var server=new SubtitleServer();var boxes=new List<GameTranslator.Core.TextBox>();server.CoverRequested+=boxes.Add;var box=new GameTranslator.Core.TextBox(.2,.8,.8,.9);
  server.SendStyle(new(Appearance:new(Position:"above",CoverEarly:true)));server.Cover("Hello",box);Assert.Empty(boxes);
  server.SendStyle(new(Appearance:new(Position:"cover",CoverEarly:true)));server.Cover("Hello",box);server.Cover("Hello",box);Assert.Single(boxes);Assert.Equal(box,boxes[0]);
 }
 [Fact] public void InstructionsHaveAnOptionalViceCityFrameAndDistinctSourceOutputNumbers(){var a=ReadingArea.Instructions().Validate();Assert.True(a.Appearance!.Accent);Assert.Equal("tajawal",a.Appearance.Font);Assert.NotEqual(a.Source,a.Output);Assert.True(a.Source.Top>a.Output.Top);}
 [Fact] public async Task ClosedPhoneCannotReadSceneryOrCreateAFalseConversation(){
  var reader=new CountReader();var engine=new CountEngine();using var session=new ReadingAreaSession([ReadingArea.Phone()],()=>reader,engine);
  await session.ProcessAsync(Frame.Blank(1280,720));Assert.Equal(0,reader.Calls);Assert.Equal(0,engine.Calls);
 }
 [Fact] public async Task VisiblePhoneRenewsItsPanelWithoutRepeatingInference(){
  long now=0;var reader=new CountReader();var engine=new CountEngine();var f=Frame.Blank(300,600);Fill(f,0,0,300,600,235,235,235);
  var a=ReadingArea.Phone() with{Source=new(0,1,0,1),DurationMs=1200};using var session=new ReadingAreaSession([a],()=>reader,engine,()=>now);
  var captions=new List<AreaCaption>();var shown=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{captions.Add(c);shown.TrySetResult();};
  await session.ProcessAsync(f);now=500;await session.ProcessAsync(f);await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));int calls=engine.Calls;
  now=1200;await session.ProcessAsync(f);Assert.Equal(calls,engine.Calls);Assert.Equal(2,captions.Count);Assert.True(captions[1].Revision>captions[0].Revision);
 }
 private sealed class CountReader:ITextReader{public int Calls;public string Read(Frame f){Calls++;return "Hello from home.";}public Reading ReadSpatial(Frame f){Calls++;return new([new("Jason",new(.35,.04,.65,.08)),new("Hello from home.",new(.1,.2,.8,.3))]);}}
 private sealed class CountEngine:ITextTranslator{public int Calls;public Task<string> TranslateAsync(string s,CancellationToken t=default){Calls++;return Task.FromResult("مرحبًا من المنزل.");}}
 [Fact] public void FontMatchingUsesSourceLineHeightAndRespectsManualMode(){var box=new GameTranslator.Core.TextBox(.1,.88,.9,.92);var line=CaptionSizing.LineHeight("First line\nsecond line",box);Assert.InRange(line!.Value,.0199,.0201);Assert.InRange(CaptionSizing.FontPixels(32,1920,1080,true,line),23,25);Assert.Equal(32,CaptionSizing.FontPixels(32,1920,1080,false,line));}
 [Fact] public void RelativePlacementAppliesToAuxiliaryAreasAndCustomCoordinatesStayIndependent(){var a=ReadingArea.Menu().Validate();Assert.Equal(a.Output,a.PresentationOutput());Assert.Equal(a.Source,(a with{Appearance=a.Appearance! with{Position="cover"}}).PresentationOutput());var above=(a with{Source=new(.65,.85,.3,.7),Output=new(.1,.2,.2,.6),Appearance=a.Appearance! with{Position="above"}}).PresentationOutput();Assert.True(above.Bottom<.65);Assert.Equal(.4,above.Right-above.Left,4);Assert.Equal(a.Output,(a with{Appearance=a.Appearance! with{Position="cover"}}).Output);}
 [Fact] public void NotificationRejectsBrightRoadThatTouchesRoiEdges(){var f=Frame.Blank(480,360);Fill(f,0,0,480,330,195,190,185);Assert.Null(SpatialText.FindMessage(f));}
 [Fact] public void NotificationFindsOnlyTheCompactBoundedCard(){var f=Frame.Blank(480,360);Fill(f,130,180,270,110,230,230,230);var box=SpatialText.FindMessage(f);Assert.NotNull(box);Assert.InRange(box!.Left,.26,.29);Assert.InRange(box.Right,.82,.85);Assert.InRange(box.Bottom-box.Top,.28,.34);}
 [Fact] public void PhonePresetIncludesBothSidesAndKeepsOutputIndependent(){var a=ReadingArea.Phone();Assert.True(a.Source.Left<.1&&a.Source.Right>.9);Assert.NotEqual(a.Source,a.Output);}
 [Fact] public void ViceCityOpacityAndStrengthAreIndependentAndBounded(){var a=new CaptionAppearance(Accent:true,AccentOpacity:45,AccentStrength:70).Validate();Assert.Equal(45,a.AccentOpacity);Assert.Equal(70,a.AccentStrength);Assert.Equal(0,(a with{AccentOpacity=-2}).Validate().AccentOpacity);}
 [Fact] public async Task NotificationOutputDoesNotEnlargeIntoAScenerySizedRectangle(){
  long now=0;var f=Frame.Blank(1280,720);Fill(f,900,510,300,115,232,232,232);
  using var session=new ReadingAreaSession([ReadingArea.Notification()],()=>new CountReader(),new CountEngine(),()=>now);
  var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>shown.TrySetResult(c);
  await session.ProcessAsync(f);now=500;await session.ProcessAsync(f);var c=await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));Assert.InRange(c.Output.Right-c.Output.Left,.10,.32);Assert.InRange(c.Output.Bottom-c.Output.Top,.02,.11);Assert.True(c.Output.Bottom<.82);Assert.NotNull(c.Panel);Assert.NotNull(c.Panel.Image);
  var plate=Convert.FromBase64String(c.Panel.Image);
  Assert.Equal(6,plate[25]);
  Assert.InRange(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(plate.AsSpan(16,4)),1,512);
  Assert.InRange(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(plate.AsSpan(20,4)),1,180);
 }
 [Fact] public void SmallOcrBoxCannotShrinkDialogueBelowReadableConfiguredFloor(){Assert.Equal(24,CaptionSizing.FontPixels(32,1920,1080,true,.006));}
 [Fact] public async Task PreviouslyTranslatedPhoneReturnsOnFirstReadWithoutAnExtraSettlingDelay(){
  long now=0;var f=Frame.Blank(300,600);Fill(f,0,0,300,600,235,235,235);var engine=new CountEngine();var a=ReadingArea.Phone() with{Source=new(0,1,0,1)};
  using var session=new ReadingAreaSession([a],()=>new CountReader(),engine,()=>now);var first=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var restored=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);int shown=0;session.Caption+=c=>{if(!c.Clear){if(++shown==1)first.TrySetResult();else restored.TrySetResult();}};
  await session.ProcessAsync(f);now=500;await session.ProcessAsync(f);await first.Task.WaitAsync(TimeSpan.FromSeconds(3));now=1500;await session.ProcessAsync(Frame.Blank(300,600));now=2500;await session.ProcessAsync(Frame.Blank(300,600));now=3000;await session.ProcessAsync(f);await restored.Task.WaitAsync(TimeSpan.FromSeconds(3));Assert.Equal(1,engine.Calls); // Jason is local terminology; only the body needs inference, and reopening reuses it.
 }
 [Fact]public void BothPhoneStylesRoundTripWithoutChangingSourceOrOutput(){var a=ReadingArea.Phone() with{Appearance=new(PhoneStyle:"floating")};var layout=new ReadingLayout(1,[new("dialogue","الحوار",ReadingAreaKind.Dialogue,new(),new()),a]);var restored=ReadingLayout.Import(layout.Export()).Areas[1];Assert.Equal("floating",restored.Appearance!.PhoneStyle);Assert.Equal(a.Source,restored.Source);Assert.Equal(a.Output,restored.Output);Assert.Equal("panel",new CaptionAppearance(PhoneStyle:"unknown").Validate().PhoneStyle);}
 private static void Fill(Frame f,int x,int y,int width,int height,byte r,byte g,byte b){for(int yy=y;yy<y+height;yy++)for(int xx=x;xx<x+width;xx++){int i=yy*f.Stride+xx*4;f.Pixels[i]=b;f.Pixels[i+1]=g;f.Pixels[i+2]=r;f.Pixels[i+3]=255;}}
}
