// SPDX-License-Identifier: AGPL-3.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameTranslator.App.Controls;
using GameTranslator.Core;
using GameTranslator.Shell;
using GameTranslator.RemotePlay;
using Frame=GameTranslator.Core.Frame;
using TextBox=GameTranslator.Core.TextBox;
namespace GameTranslator.App.Views;

/// <summary>Native PS5 frames and the same caption visuals used in the region editor, without capturing our window.</summary>
public sealed class PlayStationPlayerWindow:Window
{
    private readonly AppController controller;
    private readonly Canvas canvas=new(){Width=1280,Height=720,Background=Brushes.Black,ClipToBounds=true};
    private readonly Image image=new(){Width=1280,Height=720,Stretch=Stretch.Fill};
    private readonly TextBlock status=new(){Text="بانتظار فيديو PS5؛ افتح اللعبة من الجهاز.",Foreground=Brushes.White,Margin=new Thickness(8),TextWrapping=TextWrapping.Wrap};
    private readonly Dictionary<string,(FrameworkElement Visual,long Until)> captions=new();
    // A player is not the OCR editor: present the newest decoded native frame at up
    // to 30 Hz, independently of the deliberately slower reading-area preview.
    // Keep only one pending frame and never block the stream thread.
    private readonly DispatcherTimer frames=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(1000d/30)};
    private readonly LivePlayerFrameBuffer pending=new();private WriteableBitmap? bitmap;private volatile bool closed;
    private bool captionsEnabled;
    private (string Text,TextBox? Box,SubtitleStyle Style,double? LineHeight)? lastDialogue;
    public bool CaptionsEnabled {
        get=>captionsEnabled;
        set{captionsEnabled=value;if(!value){ClearDialogue();ClearAreas();}}
    }
    private bool NativeSource=>controller.Settings.VideoSource==VideoSourceType.RemotePlay;
    public PlayStationPlayerWindow(AppController controller,Action settings)
    {
        this.controller=controller;Title="PS5 — Dex Translator";Width=1100;Height=700;MinWidth=640;MinHeight=420;Background=Brushes.Black;Foreground=Brushes.White;
        var root=new DockPanel();var controls=new WrapPanel{FlowDirection=FlowDirection.RightToLeft,Background=new SolidColorBrush(Color.FromRgb(15,23,36))};
        void Button(string text,Action action){var b=new Button{Content=text,Padding=new Thickness(10),Margin=new Thickness(4),MinHeight=42};b.Click+=(_,_)=>action();controls.Children.Add(b);}
        Button("إعدادات الترجمة · البث مستمر",settings);
        Button("بدء الترجمة",async()=>{try{await controller.StartAsync();}catch{status.Text="تعذر بدء الترجمة؛ راجع الاتصال والمحرك من الإعدادات.";}});
        Button("إيقاف الترجمة وإبقاء الفيديو",()=>{controller.Stop();controller.StartSourcePreview();});
        Button("ملء الشاشة / استعادة",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
        DockPanel.SetDock(controls,Dock.Top);root.Children.Add(controls);DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.LowQuality);canvas.Children.Add(image);root.Children.Add(new Viewbox{Stretch=Stretch.Uniform,Child=canvas});Content=root;
        captionsEnabled=controller.DesktopOverlayEnabled;
        controller.VideoFrameObserved+=OfferFrame;
        controller.LiveSubtitleShown+=Dialogue;controller.LiveSubtitleRenewed+=RenewDialogue;controller.LiveCoverShown+=Cover;controller.SubtitlesCleared+=ClearDialogue;controller.AreaCaptionShown+=Area;controller.AreasCleared+=ClearAreas;
        frames.Tick+=(_,_)=>Refresh();Loaded+=(_,_)=>frames.Start();Closed+=(_,_)=>{
            closed=true;frames.Stop();controller.VideoFrameObserved-=OfferFrame;pending.Close();
            controller.LiveSubtitleShown-=Dialogue;controller.LiveSubtitleRenewed-=RenewDialogue;controller.LiveCoverShown-=Cover;controller.SubtitlesCleared-=ClearDialogue;controller.AreaCaptionShown-=Area;controller.AreasCleared-=ClearAreas;
            if(NativeSource&&!controller.IsRunning&&!controller.IsStarting)controller.StopSourcePreview();
        };
    }
    private void OfferFrame(Frame frame)
    {
        if(!closed&&NativeSource)pending.Offer(frame);
    }
    private void Refresh()
    {
        if(closed)return;
        if(!NativeSource){pending.Clear();if(bitmap is not null){image.Source=null;bitmap=null;}ClearDialogue();ClearAreas();if(status.Text!="تم تغيير مصدر اللعبة.")status.Text="تم تغيير مصدر اللعبة.";return;}
        foreach(var key in captions.Where(x=>Environment.TickCount64>=x.Value.Until).Select(x=>x.Key).ToArray())Remove(key);
        if(!IsVisible||WindowState==WindowState.Minimized)return;
        if(controller.SessionState.Phase!=SessionPhase.Streaming){
            pending.Clear();if(bitmap is not null){bitmap=null;image.Source=null;ClearDialogue();ClearAreas();}
            var message=controller.SessionState.Phase==SessionPhase.Connecting?"جارٍ الاتصال بـ PS5…":controller.SessionState.Reason?.Kind switch {
                DisconnectKind.LoginPasscode=>"PS5 يطلب رمز دخول مستخدم الجهاز؛ أكمل دخوله على PS5 ثم أعد الاتصال.",
                DisconnectKind.Refused=>"رفض PS5 الاتصال؛ تحقق من الحساب والاقتران وتمكين اللعب عن بُعد.",
                DisconnectKind.InUse=>"جلسة Remote Play أخرى تعمل؛ أغلقها ثم أعد المحاولة.",
                DisconnectKind.ConsoleAsleep=>"PS5 في وضع الراحة أو لا يستجيب؛ شغّله وتحقق من إعدادات الشبكة.",
                DisconnectKind.Stopped=>"بانتظار فيديو PS5…",
                _=>"انقطع اتصال PS5؛ جارٍ محاولة إعادة الاتصال."
            };
            if(status.Text!=message)status.Text=message;
            return;
        }
        if(pending.Take() is not {} frame)return;
        try{
            if(bitmap is null||bitmap.PixelWidth!=frame.Width||bitmap.PixelHeight!=frame.Height){
                bitmap=new(frame.Width,frame.Height,96,96,PixelFormats.Bgr32,null);image.Source=bitmap;
            }
            // Drop stale frames instead of waiting for the compositor or queueing work.
            if(!bitmap.TryLock(new Duration(TimeSpan.Zero)))return;
            try{
                unsafe {
                    fixed(byte* src=frame.Pixels)
                        for(var y=0;y<frame.Height;y++)
                            Buffer.MemoryCopy(src+y*frame.Stride,(byte*)bitmap.BackBuffer+y*bitmap.BackBufferStride,bitmap.BackBufferStride,frame.Width*4);
                }
                bitmap.AddDirtyRect(new Int32Rect(0,0,frame.Width,frame.Height));
            }finally{bitmap.Unlock();}
            var message=controller.IsRunning?"PS5 متصل · الترجمة تعمل":"معاينة PS5 · اضغط بدء الترجمة عند الجاهزية";
            if(!string.Equals(status.Text,message,StringComparison.Ordinal))status.Text=message;
        }catch{status.Text="بانتظار إطار الفيديو التالي من PS5.";}
    }
    private void Remove(string id){if(captions.Remove(id,out var old))canvas.Children.Remove(old.Visual);}
    private void Put(string id,FrameworkElement visual,CropRegion box,int ms){Remove(id);visual.IsHitTestVisible=false;visual.Width=(box.Right-box.Left)*1280;visual.Height=(box.Bottom-box.Top)*720;Canvas.SetLeft(visual,box.Left*1280);Canvas.SetTop(visual,box.Top*720);canvas.Children.Add(visual);captions[id]=(visual,Environment.TickCount64+ms);}
    private void Area(AreaCaption c){if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(()=>Area(c));return;}if(c.Clear){Remove(c.Id);return;}if(closed||!CaptionsEnabled||!NativeSource)return;var area=new ReadingArea(c.Id,c.Id,ReadingAreaKind.Menu,new(),c.Output,FontSize:c.FontSize,Background:c.Background,Appearance:c.Appearance);Put(c.Id,c.Panel is {} panel?CaptionVisual.Panel(panel,area):CaptionVisual.Text(c.Text,c.Appearance,c.FontSize*1280d/1920,c.Background),c.Output,c.DurationMs);}
    private void Dialogue(string text,int ms,TextBox? source){if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(()=>Dialogue(text,ms,source));return;}if(closed||!CaptionsEnabled||!NativeSource)return;var style=controller.Settings.Style;var a=style.Appearance??new();lastDialogue=(text,source,style,controller.LastCaptionLineHeight);var box=a.Position=="custom"?controller.DialogueOutput:source is {} b?new CropRegion(b.Top,b.Bottom,b.Left,b.Right):controller.Settings.Region;
        var visual=CaptionVisual.Text(text,a,CaptionSizing.FontPixels(style.FontSize,1280,720,a.MatchSize,controller.LastCaptionLineHeight),style.Background,style.Bold);visual.MaxWidth=(box.Right-box.Left)*1280;visual.Measure(new Size(visual.MaxWidth,double.PositiveInfinity));double h=Math.Min(.8,visual.DesiredSize.Height/720),y=a.Position switch{"above"=>box.Top-h-.006,"below"=>box.Bottom+.006,"cover"=>box.Top+(box.Bottom-box.Top-h)/2,_=>a.Vertical=="top"?box.Top:a.Vertical=="center"?box.Top+(box.Bottom-box.Top-h)/2:box.Bottom-h};
        y=Math.Clamp(y,0,1-h);Put("dialogue",visual,new(y,y+h,box.Left,box.Right),ms);
    }
    private void RenewDialogue(string text,int ms,TextBox? source){
        if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(()=>RenewDialogue(text,ms,source));return;}
        if(closed||!CaptionsEnabled||!NativeSource)return;
        // Use the same placement path, including recovery after a missed or expired line.
        if(lastDialogue is {} previous&&previous==(text,source,controller.Settings.Style,controller.LastCaptionLineHeight)&&captions.TryGetValue("dialogue",out var existing)){
            captions["dialogue"]=(existing.Visual,Environment.TickCount64+ms);return;
        }
        Dialogue(text,ms,source);
    }
    private void Cover(TextBox box){
        if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(()=>Cover(box));return;}
        if(closed||!CaptionsEnabled||!NativeSource)return;
        lastDialogue=null;Put("dialogue",new Border{Background=Brushes.Black},new CropRegion(box.Top,box.Bottom,box.Left,box.Right),5000);
    }
    private void ClearDialogue(){if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(ClearDialogue);return;}lastDialogue=null;Remove("dialogue");}
    private void ClearAreas(){if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke(ClearAreas);return;}foreach(var key in captions.Keys.Where(x=>x!="dialogue").ToArray())Remove(key);}
}
