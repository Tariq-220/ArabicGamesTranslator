// SPDX-License-Identifier: AGPL-3.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameTranslator.Core;
using Frame = GameTranslator.Core.Frame;
using GameTranslator.App.Views;
using GameTranslator.App.Controls;
namespace GameTranslator.App.Services;
/// <summary>Developer-only review output. No installer, account, live source or update is created.</summary>
public static class NoticeReviewRenderer
{
 public static void Run(Application app,string folder)
 {
  Directory.CreateDirectory(folder);app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
  try{
   var reader=WindowsOcrReader.Create("en")??throw new InvalidOperationException("English OCR is unavailable.");
   foreach(bool blue in new[]{false,true}){
    const int width=640,height=240;
    var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){
     dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(38,45,56)),null,new Rect(0,0,width,height));
     var card=new SolidColorBrush(blue?Color.FromArgb(230,185,220,246):Color.FromArgb(230,245,237,222));
     dc.DrawRoundedRectangle(card,null,new Rect(22,18,596,202),10,10);
     var tail=new StreamGeometry();using(var g=tail.Open()){g.BeginFigure(new Point(22,196),true,true);g.LineTo(new Point(10,226),true,false);g.LineTo(new Point(54,218),true,false);}dc.DrawGeometry(card,null,tail);
     dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(173,104,72)),null,new Point(54,49),18,18);
     dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(32,178,171)),null,new Point(586,49),12,12);
     void Text(string value,double x,double y,double size,bool bold=false,Brush? color=null)=>dc.DrawText(new FormattedText(value,System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,bold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal),size,color??Brushes.Black,1),new Point(x,y));
     if(blue)dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(20,35,55)),null,new Rect(82,27,105,34));
     Text(blue?"Lucia":"Billy",88,28,25,true,blue?Brushes.White:null);
     Text("Yo, meet here in PG for that thing.",82,83,23);
     Text("Easy money, just need an extra driver.",82,119,23);
    }
    var source=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);source.Render(drawing);var pixels=new byte[width*height*4];source.CopyPixels(pixels,width*4,0);var frame=new Frame(pixels,width,height,width*4);var reading=reader.ReadSpatial(frame);
    if(!reading.Text.Contains(blue?"Lucia":"Billy",StringComparison.OrdinalIgnoreCase)||!reading.Text.Contains("meet",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("The reference-style source card was not read: "+reading.Text);
    if(!NotificationReadingEvidence.Accepts(frame,reading,boundedCard:true))throw new InvalidOperationException("Reference-style notification evidence was rejected.");
    var raw=SpatialText.Build(frame,reading,ReadingAreaKind.Notification,false);
    var translated=raw with{Cells=raw.Cells.Select(c=>c with{Text=c.Heading?(blue?"لوسيا":"بيلي"):"تعال والتق بي في بي جي من أجل تلك المهمة. مال سهل، نحتاج فقط إلى سائق إضافي."}).ToArray()};
    var panel=SourceCardLayout.Notification(frame,reading,translated);
    var area=ReadingArea.Notification() with{Output=new(0,1,0,1),Appearance=new(Font:"tajawal",Backdrop:"source",Align:"right",Vertical:"top",Outline:false,Accent:false)};
    var actual=CaptionVisual.Panel(panel,area,width,height);actual.Width=width;actual.Height=height;
    var root=new Canvas{Width=840,Height=580,Background=new SolidColorBrush(Color.FromRgb(38,45,56))};
    TextBlock Label(string text,double top){var label=new TextBlock{Text=text,Foreground=Brushes.White,FontFamily=CaptionVisual.Font("tajawal"),FontSize=21,FlowDirection=FlowDirection.RightToLeft};Canvas.SetLeft(label,100);Canvas.SetTop(label,top);root.Children.Add(label);return label;}
    Label("العربية — مراجعة اللون والشكل من المصدر",8);Canvas.SetLeft(actual,100);Canvas.SetTop(actual,43);root.Children.Add(actual);
    Label("الأصل المستخدم للفحص",295);var original=new Image{Source=source,Width=width,Height=height};Canvas.SetLeft(original,100);Canvas.SetTop(original,330);root.Children.Add(original);
    root.Measure(new Size(840,580));root.Arrange(new Rect(0,0,840,580));root.UpdateLayout();var bitmap=new RenderTargetBitmap(840,580,96,96,PixelFormats.Pbgra32);bitmap.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var output=File.Create(Path.Combine(folder,blue?"notice-blue-082.png":"notice-beige-082.png"));png.Save(output);
   }
   int prior=DesktopCaptureStreamSession.SamplingIntervalMs;try{var live=new LiveServices();live.SetCaptureFrameRate(25);if(DesktopCaptureStreamSession.SamplingIntervalMs!=40)throw new InvalidOperationException("Saved capture cadence did not reach the live source.");live.SetCaptureFrameRate(20);if(DesktopCaptureStreamSession.SamplingIntervalMs!=50)throw new InvalidOperationException("Speed preset did not reach the live source.");}finally{DesktopCaptureStreamSession.SamplingIntervalMs=prior;}
   var player=new XboxPlayerWindow();try{player.RecordingSound=true;if(!player.RecordingSound)throw new InvalidOperationException("Deferred replay audio did not enable.");player.RecordingSound=false;if(player.RecordingSound)throw new InvalidOperationException("Replay audio did not restore mute.");}finally{player.Close();}
   File.WriteAllText(Path.Combine(folder,"review-notes.txt"),"Source-style fixtures read by actual Windows OCR and rendered by the application's native caption renderer. These are review fixtures, not a game screenshot or proof of the user's live latency/transparency. Live capture timing and deferred embedded-player audio state checked. No update package created.");
   app.Shutdown(0);
  }catch(Exception error){File.WriteAllText(Path.Combine(folder,"errors.txt"),error.ToString());app.Shutdown(1);}
 }
}
