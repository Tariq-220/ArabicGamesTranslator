// SPDX-License-Identifier: AGPL-3.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameTranslator.Translation;
using GameTranslator.Core;

namespace GameTranslator.App.Views;

/// <summary>Explicit offline model setup; displaying this window never starts a network request.</summary>
internal sealed class OfflineArabicModelDialog : Window
{
    private readonly OfflineArabicModel model;
    private readonly TextBlock state;
    private readonly ProgressBar progress;
    private readonly Button download, verify, cancel;
    private CancellationTokenSource? active;
    public string? Sample {get;private set;}

    internal OfflineArabicModelDialog(Window owner,OfflineArabicModel? model=null)
    {
        this.model=model??OfflineArabicModel.Default;
        Title="OPUS-MT · النموذج المحلي";Tag="offline-model-window";Owner=owner;
        Width=580;SizeToContent=SizeToContent.Height;MaxHeight=650;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;
        Background=owner.Background;Foreground=owner.Foreground;FontFamily=owner.FontFamily;
        FlowDirection=FlowDirection.RightToLeft;
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});
        var body=new StackPanel{Margin=new Thickness(20)};
        TextBlock Label(string text,double size=15)=>new(){Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,Foreground=Foreground,Margin=new Thickness(0,4,0,8)};
        body.Children.Add(Label("ترجمة إنجليزي ← عربي على جهازك",20));
        body.Children.Add(Label($"حجم التنزيل الكامل: {this.model.TotalBytes/1_000_000d:F1} MB. يستخدم ملفات النموذج الموجودة بعد التحقق منها. لا مفتاح ولا Python."));
        body.Children.Add(Label("المصدر والترخيص: "+OfflineArabicModel.LicenseDescription,12));
        var path=Label(this.model.InstallDirectory,12);path.FlowDirection=FlowDirection.LeftToRight;body.Children.Add(path);
        state=Label(this.model.Installed?"توجد ملفات بالحجم المتوقع؛ تحقّق منها واختبر النموذج.":"النموذج غير مكتمل. اختر التنزيل عند الاستعداد.");
        state.Tag="offline-model-state";body.Children.Add(state);
        progress=new ProgressBar{Minimum=0,Maximum=100,Height=15,Margin=new Thickness(0,4,0,10),Tag="offline-model-progress"};body.Children.Add(progress);
        var row=new StackPanel{Orientation=Orientation.Horizontal};
        Button Action(string label,string tag)=>new(){Content=label,Tag=tag,Margin=new Thickness(4),Padding=new Thickness(9,8,9,8),MinHeight=42};
        download=Action("تنزيل / إصلاح","offline-model-download");
        verify=Action("تحقق واختبار","offline-model-verify");
        cancel=Action("إغلاق","offline-model-cancel");
        row.Children.Add(download);row.Children.Add(verify);row.Children.Add(cancel);body.Children.Add(row);
        verify.IsEnabled=this.model.Installed;
        download.Click+=async(_,_)=>await PrepareAsync(true);
        verify.Click+=async(_,_)=>await PrepareAsync(false);
        cancel.Click+=(_,_)=>{if(active is {} work){work.Cancel();state.Text="جارٍ الإلغاء…";}else Close();};
        Closing+=(_,e)=>{if(active is {} work){e.Cancel=true;work.Cancel();state.Text="جارٍ الإلغاء…";}};
        Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }

    private async Task PrepareAsync(bool acquire)
    {
        if(active is not null)return;
        using var cancellation=new CancellationTokenSource();active=cancellation;
        download.IsEnabled=false;verify.IsEnabled=false;cancel.Content="إلغاء";
        progress.Value=0;progress.IsIndeterminate=!acquire;
        state.Text=acquire?"جارٍ تنزيل الملفات والتحقق منها…":"جارٍ التحقق من الملفات…";
        try{
            if(acquire){
                var reporter=new Progress<double>(p=>{if(active==cancellation&&!cancellation.IsCancellationRequested){progress.Value=Math.Clamp(p*100,0,100);state.Text=$"التنزيل والتحقق: {progress.Value:F0}%";}});
                await model.DownloadAndVerifyAsync(reporter,cancellation.Token);
            }else if(!await model.VerifyAsync(cancellation.Token)){
                state.Text="فشل التحقق من سلامة الملفات. اختر تنزيل / إصلاح.";return;
            }
            progress.IsIndeterminate=true;
            state.Text="تم التحقق من الملفات. جارٍ تشغيل عينة الترجمة محليًا…";
            var sample=await model.CreateTranslator().TranslateAsync("Open the door.",cancellation.Token);
            if(!ArabicOutputQuality.Accepts("Open the door.",sample)){
                state.Text="النموذج لم ينتج ترجمة عربية صالحة. أعد الاختبار.";return;
            }
            cancellation.Token.ThrowIfCancellationRequested();Sample=sample;progress.Value=100;
            state.Text="نجح الاختبار: "+sample;
        }catch(OperationCanceledException){state.Text="أُلغي التنزيل أو الاختبار. تُحفظ الأجزاء المتاحة للمحاولة التالية.";}
        catch(System.IO.IOException){state.Text="تعذر تنزيل أو التحقق من الملفات. تحقق من المساحة والملفات ثم أعد المحاولة.";}
        catch(System.Net.Http.HttpRequestException){state.Text="تعذر الاتصال بمصدر النموذج. تحقق من الإنترنت ثم أعد المحاولة.";}
        catch(UnauthorizedAccessException){state.Text="تعذر الوصول إلى مجلد النموذج. تحقق من صلاحية الكتابة.";}
        catch{state.Text="تعذر إعداد النموذج أو تشغيله. أعد المحاولة أو اختر محركًا آخر.";}
        finally{
            active=null;progress.IsIndeterminate=false;
            download.IsEnabled=true;verify.IsEnabled=model.Installed;cancel.Content="إغلاق";
        }
        if(Sample is not null)DialogResult=true;
    }
}
