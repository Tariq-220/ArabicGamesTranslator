// SPDX-License-Identifier: AGPL-3.0-only
// Persistent player behavior adapted from VI Translator src-tauri/src/xbox.rs.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using GameTranslator.App.Services;
using GameTranslator.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
namespace GameTranslator.App.Views;

/// <summary>The app owns a dedicated Microsoft web player. Setup navigation never hides,
/// disposes or suspends this browser; capture may keep reading it while settings are in front.</summary>
public sealed class XboxPlayerWindow : Window
{
    public const string PlayerTitle="Xbox — ArabicGames";
    private readonly WebView2 browser=new();
    private readonly TextBlock message=new(){Text="جارٍ فتح Xbox الرسمي…",Margin=new Thickness(12)};
    private bool closing,recordingSound,previousMute=true;
    /// <summary>Temporarily make the embedded source audible for loopback recording.</summary>
    public bool RecordingSound {get=>recordingSound;set{if(value==recordingSound)return;recordingSound=value;if(closing)return;if(browser.CoreWebView2 is {} web){if(value){previousMute=web.IsMuted;web.IsMuted=false;}else web.IsMuted=previousMute;}}}

    public bool RecordingPaused{get;private set;}
    private IntPtr playerHandle;
    private readonly System.Windows.Threading.DispatcherTimer pictureTimer=new(System.Windows.Threading.DispatcherPriority.Background)
        {Interval=TimeSpan.FromMilliseconds(1000)};
    private bool measuringPicture,navigationPending;
    private ulong navigationId;
    private int authPopups;
    private long pictureEpoch;
    private void InvalidatePicture(){pictureEpoch++;WindowCaptureService.SetPlayerPicture(playerHandle,null);}
    public XboxPlayerWindow()
    {
        Title=PlayerTitle;Width=1100;Height=700;MinWidth=640;MinHeight=400;
        var root=new DockPanel();DockPanel.SetDock(message,Dock.Bottom);root.Children.Add(message);root.Children.Add(browser);Content=root;
        SourceInitialized+=(_,_)=>{playerHandle=new WindowInteropHelper(this).Handle;WindowCaptureService.RegisterInternalPlayer(playerHandle);};
        Loaded+=async(_,_)=>{try{await Open();}catch(Exception){message.Text="تعذر تشغيل WebView2. ثبّت Microsoft Edge WebView2 Runtime ثم أعد فتح المصدر.";}};
        // A minimized native window cannot be captured. Keep this player drawable during settings changes.
        StateChanged+=(_,_)=>{if(!closing&&WindowState==WindowState.Minimized)WindowState=WindowState.Normal;};
        pictureTimer.Tick+=async(_,_)=>await MeasureVideoPicture();
        Closed+=(_,_)=>{closing=true;pictureTimer.Stop();WindowCaptureService.UnregisterInternalPlayer(playerHandle);browser.Dispose();};
    }
    internal Rect? CaptionTarget()
    {
        if(closing||RecordingPaused||!IsVisible||!IsActive||PresentationSource.FromVisual(this)?.CompositionTarget is not {} composition||
            WindowCaptureService.CurrentPlayerCaptureBounds(playerHandle) is not {} px)return null;
        var convert=composition.TransformFromDevice;
        return new Rect(convert.Transform(px.TopLeft),convert.Transform(px.BottomRight));
    }
    public async Task PauseForRecordingAsync(){if(closing||browser.CoreWebView2 is not {} web)return;RecordingPaused=true;InvalidatePicture();try{await web.ExecuteScriptAsync("window.__arabicGamesDisconnect?.();document.querySelectorAll('video').forEach(v=>{v.pause();if(v.srcObject)v.srcObject.getTracks().forEach(t=>t.stop());});");}catch{}web.Navigate("about:blank");message.Text="تم تحرير جلسة Remote Play للتجربة. سجّل من Xbox، ثم افتح البث من المترجم لاستئنافه. تسجيل Microsoft محفوظ.";message.Visibility=Visibility.Visible;}
    internal async Task<bool> ClearXboxLoginAsync()
    {
        if(closing||authPopups>0||browser.CoreWebView2 is not {} web)return false;
        RecordingPaused=true;InvalidatePicture();
        var completed=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void NavDone(object? sender,CoreWebView2NavigationCompletedEventArgs args){if(web.Source=="about:blank")completed.TrySetResult(args.IsSuccess);}
        web.NavigationCompleted+=NavDone;
        bool cleared=false;
        try{
            web.Navigate("about:blank");
            if(!await completed.Task.WaitAsync(TimeSpan.FromSeconds(10)))return false;
            await web.Profile.ClearBrowsingDataAsync();cleared=true;
        }catch{return false;}
        finally{try{web.NavigationCompleted-=NavDone;}catch{}}
        if(cleared&&!closing)Close();return cleared;
    }

    public void ResumeAfterRecording(){if(!RecordingPaused||closing)return;RecordingPaused=false;message.Visibility=Visibility.Collapsed;browser.CoreWebView2?.Navigate("https://play.xbox.com/remoteplay");}
    private async Task Open()
    {
        var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGames","XboxWeb");
        var options=new CoreWebView2EnvironmentOptions("--disable-features=CalculateNativeWinOcclusion --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling --autoplay-policy=no-user-gesture-required");
        var environment=await CoreWebView2Environment.CreateAsync(null,profile,options);
        if(closing)return;await browser.EnsureCoreWebView2Async(environment);if(closing)return;
        var web=browser.CoreWebView2;
        web.Settings.AreDevToolsEnabled=false;web.Settings.AreHostObjectsAllowed=false;web.Settings.IsWebMessageEnabled=false;
        web.NavigationStarting+=(_,e)=>{
            InvalidatePicture();
            if(RecordingPaused&&e.Uri=="about:blank"||XboxNavigation.Allowed(e.Uri)){navigationId=e.NavigationId;navigationPending=true;return;}
            e.Cancel=true;message.Visibility=Visibility.Visible;message.Text="تم إيقاف انتقال خارج صفحات Microsoft الآمنة.";
        };
        web.NavigationCompleted+=(_,e)=>{if(e.NavigationId==navigationId){navigationPending=false;InvalidatePicture();if(e.IsSuccess)message.Visibility=Visibility.Collapsed;}};
        web.DownloadStarting+=(_,e)=>e.Cancel=true;
        web.NewWindowRequested+=async(_,e)=>{
            e.Handled=true;if(e.Uri!="about:blank"&&!XboxNavigation.Allowed(e.Uri))return;
            var deferral=e.GetDeferral();authPopups++;InvalidatePicture();
            var content=new WebView2();var popup=new Window{Owner=this,Title="تسجيل Microsoft — ArabicGames",Width=540,Height=720,Content=content};
            popup.Closed+=(_,_)=>{try{content.Dispose();}finally{authPopups=Math.Max(0,authPopups-1);InvalidatePicture();}};popup.Show();
            try{
                await content.EnsureCoreWebView2Async(environment);
                var auth=content.CoreWebView2;auth.Settings.AreHostObjectsAllowed=false;auth.Settings.IsWebMessageEnabled=false;auth.Settings.AreDevToolsEnabled=false;
                auth.NavigationStarting+=(_,navigation)=>{if(navigation.Uri!="about:blank"&&!XboxNavigation.Allowed(navigation.Uri))navigation.Cancel=true;};
                auth.NewWindowRequested+=(_,navigation)=>navigation.Handled=true;
                auth.PermissionRequested+=(_,permission)=>permission.State=CoreWebView2PermissionState.Deny;
                auth.DownloadStarting+=(_,download)=>download.Cancel=true;
                auth.WindowCloseRequested+=(_,_)=>popup.Close();
                e.NewWindow=auth;
            }catch{popup.Close();message.Visibility=Visibility.Visible;message.Text="تعذر فتح نافذة Microsoft. أغلق تسجيل الدخول وأعد المحاولة.";}
            finally{deferral.Complete();}
        };
        web.PermissionRequested+=(_,e)=>{
            // Translation consumes video only; microphone and camera are never required.
            e.State=CoreWebView2PermissionState.Deny;
        };
        await web.AddScriptToExecuteOnDocumentCreatedAsync("""
        (()=>{try {
          if(window.top!==window || location.origin!=='https://play.xbox.com')return;
          if(typeof RTCPeerConnection==='function'){
            const peers=new Set(),Native=window.RTCPeerConnection;
            window.RTCPeerConnection=new Proxy(Native,{construct(target,args){const pc=Reflect.construct(target,args);peers.add(pc);pc.addEventListener('connectionstatechange',()=>{if(pc.connectionState==='closed')peers.delete(pc);});return pc;}});
            window.__arabicGamesDisconnect=()=>{for(const pc of peers){try{pc.close();}catch(e){}}peers.clear();};
          }
          Object.defineProperty(Document.prototype,'hidden',{configurable:true,get:()=>false});
          Object.defineProperty(Document.prototype,'visibilityState',{configurable:true,get:()=> 'visible'});
          const quiet=e=>{if(e.target===window||e.target===document)e.stopImmediatePropagation();};
          for(const t of [window,document])for(const event of ['visibilitychange','blur'])t.addEventListener(event,quiet,true);
        }catch(e){}})();
        """);
        web.Navigate("https://play.xbox.com/remoteplay");
        // Keep setup chrome out of the captured game client: it was translated as a permanent HUD label.
        message.Visibility=Visibility.Collapsed;
        web.IsMuted=!recordingSound;
        pictureTimer.Start();
    }

    private async Task MeasureVideoPicture()
    {
        if(measuringPicture||closing||RecordingPaused||navigationPending||authPopups>0||
           browser.CoreWebView2 is not {} web||!XboxNavigation.Gameplay(web.Source)||browser.ActualWidth<1||browser.ActualHeight<1)return;
        measuringPicture=true;var epoch=pictureEpoch;
        try{
            var json=await web.ExecuteScriptAsync("""
            (() => {
                const video=[...document.querySelectorAll('video')].filter(v=>v.readyState>=2&&v.videoWidth>0&&v.videoHeight>0)
                    .map(v=>[v,v.getBoundingClientRect()]).filter(([v,r])=>r.width>=320&&r.height>=180)
                    .sort((a,b)=>b[1].width*b[1].height-a[1].width*a[1].height)[0];
                if(!video)return null;
                const [v,r]=video,style=getComputedStyle(v);
                const fit=style.objectFit;
                const scale=fit==='cover'?Math.max(r.width/v.videoWidth,r.height/v.videoHeight):Math.min(r.width/v.videoWidth,r.height/v.videoHeight);
                const w=fit==='fill'?r.width:Math.min(r.width,v.videoWidth*scale);
                const h=fit==='fill'?r.height:Math.min(r.height,v.videoHeight*scale);
                const x=r.left+(r.width-w)/2,y=r.top+(r.height-h)/2;
                if(x<-.5||y<-.5||x+w>innerWidth+.5||y+h>innerHeight+.5)return null;
                return [x/innerWidth,y/innerHeight,w/innerWidth,h/innerHeight];
            })()
            """);
            if(closing||epoch!=pictureEpoch||navigationPending||authPopups>0||!XboxNavigation.Gameplay(web.Source))return;
            var m=System.Text.Json.JsonSerializer.Deserialize<double[]?>(json);
            if(m is not {Length:4}||m.Any(value=>!double.IsFinite(value))||m[2]<=0||m[3]<=0){
                WindowCaptureService.SetPlayerPicture(playerHandle,null);
                return;
            }
            var first=browser.PointToScreen(new Point(m[0]*browser.ActualWidth,m[1]*browser.ActualHeight));
            var last=browser.PointToScreen(new Point((m[0]+m[2])*browser.ActualWidth,(m[1]+m[3])*browser.ActualHeight));
            WindowCaptureService.SetPlayerPicture(playerHandle,new Rect(first,last));
        }
        catch(Exception error) when(error is InvalidOperationException or System.Runtime.InteropServices.COMException or System.Text.Json.JsonException)
        {
            WindowCaptureService.SetPlayerPicture(playerHandle,null);
        }
        finally{measuringPicture=false;}
    }
}
