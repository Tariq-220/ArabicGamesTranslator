// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameTranslator.App.Theme;
using GameTranslator.App.Views;
using GameTranslator.Core;
using GameTranslator.Core.LgTv;
using GameTranslator.RemotePlay;
using GameTranslator.Shell;

namespace GameTranslator.App.Services;

/// <summary>
/// Geliştirme aracı: <c>GameTranslator.exe --render-screens klasör</c> bütün ekranları açık ve koyu temada PNG'ye
/// döker ve kapanır. Ekranların görünümü Windows makinesi olmadan (sürekli tümleştirmede) böyle denetlenir.
/// </summary>
public static class ScreenRenderer
{
    private static IEnumerable<FrameworkElement> LogicalElements(DependencyObject root)
    {
        if(root is FrameworkElement element)yield return element;
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())foreach(var item in LogicalElements(child))yield return item;
    }
    private static void VerifyOpaqueOcr(string folder)
    {
        var reader=WindowsOcrReader.Create("en");if(reader is null){File.WriteAllText(Path.Combine(folder,"ocr-probe.txt"),"English OCR unavailable on this runner; live recognition probe skipped.");return;}
        var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){dc.DrawRectangle(Brushes.White,null,new Rect(0,0,640,120));dc.DrawText(new FormattedText("Coming home with Lucia.",System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),36,Brushes.Black,1),new Point(18,24));}
        var bitmap=new RenderTargetBitmap(640,120,96,96,PixelFormats.Pbgra32);bitmap.Render(drawing);var bytes=new byte[640*120*4];bitmap.CopyPixels(bytes,640*4,0);
        if(!GameTranslator.Translation.PaddleTextReader.IsAvailable)
            throw new InvalidOperationException("PaddleOCR models missing from the Windows build.");
        var paddle=GameTranslator.Translation.PaddleTextReader.Instance.ReadSpatial(new Frame(bytes,640,120,640*4));
        if(!TextMatch.Normalize(paddle.Text).Contains("home with lucia")||paddle.Lines.All(line=>line.Words is not {Count:>=3} words||words.Any(word=>word.Box.Right<=word.Box.Left)))
            throw new InvalidOperationException("PaddleOCR did not read the English fixture and its word positions: "+paddle.Text);
        var opaque=reader.ReadSpatial(new Frame(bytes,640,120,640*4)).Text;var zero=(byte[])bytes.Clone();for(int i=3;i<zero.Length;i+=4)zero[i]=0;var ignored=reader.ReadSpatial(new Frame(zero,640,120,640*4)).Text;
        if(string.IsNullOrWhiteSpace(opaque)||TextMatch.Normalize(opaque)!=TextMatch.Normalize(ignored))throw new InvalidOperationException("OCR must read RGB text consistently regardless of undefined capture alpha.");
        var game=new DrawingVisual();using(var dc=game.RenderOpen()){dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(53,91,158)),null,new Rect(0,0,960,130));var line=new FormattedText("Billy: Now, you couldn't pay me to go.",System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),32,Brushes.White,1);line.SetForegroundBrush(Brushes.LightGreen,0,6);dc.DrawText(line,new Point(20,30));}
        var coloured=new RenderTargetBitmap(960,130,96,96,PixelFormats.Pbgra32);coloured.Render(game);var pixels=new byte[960*130*4];coloured.CopyPixels(pixels,960*4,0);var dialogue=reader.ReadLines(new Frame(pixels,960,130,960*4),true);
        if(!TextMatch.Normalize(dialogue.Text).Contains("pay me to go")||!SpeakerMerge.HasBody(dialogue))throw new InvalidOperationException("Coloured speaker must not replace the complete white dialogue body: "+dialogue.Text);
        File.WriteAllText(Path.Combine(folder,"ocr-probe.txt"),"Synthetic Windows OCR passed with opaque and zero alpha: "+opaque+"\nPaddleOCR: "+paddle.Text+"\nBlue subtitle band: "+dialogue.Text);
    }
    private sealed class EvidenceReader(Reading lines):ITextReader
    {public string Read(Frame frame)=>lines.Text;public Reading ReadSpatial(Frame frame)=>lines;}
    private sealed class EvidenceTranslator:ITextTranslator
    {public int Calls;public Task<string> TranslateAsync(string text,CancellationToken token=default){Interlocked.Increment(ref Calls);return Task.FromResult("رسالة عربية واضحة.");}}
    private static void VerifyPhoneEvidence(WindowsOcrReader reader,string folder)
    {
        var source=new CropRegion(.11182121104655093,.8759766455174428,.3502806341923062,.7751391147904854);
        foreach(var realPhone in new[]{false,true}){
            var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(30,38,46)),null,new Rect(0,0,1280,720));
                void Text(string value,double x,double y,double size,Brush ink)=>dc.DrawText(new FormattedText(value,System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,ink,1),new Point(x,y));
                if(realPhone){
                    dc.DrawRectangle(Brushes.White,null,new Rect(500,110,300,470));Text("Kenton",565,130,28,Brushes.Black);Text("Almost there!",525,290,28,Brushes.Black);
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(40,103,216)),null,new Rect(610,430,175,60));Text("I'm on it.",625,443,24,Brushes.White);
                }else{
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(40,55,90)),null,new Rect(455,585,490,48));Text("Locals: Motherfucker!",470,593,27,Brushes.White);Text("+289 m",500,100,22,Brushes.White);
                }
            }
            var bitmap=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);bitmap.Render(drawing);var pixels=new byte[1280*720*4];bitmap.CopyPixels(pixels,1280*4,0);var frame=new Frame(pixels,1280,720,1280*4);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(Path.Combine(folder,realPhone?"phone-evidence-valid.png":"phone-evidence-gameplay.png")))encoder.Save(file);
            var reading=reader.ReadSpatial(RegionCropper.Crop(frame,source));
            if(!TextMatch.Normalize(reading.Text).Contains(realPhone?"almost there":"motherfucker"))throw new InvalidOperationException("Phone evidence OCR did not read the measured source: "+reading.Text);
            long at=0;var engine=new EvidenceTranslator();using var session=new ReadingAreaSession([ReadingArea.Phone() with{AutoDetect=false,Source=source}],()=>new EvidenceReader(reading),engine,()=>at);
            var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear&&(!realPhone||c.Panel?.Cells.Any(cell=>TextMatch.Normalize(cell.Source).Contains("almost there")&&cell.Text.Length>0)==true))shown.TrySetResult(c);};
            session.ProcessAsync(frame).GetAwaiter().GetResult();at=500;session.ProcessAsync(frame).GetAwaiter().GetResult();
            if(realPhone){var caption=shown.Task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();if(caption.Panel?.Kind!="phone"||!caption.Panel.Cells.Any(c=>TextMatch.Normalize(c.Source).Contains("almost there")&&c.Text.Length>0))throw new InvalidOperationException("The genuine phone disappeared behind the identity guard.");}
            else {Task.Delay(150).GetAwaiter().GetResult();if(shown.Task.IsCompleted||engine.Calls!=0)throw new InvalidOperationException("Recorded gameplay/HUD was sent through the phone lane.");if(session.WithoutMessageText(reading,new(source.Left,source.Top,source.Right,source.Bottom)).Lines.Count!=reading.Lines.Count)throw new InvalidOperationException("Rejected phone stole the gameplay text.");}
            File.AppendAllText(Path.Combine(folder,"ocr-probe.txt"),"\nPhone evidence "+(realPhone?"genuine phone shown":"gameplay/HUD rejected without provider call")+": "+reading.Text.Replace('\n',' '));
        }
    }
    private static void VerifyRoundedNotificationPlate(PanelLayout panel,string probe)
    {
        // Auto-placed notifications intentionally carry a synthetic rounded RGBA
        // plate. Unlike cropped source images, every opaque pixel must be the
        // sampled notification colour; the translated text is drawn separately.
        if(panel.Kind!="notification"||panel.Image is not {} image)
            throw new InvalidOperationException($"{probe}: expected a generated rounded notification plate, got {panel.Kind}, image present={panel.Image is not null}.");
        var bytes=Convert.FromBase64String(image);
        if(bytes.Length<33||!bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||bytes[24]!=8||bytes[25]!=6)
            throw new InvalidOperationException($"{probe}: generated plate is not an 8-bit RGBA PNG.");
        using var encoded=new MemoryStream(bytes);
        var decoded=new PngBitmapDecoder(encoded,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
        var bitmap=new FormatConvertedBitmap(decoded,PixelFormats.Bgra32,null,0);
        int width=bitmap.PixelWidth,height=bitmap.PixelHeight,stride=width*4;
        double scale=Math.Min(1,Math.Min(512d/panel.Width,180d/panel.Height));
        if(width!=Math.Max(1,(int)Math.Round(panel.Width*scale))||height!=Math.Max(1,(int)Math.Round(panel.Height*scale)))
            throw new InvalidOperationException($"{probe}: plate dimensions {width}x{height} do not match panel {panel.Width}x{panel.Height}.");
        var pixels=new byte[stride*height];bitmap.CopyPixels(pixels,stride,0);
        int Alpha(int x,int y)=>pixels[y*stride+x*4+3];
        if(Alpha(0,0)!=0||Alpha(width-1,0)!=0||Alpha(0,height-1)!=0||Alpha(width-1,height-1)!=0||Alpha(width/2,height/2)!=255)
            throw new InvalidOperationException($"{probe}: plate corners must be transparent and centre opaque; alpha corners={Alpha(0,0)},{Alpha(width-1,0)},{Alpha(0,height-1)},{Alpha(width-1,height-1)}, centre={Alpha(width/2,height/2)}.");
        var sampled=panel.Cells.FirstOrDefault(cell=>!cell.Heading)?.Background;
        if(!CaptionAppearance.IsColor(sampled))throw new InvalidOperationException($"{probe}: notification lacks a valid sampled body colour.");
        int rgb=Convert.ToInt32(sampled![1..],16);
        for(int i=0;i<pixels.Length;i+=4)
            if(pixels[i+3]==255&&(pixels[i]!=(byte)rgb||pixels[i+1]!=(byte)(rgb>>8)||pixels[i+2]!=(byte)(rgb>>16)))
                throw new InvalidOperationException($"{probe}: opaque plate includes pixels other than sampled body colour {sampled}; a source image or text may be baked into it.");
    }
    private static void VerifyClippedNotification(WindowsOcrReader reader,string folder,bool tall=false)
    {
        string probe=tall?"Tall selected-box notification":"Edge-clipped notification";
        var source=tall?new CropRegion(.55,.99,.78,.99):new CropRegion(.65,.99,.68,.99);int x=(int)(source.Left*1280),y=(int)(source.Top*720),w=(int)((source.Right-source.Left)*1280),h=(int)((source.Bottom-source.Top)*720);
        var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){
            dc.DrawRectangle(Brushes.DarkSlateBlue,null,new Rect(0,0,1280,720));dc.DrawRectangle(Brushes.White,null,new Rect(x,y,w,h));
            void Text(string value,int offsetY)=>dc.DrawText(new FormattedText(value,System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),24,Brushes.Black,1),new Point(x+16,y+offsetY));
            Text("Randy",14);Text("You are looking for",70);Text("something like this.",106);
        }
        var bitmap=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);bitmap.Render(drawing);var pixels=new byte[1280*720*4];bitmap.CopyPixels(pixels,1280*4,0);var frame=new Frame(pixels,1280,720,1280*4);
        var crop=RegionCropper.Crop(frame,source);if(SpatialText.FindMessage(crop) is not null||(SpatialText.FindExtendedMessage(crop) is null)!=tall)throw new InvalidOperationException($"{probe}: must exercise the selected clipped-card path.");
        long at=0;var engine=new EvidenceTranslator();using var session=new ReadingAreaSession([ReadingArea.Notification() with{Source=source}],()=>reader,engine,()=>at);
        var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear&&c.Panel?.Kind is "notification" or "source-notification" or "map")shown.TrySetResult(c);};
        var traces=new System.Collections.Concurrent.ConcurrentQueue<AreaTrace>();session.Trace+=traces.Enqueue;
        AreaCaption delivered;
        try{
            session.ProcessAsync(frame).GetAwaiter().GetResult();at=500;session.ProcessAsync(frame).GetAwaiter().GetResult();
            delivered=shown.Task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        }catch(TimeoutException error){
            throw new InvalidOperationException($"{probe}: actual OCR did not deliver a notification within 3 seconds. Translator calls={engine.Calls}. Trace: "+string.Join("; ",traces.Select(t=>$"{t.Stage}: {t.Source} {t.Error}")),error);
        }
        if(engine.Calls==0)throw new InvalidOperationException($"{probe}: a real OCR notification must reach translation.");
        var panel=delivered.Panel;
        if(panel is null||delivered.Output.Bottom>=source.Top+.05||
           !panel.Cells.Any(cell=>!cell.Heading&&!string.IsNullOrWhiteSpace(cell.Source)&&cell.Text=="رسالة عربية واضحة."))
            throw new InvalidOperationException($"{probe}: paired TV alert must appear above the source with a translated body (kind={panel?.Kind??"none"}, image present={panel?.Image is not null}, output bottom={delivered.Output.Bottom:0.000}, source top={source.Top:0.000}, body cells={panel?.Cells.Count(cell=>!cell.Heading)??0}, translated body cells={panel?.Cells.Count(cell=>!cell.Heading&&cell.Text=="رسالة عربية واضحة.")??0}). Trace: "+string.Join("; ",traces.Select(t=>$"{t.Stage}: {t.Source} {t.Error}")));
        VerifyRoundedNotificationPlate(panel,probe);
        if(!tall){var caption=shown.Task.GetAwaiter().GetResult();var visual=GameTranslator.App.Controls.CaptionVisual.Panel(caption.Panel!,ReadingArea.Notification() with{Output=caption.Output,Appearance=caption.Appearance});visual.Measure(new Size(600,300));visual.Arrange(new Rect(0,0,600,300));visual.UpdateLayout();var result=new RenderTargetBitmap(600,300,96,96,PixelFormats.Pbgra32);result.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(result));using var file=File.Create(Path.Combine(folder,"notification-079.png"));encoder.Save(file);}

        File.AppendAllText(Path.Combine(folder,"ocr-probe.txt"),tall?"\nTall selected-box notification passed real Windows OCR and live message session.":"\nEdge-clipped notification passed real Windows OCR and live message session.");
    }
    private static void VerifyMapPhoneTransition(WindowsOcrReader reader,string folder,bool navigationVisible=true)
    {
        var source=new CropRegion(.36,.94,.42,.69);
        Frame Draw(bool phone){
            int x=(int)(source.Left*1280),y=(int)(source.Top*720),w=(int)((source.Right-source.Left)*1280),h=(int)((source.Bottom-source.Top)*720);
            var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(20,45,40)),null,new Rect(0,0,1280,720));
                void Text(string text,double px,double py,double size)=>dc.DrawText(new FormattedText(text,System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,Brushes.White,1),new Point(px,py));
                if(!phone&&navigationVisible)Text("MAP     BRIEF     PROGRESS",300,70,28);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(42,48,55)),null,new Rect(x,y,w,h));
                Text(phone?"Randy":"Venture Apartments",x+14,y+12,21);
                if(phone){Text("We should leave at dawn.",x+14,y+85,18);Text("I will come meet you.",x+14,y+185,18);Text("Do not bring three cars.",x+14,y+285,18);}
                else {Text("A building with parking",x+14,y+85,20);Text("near the main road.",x+14,y+120,20);}
            }
            var bitmap=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);var pixels=new byte[1280*720*4];bitmap.CopyPixels(pixels,1280*4,0);return new(pixels,1280,720,1280*4);
        }
        long at=0;bool phoneStage=false;var map=ReadingArea.MapCard() with{Source=source,IntervalMs=16};var phoneArea=ReadingArea.Phone() with{Source=source,AutoDetect=false,IntervalMs=16};
        var mapShown=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var phoneShown=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);int wrongMap=0;
        using var session=new ReadingAreaSession([map,phoneArea],()=>reader,new EvidenceTranslator(),()=>at,game:"GTA6");
        session.Caption+=c=>{if(c.Clear)return;if(c.Id==map.Id){if(phoneStage)Interlocked.Increment(ref wrongMap);mapShown.TrySetResult();}if(c.Id==phoneArea.Id)phoneShown.TrySetResult();};
        var mapFrame=Draw(false);foreach(var time in new[]{0,150,300}){at=time;session.ProcessAsync(mapFrame).GetAwaiter().GetResult();}mapShown.Task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        phoneStage=true;var phoneFrame=Draw(true);foreach(var time in new[]{450,600,750}){at=time;session.ProcessAsync(phoneFrame).GetAwaiter().GetResult();}phoneShown.Task.WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        if(wrongMap!=0)throw new InvalidOperationException("A map caption leaked into the phone scene.");
        File.AppendAllText(Path.Combine(folder,"ocr-probe.txt"),navigationVisible?"\nMap to phone transition passed real Windows OCR without a map caption leaking into the phone scene.":"\nMap with unreadable navigation passed real Windows OCR and phone transition.");
    }
    private static void VerifyStyledMap(WindowsOcrReader reader,string folder)
    {
        var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(22,28,40)),null,new Rect(0,0,800,230));
            var title=new FormattedText("PAY 'N' SPRAY",System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),28,Brushes.White,1);title.SetFontWeight(FontWeights.Bold);dc.DrawText(title,new Point(24,16));
            var body=new FormattedText("Garage offering repairs to lower recognition",System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),32,Brushes.White,1);body.SetFontWeight(FontWeights.Bold,body.Text.IndexOf("recognition",StringComparison.Ordinal),"recognition".Length);dc.DrawText(body,new Point(24,80));dc.DrawEllipse(Brushes.Crimson,null,new Point(350,158),14,14);
            dc.DrawText(new FormattedText("They also buy vehicles",System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),28,Brushes.White,1),new Point(24,140));
        }
        var bitmap=new RenderTargetBitmap(800,230,96,96,PixelFormats.Pbgra32);bitmap.Render(drawing);var pixels=new byte[800*230*4];bitmap.CopyPixels(pixels,800*4,0);var frame=new Frame(pixels,800,230,800*4);var reading=reader.ReadSpatial(frame);
        if(!reading.Lines.Any(l=>l.Words?.Any(w=>w.Text.Contains("recognition",StringComparison.OrdinalIgnoreCase))==true))throw new InvalidOperationException("Styled map OCR missed its emphasized word: "+reading.Text);
        var panel=SourceCardLayout.BuildMap(frame,reading);
        if(!panel.Cells.SelectMany(c=>c.Runs??[]).Any(r=>r.Bold&&r.Text.Contains("recognition",StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Measured map emphasis was lost.");
        panel=panel with{Cells=panel.Cells.Select(c=>{var translated=StyledAreaText.Encode((c.Heading?new[]{new StyledRun("ورشة باي إن سبراي",true)}:StyledAreaText.Plain(c.Source).Contains("Garage",StringComparison.OrdinalIgnoreCase)?new[]{new StyledRun("مرأب يقدم خدمات الإصلاح وإعادة الطلاء لتقليل "),new StyledRun("التعرف على المركبة",true)}:new[]{new StyledRun("كما يشتري المركبات المتعقبة ويسجلها")}).Concat((c.Runs??[]).Where(r=>r.SourceIcon is not null)));if(!ArabicOutputQuality.Accepts(c.Source,translated))throw new InvalidOperationException("Styled map output rejected valid Arabic/icons.");return SourceCardLayout.Translated(c,translated);}).ToArray()};
        panel=SourceCardLayout.ArrangeMap(frame,reading,panel);var area=ReadingArea.MapCard() with{Appearance=new(Font:"tajawal",Backdrop:"source",Align:"right",Vertical:"top")};var visual=Controls.CaptionVisual.Panel(panel,area);visual.Measure(new Size(800,400));visual.Arrange(new Rect(0,0,800,400));visual.UpdateLayout();var result=new RenderTargetBitmap(800,400,96,96,PixelFormats.Pbgra32);result.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(result));using(var file=File.Create(Path.Combine(folder,"styled-map-079.png")))encoder.Save(file);
        File.AppendAllText(Path.Combine(folder,"ocr-probe.txt"),"\nStyled map passed real OCR word geometry, measured bold, restricted Arabic XML and native rich layout.");
    }
    private static void VerifyMapFieldsAndBike(WindowsOcrReader reader,string folder)
    {
        var drawing=new DrawingVisual();using(var dc=drawing.RenderOpen()){
            dc.DrawRectangle(Brushes.Teal,null,new Rect(0,0,960,470));for(int x=0;x<960;x+=90)dc.DrawLine(new Pen(Brushes.LightSkyBlue,18),new Point(x,0),new Point(x+60,470));dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(220,22,28,40)),null,new Rect(8,8,944,454));
            void Text(string text,double x,double y,Brush brush,double size=26,bool bold=false){var f=new FormattedText(text,System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,1){MaxTextWidth=860};if(bold)f.SetFontWeight(FontWeights.Bold);dc.DrawText(f,new Point(x,y));}
            Text("CASH FLOW",24,20,Brushes.White,30,true);Text("Loan store with marked bills on site. A viable robbery target now that you have a dye pack jammer.",24,80,Brushes.White);
            Text("FEATURES",24,215,Brushes.White,25,true);dc.DrawEllipse(Brushes.Crimson,null,new Point(850,231),13,13);
            Text("SECURITY",24,270,Brushes.White,25,true);Text("HIGH",800,270,Brushes.OrangeRed,25,true);Text("TAKE VALUE",24,325,Brushes.White,25,true);Text("$14,600 - $32,100",620,325,Brushes.LightGreen,25,true);Text("KEY VALUABLES",24,380,Brushes.White,25,true);Text("??",840,380,Brushes.White,25,true);
        }
        var bmp=new RenderTargetBitmap(960,470,96,96,PixelFormats.Pbgra32);bmp.Render(drawing);var pixels=new byte[960*470*4];bmp.CopyPixels(pixels,960*4,0);var frame=new Frame(pixels,960,470,960*4);var reading=AuxiliaryReadingEvidence.Select(reader.ReadMap(frame),ReadingAreaKind.MapCard);var raw=SourceCardLayout.BuildMap(frame,reading);
        var translated=raw with{Cells=raw.Cells.Select(c=>{var plain=StyledAreaText.Plain(c.Source);var text=MapFieldText.Ready(c.Source)??StyledAreaText.Encode(new[]{new StyledRun(c.Heading?"كاش فلو":plain.Contains("Loan",StringComparison.OrdinalIgnoreCase)?"محل رهونات يحتفظ بأوراق نقدية معلّمة.":"هدف مناسب للسرقة بعد حصولك على جهاز تشويش عبوات الصبغة.")}.Concat((c.Runs??[]).Where(r=>r.SourceIcon is not null)));return SourceCardLayout.Translated(c,text);}).ToArray()};
        var map=SourceCardLayout.ArrangeMap(frame,reading,translated);if(!map.Cells.Any(c=>c.Text.Contains("14,600"))||!map.Cells.Any(c=>c.Text=="مرتفعة"))throw new InvalidOperationException("Map OCR lost its money or security value: "+reading.Text);
        void Save(FrameworkElement element,string name,int width,int height){element.Measure(new Size(width,height));element.Arrange(new Rect(0,0,width,height));element.UpdateLayout();var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);image.Render(element);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var file=File.Create(Path.Combine(folder,name));encoder.Save(file);}
        var area=ReadingArea.MapCard() with{Appearance=new(Font:"tajawal",Backdrop:"source",Align:"right",Vertical:"top")};Save(Controls.CaptionVisual.Panel(map,area),"map-fields-080.png",960,540);Save(Controls.CaptionVisual.Text(string.Join("\n",translated.Cells.Select(c=>c.Text)),new(Font:"tajawal",Backdrop:"game",Align:"right",Vertical:"top"),26,85),"map-classic-080.png",960,540);
        var bikeDrawing=new DrawingVisual();using(var dc=bikeDrawing.RenderOpen()){
            dc.DrawRectangle(Brushes.DarkSlateGray,null,new Rect(0,0,1280,720));dc.DrawRoundedRectangle(Brushes.White,null,new Rect(100,190,330,490),18,18);void Text(string text,double x,double y,double size)=>dc.DrawText(new FormattedText(text,System.Globalization.CultureInfo.GetCultureInfo("en-US"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,Brushes.Black,1),new Point(x,y));Text("Jason",180,210,26);Text("Come and meet me.",120,300,22);Text("Almost there!",150,430,23);Text("Wait for my call.",120,550,22);
        }
        var bikeBmp=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);bikeBmp.Render(bikeDrawing);var data=new byte[1280*720*4];bikeBmp.CopyPixels(data,1280*4,0);long at=0;var bike=ReadingArea.BikePhone() with{Enabled=true,IntervalMs=16};var captions=new System.Collections.Concurrent.ConcurrentQueue<AreaCaption>();using var session=new ReadingAreaSession([bike],()=>reader,new EvidenceTranslator(),()=>at,game:"GTA6");session.SetTiming(new(SettleMs:0));session.Caption+=captions.Enqueue;
        var bikeFrame=new Frame(data,1280,720,1280*4);session.ProcessAsync(bikeFrame).GetAwaiter().GetResult();for(int n=0;n<100&&!captions.Any(c=>!c.Clear);n++)Task.Delay(10).GetAwaiter().GetResult();var shown=captions.LastOrDefault(c=>!c.Clear)??throw new InvalidOperationException("Genuine left-hand bike phone was not shown through real OCR.");var revision=shown.Revision;session.UpdateAreas([]);session.UpdateAreas([bike]);at=500;session.ProcessAsync(bikeFrame).GetAwaiter().GetResult();for(int n=0;n<100&&!captions.Any(c=>!c.Clear&&c.Revision>revision);n++)Task.Delay(10).GetAwaiter().GetResult();if(!captions.Any(c=>!c.Clear&&c.Revision>revision))throw new InvalidOperationException("Bike card did not reopen.");Save(Controls.CaptionVisual.Panel(shown.Panel!,bike),"bike-phone-080.png",440,740);
        File.AppendAllText(Path.Combine(folder,"ocr-probe.txt"),"\nMap currency/security fields and left-hand bike phone/re-enable passed actual Windows OCR.");
    }
    private static byte[] ReplayTestPcm(){const int frames=24000;var expected=new byte[frames*4];for(int n=0;n<frames;n++)for(int c=0;c<2;c++)System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(expected.AsSpan(n*4+c*2),(short)(8000*Math.Sin(2*Math.PI*(c==0?400:800)*n/48000)));var blocks=new List<ReplayAudioBlock>();for(int n=0;n<frames;n+=128)blocks.Add(new(1000,n,expected.Skip(n*4).Take(Math.Min(128,frames-n)*4).ToArray()));var assembled=ReplayTimeline.Audio(blocks,1000,TimeSpan.FromMilliseconds(500),48000,2);if(!assembled.SequenceEqual(expected))throw new InvalidOperationException("Audio packets lost sample precision.");return assembled;}
    private static async Task VerifyReplayAudio(Windows.Storage.StorageFile input,string folder,bool uhd,CancellationToken token){var path=Path.GetFullPath(Path.Combine(folder,uhd?"decoded-4k.wav":"decoded-1080.wav"));using(File.Create(path)){}var output=await Windows.Storage.StorageFile.GetFileFromPathAsync(path);var profile=Windows.Media.MediaProperties.MediaEncodingProfile.CreateWav(Windows.Media.MediaProperties.AudioEncodingQuality.High);profile.Audio=Windows.Media.MediaProperties.AudioEncodingProperties.CreatePcm(48000,2,16);var transcoder=new Windows.Media.Transcoding.MediaTranscoder();var operation=await transcoder.PrepareFileTranscodeAsync(input,output,profile);if(!operation.CanTranscode)throw new InvalidOperationException("Unable to decode replay AAC for review: "+operation.FailureReason);await operation.TranscodeAsync().AsTask(token);var wav=File.ReadAllBytes(path);int start=-1,length=0;for(int n=12;n+8<=wav.Length;){int size=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(n+4));if(System.Text.Encoding.ASCII.GetString(wav,n,4)=="data"){start=n+8;length=Math.Min(size,wav.Length-start);break;}if(size<0)break;n+=8+size+(size&1);}if(start<0||length<48000)throw new InvalidOperationException("Decoded recording audio is empty or too short.");int frames=length/4;for(int c=0;c<2;c++)for(int at=1920;at+960<frames-1920;at+=960){double energy=0;for(int n=0;n<960;n++){double sample=System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(start+(at+n)*4+c*2))/32768d;energy+=sample*sample;}double rms=Math.Sqrt(energy/960);if(rms<.08||rms>.4)throw new InvalidOperationException("Decoded recording audio contains a silent/distorted window: "+rms);}File.Delete(path);}
    private static void VerifyReplay(string folder)
    {
        var first=Path.GetFullPath(Path.Combine(folder,"replay-first.jpg"));var last=Path.GetFullPath(Path.Combine(folder,"replay-last.jpg"));
        foreach(var path in new[]{first,last}){var pixels=new byte[320*240*4];for(int i=0;i<pixels.Length;i+=4){int y=i/(320*4);pixels[i]=(byte)(y<120?210:20);pixels[i+1]=(byte)(path==first?40:65);pixels[i+2]=(byte)(y<120?20:210);pixels[i+3]=255;}var encoder=new JpegBitmapEncoder{QualityLevel=80};encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(320,240,96,96,PixelFormats.Bgr32,null,pixels,320*4)));using var file=File.Create(path);encoder.Save(file);}
        Task.Run(async()=>{foreach(bool uhd in new[]{false,true}){string output=Path.GetFullPath(Path.Combine(folder,uhd?"replay-4k.mp4":"replay-1080.mp4"));using(File.Create(output)){}using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(90));await ReplayRecorder.EncodeAsync([new(first,TimeSpan.Zero,TimeSpan.FromMilliseconds(250)),new(last,TimeSpan.FromMilliseconds(250),TimeSpan.FromMilliseconds(250))],ReplayTestPcm(),48000,2,output,uhd,budget.Token);var file=await Windows.Storage.StorageFile.GetFileFromPathAsync(output);var info=await file.Properties.GetVideoPropertiesAsync();if(info.Width!=(uhd?3840u:1920u)||info.Height!=(uhd?2160u:1080u)||info.Duration.TotalSeconds<.3)throw new InvalidOperationException("Replay output has incorrect dimensions/duration.");var clip=await Windows.Media.Editing.MediaClip.CreateFromFileAsync(file);var composition=new Windows.Media.Editing.MediaComposition();composition.Clips.Add(clip);using var thumbnail=await composition.GetThumbnailAsync(TimeSpan.FromMilliseconds(100),320,180,Windows.Media.Editing.VideoFramePrecision.NearestFrame);var decoder=await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(thumbnail);var pixelData=await decoder.GetPixelDataAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,Windows.Graphics.Imaging.BitmapAlphaMode.Ignore,new Windows.Graphics.Imaging.BitmapTransform(),Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation,Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);var decoded=pixelData.DetachPixelData();int top=(20*320+160)*4,bottom=(160*320+160)*4;if(decoded[top]<decoded[top+2]+80||decoded[bottom+2]<decoded[bottom]+80)throw new InvalidOperationException($"Replay orientation invalid: {decoder.PixelWidth}x{decoder.PixelHeight}; top B/R={decoded[top]}/{decoded[top+2]}, bottom B/R={decoded[bottom]}/{decoded[bottom+2]}.");if(decoded[(90*320+10)*4]+decoded[(90*320+10)*4+1]+decoded[(90*320+10)*4+2]>60)throw new InvalidOperationException("Replay aspect ratio was stretched instead of letterboxed.");await VerifyReplayAudio(file,folder,uhd,budget.Token);var header=System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(output));if(!header.Contains("avc1")||!header.Contains("mp4a"))throw new InvalidOperationException("Replay must contain H264 video and AAC audio.");}}).GetAwaiter().GetResult();
        File.Delete(first);File.Delete(last);File.AppendAllText(Path.Combine(folder,"ocr-probe.txt"),"\nReplay MP4 1080p and 4K, frame orientation, 4:3 letterboxing and AAC-to-PCM decoded stereo sound passed Windows Media Foundation. Physical sound-loopback device is not available on CI.");
    }
    public static void RunDexReview(Application app,string folder)
    {
        Directory.CreateDirectory(folder);app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        ThemeManager.Apply(app.Resources,true);
        var failures=new List<string>();
        try{
            foreach(var (name,index,width,height,initial) in new[]{
                ("01-quick",5,1366,750,false),("02-first-run",5,1366,750,true),
                ("03-cards",2,1366,750,false),("04-engines",1,1366,750,false),
                ("05-connection",3,1366,750,false),("06-settings",4,1366,750,false),
                ("07-cards-compact",2,1090,650,false),("08-quick-compact",5,1090,650,false),("09-caption-style",2,1366,750,false),("10-live",2,1366,750,false),("11-memory",4,1366,750,false),("12-log-settings",4,1366,750,false),("13-edit-card",2,1090,650,false),("14-connection-compact",3,1090,650,false),("17-update-compact",4,1090,650,false)}){
                XboxTestWindow? window=null;
                try{
                var controller=Demo(OnboardingStep.Done);
                var fixture=DexDefaults.Layout;
                var dialogue=fixture.Areas.Single(a=>a.Kind==ReadingAreaKind.Dialogue);
                controller.Settings=controller.Settings with{Region=dialogue.Source,Style=controller.Settings.Style with{Appearance=dialogue.Appearance,FontSize=dialogue.FontSize,Background=dialogue.Background}};
                controller.DialogueOutput=dialogue.Output;
                controller.ReadingAreas=fixture.Areas.Where(a=>a.Kind!=ReadingAreaKind.Dialogue).ToArray();
                var original=controller.CaptureReadingLayout();
                window=new XboxTestWindow(controller,preview:true,firstRun:initial){Width=width,Height=height,
                    Left=-10000,Top=-10000,ShowActivated=false,ShowInTaskbar=false};
                var grid=(System.Windows.Controls.Grid)window.Content;
                var tabs=LogicalElements(grid).OfType<System.Windows.Controls.TabControl>().Single(x=>Equals(x.Tag,"dex-setup-pages"));
                tabs.SelectedIndex=index;
                window.Show();window.UpdateLayout();
                if(!window.Title.StartsWith("Dex Translator",StringComparison.Ordinal)||
                    XboxPlayerWindow.PlayerTitle!="Xbox — ArabicGames")
                    throw new InvalidOperationException("Display branding changed or the saved Xbox capture-window identity was renamed.");
                if(name=="13-edit-card"){
                    var cards=(System.Windows.Controls.ComboBox)LogicalElements(grid).Single(x=>Equals(x.Tag,"reading-card-picker"));
                    var firstOptional=Array.FindIndex(original.Areas,a=>a.Kind==ReadingAreaKind.Menu);
                    if(firstOptional<1)throw new InvalidOperationException("Review fixture must contain a menu reading card.");
                    cards.SelectedIndex=firstOptional;
                    window.UpdateLayout();
                }
                if(!original.Areas.SequenceEqual(controller.CaptureReadingLayout().Areas))throw new InvalidOperationException($"Review case {name}: startup changed the saved card fixture.");
                if(!LogicalElements(grid).Any(x=>Equals(x.Tag,"connection-status")&&x.IsVisible))throw new InvalidOperationException("Status bar missing.");
                FrameworkElement Tagged(string tag)=>LogicalElements(grid).Single(x=>Equals(x.Tag,tag));
                Rect Bounds(FrameworkElement x)=>x.TransformToAncestor(grid).TransformBounds(new Rect(x.RenderSize));
                void AssertSeparate(string first,string other){
                    var a=Tagged(first);var b=Tagged(other);
                    if(!a.IsVisible||!b.IsVisible||Bounds(a).Width<20||Bounds(b).Width<20)throw new InvalidOperationException($"Review case {name}: {first} or {other} was not laid out.");
                    var intersect=Rect.Intersect(Bounds(a),Bounds(b));
                    if(!intersect.IsEmpty&&intersect.Width>2&&intersect.Height>2)throw new InvalidOperationException($"Review case {name}: {first} overlaps {other} ({intersect.Width:0}px × {intersect.Height:0}px).");
                }
                if(width==1090){
                    var nav=Bounds(Tagged("dex-navigation-frame"));
                    var settings=Tagged("dex-settings-shortcut");
                    var button=Bounds(settings);
                    if(!settings.IsVisible||button.Height<30||button.Top<nav.Top||button.Bottom>nav.Bottom-1)
                        throw new InvalidOperationException($"Review case {name}: settings was clipped in the navigation rail.");
                }
                if(name is "02-first-run" or "08-quick-compact" or "06-settings" or "17-update-compact"){
                    var rail=Tagged("dex-navigation-frame");
                    var rows=LogicalElements(rail).OfType<System.Windows.Controls.Button>().Where(b=>b.Uid=="dex-rail-row").ToArray();
                    if(rows.Length!=8)throw new InvalidOperationException($"Review case {name}: all page and utility rail rows should share one style.");
                    var selected=rows.Where(b=>b.Background is SolidColorBrush brush&&brush.Color==Color.FromRgb(24,61,49)).ToArray();
                    string expected=index==4?"dex-settings-shortcut":"dex-nav-quick";
                    if(selected.Length!=1||!Equals(selected[0].Tag,expected))
                        throw new InvalidOperationException($"Review case {name}: only the selected page should use the mint navigation treatment.");
                    foreach(var row in rows){
                        if(!row.IsVisible||!row.Focusable||row.Height!=36||row.Padding!=rows[0].Padding||row.Margin!=rows[0].Margin||
                           row.BorderThickness!=rows[0].BorderThickness||Math.Abs(Bounds(row).Height-36)>2||
                           string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(row)))
                            throw new InvalidOperationException($"Review case {name}: navigation row {row.Tag} is inconsistent or inaccessible.");
                        if(row.Content is not System.Windows.Controls.Grid iconGrid||iconGrid.Width!=116||iconGrid.ColumnDefinitions.Count!=2||
                           iconGrid.Children.OfType<System.Windows.Shapes.Path>().SingleOrDefault() is not { Width:15, Height:15 })
                            throw new InvalidOperationException($"Review case {name}: navigation icon alignment differs in {row.Tag}.");
                        if(!ReferenceEquals(row,selected[0])&&
                           (row.Background is not SolidColorBrush neutral||neutral.Color!=Color.FromRgb(23,38,53)||
                            row.BorderBrush is not SolidColorBrush border||border.Color!=Color.FromRgb(40,57,73)))
                            throw new InvalidOperationException($"Review case {name}: utility or inactive page {row.Tag} is styled differently.");
                    }
                }
                var workspaceStatus=Bounds(Tagged("connection-status"));
                if(workspaceStatus.Bottom>Bounds(tabs).Top+1)
                    throw new InvalidOperationException($"Review case {name}: connection status is not above the workspace.");
                if(index==5){
                    var stageCards=LogicalElements(grid).OfType<System.Windows.Controls.Border>().Where(e=>Equals(e.Tag,"quick-stage-card")).ToArray();
                    if(stageCards.Length!=3||stageCards.Any(card=>card.Padding!=stageCards[0].Padding||card.Margin!=stageCards[0].Margin||
                        Math.Abs(Bounds(card).Width-Bounds(stageCards[0]).Width)>2))
                        throw new InvalidOperationException($"Review case {name}: the three setup card surfaces must share spacing and width.");
                    var setupActions=new[]{"quick-open-source","quick-engine-test","quick-engine-settings","quick-pair-screen","quick-test-screen"}
                        .Select(tag=>(System.Windows.Controls.Button)Tagged(tag)).ToArray();
                    foreach(var action in setupActions){
                        if(action.Uid=="dex-primary"||action.MinHeight!=34||action.MinWidth!=146||action.Margin!=setupActions[0].Margin||
                           action.Padding!=setupActions[0].Padding||action.Background is not SolidColorBrush fill||fill.Color!=Color.FromRgb(23,38,53))
                            throw new InvalidOperationException($"Review case {name}: secondary setup control {action.Tag} is inconsistent.");
                    }
                    if(Tagged("translation-start").Uid!="dex-primary"||((System.Windows.Controls.ComboBox)Tagged("quick-source-kind")).MinHeight!=34)
                        throw new InvalidOperationException($"Review case {name}: primary and secondary controls lost their hierarchy.");
                    var stageHeaders=LogicalElements(grid).Where(e=>Equals(e.Tag,"quick-stage-header")).ToArray();
                    if(stageHeaders.Length!=3||stageHeaders.Any(e=>!e.IsVisible||Bounds(e).Height>58))
                        throw new InvalidOperationException($"Review case {name}: the three quick setup stage headers should stay compact.");
                    var extraTools=Tagged("quick-extra-tools");
                    foreach(var tag in new[]{"quick-source-options","quick-fast-dialogue","quick-desktop-overlay","quick-other-tv"})
                        if(!LogicalElements(extraTools).Any(e=>Equals(e.Tag,tag)))
                            throw new InvalidOperationException($"Review case {name}: extra tool {tag} must remain available under display options.");
                    AssertSeparate("quick-action-column","quick-session-column");
                    var quickPreview=Tagged("quick-preview-well");
                    if(!quickPreview.IsVisible||Bounds(quickPreview).Width<120)
                        throw new InvalidOperationException($"Review case {name}: quick preview is hidden or clipped.");
                    var result=Tagged("engine-check-result");
                    if(!result.IsVisible||Bounds(result).Bottom>Bounds(tabs).Top+1)
                        throw new InvalidOperationException($"Review case {name}: engine test feedback must be in the fixed status header.");
                    foreach(var tag in new[]{"quick-open-source","translation-start","quick-live-game"}){
                        var button=Tagged(tag);var pos=Bounds(button);
                        if(!button.IsVisible||pos.Width<40||pos.Height<20||pos.Left<0||pos.Right>grid.ActualWidth||pos.Top<0||pos.Bottom>grid.ActualHeight)
                            throw new InvalidOperationException($"Review case {name}: essential button {tag} is clipped or hidden.");
                    }
                    var viewport=Bounds(Tagged("quick-rows"));
                    if(Bounds(Tagged("translation-start")).Bottom>viewport.Top+1)
                        throw new InvalidOperationException($"Review case {name}: Start must be above the options.");
                    foreach(var tag in new[]{"quick-pair-screen","quick-test-screen"}){
                        var button=Tagged(tag);var pos=Bounds(button);
                        if(!button.IsVisible||pos.Top<viewport.Top-1||pos.Bottom>viewport.Bottom+1||
                            pos.Left<viewport.Left-1||pos.Right>viewport.Right+1)
                            throw new InvalidOperationException($"Review case {name}: screen action {tag} is clipped by the scroll viewport.");
                    }
                }
                if(index==3){
                    var android=Tagged("connection-android-tv");
                    var lg=Tagged("connection-lg-tv");
                    var samsung=Tagged("connection-samsung-tv");
                    AssertSeparate("connection-android-tv","connection-lg-tv");
                    AssertSeparate("connection-lg-tv","connection-samsung-tv");
                    foreach(var choice in new[]{android,lg,samsung}){
                        if(choice is not System.Windows.Controls.Button button||!button.IsVisible||!button.Focusable||Bounds(button).Height<40)
                            throw new InvalidOperationException($"Review case {name}: platform pairing choice is clipped or not accessible.");
                    }
                    foreach(var (choice,length,title,shot) in new[]{
                        (lg,8,"LG webOS","15-lg-pair"),
                        (samsung,6,"Samsung Tizen","16-samsung-pair")}){
                        var before=controller.Settings;
                        ((System.Windows.Controls.Button)choice).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        var pairWindow=window.OwnedWindows.Cast<Window>().Single(w=>w.Title=="ربط "+title);
                        try {
                            pairWindow.UpdateLayout();
                            var code=LogicalElements(pairWindow).OfType<System.Windows.Controls.TextBox>().Single(x=>Equals(x.Tag,"experimental-tv-code"));
                            var action=LogicalElements(pairWindow).OfType<System.Windows.Controls.Button>().Single(x=>Equals(x.Tag,"experimental-tv-pair"));
                            if(code.MaxLength!=length||!code.IsVisible||!action.IsVisible||!action.Focusable)
                                throw new InvalidOperationException("Experimental "+title+" code dialog is incomplete.");
                            if(!Equals(before,controller.Settings))throw new InvalidOperationException("Opening the pairing dialog changed settings.");
                            if(name=="05-connection"){
                                var image=new RenderTargetBitmap((int)pairWindow.ActualWidth,(int)pairWindow.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(pairWindow);
                                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
                                using var output=File.Create(Path.Combine(folder,shot+".png"));encoder.Save(output);
                            }
                        }finally{pairWindow.Close();}
                    }
                    if(!original.Areas.SequenceEqual(controller.CaptureReadingLayout().Areas))
                        throw new InvalidOperationException("Connection platform controls changed reading geometry.");
                }
                if(index==2&&name!="10-live"){
                    AssertSeparate("reading-video-panel","reading-inspector");
                    var bounds=Bounds(Tagged("reading-video-panel"));
                    if(bounds.Height<185||bounds.Width<270)throw new InvalidOperationException($"Review case {name}: the reading preview is too small.");
                    var toolbar=Tagged("reading-preview-toolbar");
                    if(!toolbar.IsVisible||Bounds(toolbar).Bottom>bounds.Top+1)
                        throw new InvalidOperationException($"Review case {name}: preview controls must be above the video panel.");
                    if(name=="13-edit-card"){
                        var toggle=Tagged("area-enabled");
                        if(!toggle.IsVisible||Bounds(toggle).Bottom>Bounds(Tagged("reading-sections")).Top+1)
                            throw new InvalidOperationException("Card activation must be shown before editing tabs.");
                        var selection=Bounds(Tagged("reading-selection-card"));var state=Bounds(Tagged("reading-area-status"));
                        if(state.Top<selection.Top||state.Bottom>selection.Bottom||state.Height<14)
                            throw new InvalidOperationException("Reading status must fit inside its own card.");
                        AssertSeparate("reading-edit-source","reading-edit-output");
                        if(Bounds(Tagged("reading-edit-buttons")).Top<Bounds(Tagged("reading-sections")).Bottom)
                            throw new InvalidOperationException("Reading rectangle editing overlaps the section tabs.");
                    }
                    if(name=="07-cards-compact"){
                        var preview=(System.Windows.Controls.Viewbox)Tagged("reading-preview-image");
                        var image=Bounds((FrameworkElement)preview.Child);
                        if(image.Width<390||image.Height<220)throw new InvalidOperationException($"Review case {name}: compact preview is too small ({image.Width:0} × {image.Height:0}).");
                        var sections=(System.Windows.Controls.Primitives.UniformGrid)Tagged("reading-sections");
                        if(sections.Rows!=2)throw new InvalidOperationException($"Review case {name}: inspector must use two rows to avoid splitting Arabic headings.");
                        static IEnumerable<System.Windows.Controls.TextBlock> Labels(DependencyObject root){
                            if(root is System.Windows.Controls.TextBlock block&&block.IsVisible)yield return block;
                            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                                foreach(var label in Labels(VisualTreeHelper.GetChild(root,i)))yield return label;
                        }
                        var labels=Labels(sections).Select(x=>x.Text).ToArray();
                        if(!labels.SequenceEqual(new[]{"المكان","المظهر","التوقيت","إدارة"}))
                            throw new InvalidOperationException($"Review case {name}: inspector displayed the wrong tab names.");
                    }
                }
                if(name is "09-caption-style" or "10-live"){
                    var editor=(GameTranslator.App.Controls.ReadingAreaEditor)((System.Windows.Controls.TabItem)tabs.Items[2]).Content;
                    if(name=="10-live")editor.SetExpandedPreview(true);
                    else editor.SetAppearancePage(true);
                    window.UpdateLayout();
                }
                if(name=="01-quick"||name=="08-quick-compact"){
                    var settingsBefore=controller.Settings;
                    bool overlayBefore=controller.DesktopOverlayEnabled,desktopOnlyBefore=controller.DesktopOnly,runningBefore=controller.IsRunning;
                    var cardsBefore=controller.CaptureReadingLayout().Areas;
                    var editor=(GameTranslator.App.Controls.ReadingAreaEditor)((System.Windows.Controls.TabItem)tabs.Items[2]).Content;
                    void ClickStatus(string tag,int target){
                        var button=(System.Windows.Controls.Button)Tagged(tag);
                        if(!button.IsVisible||!button.Focusable||Bounds(button).Height<30)
                            throw new InvalidOperationException($"Status shortcut {tag} is not an accessible visible button.");
                        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        window.UpdateLayout();
                        if(tabs.SelectedIndex!=target)throw new InvalidOperationException($"Status shortcut {tag} did not open page {target}.");
                    }
                    ClickStatus("status-open-source",0);
                    if(name=="01-quick"){
                        // Exercise the real modal entry point, cancel without confirming
                        // any step, and confirm the active source remains untouched.
                        var priorSettings=controller.Settings;
                        bool priorPs=controller.PreferPlayStation,priorNative=controller.NativePlayStationEnabled;
                        var configure=LogicalElements(grid).OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Content,"PS5 — اقتران مباشر"));
                        bool closedModal=false;
                        var closeModal=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
                        closeModal.Tick+=(_,_)=>{
                            var wizard=Application.Current.Windows.OfType<NativePlayStationWindow>().FirstOrDefault(w=>w.IsVisible);
                            if(wizard is null)return;
                            closeModal.Stop();closedModal=true;wizard.Close();
                        };
                        try{
                            closeModal.Start();
                            configure.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        }finally{closeModal.Stop();}
                        if(!closedModal||!Equals(priorSettings,controller.Settings)||priorPs!=controller.PreferPlayStation||priorNative!=controller.NativePlayStationEnabled)
                            throw new InvalidOperationException("Cancelling direct PS5 configuration changed source selection or saved settings.");
                    }
                    ClickStatus("status-open-screen",3);
                    ClickStatus("status-open-engine",1);
                    ClickStatus("status-open-desktop",5);
                    var desktopOptions=(System.Windows.Controls.Expander)Tagged("quick-display-options");
                    if(!desktopOptions.IsExpanded||!Tagged("quick-desktop-overlay").IsVisible)
                        throw new InvalidOperationException("Computer shortcut did not reveal its overlay toggle.");
                    ClickStatus("status-open-reading",2);
                    editor.SetExpandedPreview(true);
                    ClickStatus("status-open-screen",3);
                    if(editor.IsExpandedPreview)throw new InvalidOperationException("Status shortcut left the workspace in expanded preview.");
                    if(!Equals(settingsBefore,controller.Settings)||overlayBefore!=controller.DesktopOverlayEnabled||
                        desktopOnlyBefore!=controller.DesktopOnly||runningBefore!=controller.IsRunning||
                        !cardsBefore.SequenceEqual(controller.CaptureReadingLayout().Areas))
                        throw new InvalidOperationException("Status navigation changed saved settings, translation, or reading geometry.");
                    desktopOptions.IsExpanded=desktopOnlyBefore;
                    tabs.SelectedIndex=5;
                    ((System.Windows.Controls.ScrollViewer)Tagged("quick-rows")).ScrollToTop();
                    window.UpdateLayout();
                }
                if(name=="01-quick"){
                    // Use a fake browser callback: opening help must not send or
                    // launch anything; explicit clicks select only the two public URLs.
                    var links=new List<string>();
                    var support=XboxTestWindow.BuildSupportPage(links.Add);
                    if(links.Count!=0)throw new InvalidOperationException("Support screen launched an external link without a click.");
                    foreach(var tag in new[]{"dex-support-x","dex-support-report"}){
                        var link=LogicalElements(support).OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,tag));
                        link.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    }
                    if(!links.SequenceEqual(new[]{"https://x.com/tq_110","https://github.com/Tariq-220/ArabicGamesTranslator/issues/new?template=dex-bug.yml"}))
                        throw new InvalidOperationException("Support buttons opened an unexpected destination.");
                    // Exercise the real guide entry point and support tab, without
                    // clicking the external links or launching a browser.
                    bool sawSupport=false;
                    Exception? guideFailure=null;
                    var closeGuide=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
                    var guideDeadline=System.Diagnostics.Stopwatch.StartNew();
                    closeGuide.Tick+=(_,_)=>{
                        var dialog=Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.IsVisible&&Equals(w.Tag,"dex-help-window"));
                        if(dialog is null){
                            if(guideDeadline.Elapsed<TimeSpan.FromSeconds(5))return;
                            closeGuide.Stop();
                            guideFailure=new TimeoutException("Help dialog did not become visible with its expected tag.");
                            // Close any unexpected owned fixture dialog so ShowDialog
                            // cannot keep the dispatcher waiting until CI's outer timeout.
                            foreach(var owned in window.OwnedWindows.OfType<Window>().Where(w=>w.IsVisible).ToArray())owned.Close();
                            return;
                        }
                        closeGuide.Stop();
                        try{
                            var helpTabs=LogicalElements(dialog).OfType<System.Windows.Controls.TabControl>().Single(t=>Equals(t.Tag,"dex-help-tabs"));
                            helpTabs.SelectedItem=helpTabs.Items.OfType<System.Windows.Controls.TabItem>().Single(t=>Equals(t.Tag,"dex-help-support-tab"));
                            dialog.UpdateLayout();
                            var privacy=LogicalElements(dialog).OfType<System.Windows.Controls.TextBlock>().Single(t=>Equals(t.Tag,"dex-support-public-privacy"));
                            if(!privacy.IsVisible||!privacy.Text.Contains("علنية",StringComparison.Ordinal)||!privacy.Text.Contains("تلقائيًا",StringComparison.Ordinal))
                                throw new InvalidOperationException("Public issue privacy warning is missing.");
                            foreach(var tag in new[]{"dex-support-x","dex-support-report"}){
                                var link=LogicalElements(dialog).OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,tag));
                                if(!link.IsVisible||!link.Focusable)throw new InvalidOperationException("Support link not accessible: "+tag);
                            }
                            sawSupport=true;
                        }catch(Exception error){guideFailure=error;}
                        finally{dialog.Close();}
                    };
                    try{
                        closeGuide.Start();
                        ((System.Windows.Controls.Button)Tagged("dex-guide-support")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    }finally{closeGuide.Stop();}
                    if(!sawSupport||guideFailure is not null)throw new InvalidOperationException("Help support tab did not open correctly.",guideFailure);
                }
                if(name is "02-first-run" or "08-quick-compact" or "06-settings" or "17-update-compact"){
                    var details=(System.Windows.Controls.Expander)Tagged("session-details");
                    var fullStatus=(System.Windows.Controls.TextBlock)Tagged("session-status-full");
                    var summary=(System.Windows.Controls.TextBlock)Tagged("session-status-summary");
                    var originalText=fullStatus.Text;
                    fullStatus.Text="متوقف";window.UpdateLayout();
                    if(details.IsExpanded||summary.Visibility!=Visibility.Collapsed)
                        throw new InvalidOperationException("Idle session text should not crowd the collapsed details bar.");
                    const string sampleWarning="أوقف الترجمة قبل تغيير المصدر.";
                    fullStatus.Text=sampleWarning;window.UpdateLayout();
                    if(!summary.IsVisible||summary.Text!=sampleWarning||!Equals(summary.ToolTip,sampleWarning))
                        throw new InvalidOperationException("Actionable session messages must remain visible and accessible.");
                    details.IsExpanded=true;window.UpdateLayout();
                    if(!fullStatus.IsVisible||fullStatus.Text!=sampleWarning)
                        throw new InvalidOperationException("Full session diagnostics must remain accessible on demand.");
                    details.IsExpanded=false;fullStatus.Text=originalText;window.UpdateLayout();
                }
                if(name is "06-settings" or "17-update-compact"){
                    AssertSeparate("update-installed-version","update-channel-status");
                    AssertSeparate("update-main-card","update-options-card");
                    AssertSeparate("update-options-card","update-recovery-card");
                    var version=(System.Windows.Controls.TextBlock)Tagged("update-installed-version");
                    if(!version.Text.Contains(ArabicRelease.Version,StringComparison.Ordinal))
                        throw new InvalidOperationException("Update page must show the installed version.");
                    var updatePage=Tagged("update-page");
                    DependencyObject? ancestor=updatePage;
                    while(ancestor is not null&&ancestor is not System.Windows.Controls.ScrollViewer)
                        ancestor=VisualTreeHelper.GetParent(ancestor);
                    if(ancestor is not System.Windows.Controls.ScrollViewer scroll)
                        throw new InvalidOperationException("Update actions must be accessible in a scrollable page.");
                    if(!((System.Windows.Controls.TextBlock)Tagged("restore-data-note")).Text.Contains("المفاتيح",StringComparison.Ordinal))
                        throw new InvalidOperationException("Restore must retain the user-data safety explanation.");
                    if(name=="06-settings"){
                        var viewport=Bounds(scroll);
                        foreach(var tag in new[]{"restore-data-note","restore-previous-action"}){
                            var pos=Bounds(Tagged(tag));
                            if(pos.Top<viewport.Top-2||pos.Bottom>viewport.Bottom+2)
                                throw new InvalidOperationException("Primary recovery information should fit without scrolling on the normal update page.");
                        }
                    }
                    void AssertReachable(string tag){
                        var action=Tagged(tag);
                        action.BringIntoView();window.UpdateLayout();
                        var viewport=Bounds(scroll);var pos=Bounds(action);
                        if(!action.IsVisible||!action.Focusable||pos.Width<30||pos.Height<25||pos.Top<viewport.Top-2||pos.Bottom>viewport.Bottom+2)
                            throw new InvalidOperationException($"Update action {tag} is clipped or not accessible.");
                    }
                    foreach(var tag in new[]{"update-primary-action","update-automatic-setting","update-preview-setting","restore-previous-action"})
                        AssertReachable(tag);
                    if(Version.Parse(ArabicRelease.Version)>new Version(0,5,32)){
                        var emergency=(System.Windows.Controls.Expander)Tagged("restore-emergency-options");
                        if(emergency.IsExpanded)throw new InvalidOperationException("Emergency downgrade should be separate from normal restore.");
                        emergency.IsExpanded=true;window.UpdateLayout();
                        AssertReachable("rollback-0532");
                        emergency.IsExpanded=false;
                    }
                    scroll.ScrollToTop();window.UpdateLayout();
                }
                if(name is "11-memory" or "12-log-settings"){
                    var button=(System.Windows.Controls.Button)Tagged(name=="11-memory"?"settings-section-2":"settings-section-1");
                    button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    window.UpdateLayout();
                }
                var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
                bitmap.Render(window);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
                if(name=="04-engines"){
                    var engine=(System.Windows.Controls.ComboBox)Tagged("engine-choice");
                    var recommended=engine.Items[1];
                    if(recommended?.ToString()?.Contains("موصى به")!=true||
                        ((System.Windows.Controls.Button)Tagged("engine-option-1")).Content.ToString()?.Contains("موصى به")!=true)
                        throw new InvalidOperationException("DeepL recommendation is missing.");
                }
                if(name=="02-first-run"&&((System.Windows.Controls.Button)Tagged("quick-engine-settings")).Content.ToString()?.Contains("DeepL موصى به")!=true)
                    throw new InvalidOperationException("First-run setup should recommend DeepL.");
                using(var file=File.Create(Path.Combine(folder,name+".png")))png.Save(file);
                if(name=="08-quick-compact"){
                    var before=controller.Settings;var engineBefore=controller.ArabicEngineChoice;bool runningBefore=controller.IsRunning;
                    window.Width=700;window.Height=600;window.UpdateLayout();
                    var shortcut=(System.Windows.Controls.Button)Tagged("dex-settings-shortcut");
                    var pin=Bounds(Tagged("dex-navigation-pinned"));var body=new Rect(grid.RenderSize);
                    var button=Bounds(shortcut);var navigation=Bounds(Tagged("dex-navigation-frame"));
                    if(!shortcut.IsVisible||!shortcut.IsEnabled||!shortcut.Focusable||!shortcut.IsTabStop||
                        shortcut.FlowDirection!=FlowDirection.RightToLeft||button.Width<100||button.Height<30||
                        button.Top<navigation.Top||button.Bottom>pin.Bottom||button.Right>body.Right+1||
                        button.Bottom>body.Bottom+1||Math.Abs(pin.Top-navigation.Top)>12||button.Top>pin.Top+4)
                        throw new InvalidOperationException("Minimum-size RTL settings shortcut must stay fully visible and focusable at top of rail.");
                    shortcut.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));window.UpdateLayout();
                    if(tabs.SelectedIndex!=4||controller.Settings!=before||controller.ArabicEngineChoice!=engineBefore||controller.IsRunning!=runningBefore)
                        throw new InvalidOperationException("Settings navigation must not change engine, source or translation state.");
                }
                }catch(Exception error){failures.Add($"{name}: {error}");}
                finally{window?.Close();}
            }
            if(failures.Count>0)File.WriteAllLines(Path.Combine(folder,"errors.txt"),failures);
            app.Shutdown(failures.Count==0?0:1);
        }catch(Exception error){File.WriteAllText(Path.Combine(folder,"errors.txt"),error.ToString());app.Shutdown(1);}
    }

    public static void RunArabic(Application app,string folder)
    {
        Directory.CreateDirectory(folder);app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        VerifyOpaqueOcr(folder);
        VerifyReplay(folder);
        ThemeManager.Apply(app.Resources,true);
        try {
            if(WindowsOcrReader.Create("en") is {} phoneReader){VerifyMapFieldsAndBike(phoneReader,folder);VerifyStyledMap(phoneReader,folder);VerifyPhoneEvidence(phoneReader,folder);VerifyClippedNotification(phoneReader,folder);VerifyMapPhoneTransition(phoneReader,folder);VerifyMapPhoneTransition(phoneReader,folder,false);VerifyClippedNotification(phoneReader,folder,true);}
            AssertInternalPlayerSelectable();
            AssertObjectiveFontStaysReadable();
            for(int variant=0;variant<10;variant++){
                int selected=variant%5;
                var controller=Demo(OnboardingStep.Done);
                controller.ReadingRecoveryApplied=true;controller.PrepareRebuildAreas();
                controller.Settings=controller.Settings with{Style=controller.Settings.Style with{FontSize=22,Background=40,BottomPercent=11}};
                var window=new XboxTestWindow(controller,preview:true){Width=variant<5?960:700,Height=variant<5?850:700,Left=-10000,Top=-10000,ShowActivated=false};
                var grid=(System.Windows.Controls.Grid)window.Content;
                var tabs=LogicalElements(grid).OfType<System.Windows.Controls.TabControl>().Single(x=>Equals(x.Tag,"dex-setup-pages"));tabs.SelectedIndex=selected;
                if(tabs.TabStripPlacement!=System.Windows.Controls.Dock.Right)throw new InvalidOperationException("Main setup navigation must stay on the right.");
                window.Show();window.UpdateLayout();
                var release=LogicalElements(grid).OfType<System.Windows.Controls.TextBlock>().SelectMany(t=>t.Inlines.OfType<System.Windows.Documents.Run>()).Single(r=>Equals(r.Tag,"release-version"));
                if(release.Text!=ArabicRelease.Version||release.FlowDirection!=FlowDirection.LeftToRight||!release.Language.IetfLanguageTag.Equals("en-US",StringComparison.OrdinalIgnoreCase)||release.Text.Any(c=>c is >= '\u0660' and <= '\u0669'))throw new InvalidOperationException($"Release version must use left-to-right ASCII digits: {release.Text}, {release.FlowDirection}, {release.Language.IetfLanguageTag}.");
                if(!new Typeface(release.FontFamily,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal).TryGetGlyphTypeface(out var versionFont)||release.Text.Any(c=>!versionFont.CharacterToGlyphMap.TryGetValue(c,out var glyph)||glyph==0))throw new InvalidOperationException("Release version contains a missing glyph.");
                if(controller.Settings.Style.FontSize!=22||controller.Settings.Style.Background!=40||controller.Settings.Style.BottomPercent!=11)throw new InvalidOperationException("Saved subtitle style was overwritten on startup.");
                if(selected is 0 or 1 or 3){
                    var advanced=LogicalElements(grid).OfType<System.Windows.Controls.Expander>().Where(x=>Equals(x.Tag,"advanced-options")).ToArray();
                    if(advanced.Length!=3||advanced.Any(x=>x.IsExpanded))throw new InvalidOperationException("Advanced setup options must start collapsed and remain reachable.");
                    var before=controller.CaptureReadingLayout();foreach(var option in advanced){option.IsExpanded=true;window.UpdateLayout();option.IsExpanded=false;}
                    if(!before.Areas.SequenceEqual(controller.CaptureReadingLayout().Areas))throw new InvalidOperationException("Opening advanced options changed the saved reading layout.");
                }
                if(selected==1){
                    var engines=LogicalElements(grid).OfType<System.Windows.Controls.ComboBox>().Single(x=>Equals(x.Tag,"engine-choice"));
                    var credentials=LogicalElements(grid).Single(x=>Equals(x.Tag,"engine-credentials"));
                    var launcher=LogicalElements(grid).Single(x=>Equals(x.Tag,"local-launcher"));
                    if(!tabs.SelectedContent.Equals(tabs.Items.Cast<System.Windows.Controls.TabItem>().Single(item=>LogicalElements((DependencyObject)item.Content).Contains(launcher)).Content))
                        throw new InvalidOperationException("The local launcher must live inside the engine tab.");
                    engines.SelectedIndex=2;window.UpdateLayout();
                    if(credentials.Visibility!=Visibility.Collapsed||launcher.Visibility!=Visibility.Visible)throw new InvalidOperationException("Local engine credential controls are incorrect.");
                    engines.SelectedIndex=14;window.UpdateLayout();
                    if(engines.Items.Count!=15||controller.ArabicEngineChoice!=14||credentials.Visibility!=Visibility.Collapsed||launcher is not System.Windows.Controls.Button opusLauncher||opusLauncher.Content?.ToString()?.Contains("OPUS-MT")!=true)throw new InvalidOperationException("Offline OPUS engine selection/setup is not wired.");
                    var offlineDialog=new GameTranslator.App.Views.OfflineArabicModelDialog(window);
                    var offlineControls=LogicalElements(offlineDialog).OfType<FrameworkElement>().Select(e=>e.Tag).ToArray();
                    if(!new[]{"offline-model-download","offline-model-verify","offline-model-cancel","offline-model-progress"}.All(t=>offlineControls.Contains(t)))throw new InvalidOperationException("Offline setup actions missing.");
                    offlineDialog.Close();
                    engines.SelectedIndex=10;window.UpdateLayout();
                    if(credentials.Visibility!=Visibility.Visible||launcher.Visibility!=Visibility.Visible)throw new InvalidOperationException("Cloud credentials or the local launch shortcut are hidden.");
                    if(!LogicalElements(grid).Any(x=>Equals(x.Tag,"azure-region")&&x.IsVisible))throw new InvalidOperationException("Azure region is not accessible.");
                }
                foreach(var element in LogicalElements(grid).Where(x=>x.IsVisible&&(Equals(x.Tag,"capture-window")||Equals(x.Tag,"engine-choice")||Equals(x.Tag,"engine-test")))){
                    var bounds=element.TransformToAncestor(grid).TransformBounds(new Rect(element.RenderSize));
                    if(bounds.Left < -1 || bounds.Right > grid.ActualWidth+1)throw new InvalidOperationException("Horizontal clipping: "+element.Tag);
                }
                if(selected==2){
                    void ClickCardButton(System.Windows.Controls.Button button){
                        if(!button.IsVisible||!button.IsEnabled)throw new InvalidOperationException($"Reading action {button.Tag ?? button.Content} is not reachable.");
                        button.BringIntoView();window.UpdateLayout();button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));window.UpdateLayout();
                    }
                    System.Windows.Controls.Button CardButton(string tag)=>LogicalElements(grid).OfType<System.Windows.Controls.Button>().Single(x=>Equals(x.Tag,tag));
                    void Section(string label){
                        var sections=(System.Windows.Controls.Primitives.UniformGrid)LogicalElements(grid).Single(x=>Equals(x.Tag,"reading-sections"));
                        ClickCardButton(sections.Children.OfType<System.Windows.Controls.Button>().Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label));
                    }
                    void ShowAddCards(){
                        Section("إدارة");
                        var presets=LogicalElements(grid).OfType<System.Windows.Controls.Expander>().Single(x=>Equals(x.Header,"إضافة بطاقة أو استيراد تخطيط"));
                        if(!presets.IsVisible)throw new InvalidOperationException("Add card panel hidden.");
                        presets.IsExpanded=true;window.UpdateLayout();
                    }
                    var readingPreview=LogicalElements(grid).OfType<System.Windows.Controls.DockPanel>().Single(x=>Equals(x.Tag,"reading-preview"));
                    var expand=CardButton("expand-reading-preview");var width=readingPreview.ActualWidth;
                    ClickCardButton(expand);var expandedWidth=readingPreview.ActualWidth;
                    if(expandedWidth<=width)throw new InvalidOperationException("The expanded preview must use the editor column.");
                    ClickCardButton(LogicalElements(grid).OfType<System.Windows.Controls.Button>().Single(x=>Equals(x.Content,"رجوع للتشغيل السريع")));
                    ClickCardButton(CardButton("dex-nav-reading"));
                    if(tabs.SelectedIndex!=2||readingPreview.ActualWidth>=expandedWidth)throw new InvalidOperationException("Return to reading editor must restore its normal preview.");
                    var scope=LogicalElements(grid).OfType<System.Windows.Controls.CheckBox>().Single(x=>Equals(x.Tag,"dialogue-only"));
                    var beforeScope=controller.CaptureReadingLayout();
                    scope.IsChecked=true;
                    if(!controller.DialogueCardsOnly||!beforeScope.Areas.SequenceEqual(controller.CaptureReadingLayout().Areas))
                        throw new InvalidOperationException("Dialogue-only mode changed the saved reading cards.");
                    scope.IsChecked=false;
                    ShowAddCards();var add=CardButton("add-car-phone");ClickCardButton(add);ClickCardButton(add);
                    if(controller.ReadingAreas.Count(a=>a.Kind==ReadingAreaKind.Phone&&a.Variant=="car")!=1)throw new InvalidOperationException("Car phone preset was duplicated or missing.");
                    var choice=LogicalElements(grid).OfType<System.Windows.Controls.ComboBox>().Single(x=>Equals(x.Tag,"reading-card-picker"));
                    string? CardTitle()=> (choice.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString();
                    if(CardTitle()?.Contains("جوال السيارة")!=true)throw new InvalidOperationException("Car phone selection switched to another card.");
                    var beforeBike=controller.ReadingAreas.ToArray();var bikeAdd=CardButton("add-bike-phone");ClickCardButton(bikeAdd);ClickCardButton(bikeAdd);
                    var bike=controller.ReadingAreas.Single(a=>a.Variant=="bike");if(bike.Enabled||!beforeBike.All(a=>controller.ReadingAreas.Contains(a)))throw new InvalidOperationException("Adding the disabled bike card changed an existing phone card.");
                    if(CardTitle()?.Contains("جوال الدباب")!=true)throw new InvalidOperationException("Bike phone selection switched to another card.");
                    var snapshot=controller.ReadingAreas.ToArray();var extra=CardButton("add-additional-area");ClickCardButton(extra);
                    var added=controller.ReadingAreas.Single(a=>!snapshot.Any(old=>old.Id==a.Id));if(added.Enabled||!added.Independent||added.Kind!=bike.Kind||added.FontSize!=bike.FontSize||!snapshot.All(a=>controller.ReadingAreas.Contains(a)))throw new InvalidOperationException("Independent reader changed the existing cards or did not copy their style.");
                    choice.SelectedIndex=controller.ReadingAreas.ToList().FindIndex(a=>a.Id==bike.Id)+1;
                    Section("المكان");
                    var otherCards=controller.ReadingAreas.Where(a=>a.Id!=bike.Id).ToArray();
                    ClickCardButton(CardButton("grow-area-output"));
                    var frame=new System.Windows.Threading.DispatcherFrame();
                    var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};
                    timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};timer.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);
                    var resized=controller.ReadingAreas.Single(a=>a.Id==bike.Id);var expected=bike.ResizeOutput(1.2).Validate();
                    if(resized.Output==bike.Output||resized.Output!=expected.Output||resized.Source!=bike.Source||resized.ManualOutput!=expected.ManualOutput||!otherCards.All(a=>controller.ReadingAreas.Contains(a)))
                        throw new InvalidOperationException("Resizing must update only the selected card saved output, not its reading rectangle or other cards.");
                    ShowAddCards();
                    var addMap=LogicalElements(grid).OfType<System.Windows.Controls.Button>().Single(x=>x.Content is string title&&title=="+ وصف مهمة الخريطة");ClickCardButton(addMap);
                    var before=controller.ReadingAreas.Single(a=>a.Kind==ReadingAreaKind.MapCard&&!a.Independent);
                    Section("المظهر");var mapChoice=LogicalElements(grid).OfType<System.Windows.Controls.ComboBox>().Single(x=>Equals(x.Tag,"map-style"));
                    if(!mapChoice.IsVisible)throw new InvalidOperationException("Map style selector must be visible in appearance.");
                    mapChoice.SelectedIndex=1;var changed=controller.ReadingAreas.Single(a=>a.Id==before.Id);
                    if(changed.MapStyle!="classic"||changed.Source!=before.Source||changed.Output!=before.Output)throw new InvalidOperationException("Map style switch moved its saved rectangles.");
                    mapChoice.SelectedIndex=2;changed=controller.ReadingAreas.Single(a=>a.Id==before.Id);
                    if(!changed.UsesMapOverlay||changed.PresentationOutput()!=before.Source||changed.Output!=before.Output)
                        throw new InvalidOperationException("The map overlay must use the source without replacing the saved output.");
                    var phoneOptions=LogicalElements(grid).Single(x=>Equals(x.Tag,"phone-style-options"));
                    if(phoneOptions.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Phone options must be hidden on the map card.");
                    mapChoice.SelectedIndex=0;
                    ShowAddCards();var controls=CardButton("add-controls");ClickCardButton(controls);ClickCardButton(controls);
                    if(controller.ReadingAreas.Count(a=>a.Kind==ReadingAreaKind.Controls)!=1||controller.ReadingAreas.Single(a=>a.Kind==ReadingAreaKind.Controls).Enabled)throw new InvalidOperationException("Controls trial card must be unique and initially disabled.");
                    Section("المكان");
                }
                if(selected==0){
                    var toggle=LogicalElements(grid).OfType<System.Windows.Controls.CheckBox>().Single(x=>Equals(x.Tag,"desktop-overlay"));
                    if(!toggle.IsVisible||toggle.IsChecked==true||DesktopSubtitleOverlay.IsOverlayEnabled)throw new InvalidOperationException("Desktop overlay must be visible as an option and disabled for TV reading.");
                    if(!LogicalElements(grid).OfType<System.Windows.Controls.Button>().Any(x=>x.Content is string text&&text.StartsWith("معاينة المصدر")&&x.IsVisible))throw new InvalidOperationException("Source preview action is missing.");
                }
                if(tabs.Items.Count!=6)throw new InvalidOperationException("Rebuild navigation pages are incomplete.");

                foreach(var tag in new[]{"connection-status"}){
                    var control=LogicalElements(grid).Single(x=>Equals(x.Tag,tag));var bounds=control.TransformToAncestor(grid).TransformBounds(new Rect(control.RenderSize));
                    if(!control.IsVisible||bounds.Top<0||bounds.Bottom>grid.ActualHeight)throw new InvalidOperationException("Fixed connection control is hidden: "+tag);
                }
                if(selected==4){
                    // Preferences now uses a separate scrollable pane per category. Validate the
                    // actually visible pane and its scrolling behavior, not the old setup-scroll tag.
                    var preferencePage=(DependencyObject)tabs.SelectedContent;
                    for(int section=0;section<3;section++){
                        var select=LogicalElements(preferencePage).OfType<System.Windows.Controls.Button>().Single(x=>Equals(x.Tag,"settings-section-"+section));
                        if(!select.IsVisible||!select.IsEnabled)throw new InvalidOperationException($"Settings category {section} is inaccessible at variant {variant}.");
                        select.BringIntoView();select.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));window.UpdateLayout();
                        var panes=LogicalElements(preferencePage).OfType<System.Windows.Controls.ScrollViewer>().Where(x=>x.IsVisible).ToArray();
                        if(panes.Length!=1||panes[0].ActualHeight<=0||panes[0].VerticalScrollBarVisibility is System.Windows.Controls.ScrollBarVisibility.Disabled or System.Windows.Controls.ScrollBarVisibility.Hidden)
                            throw new InvalidOperationException($"Settings category {section} has no usable scrolling pane at variant {variant}.");
                        var pane=panes[0];double max=pane.ScrollableHeight,prior=pane.VerticalOffset;
                        if(max>1){pane.ScrollToBottom();window.UpdateLayout();if(pane.VerticalOffset<max-2)throw new InvalidOperationException($"Settings category {section} cannot reach bottom at variant {variant}.");pane.ScrollToVerticalOffset(prior);window.UpdateLayout();}
                    }
                    LogicalElements(preferencePage).OfType<System.Windows.Controls.Button>().Single(x=>Equals(x.Tag,"settings-section-0")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));window.UpdateLayout();
                }else if(!LogicalElements(grid).OfType<System.Windows.Controls.ScrollViewer>().Any(x=>Equals(x.Tag,"setup-scroll")&&x.IsVisible&&x.VerticalScrollBarVisibility==System.Windows.Controls.ScrollBarVisibility.Visible))
                    throw new InvalidOperationException($"Setup scrollbar is hidden at selected page {selected}, variant {variant}.");
                var visual=(FrameworkElement)window;
                var bitmap=new RenderTargetBitmap((int)visual.ActualWidth,(int)visual.ActualHeight,96,96,PixelFormats.Pbgra32);
                bitmap.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var file=File.Create(Path.Combine(folder,$"arabic-{variant+1}.png")))encoder.Save(file);
                window.Close();
            }
            RenderPresentation(folder);
            app.Shutdown(0);
        }catch(Exception error){File.WriteAllText(Path.Combine(folder,"errors.txt"),error.ToString());app.Shutdown(1);}
    }

    private static void RenderPresentation(string folder)
    {
        using var _unused=new System.IO.MemoryStream();
        for(int variant=0;variant<7;variant++){
            var root=new System.Windows.Controls.Grid{Width=1280,Height=720,FlowDirection=FlowDirection.LeftToRight,Background=new LinearGradientBrush(Color.FromRgb(41,52,65),Color.FromRgb(85,94,78),45)};
            if(variant==0){
                var visual=GameTranslator.App.Controls.CaptionVisual.Text("جيسون: افتح الباب، لوسيا. سنعود إلى المنزل.",new(Backdrop:"game",Accent:false),30,78);visual.HorizontalAlignment=HorizontalAlignment.Center;visual.VerticalAlignment=VerticalAlignment.Bottom;visual.Margin=new Thickness(0,0,0,65);visual.MaxWidth=980;root.Children.Add(visual);
                visual.Measure(new Size(980,double.PositiveInfinity));if(visual.DesiredSize.Width>=980||visual.DesiredSize.Height-visual.Margin.Top-visual.Margin.Bottom>110)throw new InvalidOperationException("Dialogue background must hug its text.");
            }else if(variant is 1 or 3 or 5){
                var cells=new List<PanelCell>{new("Kenton","كينتون",new(.25,.02,.75,.08),"#F1F1F4","#20232A",.04,Heading:true),new("Map Pin Unavailable","علامة الخريطة غير متاحة",new(.07,.13,.93,.21),"#FAFAFA","#20232A",.028,Bubble:true),new("Dropped off scuba to your boat man. Happy hunting!","أوصلت معدات الغوص إلى قاربك. صيدًا موفقًا!",new(.06,.31,.9,.43),"#FAFAFA","#20232A",.03,Bubble:true),new("Still can't believe you found them doubloons.","ما زلت لا أصدق أنك وجدت تلك العملات الذهبية. نحتاجك عند السفن الغارقة.",new(.06,.47,.9,.65),"#FAFAFA","#20232A",.03,Bubble:true),new("Yeah, I'm on it man.","نعم، سأهتم بالأمر.",new(.28,.72,.96,.80),"#2867D8","#FFFFFF",.03,Bubble:true),new("Got a few things to take care of right now.","لدي بعض الأمور الآن، لكنني سأبدأ البحث لاحقًا.",new(.23,.84,.96,.97),"#2867D8","#FFFFFF",.03,Bubble:true)};
                var panel=SpatialText.ReflowPhone(new PanelLayout(420,740,"phone",null,cells));if(variant==5)panel=panel with{Cells=panel.Cells.Select((c,i)=>i==2?c with{Text=""}:c).ToArray()};var translated=GameTranslator.App.Controls.CaptionVisual.Panel(panel,ReadingArea.Phone() with{Appearance=new(Font:"tajawal",Align:"right",Vertical:"top",PhoneStyle:variant is 3 or 5?"floating":"panel")});translated.Width=360;translated.Height=650;translated.HorizontalAlignment=HorizontalAlignment.Left;translated.Margin=new Thickness(310,35,0,0);root.Children.Add(translated);
                var original=GameTranslator.App.Controls.CaptionVisual.Panel(panel with{Cells=cells.Select(c=>c with{Text=c.Source}).ToArray()},ReadingArea.Phone());original.Width=360;original.Height=650;original.HorizontalAlignment=HorizontalAlignment.Right;original.Margin=new Thickness(0,35,200,0);root.Children.Add(original);
            }else if(variant is 4 or 6){
                var notification=new PanelLayout(440,190,"notification",null,[new("Andy","آندي",new(.14,.04,.95,.23),"#F3F3F3","#20232A",.11,Heading:true),new("Hey it's Andy. Just ask for me when you get here and we'll grab the clothes from my car.","مرحبًا، أنا آندي. اسأل عني عندما تصل وسنأخذ الملابس من سيارتي.",new(.06,.28,.95,.94),"#F3F3F3","#20232A",.105,Bubble:true)]);
                if(variant==6)notification=notification with{Cells=notification.Cells.Select(c=>c.Heading?c with{Text=""}:c).ToArray()};var notice=GameTranslator.App.Controls.CaptionVisual.Panel(notification,ReadingArea.Notification());notice.Width=440;notice.Height=200;notice.HorizontalAlignment=HorizontalAlignment.Center;notice.VerticalAlignment=VerticalAlignment.Center;root.Children.Add(notice);
            }else{
                var card=GameTranslator.App.Controls.CaptionVisual.Text("اتبع لوسيا إلى السيارة",new(Font:"tajawal",Backdrop:"none",Accent:true),32,0);card.HorizontalAlignment=HorizontalAlignment.Center;card.VerticalAlignment=VerticalAlignment.Bottom;card.Margin=new Thickness(0,0,0,65);root.Children.Add(card);
            }
            root.Measure(new Size(1280,720));root.Arrange(new Rect(0,0,1280,720));root.UpdateLayout();var image=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);image.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using var file=File.Create(Path.Combine(folder,$"presentation-{variant+1}.png"));png.Save(file);
        }
    }

    private static void AssertObjectiveFontStaysReadable()
    {
        var area=ReadingArea.Instructions() with{FontSize=36,Output=new(.8,.835,.2,.8)};
        foreach(var text in new[]{"التقط الطرد","سلّم الطرد إلى كشك سيليريكا"}){
            var layout=MissionCaptionLayout.Arrange(area,text,text,1920,1080);var visual=GameTranslator.App.Controls.CaptionVisual.Panel(layout.Panel,area with{Output=layout.Output});
            visual.Measure(new Size(layout.Panel.Width,layout.Panel.Height));visual.Arrange(new Rect(0,0,layout.Panel.Width,layout.Panel.Height));visual.UpdateLayout();
            var label=(System.Windows.Controls.TextBlock)((System.Windows.Controls.Border)((System.Windows.Controls.Canvas)((System.Windows.Controls.Viewbox)visual).Child).Children[0]).Child;
            if(Math.Abs(label.FontSize-36)>.01)throw new InvalidOperationException("Objective text was shrunk to its OCR cell.");
        }
    }
    private static void AssertInternalPlayerSelectable()
    {
        var player=new Window{Title=XboxPlayerWindow.PlayerTitle,Width=640,Height=360,Left=-10000,Top=-10000,ShowActivated=false};
        player.Show();var handle=new System.Windows.Interop.WindowInteropHelper(player).Handle;
        try{
            if(WindowCaptureService.GetTopLevelWindowTitles().Contains(player.Title))throw new InvalidOperationException("Unregistered app window leaked into capture sources.");
            WindowCaptureService.RegisterInternalPlayer(handle);
            if(!WindowCaptureService.GetTopLevelWindowTitles().Contains(player.Title)||WindowCaptureService.FindWindowBySubstring(player.Title)!=handle)
                throw new InvalidOperationException("Internal Xbox player is not selectable as a capture source.");
        }finally{WindowCaptureService.UnregisterInternalPlayer(handle);player.Close();}
    }

    public static void Run(Application app, string folder)
    {
        Directory.CreateDirectory(folder);
        // Açılan ilk pencere kendiliğinden ana pencere sayılır; kapanınca uygulama da kapanmasın.
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var log = Path.Combine(folder, "errors.txt");
        // Bir ekranın hatası diğerlerini durdurmasın; hatalar dosyaya yazılır.
        app.DispatcherUnhandledException += (_, e) =>
        {
            File.AppendAllText(log, $"[dispatcher] {e.Exception}\n\n");
            e.Handled = true;
        };
        foreach (var dark in new[] { false, true })
        {
            ThemeManager.Apply(app.Resources, dark);
            var suffix = dark ? "koyu" : "acik";
            foreach (var step in Enum.GetValues<OnboardingStep>().Where(s => s != OnboardingStep.Done))
            {
                var controller = Demo(step);
                Save(() => new OnboardingView(controller), 640, 720, Path.Combine(folder, $"adim-{(int)step + 1}-{step}-{suffix}.png"));
            }
            Save(() => new MainView(Demo(OnboardingStep.Done)), 640, 720, Path.Combine(folder, $"ana-{suffix}.png"));
            // Uygulamanın gerçek penceresi: XAML'ı (simge dahil) açılıştaki gibi yüklenir.
            Save(() => Detach(new ShellWindow(Demo(OnboardingStep.Done))), 640, 720, Path.Combine(folder, $"pencere-{suffix}.png"));
            Save(() => Detach(new SettingsWindow(Demo(OnboardingStep.Done))), 600, 720, Path.Combine(folder, $"ayarlar-{suffix}.png"));
            Save(() => Detach(new AboutWindow()), 460, 640, Path.Combine(folder, $"hakkinda-{suffix}.png"));
        }
        app.Shutdown();
    }

    /// <summary>Pencerenin içeriğini başka bir pencerede çizebilmek için kendi penceresinden ayırır.</summary>
    private static FrameworkElement Detach(Window window)
    {
        var content = (FrameworkElement)window.Content;
        window.Content = null;
        return content;
    }

    private static AppController Demo(OnboardingStep step)
    {
        var controller = new AppController(new DemoServices(), new DemoStore(step == OnboardingStep.Done), new DemoSettings(), new DemoSleep(),
            Localizer.Current, action => action());
        if (step != OnboardingStep.Done) controller.Step = step;
        return controller;
    }

    private static void Save(Func<FrameworkElement> make, int width, int height, string path)
    {
        try
        {
            Render(make(), width, height, path);
        }
        catch (Exception error)
        {
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(path)!, "errors.txt"), $"[{Path.GetFileName(path)}] {error}\n\n");
        }
    }

    private static void Render(FrameworkElement view, int width, int height, string path)
    {
        // Görüntüye pencere zemini de girsin (içerik saydam zemin üzerinde çizilir).
        var root = new System.Windows.Controls.Border { Child = view };
        root.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "backgroundBrush");
        root.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "textPrimaryBrush");
        var window = new Window
        {
            Content = root, Width = width, Height = height, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            Left = -10000, Top = -10000, ShowActivated = false,
        };
        window.SetResourceReference(Window.BackgroundProperty, "backgroundBrush");
        window.Show();
        window.UpdateLayout();
        // Yükleme sırasında başlayan arama vb. işlerin ekrana yansıması için kısa bekleme.
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);

        var bitmap = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        // Render the RTL parent too: rendering Content alone omits its mirroring transform.
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
        window.Close();
    }

    // Screenshot fixtures only. RFC 5737 TEST-NET-1 addresses are reserved for
    // documentation, not real devices. These services return fabricated records
    // without authenticating, pairing, opening a stream or using device data.
    private const string DemoConsoleAddress="192.0.2.20";
    private const string DemoConsoleName="DEMO-PS5";
    private const string DemoTvAddress="192.0.2.30";
    private const string DemoTvName="[LG] DEMO webOS TV";
    private const string DemoAuthPlaceholder="DEMO-ONLY-NOT-A-CREDENTIAL";

    private sealed class DemoServices : IAppServices
    {
        public ITranslationModel Translation { get; } = new DemoTranslation();
        public Task<IReadOnlyList<ConsoleInfo>> DiscoverConsolesAsync() => Task.FromResult<IReadOnlyList<ConsoleInfo>>([new(DemoConsoleAddress, DemoConsoleName, true)]);
        // Zero-filled bytes represent an inert account-shaped fixture, not an actual account.
        public Task<byte[]> AccountIdFromRedirectAsync(Uri redirect) => Task.FromResult(new byte[8]);
        public Task<RegisteredConsole> RegisterAsync(string host, byte[] accountId, uint pin) => throw new NotSupportedException();
        public Task<IReadOnlyList<LgTv>> DiscoverTvsAsync() => Task.FromResult<IReadOnlyList<LgTv>>([new(DemoTvName, DemoTvAddress)]);
        public Task<TvPairing> PairTvAsync(LgTv tv, string? key, string server) => throw new NotSupportedException();
        public IStreamSession MakeStream(RegisteredConsole? console, byte[]? accountId, UserSettings? settings = null) => throw new NotSupportedException();
        public IKeeper MakeKeeper(LgTv tv, string? key, IReadOnlyDictionary<string, string> parameters, Func<bool> appConnected, Action<LgTv> onMoved) => throw new NotSupportedException();
        public string? BundledTvAppVersion => null;
        public Task<bool> IsDevModeOnAsync(string host) => Task.FromResult(false);
        public Task<string> FetchDevKeyAsync(string host, string passphrase) => throw new NotSupportedException();
        public Task<string?> InstalledTvAppVersionAsync(string host, string devKey) => throw new NotSupportedException();
        public Task InstallTvAppAsync(string host, string devKey) => throw new NotSupportedException();
        public Task<int?> RenewDevSessionAsync(string host, string devKey) => Task.FromResult<int?>(null);
        public BundledTvApp? BundledApp(TvBrand brand) => null;
        public Task<bool> IsSamsungDevModeOnAsync(string host) => Task.FromResult(false);
        public Task InstallSamsungAppAsync(string host, BundledTvApp app, Action<TvInstallEvent> onEvent) => throw new NotSupportedException();
        public Task<bool> IsAndroidDebugOnAsync(string host) => Task.FromResult(false);
        public Task<IReadOnlyList<string>> ScanAndroidTvsAsync() => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string> InstallAndroidAppAsync(string host, BundledTvApp app, Action<TvInstallEvent> onEvent) => throw new NotSupportedException();
        public ITextReader? MakeReader(string language) => null;
    }

    private sealed class DemoTranslation : ITranslationModel
    {
        public bool IsSupported(string source, string target) => source == "en";
        public bool IsInstalled(string source, string target) => true;
        public Task DownloadAsync(string source, string target, IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;
        public ITextTranslator Create(string source, string target) => throw new NotSupportedException();
    }

    private sealed class DemoStore : IAppStore
    {
        private readonly Dictionary<string,object?> values=new();
        public DemoStore(bool ready)
        {
            if(!ready)return;
            // Shape-only, all-zero byte arrays and a plainly inert placeholder
            // let the fixture display saved-device UI; no real credentials exist.
            values[StoreKeys.AccountId]=new byte[8];
            values[StoreKeys.Console]=new RegisteredConsole(DemoConsoleAddress,DemoConsoleName,new byte[16],new byte[16]);
            values[StoreKeys.Tv]=new LgTv(DemoTvName,DemoTvAddress);
            values[StoreKeys.TvKey]=DemoAuthPlaceholder;
        }
        public void Save<T>(string key,T value)=>values[key]=value;
        public T? Load<T>(string key)=>values.TryGetValue(key,out var value)?(T?)value:default;
        public void Remove(string key)=>values.Remove(key);
    }

    private sealed class DemoSettings : ISettingsStore
    {
        public UserSettings Load() => new();
        public void Save(UserSettings settings) { }
    }

    private sealed class DemoSleep : ISleepGuard
    {
        public void Begin() { }
        public void End() { }
    }
}
