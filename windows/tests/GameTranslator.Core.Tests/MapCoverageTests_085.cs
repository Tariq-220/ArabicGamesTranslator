// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;
namespace GameTranslator.Core.Tests;
public class MapCoverageReadingAreaTests_085{
 static Frame Flat(){var f=Frame.Blank(600,400);for(int n=0;n<f.Pixels.Length;n+=4){f.Pixels[n]=f.Pixels[n+1]=f.Pixels[n+2]=35;f.Pixels[n+3]=255;}return f;}
 [Fact]public void StoreStyleAndBothTitlesDoNotNeedAnOcrIcon(){var r=new Reading([new("NOLA - OCEAN BEACH",new(.05,.05,.8,.12)),new("Fashion retailer selling vibrant clubwear, footwear, and accessories.",new(.05,.2,.9,.4)),new("STYLE FORMAL",new(.05,.55,.9,.62)),new("FEATURES",new(.05,.75,.3,.82))]);var split=MapFieldText.Split(r);Assert.Contains(split.Lines,l=>l.Text=="FORMAL");Assert.True(MapSceneEvidence.CardPresent(Flat(),split));Assert.Contains("الطراز",MapFieldText.Ready("STYLE"));Assert.Equal("رسمي",MapFieldText.Ready("FORMAL"));Assert.Equal("نولا – شاطئ المحيط",SourceCardLayout.Ready("NOLA - OCEAN BEACH"));}
 [Fact]public void TwoMissionHeadingsAndProseAreMapEvidenceWithoutFields(){var r=new Reading([new("TAKE OUT KITTY LITTER",new(.05,.05,.9,.13)),new("ROCKRIDGE LAB",new(.05,.23,.7,.32)),new("Find and destroy the Kitty Litter lab in Rockridge.",new(.05,.43,.9,.63))]);Assert.True(MapSceneEvidence.CardPresent(Flat(),r));Assert.False(MapSceneEvidence.CardPresent(Flat(),new([new("AJAX GYM JOB",new(.05,.05,.9,.13)),new("WE ARE ALL READY",new(.05,.23,.7,.32)),new("We all on standby and ready to go.",new(.05,.43,.9,.63))])));}
 [Fact]public void MissingProviderIconCannotHideValidArabicBody(){StyledRun[] original=[new("The garage offers repairs "),new("",SourceIcon:new(.2,.2,.3,.3)),new(" and new paint.")];var source=StyledAreaText.Encode(original);var translated=StyledAreaText.Encode([new("المرآب يقدم خدمات الإصلاح وإعادة الطلاء.")]);Assert.False(StyledAreaText.Accepts(source,translated));var fixedValue=StyledAreaText.RestoreSourceIcons(source,translated);Assert.True(StyledAreaText.Accepts(source,fixedValue));Assert.Equal(new TextBox(.2,.2,.3,.3),Assert.Single(StyledAreaText.Decode(fixedValue,original),r=>r.SourceIcon is not null).SourceIcon);Assert.False(StyledAreaText.Accepts(source,StyledAreaText.RestoreSourceIcons(source,"<ag>The garage offers repairs.</ag>")));}
 [Fact]public void MisreadFeatureDigitIsKeptAsNativeSymbol(){var f=Flat();for(int y=293;y<319;y++)for(int x=500;x<524;x++){int n=y*f.Stride+x*4;f.Pixels[n]=f.Pixels[n+1]=f.Pixels[n+2]=240;}var r=new Reading([new("FEATURES",new(.05,.73,.4,.8),LineHeight:.065),new("2",new(.83,.73,.88,.8),LineHeight:.065)]);var p=SourceCardLayout.BuildMap(f,r);Assert.DoesNotContain(p.Cells,c=>StyledAreaText.Plain(c.Source)=="2");Assert.Contains(p.Cells.SelectMany(c=>c.Runs??[]),r=>r.SourceIcon is not null);}
 sealed class Reader(Reading r):ITextReader{public string Read(Frame f)=>r.Text;public Reading ReadSpatial(Frame f)=>r;}
 sealed class Engine:ITextTranslator{public bool SupportsStyledAreas=>true;public Task<string> TranslateAsync(string s,CancellationToken t=default)=>Task.FromResult(StyledAreaText.Encode([new("وصف متجر الملابس والأحذية والإكسسوارات.")]));}
 [Fact]public async Task ReadyHeadingsAndFieldsSurviveTheLiveMapPath(){var r=new Reading([new("NOLA - OCEAN BEACH",new(.05,.05,.9,.13)),new("Fashion retailer selling vibrant clubwear, footwear, and accessories.",new(.05,.23,.9,.46)),new("STYLE FORMAL",new(.05,.60,.9,.68)),new("FEATURES",new(.05,.80,.4,.88))]);long at=100;var events=new ConcurrentQueue<AreaCaption>();using var s=new ReadingAreaSession([ReadingArea.MapCard() with{Source=new(0,1,0,1),IntervalMs=16}],()=>new Reader(r),new Engine(),()=>at,game:"GTA6");s.SetTiming(new(SettleMs:0));s.Caption+=events.Enqueue;await s.ProcessAsync(Flat());for(int n=0;n<200&&!events.Any(c=>c.Text.Contains("نولا")&&c.Text.Contains("الطراز")&&c.Text.Contains("رسمي")&&c.Text.Contains("وصف"));n++)await Task.Delay(5);Assert.Contains(events,c=>c.Text.Contains("نولا")&&c.Text.Contains("الطراز")&&c.Text.Contains("رسمي")&&c.Text.Contains("وصف"));}
 [Fact]
 public async Task MapOverlayMasksTranslatedSourceWithoutCoveringNativeValuesOrRereading()
 {
  var area=ReadingArea.MapCard() with{MapStyle="overlay",Source=new(.101,.902,.101,.902),Structured=false,IntervalMs=16};
  var reading=new Reading([
   new("NOLA - OCEAN BEACH",new(.05,.05,.65,.13)),
   new("Fashion retailer selling vibrant clubwear, footwear, and accessories.",new(.05,.23,.9,.46)),
   new("GOAL",new(.05,.60,.32,.68)),
   new("$14,600",new(.7,.60,.94,.68))]);
  var reader=new OverlayReader(reading);
  var captions=new ConcurrentQueue<AreaCaption>();
  using var session=new ReadingAreaSession([area],()=>reader,new OverlayEngine(),()=>100,game:"GTA6");
  session.SetTiming(new(SettleMs:0));
  session.Caption+=captions.Enqueue;
  await session.ProcessAsync(Flat());
  for(int n=0;n<200&&!captions.Any(c=>c.Text.Contains("وصف"));n++)await Task.Delay(5);
  var caption=Assert.Single(captions,c=>c.Text.Contains("وصف"));
  Assert.Equal(new CropRegion(.10,.90,.10,.90),caption.Output);
  Assert.Equal("right",caption.Appearance?.Align);
  Assert.Equal("map",caption.Panel!.Kind);
  Assert.NotNull(caption.Panel.Image);
  VerifyMask(caption.Panel);
  Assert.DoesNotContain(caption.Panel.Cells,c=>c.Source=="$14,600");
  Assert.InRange(Assert.Single(caption.Panel.Cells,c=>c.Text.Contains("وصف")).Box.Top,.17,.23);
  Assert.Equal(1,reader.SpatialReads);
  Assert.Equal(0,reader.MapReads);
  var dialogue=new ReadingArea("dialogue","الحوار",ReadingAreaKind.Dialogue,new(),new());
  var imported=ReadingLayout.Import(new ReadingLayout(1,[dialogue,area]).Export()).Areas[1];
  Assert.Equal("overlay",imported.MapStyle);
  Assert.Equal(area.Output,imported.Output);
  Assert.Equal(area.Output,(imported with{MapStyle="classic"}).PresentationOutput());
 }

 private static void VerifyMask(PanelLayout panel)
 {
  var png=Convert.FromBase64String(panel.Image!);
  int Number(int offset)=>System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset,4));
  int width=Number(16),height=Number(20);
  Assert.Equal(6,png[25]); // RGBA
  using var compressed=new MemoryStream(png,41,Number(33));
  using var stream=new System.IO.Compression.ZLibStream(compressed,System.IO.Compression.CompressionMode.Decompress);
  using var pixels=new MemoryStream();
  stream.CopyTo(pixels);
  var rgba=pixels.ToArray();
  byte Alpha(double x,double y)=>rgba[(int)(y*height)*(width*4+1)+1+4*(int)(x*width)+3];
  Assert.Equal(255,Alpha(.5,.3));
  Assert.Equal(255,Alpha(.5,.461)); // include the bottom edge of the source glyphs
  Assert.Equal(0,Alpha(.75,.64)); // native amount
  Assert.Equal(0,Alpha(.95,.95)); // game image
 }

 private sealed class OverlayReader(Reading reading):ITextReader
 {
  public int SpatialReads {get;private set;}
  public int MapReads {get;private set;}
  public string Read(Frame frame)=>reading.Text;
  public Reading ReadSpatial(Frame frame){SpatialReads++;return reading;}
  public Reading ReadMap(Frame frame){MapReads++;return reading;}
 }

 private sealed class OverlayEngine:ITextTranslator
 {
  public Task<string> TranslateAsync(string text,CancellationToken token=default)=>Task.FromResult("وصف متجر الملابس والأحذية.");
 }

 [Fact] public void MapStyleFieldSurvivesThePhotoStudioControlFilter(){var input=new Reading(new[]{new TextLine("Fashion retailer selling clothes and accessories."),new TextLine("STYLE"),new TextLine("FORMAL"),new TextLine("FEATURES")});var selected=AuxiliaryReadingEvidence.Select(input,ReadingAreaKind.MapCard);Assert.Contains("STYLE",selected.Text);Assert.True(AuxiliaryReadingEvidence.IsControl("STYLE"));}
}
