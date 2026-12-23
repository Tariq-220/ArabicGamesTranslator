// SPDX-License-Identifier: AGPL-3.0-only
// Arabic console translation prototype, derived from Sefflex/GameTranslator.
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameTranslator.App.Services;
using GameTranslator.Core;
using GameTranslator.Core.LgTv;
using GameTranslator.Shell;
using GameTranslator.Translation;
using InputBox = System.Windows.Controls.TextBox;

namespace GameTranslator.App.Views;

public sealed class XboxTestWindow : Window
{
    private readonly AppController controller;
    private readonly ReplayRecorder replay=new();private Window? replayWindow;private readonly CancellationTokenSource replayLifetime=new();
    private XboxPlayerWindow? xboxPlayer;
    private PlayStationPlayerWindow? playStationPlayer;
    private readonly System.Threading.CancellationTokenSource updateCancel=new();
    private readonly TextBlock updateLabel=Label("لم يُفحص التحديث بعد.");
    private readonly TextBlock updateChannelLabel=Label("",13);
    private readonly TextBlock restoreLabel=Label("",13);
    private readonly Button updateButton=new(){Content="فحص التحديث",MinHeight=48,Margin=new Thickness(4)};
    private sealed record PendingSignedUpdate(SignedGitHubUpdateClient Client,SignedGitHubUpdateClient.VerifiedUpdate Release,string Zip,bool PreviewSelected,bool Recovery);
    private PendingSignedUpdate? readyInstaller;
    private bool checkingUpdate;
    private System.Threading.CancellationTokenSource? activeUpdateDownload;

    private readonly ComparisonLog comparison = new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArabicGames", "Comparison", "comparison.jsonl"));
    private readonly CheckBox recordComparison = new() { Content="تسجيل المقارنة محليًا (اختياري) — قد يتضمن النص المقروء على الشاشة", IsChecked=false, Foreground=Brushes.White, Margin=new Thickness(4) };
    private string comparisonSession=Guid.NewGuid().ToString("N"), comparisonEngine="", comparisonGame="";
    private bool comparisonLatest;
    private readonly TextBlock logState=Label("السجل التفصيلي اختياري ومحلي. راجع محتواه قبل مشاركته؛ قد يتضمن نصًا شخصيًا ظاهرًا على الشاشة.");
    private readonly ComboBox windows = new() { MinWidth = 300, Width=480,MaxWidth=480,Tag="capture-window", Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(34,50,71)), FlowDirection = FlowDirection.LeftToRight };
    private readonly TextBlock connectionBar = Label("", 13);
    private readonly TextBlock sourceState = Label("المصدر: بانتظار الصورة", 13);
    private readonly TextBlock targetState = Label("الشاشة: غير متصلة", 13);
    private readonly TextBlock overlayState = Label("الكمبيوتر: غير مفعّل", 13);
    private readonly TextBlock readState = Label("آخر بطاقة قرأت: لا توجد", 13);
    private long frameObservedAt;
    private bool hasObservedFrame;
    private string? readCard;
    private readonly TextBlock status = Label("جاهز — افتح مصدر اللعبة أولًا.");
    private readonly TextBlock source = Label("النص الإنجليزي سيظهر هنا.");
    private readonly TextBlock translated = Label("الترجمة العربية ستظهر هنا.", 24);
    private readonly TextBlock timing = Label("لم يُقَس زمن المعالجة بعد.");
    private readonly Button start = new() { Content = "بدء الترجمة", Foreground = Brushes.White, Padding = new Thickness(18, 10, 18, 10), Margin = new Thickness(4) };
    private readonly Slider top = new() { Minimum = 30, Maximum = 90, Value = 62, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 220 };
    private readonly Slider readLeft = new() { Minimum=0,Maximum=30,Value=10,TickFrequency=1,IsSnapToTickEnabled=true,Width=220 };
    private readonly Slider readRight = new() { Minimum=60,Maximum=100,Value=90,TickFrequency=1,IsSnapToTickEnabled=true,Width=220 };
    private readonly PasswordBox key = new() { Width = 320, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(34,50,71)), FlowDirection = FlowDirection.LeftToRight };
    private readonly ComboBox engineChoice = new() { MinWidth = 350, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(34,50,71)) };
    private string lastEngineCheck="لم يُختبر المحرك بعد.";
    private enum ProbeState { Untested, Running, Passed, Rejected, Failed }
    private ProbeState engineProbe;
    private readonly TextBlock probeChip=Label("اختبار المحرك: لم يُجرَ",12);
    private bool engineTestPassed;
    private bool testingKey;
    private readonly ComboBox deepLMode=new(){MinWidth=350,MinHeight=48};
    private readonly Button engineHelp=new(){Content="كيف تحصل على API؟ ↗",MinHeight=48,Padding=new Thickness(14,8,14,8),Margin=new Thickness(8,0,0,0)};
    private readonly ComboBox cloudModel=new(){MinWidth=350,MinHeight=48,FlowDirection=FlowDirection.LeftToRight};
    private AiProvider CloudProvider => engineChoice.SelectedIndex==8?AiProvider.OpenAi:engineChoice.SelectedIndex==9?AiProvider.Claude:AiProvider.Gemini;
    private string? SelectedCloudModel => cloudModel.SelectedItem as string;
    private const int AzureRaceEngine=11;
    private const int DeepLRaceEngine=12, DeepLGeminiRaceEngine=13, OfflineOpusEngine=14;
    private bool IsOfflineOpus=>engineChoice.SelectedIndex==OfflineOpusEngine;
    private bool UsesDeepLRace => engineChoice.SelectedIndex is DeepLRaceEngine or DeepLGeminiRaceEngine;
    private bool UsesDeepL => engineChoice.SelectedIndex is 1 or DeepLRaceEngine or DeepLGeminiRaceEngine;
    private bool UsesAzure => engineChoice.SelectedIndex is 10 or AzureRaceEngine;
    private string ProviderKeyId => UsesAzure?"arabic-cloud-key:azure":"arabic-cloud-key:"+CloudProvider.Id();
    private readonly InputBox azureRegion=new(){MinHeight=48,FlowDirection=FlowDirection.LeftToRight,MaxLength=64,Tag="azure-region"};
    private readonly StackPanel credentialPanel=new(){Tag="engine-credentials"};
    private readonly TextBlock engineHint=Label("");
    private System.Diagnostics.Process? localEngineProcess;
    private string? runningLocalModel;
    private readonly Button localLauncher=new(){Content="تشغيل المحرك المحلي",MinHeight=48,Margin=new Thickness(4),Tag="local-launcher"};
    private readonly Button testEngine=new(){Content="حفظ واختبار المحرك",MinHeight=48,Margin=new Thickness(4),Tag="engine-test"};
    private bool resetWindowPreference;private FrameworkElement? capturePicker;
    private bool DirectPs5=>controller.PreferPlayStation&&controller.NativePlayStationEnabled;
    private readonly TextBlock consoleHelp=Label("");private readonly TextBlock sourceInstruction=Label("");
    private readonly TextBlock connectionInfo = Label("", 16);
    private readonly Action<string, int, GameTranslator.Core.TextBox?> overlay;
    private readonly Action<string,int,GameTranslator.Core.TextBox?> renewOverlay;

    public XboxTestWindow(AppController controller, bool preview=false, bool firstRun=false)
    {
        this.controller = controller;
        // A review can display the first-run screen with an existing synthetic layout.
        // Presenting that screen must not initialize or reset the reviewing profile.
        if(!preview&&firstRun)
        {
            controller.PrepareDialogueReading();
            if(!controller.ReadingRecoveryApplied){
                controller.Settings=controller.Settings with{Region=new CropRegion(.62,.97,.12,.78)};
                controller.DesktopOverlayEnabled=false;
                controller.ReadingRecoveryApplied=true;
            }
            controller.PrepareRebuildAreas();
        }
        start.MinHeight=56;start.MinWidth=190;start.Tag="translation-start";windows.MinHeight=48;engineChoice.MinHeight=48;key.MinHeight=48;recordComparison.MinHeight=44;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative) });
        Icon=System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/GameTranslator;component/Assets/GameTranslator.ico"));
        Title = "Dex Translator — Xbox / PS5 — \u200E"+ArabicRelease.Version+"\u200E";
        var workArea=SystemParameters.WorkArea; MinWidth=Math.Min(700,workArea.Width); MinHeight=Math.Min(600,workArea.Height); Width=Math.Min(1120,workArea.Width); Height=Math.Min(820,workArea.Height);
        FlowDirection = FlowDirection.RightToLeft;
        FontFamily = new FontFamily("pack://application:,,,/GameTranslator;component/Assets/Fonts/#Noto Sans Arabic"); FontSize = 15;
        Background = new SolidColorBrush(Color.FromRgb(12, 18, 27)); Foreground = Brushes.White;
        Resources.Add(typeof(Slider),new Style(typeof(Slider)){Setters={new Setter(Slider.MinHeightProperty,44.0),new Setter(Slider.IsMoveToPointEnabledProperty,true)}});
        Resources.Add(typeof(ComboBoxItem),new Style(typeof(ComboBoxItem), (Style)FindResource(typeof(ComboBoxItem))){Setters={new Setter(ComboBoxItem.MinHeightProperty,44.0)}});
        var root = new StackPanel { Margin = new Thickness(24) };
        root.Children.Add(Label("Dex للترجمة", 30));
        root.Children.Add(Button("ابدأ هنا — خطوات التفعيل وحل المشاكل",ShowActivationSteps));
        root.Children.Add(Button("ربط الشاشة: العنوان والخطوات",()=>MessageBox.Show(this,
            $"عنوان اللابتوب: {controller.ComputerAddress??"غير متصل"}\nالمنفذ: {controller.ServerPort}\n\nعلى شاشة Android / Google TV: OK ثم إعدادات الربط.\nفعّل مصدر كمبيوتر (بدون رمز الجوال).\nاكتب عنوان اللابتوب بدل عنوان الجوال، ثم حفظ وربط الجوال.\nاختر HDMI ثم عرض اللعبة وعودة للعب.\nمن اللابتوب اضغط اختبار الحروف العربية.\n\nالجهازان على نفس الشبكة الخاصة. لا تفتح منفذ الراوتر للإنترنت.",
            "ربط الشاشة باللابتوب",MessageBoxButton.OK,MessageBoxImage.Information)));
        root.Children.Add(updateLabel);root.Children.Add(updateButton);
        updateButton.Tag="update-primary-action";
        updateChannelLabel.Tag="update-channel-status";
        restoreLabel.Tag="restore-status";
        updateChannelLabel.Text=controller.PreviewUpdates?"القناة: Preview":"القناة: مستقرة";
        updateButton.Click+=async(_,_)=>{if(checkingUpdate){activeUpdateDownload?.Cancel();return;}if(readyInstaller!=null)await InstallReadyUpdate();else await CheckForUpdate();};
        var automaticUpdates=new CheckBox{Content="فحص وتنزيل تلقائي (خارج اللعب)",ToolTip="يفحص التحديث وينزّله تلقائيًا خارج جلسة اللعب؛ التثبيت بقرارك.",Tag="update-automatic-setting",IsChecked=controller.AutoUpdateEnabled,Margin=new Thickness(4),MinHeight=40};automaticUpdates.Checked+=(_,_)=>controller.AutoUpdateEnabled=true;automaticUpdates.Unchecked+=(_,_)=>controller.AutoUpdateEnabled=false;root.Children.Add(automaticUpdates);
        var previewUpdates=new CheckBox{Content="تحديثات Preview التجريبية",ToolTip="تلقي النسخ التجريبية عند تفعيل قناة Preview.",Tag="update-preview-setting",IsChecked=controller.PreviewUpdates,Margin=new Thickness(4),MinHeight=40};
        void SetUpdateChannel(bool enabled){
            controller.PreviewUpdates=enabled;
            readyInstaller=null;
            activeUpdateDownload?.Cancel();
            updateButton.Content="فحص التحديث";
            updateChannelLabel.Text=enabled?"القناة: Preview":"القناة: مستقرة";
            updateLabel.Text="تغيّرت القناة. اضغط فحص التحديث.";
        }
        previewUpdates.Checked+=(_,_)=>SetUpdateChannel(true);
        previewUpdates.Unchecked+=(_,_)=>SetUpdateChannel(false);
        root.Children.Add(previewUpdates);
        var rollbackInstalled=new Button{Content="التحقق من نسخة الاستعادة",Tag="restore-previous-action",MinHeight=42,Margin=new Thickness(4)};
        rollbackInstalled.Click+=async(_,_)=>await RestorePreviousWindows(preview);
        root.Children.Add(rollbackInstalled);
        if(!preview)Loaded+=async(_,_)=>{_=CommunityCorrections.RefreshAsync();if(controller.AutoUpdateEnabled)await CheckForUpdate();};
        root.Children.Add(Label("1 · مصدر اللعبة — Xbox أو PS5"));
        var consoleActions=new StackPanel();consoleActions.Children.Add(Button("Xbox — فتح البث داخل التطبيق",OpenXboxPlayer));consoleActions.Children.Add(Button("تجربة تسجيل Xbox · تحرير البث",async()=>await PauseXboxForRecording()));var replayButton=Button("تسجيل آخر لقطة من البث",OpenReplay);replayButton.Tag="replay-open";consoleActions.Children.Add(replayButton);
        consoleActions.Children.Add(Button("اختيار نافذة بث خارجية",()=>{resetWindowPreference=true;RefreshWindows();UpdateConsoleHelp();}));
        consoleActions.Children.Add(Button("PS5 — فتح البث داخل التطبيق",OpenPlayStationPlayer));consoleActions.Children.Add(Button("PS5 — اقتران مباشر",ConfigurePlayStation));root.Children.Add(consoleActions);
        var consoleDetails=new StackPanel();consoleDetails.Children.Add(consoleHelp);UpdateConsoleHelp();
        consoleDetails.Children.Add(Button("بديل: قراءة Sony Remote Play الخارجي",LaunchPlayStation));
        consoleDetails.Children.Add(Button("خطوات ربط PS5 الرسمية",()=>OpenUrl("https://remoteplay.dl.playstation.net/remoteplay/lang/en/ps5_win.html")));
        consoleDetails.Children.Add(Button("مسح جلسة Xbox المحلية",async()=>await ClearXboxLogin()));
        consoleDetails.Children.Add(Button("نسيان حساب واقتران PlayStation",()=>{
            if(MessageBox.Show(this,"سيُحذف معرّف حساب PSN واقتران جهاز PlayStation من Dex فقط، وتبقى إعداداتك والشاشة والترجمات.","نسيان PlayStation",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            playStationPlayer?.Close();controller.ForgetPlayStation();UpdateConsoleHelp();status.Text="تم نسيان بيانات اقتران PlayStation المحلية.";
        }));
        root.Children.Add(sourceInstruction);
        consoleDetails.Children.Add(Label("المحركات السحابية ترسل النص المقروء للمزوّد؛ اختر نافذة اللعبة لتجنّب قراءة إشعاراتك. QuickMT المحلي لا يحتاج خدمة ترجمة سحابية."));
        var pick = new StackPanel(); windows.Width=double.NaN;windows.MinWidth=0;windows.MaxWidth=double.PositiveInfinity;windows.HorizontalAlignment=HorizontalAlignment.Stretch;pick.Children.Add(windows);pick.Children.Add(Button("تحديث النوافذ", RefreshWindows)); capturePicker=pick;pick.Visibility=DirectPs5?Visibility.Collapsed:Visibility.Visible;root.Children.Add(pick);
        var verifySource=Button("معاينة المصدر وضبط المناطق — بدون تشغيل الترجمة",()=>{var target=(windows.SelectedItem as ComboBoxItem)?.Tag as string;if(!DirectPs5&&target is null){status.Text="اختر نافذة البث أولًا.";return;}controller.Settings=controller.Settings with{VideoSource=DirectPs5?VideoSourceType.RemotePlay:VideoSourceType.DesktopScreen,DesktopWindowName=target};try{controller.StartSourcePreview();status.Text="المعاينة تعمل. افتح مناطق القراءة؛ الترجمة لم تبدأ بعد.";}catch{status.Text="تعذر فتح المعاينة؛ تحقق من مصدر البث.";}});root.Children.Add(verifySource);
        consoleDetails.Children.Add(Label("عند ظهور صورة سوداء جرّب التقاط الشاشة كاملة. عند اللعب على التلفزيون تصغر هذه الواجهة تلقائيًا؛ أبقِ نافذة البث ظاهرة."));
        root.Children.Add(new Expander{Header="تفاصيل ربط الكونسول والخصوصية",Content=consoleDetails,Foreground=Brushes.White,Margin=new Thickness(4,8,4,8)});
        var crop = Row(); crop.Children.Add(Label("بداية منطقة القراءة من أعلى الصورة (%)")); crop.Children.Add(top); root.Children.Add(crop);
        top.Value = controller.Settings.Region.Top * 100;
        readLeft.Value=controller.Settings.Region.Left*100;readRight.Value=controller.Settings.Region.Right*100;
        var leftRow=Row();leftRow.Children.Add(Label("بداية القراءة من اليسار (%)"));leftRow.Children.Add(readLeft);root.Children.Add(leftRow);
        var rightRow=Row();rightRow.Children.Add(Label("نهاية القراءة من اليمين (%) — قلّلها لاستبعاد الأزرار"));rightRow.Children.Add(readRight);root.Children.Add(rightRow);
        var regionLabel=Label("");root.Children.Add(regionLabel);
        void ApplyCrop(){controller.Settings=controller.Settings with {Region=new CropRegion(top.Value/100,controller.Settings.Region.Bottom,readLeft.Value/100,readRight.Value/100)};regionLabel.Text=$"منطقة الحوار: أعلى {(int)top.Value}% · يسار {(int)readLeft.Value}% · يمين {(int)readRight.Value}%";}
        top.ValueChanged+=(_,_)=>ApplyCrop();readLeft.ValueChanged+=(_,_)=>ApplyCrop();readRight.ValueChanged+=(_,_)=>ApplyCrop();
        // Opening a presentation must not write the slider's clamped display value over a saved region.
        regionLabel.Text=$"منطقة الحوار: أعلى {controller.Settings.Region.Top:P0} · يسار {controller.Settings.Region.Left:P0} · يمين {controller.Settings.Region.Right:P0}";
        var dialogueOnly=Button("الحوار فقط — استبعاد أزرار اليمين",()=>{controller.Stop();controller.ReadingContentMode="dialogue";top.Value=70;readLeft.Value=12;readRight.Value=78;ApplyCrop();status.Text="ضُيقت القراءة للحوار. اضغط بدء الترجمة؛ إذا انقص آخر الحوار ارفع نهاية اليمين تدريجيًا.";});root.Children.Add(dialogueOnly);
        root.Children.Add(Button("استعادة منطقة القراءة الواسعة",()=>{top.Value=62;readLeft.Value=10;readRight.Value=90;ApplyCrop();}));
        var latest = new CheckBox { IsChecked=controller.PreferLatestDialogue,Content="تقليل الازدحام — تجاوز السطر القديم",MaxWidth=350,Tag="latest-only",MinHeight=44, Margin=new Thickness(4), Foreground=Brushes.White };
        latest.Checked+=(_,_)=>controller.PreferLatestDialogue=true;
        latest.Unchecked+=(_,_)=>controller.PreferLatestDialogue=false;
        root.Children.Add(latest);
        var timingOptions=new StackPanel();
        void TimingSlider(string caption,int min,int max,int current,Action<int> update){var slider=new Slider{Minimum=min,Maximum=max,Value=current,IsSnapToTickEnabled=true,TickFrequency=1};GameTranslator.App.Controls.ReadingAreaEditor.AddSlider(timingOptions,caption,slider,"0");slider.ValueChanged+=(_,_)=>update((int)slider.Value);}
        void ApplyTiming(ReadingTiming value){controller.Timing=value;}
        ApplyTiming(controller.Timing);
        TimingSlider("إطارات القراءة في الثانية",1,60,controller.Timing.CaptureFps,n=>ApplyTiming(controller.Timing with{CaptureFps=n}));
        TimingSlider("إطارات المعاينة في الثانية",1,60,controller.Timing.PreviewFps,n=>ApplyTiming(controller.Timing with{PreviewFps=n}));
        TimingSlider("فاصل جميع المناطق · ms",16,2000,controller.Timing.AreaReadMs??450,n=>ApplyTiming(controller.Timing with{AreaReadMs=n}));
        TimingSlider("انتظار استقرار النص · ms",0,1000,controller.Timing.SettleMs,n=>ApplyTiming(controller.Timing with{SettleMs=n}));
        TimingSlider("أقل مدة للحوار قبل استبداله · ms",0,3000,controller.Timing.MinimumDisplayMs,n=>ApplyTiming(controller.Timing with{MinimumDisplayMs=n}));
        TimingSlider("اعتبار المصدر اختفى بعد · ms",50,5000,controller.Timing.GoneMs,n=>ApplyTiming(controller.Timing with{GoneMs=n}));
        var fullPreview=new CheckBox{Content="معاينة بدقة المصدر · حتى 4K إذا وفرها المصدر",IsChecked=controller.Timing.FullResolutionPreview,Foreground=Brushes.White,MinHeight=40};fullPreview.Checked+=(_,_)=>ApplyTiming(controller.Timing with{FullResolutionPreview=true});fullPreview.Unchecked+=(_,_)=>ApplyTiming(controller.Timing with{FullResolutionPreview=false});timingOptions.Children.Add(fullPreview);
        timingOptions.Children.Add(Label("المعاينة مستقلة عن OCR. رفع المعدل يزيد الحمل؛ الأرقام حد أقصى، ولا ترفع دقة بث Remote Play نفسه. فاصل المنطقة الخاص يعمل عند إلغاء الفاصل العام."));
        timingOptions.Children.Add(Button("استخدام فواصل البطاقات الخاصة",()=>ApplyTiming(controller.Timing with{AreaReadMs=null})));
        var timingExpander=new Expander{Header="التوقيت والأداء · القراءة والمعاينة",IsExpanded=false,Content=timingOptions,Foreground=Brushes.White};
        root.Children.Add(Button("إصلاح قراءة الإنجليزية — إعدادات لغة Windows",()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:regionlanguage"){UseShellExecute=true})));
        root.Children.Add(Label("هذا يغيّر فاصل قراءة الإطارات فقط، ولا يسرّع Remote Play أو محرك الترجمة. اتركه مطفأً إذا ارتفع الحمل."));
        root.Children.Add(recordComparison);root.Children.Add(logState);
        root.Children.Add(Button("تصدير السجل لإرساله هنا — JSONL",()=>ComparisonExportDialog.Save(this,comparison.FilePath,text=>logState.Text=text)));
        var sharedCorrections=new CheckBox{Content="استخدام التصحيحات المشتركة والتحسين اللغوي — أوقفه مؤقتًا للمقارنة",IsChecked=CommunityCorrections.PublicEnabled,MinHeight=44,Foreground=Brushes.White,Margin=new Thickness(4)};sharedCorrections.Checked+=(_,_)=>{CommunityCorrections.PublicEnabled=true;};sharedCorrections.Unchecked+=(_,_)=>{CommunityCorrections.PublicEnabled=false;status.Text="أُوقفت التصحيحات العامة. أوقف الترجمة ثم ابدأها لمسح نتائج الجلسة السابقة. تصحيحاتك الشخصية باقية.";};root.Children.Add(sharedCorrections);
        root.Children.Add(Button("السجل — تصحيح سطر أو الإبلاغ عن خطأ لغوي",()=>new TranslationHistoryWindow(comparison.FilePath){Owner=this}.ShowDialog()));
        root.Children.Add(Button("فتح مجلد سجل المقارنة",()=>{var folder=System.IO.Path.GetDirectoryName(comparison.FilePath)!;System.IO.Directory.CreateDirectory(folder);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe",folder){UseShellExecute=true});}));
        root.Children.Add(Label("لريد ديد 2: ابدأ من 62% إلى 97%، ثم ارفع البداية لتقليل مساحة القراءة إذا كانت الترجمة واضحة."));
        var controls = Row(); controls.Children.Add(start); controls.Children.Add(Button("اختبار الحروف العربية", () => controller.SendTestSubtitle()));
        var show = new CheckBox { Content = "إظهار العربية على الكمبيوتر — اتركه مطفأً عند اللعب على التلفزيون", Tag="desktop-overlay", IsChecked = controller.DesktopOverlayEnabled, Margin = new Thickness(10), VerticalAlignment = VerticalAlignment.Center };
        show.Checked += (_, _) => {controller.DesktopOverlayEnabled=true;DesktopSubtitleOverlay.IsOverlayEnabled = true;if(playStationPlayer is {} player)player.CaptionsEnabled=true;};
        show.Unchecked += (_, _) => {AreaOverlayWindow.ClearAll();controller.DesktopOverlayEnabled=false;DesktopSubtitleOverlay.IsOverlayEnabled = false;if(playStationPlayer is {} player)player.CaptionsEnabled=false;};
        root.Children.Insert(root.Children.IndexOf(pick)+1,show);
        var recover=Button("إصلاح القراءة — استعادة الحوار واستبعاد الأزرار",()=>{controller.ResetDialogueReading();show.IsChecked=false;top.Value=70;readLeft.Value=12;readRight.Value=78;ApplyCrop();source.Text="";translated.Text="";DesktopSubtitleOverlay.Clear();status.Text="استُعيدت قراءة الحوار. اختر نافذة اللعبة ثم اضغط بدء الترجمة؛ مفاتيحك ونماذجك محفوظة.";});recover.Tag="reading-recovery";
        root.Children.Insert(root.Children.IndexOf(pick)+2,recover);root.Children.Add(controls);
        root.Children.Add(Label("2 · محرك الترجمة"));
        root.Children.Add(Label("اسم اللعبة للسياق — غيّره قبل بدء القراءة"));
        LiveServices.DialogueGame=controller.DialogueGame;
        var gameName=new InputBox{Text=LiveServices.DialogueGame,MaxLength=100,Foreground=Brushes.White,Background=new SolidColorBrush(Color.FromRgb(34,50,71)),FlowDirection=FlowDirection.LeftToRight};
        gameName.TextChanged+=(_,_)=>{if(controller.IsRunning)controller.Stop();LiveServices.DialogueGame=gameName.Text;controller.DialogueGame=gameName.Text;};root.Children.Add(gameName);
        var gamePresets=Row();gamePresets.Children.Add(Button("Grand Theft Auto VI — GTA 6",()=>{controller.Stop();gameName.Text="Grand Theft Auto VI";status.Text="تم اختيار GTA 6. ابدأ الترجمة بالسياق والحزمة الصحيحين.";}));gamePresets.Children.Add(Button("Red Dead Redemption 2",()=>{controller.Stop();gameName.Text="Red Dead Redemption 2";}));root.Children.Add(gamePresets);
        engineChoice.Items.Add("Gemini — اختر نموذج Flash من القائمة أدناه");engineChoice.Items.Add("DeepL — موصى به (مفتاحك الخاص)");engineChoice.Items.Add("QuickMT — محلي على اللابتوب");engineChoice.Items.Add("Jisr فصحى — محلي");engineChoice.Items.Add("Jisr سعودي — محلي");engineChoice.Items.Add("Gemini — اختيار Flash-Lite");engineChoice.Items.Add("HY-MT 1.8B — محلي Q4_K_M / تجريبي");engineChoice.Items.Add("Google — إنترنت بدون مفتاح / تجريبي");engineChoice.Items.Add("OpenAI — مفتاح مستقل / اختباري");engineChoice.Items.Add("Claude — مفتاح مستقل / اختباري");engineChoice.Items.Add("Microsoft Azure — ترجمة سحابية / للمقارنة");engineChoice.Items.Add("الأسرع تجريبيًا — Microsoft Azure وGoogle");engineChoice.Items.Add("الأسرع تجريبيًا — DeepL + Google");engineChoice.Items.Add("الأسرع تجريبيًا — DeepL + Gemini Flash");engineChoice.Items.Add("OPUS-MT — محلي مدمج، إنجليزي إلى عربي");engineChoice.SelectedIndex=controller.ArabicEngineChoice==1&&controller.DeepLRaceEnabled?(controller.DeepLRaceWithGemini?DeepLGeminiRaceEngine:DeepLRaceEngine):Math.Clamp(controller.ArabicEngineChoice,0,OfflineOpusEngine);engineChoice.Tag="engine-choice";LiveServices.GeminiModel=engineChoice.SelectedIndex==5?"gemini-3.5-flash-lite":null;
        // Keep stable engine indices/settings; only collapse experimental choices.
        var engineLabels=engineChoice.Items.Cast<string>().ToArray();var selectedEngine=engineChoice.SelectedIndex;engineChoice.Items.Clear();
        for(int i=0;i<engineLabels.Length;i++)engineChoice.Items.Add(new ComboBoxItem{Content=engineLabels[i],Visibility=i is 0 or 1 or 2 or AzureRaceEngine or DeepLRaceEngine or DeepLGeminiRaceEngine or OfflineOpusEngine||i==selectedEngine?Visibility.Visible:Visibility.Collapsed});
        engineChoice.SelectedIndex=selectedEngine;
        bool allEngines=false;
        var extraEngines=Button("عرض المحركات الإضافية والتجريبية",()=>{allEngines=!allEngines;for(int i=0;i<engineChoice.Items.Count;i++)((ComboBoxItem)engineChoice.Items[i]).Visibility=allEngines||i is 0 or 1 or 2 or AzureRaceEngine or DeepLRaceEngine or DeepLGeminiRaceEngine or OfflineOpusEngine||i==engineChoice.SelectedIndex?Visibility.Visible:Visibility.Collapsed;});
        engineChoice.SelectionChanged+=(_,_)=>ChooseEngine();var engineRow=new StackPanel();engineRow.Children.Add(engineChoice);engineRow.Children.Add(engineHelp);engineHelp.Click+=(_,_)=>OpenEnginePage();root.Children.Add(engineRow);root.Children.Add(cloudModel);
        foreach(var label in new[]{"DeepL: تلقائي — إعداد الخدمة الحالي","DeepL: أسرع — latency_optimized","DeepL: تفضيل الجودة — prefer_quality_optimized"})deepLMode.Items.Add(label);
        deepLMode.SelectedIndex=Math.Clamp(controller.DeepLModeChoice,0,2);
        void ApplyDeepLMode(){LiveServices.DeepLModelType=deepLMode.SelectedIndex==1?"latency_optimized":deepLMode.SelectedIndex==2?"prefer_quality_optimized":null;}
        ApplyDeepLMode();deepLMode.SelectionChanged+=(_,_)=>{controller.Stop();controller.DeepLModeChoice=deepLMode.SelectedIndex;ApplyDeepLMode();};root.Children.Add(deepLMode);
        cloudModel.SelectionChanged+=(_,_)=>{if(SelectedCloudModel is {} model){controller.Stop();SecureStore.Default.Save("arabic-cloud-model:"+CloudProvider.Id(),model);if(CloudProvider==AiProvider.Gemini)LiveServices.GeminiModel=model;}};
        root.Children.Add(engineHint);
        var localFallback=new CheckBox{Content="استخدام QuickMT احتياطيًا عند تعطل DeepL",MinHeight=44,
            IsChecked=SecureStore.Default.Load<bool>("deepl-quickmt-fallback"),Foreground=Brushes.White};
        localFallback.Checked+=(_,_)=>{SecureStore.Default.Save("deepl-quickmt-fallback",true);};
        localFallback.Unchecked+=(_,_)=>{SecureStore.Default.Save("deepl-quickmt-fallback",false);};
        root.Children.Add(localFallback);
        localLauncher.Click+=(_,_)=>StartLocalModel();engineRow.Children.Insert(1,localLauncher);
        credentialPanel.Children.Add(Label("مفتاح API — اتركه فارغًا للاحتفاظ بالمفتاح المحفوظ"));credentialPanel.Children.Add(key);
        azureRegion.Text=SecureStore.Default.Load<string>("arabic-azure-region")??"";
        var regionGroup=new StackPanel{Tag="azure-region-group"};regionGroup.Children.Add(Label("منطقة مورد Azure مثل eastus — اتركها فارغة للمورد العالمي"));regionGroup.Children.Add(azureRegion);credentialPanel.Children.Add(regionGroup);
        root.Children.Add(credentialPanel);testEngine.Click+=async(_,_)=>await SaveKey();root.Children.Add(testEngine);RefreshCloudModels();
        
        root.Children.Add(Label("المفتاح يُحفظ بتشفير Windows؛ الخانة الفارغة لا تعني حذفه. الاختبار يرسل جملة قصيرة وقد يحتسبها المزوّد ضمن حصتك."));

        root.Children.Add(Label("3 · ربط الشاشة — اختر نظام التلفزيون. يجب أن تكون الشاشة والكمبيوتر على الشبكة المحلية نفسها."));
        connectionInfo.Text=$"عنوان الكمبيوتر: {controller.ComputerAddress ?? "غير متصل"} | المنفذ: {controller.ServerPort}";
        root.Children.Add(connectionInfo);
        var copyTvAddress=Button("نسخ عنوان الكمبيوتر",()=>Clipboard.SetText(controller.ComputerAddress??""));
        root.Children.Add(copyTvAddress);
        var platformOptions=new StackPanel{Tag="connection-platforms",Margin=new Thickness(0,4,0,4)};
        platformOptions.Children.Add(Label("اختر نظام الشاشة",16));
        var platformRow=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Tag="connection-platform-row"};
        var androidPair=Button("Android / Google TV\nربط بالرمز",ShowTvCodePairing);
        androidPair.Tag="connection-android-tv";
        androidPair.ToolTip="افتح رمز الشاشة من تطبيق Dex أو استخدم اكتشاف الكمبيوتر / العنوان اليدوي على التلفزيون.";
        var lgPair=Button("LG webOS\nتجريبي · ربط بالرمز",()=>ShowTvConnections(TvBrand.Lg));
        lgPair.Tag="connection-lg-tv";
        lgPair.ToolTip="ربط تجريبي لشاشة LG مثبت عليها تطبيق Dex. يحتاج Developer Mode للتثبيت.";
        var samsungPair=Button("Samsung Tizen\nتجريبي · ربط بالرمز",()=>ShowTvConnections(TvBrand.Samsung));
        samsungPair.Tag="connection-samsung-tv";
        samsungPair.ToolTip="ربط تجريبي لشاشة Samsung مثبت عليها نسخة المطوّر الموقّعة.";
        foreach(var item in new[]{androidPair,lgPair,samsungPair}){
            item.FontSize=14;item.MinHeight=55;item.Margin=new Thickness(2);item.Padding=new Thickness(4);
            platformRow.Children.Add(item);
        }
        platformOptions.Children.Add(platformRow);
        var platformHint=Label("Android: الرمز أو اكتشاف الكمبيوتر من Dex على الشاشة. LG وSamsung: ربط تجريبي؛ لم يُتحقق منه على تلفزيون فعلي.",12);
        platformHint.Foreground=Brushes.LightSteelBlue;platformHint.Margin=new Thickness(4,1,4,1);
        platformOptions.Children.Add(platformHint);
        root.Children.Add(platformOptions);
        root.Children.Add(Button("تحميل تطبيق Android / Google TV (APK الشاشة)",()=>OpenUrl("https://github.com/Tariq-220/ArabicGamesTranslator/releases")));
        root.Children.Add(Button("Monitor / شاشة ثانية — QR للجوال والتابلت",ShowSecondScreen));
        root.Children.Add(Button("Monitor — إظهار العربية على شاشة الكمبيوتر",()=>{show.IsChecked=true;DesktopSubtitleOverlay.IsOverlayEnabled=true;status.Text="الترجمة ستظهر فوق نافذة اللعب على اللابتوب. للشاشة المنفصلة امسح QR من الجوال أو التابلت.";}));
        root.Children.Add(Label("4 · شكل النص على اللابتوب — إعدادات شاشة TCL تعدل من ريموت الشاشة"));
        var font=new Slider {Minimum=14,Maximum=48,Value=Math.Clamp(controller.Settings.Style.FontSize,14,48),Width=240,IsSnapToTickEnabled=true,TickFrequency=1};
        var background=new Slider {Minimum=0,Maximum=100,Value=Math.Clamp(controller.Settings.Style.Background,0,100),Width=240,IsSnapToTickEnabled=true,TickFrequency=5};
        var position=new Slider {Minimum=2,Maximum=25,Value=Math.Clamp(controller.Settings.Style.BottomPercent,2,25),Width=240,IsSnapToTickEnabled=true,TickFrequency=1};
        TextBlock fontLabel=Label(""),backgroundLabel=Label(""),positionLabel=Label("");
        void ApplyStyle(){controller.Settings=controller.Settings with {Style=controller.Settings.Style with {FontSize=(int)font.Value,Background=(int)background.Value,BottomPercent=(int)position.Value,Placement=SubtitlePlacement.Fixed}};fontLabel.Text=$"حجم الخط: {(int)font.Value}";backgroundLabel.Text=$"الخلفية: {(int)background.Value}%";positionLabel.Text=$"ارتفاع النص عن الأسفل: {(int)position.Value}%";}
        font.ValueChanged+=(_,_)=>ApplyStyle();background.ValueChanged+=(_,_)=>ApplyStyle();position.ValueChanged+=(_,_)=>ApplyStyle();
        var presets=Row();presets.Children.Add(Button("خط صغير",()=>font.Value=20));presets.Children.Add(Button("خط متوسط",()=>font.Value=26));root.Children.Add(presets);
        root.Children.Add(fontLabel);root.Children.Add(font);root.Children.Add(backgroundLabel);root.Children.Add(background);root.Children.Add(positionLabel);root.Children.Add(position);
        root.Children.Add(status); root.Children.Add(timing);
        source.FlowDirection = FlowDirection.LeftToRight;
        root.Children.Add(Card(source)); root.Children.Add(Card(translated));
        root.Children.Add(Label("القياس من وصول الإطار للبرنامج إلى تجهيز الترجمة؛ لا يشمل تأخر بث Xbox أو زمن عرض التلفزيون."));
        root.Children.Add(Label("PS5: اختر نافذة PS Remote Play أو chiaki-ng. اتصال حساب Microsoft/Sony يتم في التطبيق الرسمي؛ لا ندعي اختبار جهاز PS5 فعلي هنا."));
        // Keep the session controls visible while setup options live in four calm cards.
        root.Children.Remove(latest);root.Children.Remove(dialogueOnly);
        var quickReading=new StackPanel();quickReading.Children.Add(Label("قراءة الحوار والسرعة",17));
        var quickRow=new WrapPanel();quickRow.Children.Add(latest);quickReading.Children.Add(quickRow);quickReading.Children.Add(dialogueOnly);
        var faster=new CheckBox{Content="تحسين السرعة · تجريبي (يعيد توقيتك السابق عند إيقافه)",IsChecked=controller.SpeedBoostEnabled,Foreground=Brushes.White,MinHeight=40};faster.Checked+=(_,_)=>controller.SpeedBoostEnabled=true;faster.Unchecked+=(_,_)=>controller.SpeedBoostEnabled=false;quickReading.Children.Add(faster);
        var readingMode=new ComboBox{Tag="reading-mode",MinHeight=48,MinWidth=260,Margin=new Thickness(4)};foreach(var label in new[]{"حوار اللعبة — أسفل الصورة","قوائم وخريطة — كامل الصورة","رسائل هاتف اللعبة — يمين","رسائل هاتف اللعبة — يسار"})readingMode.Items.Add(label);var modes=new[]{"dialogue","menus","phone-right","phone-left"};readingMode.SelectedIndex=Math.Max(0,Array.IndexOf(modes,controller.ReadingContentMode));readingMode.SelectionChanged+=(_,_)=>{controller.Stop();string mode=modes[Math.Max(0,readingMode.SelectedIndex)];controller.ReadingContentMode=mode;var r=mode=="dialogue"?controller.DialogueCaptureRegion:ReadingModes.Region(mode);top.Value=r.Top*100;readLeft.Value=r.Left*100;readRight.Value=r.Right*100;ApplyCrop();status.Text="تم تغيير منطقة القراءة. افتح الحوار أو قائمة الرسائل، ثم اضغط بدء الترجمة. ارجع إلى نمط الحوار عند الانتهاء.";};quickReading.Children.Add(Label("ماذا تريد ترجمته؟",16));quickReading.Children.Add(readingMode);dialogueOnly.Click+=(_,_)=>readingMode.SelectedIndex=0;quickReading.Children.Add(Label("القوائم والرسائل تظهر مترجمة في شريط النص؛ إذا اختلف مكان الهاتف اختر الجهة أو عدّل المنطقة يدويًا.",13));
        root.Children.Insert(root.Children.IndexOf(pick)+1,Card(quickReading));
        root.Children.Insert(root.Children.IndexOf(root.Children.OfType<TextBlock>().First(x=>x.Text.StartsWith("3 ·")))+1,Button("اختبار وصول العربية للشاشة — لا يبدأ ترجمة اللعبة",()=>controller.SendTestSubtitle()));
        var items=root.Children.Cast<UIElement>().ToList();
        int Section(string prefix)=>items.FindIndex(x=>x is TextBlock t&&t.Text.StartsWith(prefix,StringComparison.Ordinal));
        int sourceAt=Section("1 ·"),engineAt=Section("2 ·"),screenAt=Section("3 ·"),styleAt=Section("4 ·");
        var lastOptions=items.IndexOf(status);
        var cropAt=items.IndexOf(crop);var controlsAt=items.IndexOf(controls);
        root.Children.Clear();controls.Children.Remove(start);
        foreach(var child in items.OfType<Border>())if(child.Child==source||child.Child==translated)child.Child=null;
        var shell=new Grid{Margin=new Thickness(16)};
        shell.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        shell.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        shell.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        shell.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        SolidColorBrush Ink(byte r,byte g,byte b)=>new(Color.FromRgb(r,g,b));
        var surface=Ink(18,28,40);var edge=Ink(40,57,73);var muted=Ink(163,180,197);var mint=Ink(154,241,211);
        Border Surface(UIElement child,double padding=10)=>new(){Child=child,Padding=new Thickness(padding),Background=surface,BorderBrush=edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
        var title=new StackPanel();
        title.Children.Add(new TextBlock{Text="Dex للترجمة",FontSize=19,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,2,4,1)});
        var buildLine=Label("DEX TRANSLATOR  /  WINDOWS   ·   ",12);
        buildLine.Inlines.Add(new System.Windows.Documents.Run(ArabicRelease.Version){FontFamily=new FontFamily("Segoe UI"),FlowDirection=FlowDirection.LeftToRight,Language=System.Windows.Markup.XmlLanguage.GetLanguage("en-US"),Tag="release-version"});
        buildLine.Foreground=mint;buildLine.Margin=new Thickness(4,0,4,3);title.Children.Add(buildLine);
        var brand=new DockPanel{LastChildFill=true};
        var logo=new Image{Source=Icon,Width=34,Height=34,Margin=new Thickness(9,0,4,0)};
        DockPanel.SetDock(logo,Dock.Left);brand.Children.Add(logo);brand.Children.Add(title);
        var topBar=new StackPanel();topBar.Children.Add(Surface(brand,5));shell.Children.Add(topBar);
        updateLabel.Tag="update-status";connectionBar.Tag="connection-status";
        start.Uid="dex-primary";start.Background=mint;start.Foreground=Ink(18,55,37);start.MinHeight=40;start.MinWidth=115;start.Padding=new Thickness(10,4,10,4);
        var toolbar=new DockPanel{LastChildFill=true,Margin=new Thickness(0,6,0,5)};
        var commands=new WrapPanel();DockPanel.SetDock(commands,Dock.Right);toolbar.Children.Add(commands);

        var titleArea=new StackPanel();var pageName=new TextBlock{Text="منطقة القراءة",FontSize=26,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,0,4,3)};
        var pageContext=new TextBlock{FontSize=12,Foreground=muted,Margin=new Thickness(4,0,4,2)};
        titleArea.Children.Add(pageName);titleArea.Children.Add(pageContext);
        var flow=new TextBlock{Text="١ اختر المصدر     ٢ حدّد البطاقة والمنطقة     ٣ ابدأ الترجمة",FontSize=12,Foreground=muted,Margin=new Thickness(5,0,5,3)};
        titleArea.Children.Add(flow);toolbar.Children.Add(titleArea);
        Grid.SetRow(toolbar,1);shell.Children.Add(toolbar);
        var tabs=new TabControl{Tag="dex-setup-pages",TabStripPlacement=Dock.Right,FlowDirection=FlowDirection.RightToLeft,Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
        // The page host keeps the existing controls and handlers; navigation is an independent rail.
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.Name="PART_SelectedContentHost";
        presenter.SetValue(ContentPresenter.ContentSourceProperty,"SelectedContent");
        tabs.Template=new ControlTemplate(typeof(TabControl)){VisualTree=presenter};
        void UpdateDesktopTarget(){
            // Native PS5 draws the same captions into its own live player. Suppress
            // the desktop overlay path for that source (including renewal events).
            if(controller.Settings.VideoSource==VideoSourceType.RemotePlay&&playStationPlayer is not null){
                DesktopSubtitleOverlay.PlayerTarget=()=>null;
                return;
            }
            bool xbox=controller.Settings.DesktopWindowName?.Contains(XboxPlayerWindow.PlayerTitle,StringComparison.OrdinalIgnoreCase)==true;
            DesktopSubtitleOverlay.PlayerTarget=xbox&&xboxPlayer is {} player ? player.CaptionTarget : null;
        }
        var quickTest=Button("اختبار العربية على الشاشة",()=>{
            if(controller.DesktopOnly){UpdateDesktopTarget();DesktopSubtitleOverlay.Display("تجربة الترجمة العربية",3200,controller.Settings.Style);status.Text="أُرسلت جملة اختبار للعرض على الكمبيوتر فقط.";return;}
            controller.SendTestSubtitle();status.Text="أُرسلت جملة اختبار للربط فقط. لترجمة اللعبة اضغط بدء الترجمة.";});quickTest.Tag="screen-test";
        void AddTab(string title,int from,int until){
            var content=new StackPanel{Margin=new Thickness(8),FlowDirection=FlowDirection.RightToLeft};
            var advanced=new StackPanel();
            bool sourceTab=title.StartsWith("①");
            content.Children.Add(Label(sourceTab?"افتح البث أو اختر نافذة التقاط.":title.StartsWith("②")?"إعدادات المحرك المختار": "ربط الشاشة ووجهة العرض",19));
            for(int n=from;n<until;n++){
                if(n==cropAt){n=controlsAt;continue;}
                if(items[n] is FrameworkElement obsolete && Equals(obsolete.Tag,"reading-recovery"))continue;
                if(items[n] is Border oldMode && ReferenceEquals(oldMode.Child,quickReading))continue;
                if(items[n]==controls||items[n]==testEngine)continue;
                var element=items[n];
                bool daily=sourceTab?ReferenceEquals(element,consoleActions)||ReferenceEquals(element,sourceInstruction)||ReferenceEquals(element,pick)||ReferenceEquals(element,show)
                    :title.StartsWith("②")?ReferenceEquals(element,gameName)||ReferenceEquals(element,gamePresets)||ReferenceEquals(element,engineRow)||ReferenceEquals(element,cloudModel)||ReferenceEquals(element,deepLMode)||ReferenceEquals(element,engineHint)||ReferenceEquals(element,credentialPanel)
                    :ReferenceEquals(element,connectionInfo)||ReferenceEquals(element,platformOptions)||ReferenceEquals(element,copyTvAddress)||
                        element is Button button&&(button.Content?.ToString()?.Contains("اختبار وصول")==true);
                if(sourceTab&&element is Button previewAction&&previewAction.Content?.ToString()?.StartsWith("معاينة المصدر")==true)daily=true;
                (daily?content:advanced).Children.Add(element);
            }
            if(sourceTab){
                foreach(var button in consoleActions.Children.OfType<Button>().Where(b=>b.Content?.ToString()?.Contains("تجربة")==true).ToArray()){consoleActions.Children.Remove(button);advanced.Children.Add(button);}
                advanced.Children.Add(timingExpander);
            }
            if(title.StartsWith("②")){quickReading.Children.Remove(faster);advanced.Children.Add(extraEngines);advanced.Children.Add(faster);}
            if(title.StartsWith("②"))content.Children.Add(testEngine);
            if(title.StartsWith("④"))content.Children.Add(quickTest);
            content.Children.Add(new Expander{Tag="advanced-options",Header="خيارات متقدمة وبدائل · اضغط لإظهارها",IsExpanded=false,Foreground=Brushes.White,Margin=new Thickness(0,16,0,0),Content=advanced});
            UIElement pageBody=content;
            if(title.StartsWith("②")){
                var splitter=new Grid{FlowDirection=FlowDirection.RightToLeft};
                splitter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                splitter.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(205)});
                var options=new StackPanel{Margin=new Thickness(5)};
                options.Children.Add(Label("محركات الترجمة",19));
                options.Children.Add(Label("المحرك المحدد له إعداداته المحفوظة.",12));
                var modelButtons=new List<(int Id,Button Item)>();
                foreach(var (id,label) in new[]{(1,"DeepL · موصى به"),(0,"Gemini"),(2,"QuickMT"),(OfflineOpusEngine,"OPUS-MT محلي")}){
                    var choice=Button(label,()=>engineChoice.SelectedIndex=id);choice.MinHeight=40;choice.Tag="engine-option-"+id;
                    modelButtons.Add((id,choice));options.Children.Add(choice);
                }
                void PaintOptions(){
                    foreach(var (id,item) in modelButtons){
                        bool isCurrent=engineChoice.SelectedIndex==id;
                        item.BorderBrush=isCurrent?Ink(81,140,122):edge;item.Background=isCurrent?Ink(25,59,49):surface;
                    }
                }
                engineChoice.SelectionChanged+=(_,_)=>PaintOptions();PaintOptions();
                // Do not remove the actual choice control: it still includes all existing/local/race selections.
                var railPanel=Surface(options,7);railPanel.Margin=new Thickness(9,0,0,0);
                Grid.SetColumn(railPanel,1);splitter.Children.Add(railPanel);
                splitter.Children.Add(Surface(content,5));pageBody=splitter;
            }else pageBody=Surface(content,7);
            var scroll=new ScrollViewer{Tag="setup-scroll",Content=pageBody,VerticalScrollBarVisibility=ScrollBarVisibility.Visible,PanningMode=PanningMode.VerticalOnly,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            tabs.Items.Add(new TabItem{Header=title,MinHeight=44,Padding=new Thickness(10,8,10,8),Content=scroll});
        }
        AddTab("① مصدر اللعبة",sourceAt,engineAt);
        AddTab("② محرك الترجمة",engineAt,screenAt);
        var readingEditor=new GameTranslator.App.Controls.ReadingAreaEditor(controller){FlowDirection=FlowDirection.RightToLeft};
        var readingTab=new TabItem{Header="③ مناطق القراءة",Padding=new Thickness(12),MinHeight=52,Content=readingEditor};
        tabs.Items.Add(readingTab);
        var largePreview=Button("عرض مباشر موسّع",()=>{tabs.SelectedItem=readingTab;readingEditor.SetExpandedPreview(!readingEditor.IsExpandedPreview);});

        var exitLive=Button("رجوع للتشغيل السريع",()=>{readingEditor.SetExpandedPreview(false);tabs.SelectedIndex=5;});
        exitLive.Visibility=Visibility.Collapsed;commands.Children.Add(exitLive);
        var sourceShortcut=Button("إعدادات مصدر اللعبة",()=>tabs.SelectedIndex=0);
        void OpenHistory()=>new TranslationHistoryWindow(comparison.FilePath,[sourceState,targetState,overlayState,connectionBar,readState]){Owner=this}.ShowDialog();
        AddTab("④ الشاشة والربط",screenAt,styleAt);
        var appearance=new StackPanel{FlowDirection=FlowDirection.RightToLeft};
        appearance.Children.Add(Label("الخط والخلفية والموقع تُعدّل لكل مربع من «مناطق القراءة». الحوار مستقل عن القوائم والرسائل.",18));
        var packStatus=Label(ArabicGamePackStore.Shared.Status,14);
        ArabicGamePackStore.Shared.Enabled=controller.ArabicPacksEnabled;
        var packEnabled=new CheckBox{Content="حزمة GTA 6 العربية الجاهزة — Sefflex (قبل المحرك)",IsChecked=controller.ArabicPacksEnabled,MinHeight=44};
        packEnabled.Checked+=(_,_)=>{controller.ArabicPacksEnabled=true;_=ArabicGamePackStore.Shared.EnsureAsync();};packEnabled.Unchecked+=(_,_)=>controller.ArabicPacksEnabled=false;
        Action packChanged=()=>Dispatcher.BeginInvoke(()=>packStatus.Text=ArabicGamePackStore.Shared.Status);
        if(!preview){ArabicGamePackStore.Shared.Changed+=packChanged;Loaded+=(_,_)=>_=ArabicGamePackStore.Shared.EnsureAsync();Closed+=(_,_)=>ArabicGamePackStore.Shared.Changed-=packChanged;}
        appearance.Children.Add(packEnabled);appearance.Children.Add(packStatus);
        appearance.Children.Add(Button("استيراد تصحيحات Dex من الجوال",ImportPhoneCorrections));
        appearance.Children.Add(Button("المساهمة الاختيارية في ذاكرة Dex المشتركة",()=>{
            var panel=new StackPanel{Margin=new Thickness(18)};
            var dialog=new Window{Owner=this,Title="ذاكرة Dex المشتركة",SizeToContent=SizeToContent.Height,
                Width=520,Content=panel,FlowDirection=FlowDirection.RightToLeft,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var token=new PasswordBox{MinHeight=36};
            var state=Label(LiveServices.SharedMemoryStatus,14);
            panel.Children.Add(Label("المساهمة متوقفة افتراضيًا. إذا وافقت، يحفظ Dex عند انتهاء جلسة الترجمة مقتطفات قصيرة من حوار اللعبة الظاهر ونتائج DeepL المقبولة فقط، لأجل مراجعة بشرية وتحسين الذاكرة المشتركة. لا تُشارك الصور أو الصوت أو السجل الكامل أو مفاتيح API أو بيانات الحسابات. لا تستخدم المساهمة أثناء ظهور محادثاتك الخاصة أو معلوماتك الشخصية.",15));
            panel.Children.Add(Label("التنزيل التلقائي للتصحيحات المعتمدة مستقل عن المساهمة. يتحقق Dex من خادم المراجعة قبل الإرسال؛ وإذا لم يكن الخادم جاهزًا، تبقى المقتطفات على جهازك.",14));
            panel.Children.Add(state);
            panel.Children.Add(Button("فتح صفحة رمز المساهمة",()=>System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(SharedDialogueMemory.Origin){UseShellExecute=true})));
            panel.Children.Add(token);
            var consent=new CheckBox{Content=new TextBlock{Text="أفهم ما سيُحفظ وأوافق على المساهمة الاختيارية عند نهاية جلساتي القادمة.",TextWrapping=TextWrapping.Wrap},IsChecked=false,MinHeight=44};
            panel.Children.Add(consent);
            panel.Children.Add(Button("أوافق وأفعّل المساهمة",()=>{
                if(consent.IsChecked!=true){MessageBox.Show(dialog,"راجع شرح المساهمة واختر الموافقة أولًا.");return;}
                string value=token.Password.Trim();
                if(!System.Text.RegularExpressions.Regex.IsMatch(value,"^[a-f0-9]{64}$")){
                    MessageBox.Show(dialog,"تحقق من رمز المساهمة.");return;
                }
                try{LiveServices.EnableSharedMemory(value);state.Text=LiveServices.SharedMemoryStatus+" · تبدأ مع الجلسة القادمة.";}
                catch{state.Text="تعذر حفظ الموافقة؛ المساهمة غير مفعلة.";}
                token.Clear();
            }));
            panel.Children.Add(Button("إيقاف المساهمة وحذف المقتطفات المعلقة",()=>{
                try{LiveServices.DisableSharedMemory();state.Text=LiveServices.SharedMemoryStatus;}
                catch{state.Text="توقفت المساهمة الآن؛ تعذر حفظ الإيقاف، حاول مجددًا.";}
                consent.IsChecked=false;token.Clear();
            }));
            panel.Children.Add(Button("إعادة محاولة المقتطفات المعلقة",async()=>{
                await LiveServices.RetrySharedMemoryAsync();state.Text=LiveServices.SharedMemoryStatus;
            }));
            dialog.ShowDialog();
        }));
        async Task ImportHistory(string path)
        {
            try
            {
                var game=controller.DialogueGame;
                int count=await Task.Run(()=>LiveServices.ImportSessionHistory(path,game));
                logState.Text=count>0?$"أُضيفت {count} ترجمة محفوظة للعبة الحالية ({game}).":
                    $"لم تُضف ترجمات حوار جديدة للعبة الحالية ({game}).";
            }
            catch(Exception error) when(error is System.IO.IOException or UnauthorizedAccessException)
            {
                logState.Text="تعذّر قراءة سجل الترجمة.";
            }
        }
        var importHistory=new Button{Content="إضافة ترجمات سجل هذا الجهاز إلى الذاكرة المحلية",MinHeight=44};
        var importFile=new Button{Content="استيراد سجل الحوار من الجوال أو ويندوز (JSONL)",MinHeight=44};
        async Task ImportOnce(string path)
        {
            importHistory.IsEnabled=importFile.IsEnabled=false;
            try{await ImportHistory(path);}
            finally{importHistory.IsEnabled=importFile.IsEnabled=true;}
        }
        importHistory.Click+=async(_,_)=>await ImportOnce(comparison.FilePath);
        importFile.Click+=async(_,_)=>
        {
            var picker=new Microsoft.Win32.OpenFileDialog{Filter="سجل المقارنة (*.jsonl)|*.jsonl",CheckFileExists=true};
            if(picker.ShowDialog(this)==true)await ImportOnce(picker.FileName);
        };
        appearance.Children.Add(importHistory);
        appearance.Children.Add(importFile);
        appearance.Children.Add(Button("فحص / تحديث الحزمة العربية",()=>_=ArabicGamePackStore.Shared.EnsureAsync(force:true)));
        appearance.Children.Add(Label("تُنزل مباشرة من خادم GameTranslator العام (نحو 20 MB أول مرة). المطابقة التامة قبل المحرك؛ النصوص غير الموجودة تستخدم المحرك المختار. لا يعني عدد المداخل ضمان دقة كل جملة.",13));
        appearance.Children.Add(recordComparison);appearance.Children.Add(logState);
        appearance.Children.Add(Button("تصدير سجل المقارنة",()=>ComparisonExportDialog.Save(this,comparison.FilePath,text=>logState.Text=text)));
        appearance.Children.Add(Button("سجل النصوص المباشر — بحث ونسخ",()=>new LiveTranslationLogWindow(comparison.FilePath){Owner=this}.Show()));
        appearance.Children.Add(Button("التصحيحات والسجل",OpenHistory));
        var updatePage=new StackPanel{Tag="update-page"};
        Border UpdateCard(string heading,Panel body,string tag,bool important=false){
            var content=new StackPanel();
            content.Children.Add(new TextBlock{Text=heading,FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=important?mint:Brushes.White,Margin=new Thickness(4,1,4,2)});
            content.Children.Add(body);
            var card=Surface(content,6);card.Tag=tag;card.Margin=new Thickness(0,0,0,6);
            if(important){card.Background=Ink(22,47,43);card.BorderBrush=Ink(48,87,75);}
            return card;
        }
        var currentUpdate=new StackPanel();
        var installedVersion=new TextBlock{Text="Windows  "+ArabicRelease.Version,Tag="update-installed-version",FontSize=19,FontWeight=FontWeights.SemiBold,FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(4,1,4,1),Foreground=mint,VerticalAlignment=VerticalAlignment.Center};
        var updateInfo=new DockPanel{Tag="update-version-channel-row",Margin=new Thickness(0,1,0,1),LastChildFill=true};
        DockPanel.SetDock(installedVersion,Dock.Left);updateInfo.Children.Add(installedVersion);
        updateChannelLabel.Foreground=muted;updateChannelLabel.Margin=new Thickness(4,1,4,1);updateChannelLabel.VerticalAlignment=VerticalAlignment.Center;updateInfo.Children.Add(updateChannelLabel);
        currentUpdate.Children.Add(updateInfo);
        updateLabel.FontSize=13;updateLabel.Margin=new Thickness(4,1,4,3);currentUpdate.Children.Add(updateLabel);
        updateButton.Uid="dex-primary";updateButton.Background=mint;updateButton.Foreground=Ink(18,55,37);
        updateButton.MinHeight=42;updateButton.FontSize=14;updateButton.Margin=new Thickness(4,1,4,1);currentUpdate.Children.Add(updateButton);
        updatePage.Children.Add(UpdateCard("الإصدار الحالي والتحديث",currentUpdate,"update-main-card",true));
        var updateOptions=new StackPanel();
        foreach(var choice in new[]{automaticUpdates,previewUpdates}){choice.MinHeight=32;choice.FontSize=13;choice.Margin=new Thickness(4,1,4,1);updateOptions.Children.Add(choice);}
        updatePage.Children.Add(UpdateCard("إعدادات التحديث",updateOptions,"update-options-card"));
        var recovery=new StackPanel();
        restoreLabel.Foreground=muted;restoreLabel.Margin=new Thickness(4,1,4,3);
        restoreLabel.Text="استعادة نسخة مستقرة بتحديث موقّع وإصدار أعلى.";
        var recoveryInfo=new WrapPanel{Tag="restore-info"};
        recoveryInfo.Children.Add(restoreLabel);
        var keepData=Label("الإعدادات والسجل والمفاتيح تبقى محفوظة.",12);keepData.Tag="restore-data-note";keepData.Foreground=muted;keepData.Margin=new Thickness(4,0,4,2);recoveryInfo.Children.Add(keepData);
        recovery.Children.Add(recoveryInfo);
        rollbackInstalled.FontSize=14;rollbackInstalled.Margin=new Thickness(4,1,4,1);recovery.Children.Add(rollbackInstalled);
        updatePage.Children.Add(UpdateCard("نسخة الاستعادة",recovery,"update-recovery-card"));
        appearance.Children.Add(updatePage);
        var preferencesGroups=appearance.Children.Cast<UIElement>().ToArray();
        int logIndex=Array.IndexOf(preferencesGroups,recordComparison),upIndex=Array.IndexOf(preferencesGroups,updatePage);
        var preferencesGrid=new Grid{FlowDirection=FlowDirection.RightToLeft};
        preferencesGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        preferencesGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(192)});
        var preferencesBody=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        preferencesGrid.Children.Add(preferencesBody);
        var categories=new StackPanel();categories.Children.Add(Label("أقسام الإعدادات",16));
        var categoriesCard=Surface(categories,8);categoriesCard.Margin=new Thickness(8,0,0,0);Grid.SetColumn(categoriesCard,1);preferencesGrid.Children.Add(categoriesCard);
        appearance.Children.Clear();
        var sections=new List<(Button Select,Border Body)>();
        void ShowPreferences(int selected){
            preferencesBody.Content=sections[selected].Body;
            for(int i=0;i<sections.Count;i++){
                var b=sections[i].Select;
                b.Background=i==selected?Ink(23,58,52):surface;b.Foreground=i==selected?mint:muted;
            }
        }
        void AddPreferenceSection(string name,IEnumerable<UIElement> widgets){
            var stack=new StackPanel();stack.Children.Add(Label(name,18));
            foreach(var widget in widgets)stack.Children.Add(widget);
            int i=sections.Count;var select=Button(name,()=>ShowPreferences(i));select.Tag="settings-section-"+i;select.MinHeight=38;select.FontSize=13;
            categories.Children.Add(select);
            sections.Add((select,Surface(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},10)));
        }
        AddPreferenceSection("التحديث والاستعادة",preferencesGroups.Skip(upIndex));
        AddPreferenceSection("السجل والتصحيح",preferencesGroups.Skip(logIndex).Take(upIndex-logIndex));
        AddPreferenceSection("الذاكرة والحزم",preferencesGroups.Skip(1).Take(logIndex-1));
        ShowPreferences(0);
        tabs.Items.Add(new TabItem{Header="⑤ السجل والتحديث",Padding=new Thickness(12),MinHeight=52,Content=preferencesGrid});
        var quickBody=new Grid{Margin=new Thickness(2)};
        var quickGrid=new Grid{Tag="quick-layout",FlowDirection=FlowDirection.RightToLeft};
        quickGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var quickSideWidth=new ColumnDefinition{Width=new GridLength(264)};quickGrid.ColumnDefinitions.Add(quickSideWidth);
        var quickRows=new List<(Border frame,TextBlock heading,TextBlock value)>();
        var quickMain=new StackPanel();
        var quickMainHost=new DockPanel{Tag="quick-action-column",Margin=new Thickness(0,0,10,0)};
        Grid.SetColumn(quickMainHost,0);
        quickGrid.Children.Add(quickMainHost);
        var quickSide=new StackPanel();
        var quickSideCard=Surface(quickSide,10);
        quickSideCard.Tag="quick-session-column";
        Grid.SetColumn(quickSideCard,1);quickGrid.Children.Add(quickSideCard);
        quickBody.Children.Add(quickGrid);
        var quickInfo=Label("",13);var quickEngineState=Label("",13);var quickTvState=Label("",13);
        var stepReady=Ink(154,241,211);var stepPending=Ink(255,211,151);
        var sourceKinds=new ComboBox{Tag="quick-source-kind",MinHeight=34,FontSize=13,Margin=new Thickness(3),MinWidth=146,MaxWidth=240,Background=Ink(23,38,53),BorderBrush=edge,
            ItemsSource=new[]{"Xbox Remote Play","PS5 Remote Play","نافذة بث خارجية"}};
        var saveSource=controller.Settings.DesktopWindowName??"";
        sourceKinds.SelectedIndex=controller.PreferPlayStation?1:saveSource.Length>0&&!saveSource.Contains("Xbox",StringComparison.OrdinalIgnoreCase)?2:0;
        var externalBox=new ComboBox{MinHeight=34,FontSize=13,MinWidth=170,Margin=new Thickness(3),Background=Ink(23,38,53),BorderBrush=edge,Tag="quick-external-window",Visibility=Visibility.Collapsed};
        void CopyExternal(){
            externalBox.Items.Clear();
            foreach(var row in windows.Items.OfType<ComboBoxItem>())externalBox.Items.Add(new ComboBoxItem{Content=row.Content,Tag=row.Tag});
            externalBox.SelectedIndex=windows.SelectedIndex;
        }
        externalBox.SelectionChanged+=(_,_)=>{if(externalBox.SelectedItem is ComboBoxItem item)
            foreach(var row in windows.Items.OfType<ComboBoxItem>())if(Equals(row.Tag,item.Tag)){windows.SelectedItem=row;break;}};
        void ChangeSourceUi(){
            externalBox.Visibility=sourceKinds.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
            if(sourceKinds.SelectedIndex==2){RefreshWindows();CopyExternal();}
        }
        sourceKinds.SelectionChanged+=(_,_)=>ChangeSourceUi();
        var openingSource=false;
        var sourceOpen=Button("فتح نافذة اللعبة",async()=>{
            if(openingSource)return;
            if(controller.IsRunning){status.Text="الترجمة تعمل؛ أوقفها قبل تبديل المصدر.";return;}
            openingSource=true;
            try{
                if(sourceKinds.SelectedIndex==0)OpenXboxPlayer();
                else if(sourceKinds.SelectedIndex==1)OpenPlayStationPlayer();
                else if(sourceKinds.SelectedIndex==2){RefreshWindows();CopyExternal();}
                if(sourceKinds.SelectedIndex!=1||DirectPs5)verifySource.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await controller.ListenForSavedScreenAsync();
            }
            finally{openingSource=false;}
        });
        sourceOpen.Tag="quick-open-source";
        // All quick-setup secondary actions use the same neutral control
        // treatment. The translation Start/Stop remains the single mint CTA.
        void CompactButton(Button b){
            b.MinHeight=34;b.FontSize=13;b.Padding=new Thickness(8,3,8,3);b.Margin=new Thickness(3);
            b.Background=Ink(23,38,53);b.BorderBrush=edge;b.Foreground=Brushes.White;
        }
        CompactButton(sourceOpen);sourceOpen.MinWidth=146;
        Border QuickRow(string name,TextBlock value,params UIElement[] children){
            var content=new StackPanel();
            var heading=new TextBlock{Text=name,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,1,4,1),VerticalAlignment=VerticalAlignment.Center};
            value.Margin=new Thickness(4,1,4,1);value.Foreground=muted;value.VerticalAlignment=VerticalAlignment.Center;
            var header=new WrapPanel{Tag="quick-stage-header"};header.Children.Add(heading);header.Children.Add(value);content.Children.Add(header);
            var row=new WrapPanel();foreach(var child in children)row.Children.Add(child);content.Children.Add(row);
            var frame=Surface(content,6);frame.Tag="quick-stage-card";frame.Margin=new Thickness(0,0,0,6);quickRows.Add((frame,heading,value));return frame;
        }
        var sourceStep=QuickRow("١ · مصدر اللعبة",quickInfo,sourceKinds,sourceOpen,externalBox);
        quickMain.Children.Add(sourceStep);
        ChangeSourceUi();
        var quickEngineButton=Button("اختبار المحرك",async()=>await SaveKey());quickEngineButton.Tag="quick-engine-test";CompactButton(quickEngineButton);quickEngineButton.MinWidth=146;
        var engineDetails=Button(firstRun?"اختر المحرك · DeepL موصى به":"إعدادات المحرك",()=>tabs.SelectedIndex=1);engineDetails.Tag="quick-engine-settings";CompactButton(engineDetails);engineDetails.MinWidth=146;
        var engineStep=QuickRow("٢ · محرك الترجمة",quickEngineState,quickEngineButton,engineDetails);
        quickMain.Children.Add(engineStep);
        var code=new InputBox{MinHeight=35,Width=135,MaxLength=8,FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(5),Tag="quick-tv-code"};
        System.Windows.Automation.AutomationProperties.SetName(code,"رمز التلفزيون");
        var codeStatus=Label("",13);
        var legacyNotice=new CheckBox{Content="السماح مؤقتًا بالشبكة المنزلية (غير مشفر)",IsChecked=false,Margin=new Thickness(5)};
        legacyNotice.ToolTip="يسمح لنفس عنوان هذه الشاشة لمدة 30 دقيقة فقط. لا تستخدم شبكة مشتركة أو عامة.";
        var pairPanel=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(5)};
        pairPanel.Children.Add(Label("على التلفزيون اعرض رمز الشاشة، واكتب الأرقام الثمانية هنا.",13));
        pairPanel.Children.Add(legacyNotice);
        pairPanel.Children.Add(Label("للشاشة القديمة فقط · 30 دقيقة · شبكة منزلية موثوقة",12));
        var codeControls=Row();codeControls.Children.Add(code);pairPanel.Children.Add(codeControls);
        Button? confirmPair=null;
        confirmPair=Button("تأكيد الربط",async()=>{
            confirmPair!.IsEnabled=false;codeStatus.Text="جارٍ التحقق من الرمز…";
            try{
                string? host=await controller.PairScreenCodeAsync(code.Text);
                codeStatus.Text=host is null?"تعذر الربط. جدّد الرمز وتأكد أن الجهازين على نفس الشبكة.":"حُفظت الشاشة. انتظر اتصال التطبيق على التلفزيون.";
                if(host is not null){
                    if(legacyNotice.IsChecked==true&&controller.Server.EnableTemporaryTrustedLegacyLan(host))
                        codeStatus.Text="حُفظت الشاشة. الاتصال المحلي غير المشفر مسموح لمدة 30 دقيقة.";
                    else codeStatus.Text=controller.Server.SecureReceiver is not null?"حُفظت الشاشة. أوقف الربط الآمن أولاً إذا أردت استخدام اتصال قديم.":"حُفظت الشاشة؛ فعّل اتصال الشبكة المنزلية مؤقتًا إن كانت النسخة قديمة.";
                    code.Clear();
                }
            }catch(ArgumentException e){codeStatus.Text=e.Message;}
            catch{codeStatus.Text="تعذر الربط. راجع الشبكة أو اختر الاكتشاف من صفحة الاتصال.";}
            finally{confirmPair.IsEnabled=true;}
        });
        CompactButton(confirmPair);codeControls.Children.Add(confirmPair);pairPanel.Children.Add(codeStatus);
        var openInlinePair=Button("ربط الشاشة بالرمز",()=>{pairPanel.Visibility=pairPanel.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;if(pairPanel.IsVisible)code.Focus();});
        CompactButton(openInlinePair);openInlinePair.MinWidth=146;openInlinePair.Tag="quick-pair-screen";
        var testInline=Button("اختبار وصول الترجمة",()=>quickTest.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)));CompactButton(testInline);testInline.MinWidth=146;testInline.Tag="quick-test-screen";
        var goTv=Button("ربط LG / Samsung وخيارات الشاشة",()=>tabs.SelectedIndex=3);goTv.Tag="quick-other-tv";CompactButton(goTv);
        var pcToggle=new CheckBox{Content="طبقة الكمبيوتر",Tag="quick-desktop-overlay",IsChecked=show.IsChecked,Margin=new Thickness(5),VerticalAlignment=VerticalAlignment.Center};
        pcToggle.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,new System.Windows.Data.Binding("IsChecked"){Source=show,Mode=System.Windows.Data.BindingMode.TwoWay});
        var onlyPc=new CheckBox{Content="الكمبيوتر فقط",IsChecked=controller.DesktopOnly,Margin=new Thickness(6),VerticalAlignment=VerticalAlignment.Center};
        onlyPc.Checked+=(_,_)=>{controller.DesktopOnly=true;show.IsChecked=true;UpdateDesktopTarget();};
        onlyPc.Unchecked+=(_,_)=>controller.DesktopOnly=false;
        var secondScreen=Button("الجوال / شاشة ثانية",ShowSecondScreen);CompactButton(secondScreen);
        var tvCard=QuickRow("٣ · مكان عرض الترجمة",quickTvState,openInlinePair,testInline);
        Expander? displayOptions=null;
        WrapPanel? extraDisplayTools=null;
        if(tvCard.Child is StackPanel tvContent){
            tvContent.Children.Add(pairPanel);
            var extra=new WrapPanel{Tag="quick-extra-tools"};extra.Children.Add(onlyPc);extra.Children.Add(pcToggle);extra.Children.Add(secondScreen);extra.Children.Add(goTv);
            var secureTools=Button("ربط آمن تجريبي",ShowSecureLanEnrollment);secureTools.Tag="quick-secure-lan";CompactButton(secureTools);extra.Children.Add(secureTools);
            var legacyTools=Button("اتصال منزلي مؤقت",ShowTrustedLegacyLan);legacyTools.Tag="quick-trusted-legacy-lan";CompactButton(legacyTools);extra.Children.Add(legacyTools);
            extraDisplayTools=extra;
            displayOptions=new Expander{Tag="quick-display-options",Header="خيارات إضافية · الكمبيوتر وLG / Samsung",Content=extra,Margin=new Thickness(3,0,2,0),Foreground=muted};
            displayOptions.IsExpanded=controller.DesktopOnly;
            tvContent.Children.Add(displayOptions);
        }
        quickMain.Children.Add(tvCard);
        var quickStart=new DockPanel{Tag="quick-start-row",LastChildFill=true,Margin=new Thickness(0,5,0,5)};
        DockPanel.SetDock(start,Dock.Left);quickStart.Children.Add(start);
        var quickReady=Label("افتح نافذة اللعبة أولًا.",12);quickReady.Foreground=muted;quickReady.VerticalAlignment=VerticalAlignment.Center;quickReady.Margin=new Thickness(6,1,6,1);quickStart.Children.Add(quickReady);
        var launchPanel=Surface(quickStart,4);
        launchPanel.Margin=new Thickness(0,0,0,5);launchPanel.Background=Ink(22,47,43);launchPanel.BorderBrush=Ink(48,87,75);
        DockPanel.SetDock(launchPanel,Dock.Top);quickMainHost.Children.Add(launchPanel);
        quickMainHost.Children.Add(new ScrollViewer{Tag="quick-rows",Content=quickMain,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        quickSide.Children.Add(new TextBlock{Text="معاينة اللعبة",FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,2,4,3)});
        var quickImage=new Image{Stretch=Stretch.Uniform};
        var imageHint=Label("بانتظار صورة اللعبة",12);imageHint.Foreground=muted;
        imageHint.VerticalAlignment=VerticalAlignment.Center;imageHint.HorizontalAlignment=HorizontalAlignment.Center;
        var previewWell=new Grid{Tag="quick-preview-well",Height=132,ClipToBounds=true,Background=Ink(11,20,31),Margin=new Thickness(0,2,0,5)};
        previewWell.Children.Add(quickImage);previewWell.Children.Add(imageHint);quickSide.Children.Add(previewWell);
        GameTranslator.Core.Frame? previewFrame=null;
        var quickReadingButton=Button("تعديل مناطق القراءة",()=>tabs.SelectedItem=readingTab);CompactButton(quickReadingButton);quickSide.Children.Add(quickReadingButton);
        CompactButton(largePreview);quickSide.Children.Add(largePreview);
        var openLiveGame=Button("عرض اللعبة مع الترجمة على الكمبيوتر",()=>{
            // Explicit action only. Do not stop a running translation or start one
            // simply because the user wants to see the game player.
            bool busy=controller.IsRunning||controller.IsStarting;
            if(preview)return; // The screenshot fixture must never launch a real console session.
            if(sourceKinds.SelectedIndex==0){
                bool currentXbox=controller.Settings.VideoSource==VideoSourceType.DesktopScreen&&
                    controller.Settings.DesktopWindowName?.Contains(XboxPlayerWindow.PlayerTitle,StringComparison.OrdinalIgnoreCase)==true;
                if(xboxPlayer is {} player&&currentXbox){
                    player.WindowState=WindowState.Normal;player.Activate();
                }else{
                    if(busy){status.Text="أوقف ترجمة المصدر الحالي أولًا لفتح بث Xbox.";return;}
                    OpenXboxPlayer();
                }
                if(xboxPlayer is null)return;
            }else if(sourceKinds.SelectedIndex==1){
                if(playStationPlayer is {} player&&controller.Settings.VideoSource==VideoSourceType.RemotePlay){
                    player.WindowState=WindowState.Normal;player.Activate();
                }else{
                    if(busy){status.Text="أوقف ترجمة المصدر الحالي أولًا لفتح بث PS5.";return;}
                    OpenPlayStationPlayer();
                }
                if(playStationPlayer is null)return;
            }else{
                // External streaming already uses the desktop overlay rather than
                // the internal Xbox / PS5 player; don't silently switch its capture.
                if(controller.Settings.VideoSource!=VideoSourceType.DesktopScreen||
                    string.IsNullOrWhiteSpace(controller.Settings.DesktopWindowName)){
                    status.Text="اختر نافذة البث الخارجية واضبط المعاينة من مصدر اللعبة أولًا.";return;
                }
            }
            UpdateDesktopTarget();
            show.IsChecked=true;
            if(playStationPlayer is {} nativePlayer&&controller.Settings.VideoSource==VideoSourceType.RemotePlay)
                nativePlayer.CaptionsEnabled=true;
            status.Text=controller.IsRunning?"نافذة اللعبة تعرض الترجمة على الكمبيوتر.":"نافذة اللعبة جاهزة؛ ابدأ الترجمة عندما تريد.";
        });
        CompactButton(openLiveGame);
        openLiveGame.Tag="quick-live-game";
        openLiveGame.ToolTip="يفتح نافذة بث Xbox أو PS5 مع عرض الترجمة عليها، أو يفعّل الطبقة لمصدر خارجي. لا يبدأ الترجمة تلقائيًا.";
        quickSide.Children.Add(openLiveGame);
        CompactButton(sourceShortcut);sourceShortcut.Tag="quick-source-options";
        // Keep secondary tools in the existing on-demand display options
        // rather than adding a second footer-like section to quick setup.
        extraDisplayTools?.Children.Add(sourceShortcut);
        var fastDialogue=new CheckBox{Content="حوار أسرع · تجريبي",Tag="quick-fast-dialogue",IsChecked=controller.QuickDialogue,Margin=new Thickness(4,7,4,4),
            ToolTip="يقلّل انتظار ثبات نص الحوار فقط؛ لا يغيّر توقيت بقية البطاقات أو المحرك."};
        fastDialogue.Checked+=(_,_)=>controller.QuickDialogue=true;
        fastDialogue.Unchecked+=(_,_)=>controller.QuickDialogue=false;
        PropertyChangedEventHandler syncFast=(_,e)=>{if(e.PropertyName==nameof(AppController.QuickDialogue))
            Dispatcher.InvokeAsync(()=>fastDialogue.IsChecked=controller.QuickDialogue);};
        controller.PropertyChanged+=syncFast;
        Closed+=(_,_)=>controller.PropertyChanged-=syncFast;
        extraDisplayTools?.Children.Add(fastDialogue);
        bool? denseQuick=null;
        quickBody.SizeChanged+=(_,e)=>{
            bool dense=e.NewSize.Height<410||e.NewSize.Width<940;
            if(denseQuick==dense)return;
            denseQuick=dense;
            quickSideWidth.Width=new GridLength(dense?175:264);
            previewWell.Height=dense?87:132;
            quickStart.Margin=dense?new Thickness(0):new Thickness(0,5,0,5);
            foreach(var (frame,heading,value) in quickRows){
                frame.Padding=new Thickness(dense?3:6);
                frame.Margin=new Thickness(0,0,0,dense?4:6);
                heading.Margin=dense?new Thickness(4,0,4,0):new Thickness(4,1,4,1);
                value.Margin=new Thickness(4,0,4,1);
            }
        };
        var quickPage=new TabItem{Header="التشغيل السريع",Content=quickBody};
        tabs.Items.Add(quickPage);
        void RefreshQuick(){
            bool sourceReady=controller.LastFrame is not null&&Environment.TickCount64-frameObservedAt<=3000;
            bool screenReady=controller.DesktopOnly||controller.TvClients>0||controller.DesktopOverlayEnabled;
            bool engineReady=engineTestPassed||HasSavedQuickEngine()||(!IsOfflineOpus&&controller.Settings.Style.Appearance?.ReviewedOnly==true);
            var engineName=UsesDeepL?"DeepL":(engineChoice.SelectedItem as ComboBoxItem)?.Content?.ToString()?.Split('—')[0].Trim()??"المحرك المحفوظ";
            string sourceHint=sourceReady?"الصورة تصل":hasObservedFrame&&controller.IsRunning?"توقفت الصورة":"بانتظار الصورة";
            bool probeNeedsReview=engineProbe is ProbeState.Rejected or ProbeState.Failed;
            string engineHint=testingKey?"جارٍ الاختبار":probeNeedsReview?"راجع الاختبار":engineReady?"جاهز":"بحاجة لضبط";
            string screenHint=controller.DesktopOnly?"الكمبيوتر فقط":controller.TvClients>0?"الشاشة متصلة":
                controller.DesktopOverlayEnabled?"طبقة الكمبيوتر":controller.Tv is not null?"بانتظار الشاشة":"لم تُربط شاشة";
            void SetStep(TextBlock line,string value,bool ready){line.Text=(ready?"✓  ":"")+value;line.Foreground=ready?stepReady:stepPending;}
            SetStep(quickInfo,sourceHint,sourceReady);
            SetStep(quickEngineState,engineName+" · "+engineHint,engineReady&&!testingKey&&!probeNeedsReview);
            SetStep(quickTvState,screenHint,screenReady);
            quickReady.Text=controller.IsRunning?"الترجمة شغّالة":!sourceReady?"افتح نافذة اللعبة أولًا":testingKey?"جارٍ اختبار المحرك":probeNeedsReview?"راجع نتيجة اختبار المحرك فوق":!engineReady?"اضبط محرك الترجمة":!screenReady?"اربط الشاشة أو اختر الكمبيوتر":"جاهز للترجمة";
            quickReady.Foreground=controller.IsRunning||sourceReady&&screenReady&&engineReady&&!testingKey&&!probeNeedsReview?stepReady:stepPending;
            quickEngineButton.IsEnabled=!testingKey;

        }
        void DrawQuickPreview(){
            if(!quickPage.IsSelected)return;
            var next=Environment.TickCount64-frameObservedAt<=3000?controller.LastFrame:null;
            imageHint.Visibility=next is null?Visibility.Visible:Visibility.Collapsed;
            if(!ReferenceEquals(next,previewFrame)){
                previewFrame=next;
                if(next is null)quickImage.Source=null;
                else{
                    var small=next.Fit(480);
                    var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(small.Width,small.Height,96,96,PixelFormats.Bgr32,null,small.Pixels,small.Stride);
                    bitmap.Freeze();quickImage.Source=bitmap;
                }
            }
        }
        var workspace=new Grid{FlowDirection=FlowDirection.RightToLeft};
        var railWidth=new ColumnDefinition{Width=new GridLength(172)};
        workspace.ColumnDefinitions.Add(railWidth);workspace.ColumnDefinitions.Add(new ColumnDefinition());
        var rail=new StackPanel{Tag="dex-navigation"};var caption=Label("مساحة العمل",12);caption.Foreground=muted;rail.Children.Add(caption);
        var railBody=new DockPanel();
        var railCard=Surface(railBody,7);railCard.Tag="dex-navigation-frame";railCard.Margin=new Thickness(0,0,10,0);workspace.Children.Add(railCard);
        Grid.SetColumn(tabs,1);workspace.Children.Add(tabs);
        var pages=new (string title,int index,bool appearance)[]{
            (firstRun?"إعداد أول مرة":"تشغيل سريع",5,false),("منطقة القراءة",2,false),("مظهر الترجمة",2,true),("النماذج",1,false),("الاتصال",3,false)};
        var nav=new List<Button>(); bool showingAppearance=false;
        Button? preferences=null;
        var railNeutral=Ink(23,38,53);var railSelected=Ink(24,61,49);var railSelectedEdge=Ink(83,147,117);
        void SetRailSelected(Button item,bool selected){
            item.Background=selected?railSelected:railNeutral;
            item.Foreground=selected?mint:muted;
            item.BorderBrush=selected?railSelectedEdge:edge;
            System.Windows.Automation.AutomationProperties.SetItemStatus(item,selected?"الصفحة المحددة":"");
        }
        void PaintNavigation(){
            for(int i=0;i<nav.Count;i++){
                bool selected=pages[i].index==tabs.SelectedIndex&&(pages[i].index!=2||pages[i].appearance==showingAppearance);
                SetRailSelected(nav[i],selected);
                if(selected)pageName.Text=pages[i].title;
            }
            if(preferences is not null)SetRailSelected(preferences,tabs.SelectedIndex==4);
            if(tabs.SelectedIndex==0)pageName.Text="مصدر اللعبة";
            if(tabs.SelectedIndex==4)pageName.Text="إعدادات التطبيق";
            if(readingEditor.IsExpandedPreview)pageName.Text="العرض المباشر";
            pageContext.Text=tabs.SelectedIndex switch{
                5=>firstRun?"اربط المصدر والمحرك والشاشة من مكان واحد.":"افتح اللعبة وابدأ بإعداداتك المحفوظة، من نفس الصفحة.",
                2 when readingEditor.IsExpandedPreview=>"معاينة الترجمة بدون أدوات التحرير.",
                2 when showingAppearance=>"غيّر مظهر الترجمة بدون تغيير مكان القراءة.",
                2=>"اختر بطاقة وعدّلها بجانب المعاينة.",
                1=>"إعدادات كل محرك تبقى مستقلة.",
                3=>"اربط الشاشة أو اختر مكان عرض الترجمة.",
                4=>"التحديثات والسجل وذاكرة الترجمة.",
                _=>"اختر نافذة اللعب أو مصدر الالتقاط."};
            flow.Visibility=Visibility.Collapsed;
        }
        void SetCompact(bool compact){
            railWidth.Width=new GridLength(compact?0:172);railCard.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
            largePreview.Content=compact?"رجوع لمنطقة القراءة":"العرض المباشر";
            exitLive.Visibility=compact?Visibility.Visible:Visibility.Collapsed;
            flow.Visibility=compact||tabs.SelectedIndex==5?Visibility.Collapsed:Visibility.Visible;
            PaintNavigation();
        }
        void StyleRailRow(Button target,string icon){
            string title=target.Content?.ToString()??"";
            var text=new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.NoWrap,
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(3,0,0,0),TextAlignment=TextAlignment.Right};
            var shape=new System.Windows.Shapes.Path{Data=Geometry.Parse(icon),StrokeThickness=1.4,Width=15,Height=15,
                Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            shape.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){Source=target});
            // An identical fixed content grid keeps every leading icon and label
            // aligned even when wording differs. The shared button template
            // retains its keyboard-focus and hover affordance.
            var titlePanel=new Grid{Tag="dex-rail-row-content",Width=116,FlowDirection=FlowDirection.RightToLeft};
            titlePanel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(20)});
            titlePanel.ColumnDefinitions.Add(new ColumnDefinition());
            titlePanel.Children.Add(shape);Grid.SetColumn(text,1);titlePanel.Children.Add(text);
            System.Windows.Automation.AutomationProperties.SetName(target,title);
            target.ToolTip=title;target.Uid="dex-rail-row";
            target.ContentTemplate=null;target.Content=titlePanel;
            target.FontSize=13;target.Height=36;target.MinHeight=36;target.Padding=new Thickness(5,2,5,2);
            target.Margin=new Thickness(1,2,1,2);target.BorderThickness=new Thickness(1);
            SetRailSelected(target,false);
        }
        // The status strip and rail share the same navigation code. A shortcut
        // changes only the visible page, never starts the capture, engine or connection.
        void NavigatePage(int index,bool appearance=false){
            if(readingEditor.IsExpandedPreview)readingEditor.SetExpandedPreview(false);
            showingAppearance=appearance;
            tabs.SelectedIndex=index;
            readingEditor.SetAppearancePage(showingAppearance);
            PaintNavigation();
        }
        void ShowDesktopOptions(){
            NavigatePage(5);
            if(displayOptions is null)return;
            displayOptions.IsExpanded=true;
            tabs.UpdateLayout();
            pcToggle.BringIntoView();
            pcToggle.Focus();
        }
        foreach(var page in pages){
            var item=Button(page.title,()=>NavigatePage(page.index,page.appearance));
            StyleRailRow(item,page.index switch{
                5=>"M6,3 L19,11 6,19 Z",
                2 when page.appearance=>"M2,4 L20,4 20,16 2,16 Z M8,21 L14,21 M11,16 L11,21",
                2=>"M3,8 L3,3 8,3 M14,3 L19,3 19,8 M19,14 L19,19 14,19 M8,19 L3,19 3,14 M7,11 L15,11",
                1=>"M2,7 L11,2 20,7 11,12 Z M2,11 L11,16 20,11 M2,15 L11,20 20,15",
                _=>"M8,5 L5,5 2,8 2,12 5,15 8,15 M14,5 L17,5 20,8 20,12 17,15 14,15 M7,10 L15,10"});
            item.Tag=page.index switch{5=>"dex-nav-quick",2 when page.appearance=>"dex-nav-appearance",2=>"dex-nav-reading",1=>"dex-nav-engine",_=>"dex-nav-connection"};
            rail.Children.Add(item);nav.Add(item);
        }
        var historyAction=Button("سجل الترجمات",OpenHistory);historyAction.Tag="dex-history-shortcut";
        StyleRailRow(historyAction,"M5,3 L19,3 19,21 5,21 Z M8,8 L16,8 M8,12 L16,12 M8,16 L14,16");rail.Children.Add(historyAction);
        var guideAction=Button("الدليل والدعم",ShowActivationSteps);guideAction.Tag="dex-guide-support";
        StyleRailRow(guideAction,"M12,2 A10,10 0 1 1 11.99,2 M9,8 C9,4 16,4 16,8 C16,11 12,11 12,14 M12,17 L12,18");rail.Children.Add(guideAction);
        var pinnedNav=new StackPanel{Tag="dex-navigation-pinned"};
        preferences=Button("الإعدادات",()=>NavigatePage(4));
        preferences.Tag="dex-settings-shortcut";
        StyleRailRow(preferences,"M3,6 L21,6 M3,12 L21,12 M3,18 L21,18 M8,3 L8,9 M15,9 L15,15 M10,15 L10,21");
        System.Windows.Automation.AutomationProperties.SetName(preferences,"إعدادات التطبيق");
        pinnedNav.Children.Add(preferences);
        pinnedNav.Children.Add(new Separator{Margin=new Thickness(1,3,1,3),Background=edge});
        DockPanel.SetDock(pinnedNav,Dock.Top);railBody.Children.Add(pinnedNav);
        railBody.Children.Add(new ScrollViewer{Content=rail,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        readingEditor.ExpandedPreviewChanged+=SetCompact;
        tabs.SelectionChanged+=(_,e)=>{if(ReferenceEquals(e.Source,tabs))PaintNavigation();};
        tabs.SelectedItem=quickPage;
        PaintNavigation();
        Grid.SetRow(workspace,2);shell.Children.Add(workspace);
        var live=new StackPanel{Margin=new Thickness(4)};
        var states=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,FlowDirection=FlowDirection.RightToLeft};
        var probeDetails=Label("",13);
        var probePopup=new System.Windows.Controls.Primitives.Popup{Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen=false,AllowsTransparency=true};
        var probeSheet=new StackPanel{MaxWidth=365,FlowDirection=FlowDirection.RightToLeft};
        probeSheet.Children.Add(Label("تفاصيل اختبار المحرك",16));probeSheet.Children.Add(probeDetails);
        probeSheet.Children.Add(Button("إغلاق",()=>probePopup.IsOpen=false));
        probePopup.Child=Surface(probeSheet,10);
        // Real buttons provide familiar hover, focus and keyboard activation.
        // Each status still uses its original TextBlock so updates remain visible.
        var destinations=new (TextBlock State,string Tag,string Hint,Action Open)[]
        {
            (sourceState,"status-open-source","فتح إعدادات مصدر اللعبة",()=>NavigatePage(0)),
            (targetState,"status-open-screen","فتح إعدادات ربط الشاشة",()=>NavigatePage(3)),
            (overlayState,"status-open-desktop","فتح خيارات طبقة الكمبيوتر",ShowDesktopOptions),
            (connectionBar,"status-open-engine","فتح إعدادات محرك الترجمة",()=>NavigatePage(1)),
            (readState,"status-open-reading","فتح مناطق القراءة",()=>NavigatePage(2)),
            (probeChip,"engine-check-result","تفاصيل اختبار المحرك",()=>{probeDetails.Text=lastEngineCheck;probePopup.IsOpen=true;})
        };
        foreach(var (state,tag,hint,open) in destinations){
            var chipBody=new DockPanel{Margin=new Thickness(2,0,2,0)};
            var point=new System.Windows.Shapes.Ellipse{Width=6,Height=6,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,1,0)};
            point.SetBinding(System.Windows.Shapes.Shape.FillProperty,new System.Windows.Data.Binding("Foreground"){Source=state});
            DockPanel.SetDock(point,Dock.Left);chipBody.Children.Add(point);
            var chevron=new TextBlock{Text="‹",FontSize=14,Margin=new Thickness(1,0,1,0),VerticalAlignment=VerticalAlignment.Center};
            chevron.SetBinding(TextBlock.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=state});
            DockPanel.SetDock(chevron,Dock.Right);chipBody.Children.Add(chevron);
            state.Margin=new Thickness(2,1,2,1);
            state.VerticalAlignment=VerticalAlignment.Center;
            chipBody.Children.Add(state);
            var button=Button("",open);
            button.Tag=tag;button.MinHeight=38;button.FontSize=13;button.Margin=new Thickness(3,0,3,0);
            button.Padding=new Thickness(3,0,3,0);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.BorderBrush=edge;button.Cursor=System.Windows.Input.Cursors.Hand;button.ToolTip=hint;
            button.ContentTemplate=null;button.Content=chipBody;
            button.SetBinding(Control.BackgroundProperty,new System.Windows.Data.Binding("Background"){Source=state});
            button.SetBinding(Control.ForegroundProperty,new System.Windows.Data.Binding("Foreground"){Source=state});
            button.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,new System.Windows.Data.Binding("Text"){Source=state});
            System.Windows.Automation.AutomationProperties.SetHelpText(button,hint);
            if(ReferenceEquals(state,probeChip))probePopup.PlacementTarget=button;
            states.Children.Add(button);
        }

        var watch=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(750)};
        watch.Tick+=(_,_)=>{UpdateConnectionBar();RefreshQuick();};
        var previewWatch=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(125)};
        previewWatch.Tick+=(_,_)=>DrawQuickPreview();
        if(!preview)Loaded+=(_,_)=>{watch.Start();previewWatch.Start();};
        Closed+=(_,_)=>{watch.Stop();previewWatch.Stop();};
        var diagnostics=new DockPanel();
        status.FontSize=12;status.Margin=new Thickness(4,2,4,2);status.Tag="session-status-full";
        // Detailed OCR/pipeline status stays intact, but routine diagnostics no
        // longer duplicate the fixed top status strip and the quick setup steps.
        var livePreview=new StackPanel();livePreview.Children.Add(status);livePreview.Children.Add(timing);livePreview.Children.Add(Card(source));livePreview.Children.Add(Card(translated));
        var details=new Expander{Tag="session-details",Header="تفاصيل الجلسة",MaxWidth=480,MinWidth=118,Content=new ScrollViewer{Content=livePreview,MaxHeight=160,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,PanningMode=PanningMode.VerticalOnly},IsExpanded=false,Foreground=Brushes.White};
        DockPanel.SetDock(details,Dock.Left);diagnostics.Children.Add(details);
        var sessionSummary=new TextBlock{Tag="session-status-summary",FontSize=12,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,1,4,1)};
        void RefreshSessionSummary(){
            string text=status.Text;
            bool routine=string.IsNullOrWhiteSpace(text)||text=="متوقف"||text=="جاهز — افتح مصدر اللعبة أولًا."||
                (!controller.OcrMissing&&controller.IsRunning&&controller.TranslatorStatus==TranslatorStatus.Ready&&text.StartsWith("الترجمة تعمل — ",StringComparison.Ordinal));
            sessionSummary.Text=text;sessionSummary.ToolTip=text;
            sessionSummary.Visibility=routine?Visibility.Collapsed:Visibility.Visible;
        }
        var statusDescriptor=DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock));
        EventHandler statusChanged=(_,_)=>RefreshSessionSummary();
        statusDescriptor.AddValueChanged(status,statusChanged);Closed+=(_,_)=>statusDescriptor.RemoveValueChanged(status,statusChanged);
        RefreshSessionSummary();
        diagnostics.Children.Add(sessionSummary);
        live.Children.Add(diagnostics);
        var statusHeader=Surface(states,3);statusHeader.Margin=new Thickness(0,4,0,0);
        topBar.Children.Add(statusHeader);
        Grid.SetRow(live,3);shell.Children.Add(live);
        Content=shell;UpdateConnectionBar();RefreshQuick();
        DesktopSubtitleOverlay.IsOverlayEnabled = controller.DesktopOverlayEnabled;
        if(!preview)DesktopSubtitleOverlay.Initialize();
        Action<string,string> rejected=(english,arabic)=>{var dialect=ArabicOutputQuality.Accepts(english,arabic)&&ArabicRegister.NeedsRephrase(english,arabic);var reason=dialect?"dialect_output":"untranslated_output";if(recordComparison.IsChecked==true)comparison.Add(new ComparisonEntry(DateTimeOffset.UtcNow,comparisonSession,comparisonGame,comparisonEngine,english,arabic,null,controller.Settings.Region,comparisonLatest,"rejected_output",ArabicRelease.Version,DesktopCaptureStreamSession.SamplingIntervalMs,controller.PreferPlayStation?"PS5":"Xbox",WindowsOcrReader.SelectedLanguage,reason,CommunityCorrections.CurrentRevision,CommunityCorrections.PublicEnabled));logState.Text=dialect?"أعاد المحرك صياغة عامية؛ تُعاد المحاولة بالفصحى. التفاصيل في السجل.":"أعاد المحرك نصًا ناقصًا أو إنجليزيًا؛ تُعاد المحاولة. التفاصيل في السجل.";};
        Action<string,string> discarded=(english,reason)=>{if(recordComparison.IsChecked==true)comparison.Add(new ComparisonEntry(DateTimeOffset.UtcNow,comparisonSession,comparisonGame,comparisonEngine,english,"",null,controller.Settings.Region,comparisonLatest,"discarded",ArabicRelease.Version,DesktopCaptureStreamSession.SamplingIntervalMs,controller.PreferPlayStation?"PS5":"Xbox",WindowsOcrReader.SelectedLanguage,reason,CommunityCorrections.CurrentRevision,CommunityCorrections.PublicEnabled));};
        Action<AreaTrace> areaTrace=entry=>{
            if(controller.IsRunning&&entry.Stage is ("ocr_read" or "translating" or "shown" or "partial")&&!string.IsNullOrWhiteSpace(entry.Source))
                SetReadCard(entry.AreaName);
            if(recordComparison.IsChecked==true)comparison.Add(new ComparisonEntry(DateTimeOffset.UtcNow,comparisonSession,comparisonGame,comparisonEngine,entry.Source,entry.Translation,null,controller.ReadingAreas.FirstOrDefault(a=>a.Id==entry.AreaId)?.Source??new(),comparisonLatest,entry.Stage,ArabicRelease.Version,Error:entry.Error,AreaId:entry.AreaId,AreaName:entry.AreaName,ElapsedMs:entry.ElapsedMs));};
        controller.TranslationRejected+=rejected;controller.LineDiscarded+=discarded;controller.AreaTraceObserved+=areaTrace;Closed+=(_,_)=>{controller.TranslationRejected-=rejected;controller.LineDiscarded-=discarded;controller.AreaTraceObserved-=areaTrace;};
        overlay = (text, ms, box) => {
            UpdateDesktopTarget();
            DesktopSubtitleOverlay.Display(text, ms, controller.Settings.Style with{StackPrevious=false}, box,controller.LastCaptionLineHeight);
            if(recordComparison.IsChecked==true && controller.IsRunning && !string.IsNullOrWhiteSpace(controller.LastTranslation) && !string.IsNullOrWhiteSpace(controller.LastSource)) {
                var queued=comparison.Add(new ComparisonEntry(DateTimeOffset.UtcNow,comparisonSession,comparisonGame,comparisonEngine+(controller.DialogueCardsOnly?" / dialogue-only":" / enabled-cards")+(controller.QuickDialogue?" / quick-dialogue":""),controller.LastSource,controller.LastTranslation,controller.LastPresentationRestored?null:controller.LastLineMetrics,controller.Settings.Region,comparisonLatest,controller.LastPresentationRestored?"restored":controller.LastLineMetrics?.Origin==LineOrigin.Pack?"reviewed_dictionary":"engine_or_cache",ArabicRelease.Version,DesktopCaptureStreamSession.SamplingIntervalMs,controller.PreferPlayStation?"PS5":"Xbox",WindowsOcrReader.SelectedLanguage,RulesRevision:CommunityCorrections.CurrentRevision,PublicCorrections:CommunityCorrections.PublicEnabled));
                logState.Text=comparison.Error ?? (queued?"السجل مفعّل — يحفظ السطور المعروضة وأوقاتها محليًا. لا يشمل زمن البث والتلفزيون.":"ازدحم السجل؛ لم يُحفظ هذا السطر.");
            }
        };
        controller.AreasCleared+=AreaOverlayWindow.ClearAll;
        Action<AreaCaption> desktopCard=caption=>{UpdateDesktopTarget();AreaOverlayWindow.Apply(caption);};
        controller.AreaCaptionShown+=desktopCard;
        renewOverlay=(text,ms,box)=>DesktopSubtitleOverlay.Display(text,ms,controller.Settings.Style with{StackPrevious=false},box,controller.LastCaptionLineHeight);
        controller.LiveSubtitleRenewed+=renewOverlay;controller.LiveSubtitleShown += overlay;controller.LiveCoverShown+=DesktopSubtitleOverlay.Cover;
        controller.SubtitlesCleared += DesktopSubtitleOverlay.Clear;
        controller.VideoFrameObserved+=replay.Push;
        Closed+=(_,_)=>{controller.VideoFrameObserved-=replay.Push;DesktopCaptureStreamSession.ReplayCaptureEnabled=false;replayLifetime.Cancel();if(xboxPlayer is {} player)player.RecordingSound=false;replay.Dispose();replayWindow?.Close();};
        controller.PropertyChanged += Changed;
        start.Click += async (_, _) =>
        {
            if (controller.IsRunning) { controller.Stop();AreaOverlayWindow.ClearAll(); return; }
            if(testingKey||controller.IsStarting)return;
            string? target=(windows.SelectedItem as ComboBoxItem)?.Tag as string;
            if(DirectPs5){if(!controller.HasAccount||controller.Console==null||!GameTranslator.RemotePlay.StreamSession.IsNativeAvailable){status.Text="أكمل اقتران PS5 المباشر وتأكد من وجود المحرك الأصلي.";return;}}
            else if(target==null){status.Text="اختر نافذة البث أولًا.";return;}
            ITextTranslator? quickFallback=engineChoice.SelectedIndex==1&&localFallback.IsChecked==true?ConfiguredQuickMt():null;
            bool hasSavedEngine=HasSavedQuickEngine();
            if(!engineTestPassed&&!hasSavedEngine&&(IsOfflineOpus||controller.Settings.Style.Appearance?.ReviewedOnly!=true)){
                await SaveKey();
                if(!engineTestPassed){
                    if(quickFallback is null)return;
                    try{
                        if(!ArabicOutputQuality.Accepts("Open the door.",await quickFallback.TranslateAsync("Open the door."))){
                            status.Text="QuickMT متصل لكن عينة الترجمة غير صالحة.";
                            return;
                        }
                        status.Text="DeepL غير متاح حاليًا. QuickMT جاهز للترجمة الاحتياطية.";
                    }
                    catch(TranslatorException){status.Text="شغّل QuickMT من الزر العلوي وانتظر Ready، ثم ابدأ الترجمة.";return;}
                }
            }
            if((engineChoice.SelectedIndex==0||engineChoice.SelectedIndex==5)&&!controller.HasGeminiKey || UsesDeepL&&!controller.HasDeepLKey&&quickFallback is null){status.Text="أدخل مفتاح المحرك المختار واحفظه أولًا؛ لن نستبدله بمترجم آخر تلقائيًا.";return;}
            if(engineChoice.SelectedIndex==DeepLGeminiRaceEngine&&!controller.HasGeminiKey){status.Text="احفظ مفتاح Gemini من خيار Gemini أولًا ثم ارجع إلى سباق DeepL وGemini.";return;}
            if(engineChoice.SelectedIndex>=8 && !IsOfflineOpus && !UsesDeepL && string.IsNullOrWhiteSpace(SecureStore.Default.Load<string>(ProviderKeyId))){status.Text="أدخل مفتاح هذا المزوّد واحفظه أولًا.";return;}
            try {
            if(IsLocalModel){try{controller.SessionTranslator=LocalTranslator();}catch{status.Text="شغّل النموذج المحلي أولًا وانتظر Ready، ثم ابدأ القراءة.";return;}}
            else controller.SessionTranslator=engineChoice.SelectedIndex switch
            {
                DeepLRaceEngine or DeepLGeminiRaceEngine=>DeepLRaceTranslator(),
                10 or AzureRaceEngine=>MicrosoftTranslator(SecureStore.Default.Load<string>(ProviderKeyId)!),
                8 or 9=>new AiTranslator(CloudProvider,SecureStore.Default.Load<string>(ProviderKeyId)!,SelectedCloudModel,null,game:LiveServices.DialogueGame),
                7=>new GoogleGtxTranslator(),
                0 or 5 when controller.HasGeminiKey=>controller.CreateSavedGeminiTranslator(),
                1=>controller.HasDeepLKey?controller.CreateSavedDeepLTranslator():quickFallback,
                _=>null
            };
            if(!IsOfflineOpus&&controller.SessionTranslator is {} selectedTranslator)
                controller.SessionTranslator=LiveServices.UseSessionMemory(selectedTranslator,ReferenceEquals(selectedTranslator,quickFallback)?null:quickFallback);
            } catch(Exception error) when(error is ArgumentException or InvalidOperationException){status.Text="راجع إعداد المحرك المختار ومفتاحه قبل بدء الترجمة.";return;}
            start.IsEnabled = false;
            try
            {
                controller.Settings = controller.Settings with
                {
                    SourceLanguage = "en", TargetLanguage = "ar", VideoSource = DirectPs5?VideoSourceType.RemotePlay:VideoSourceType.DesktopScreen,
                    DesktopWindowName = target, Region = controller.Settings.Region,
                    DubbingEnabled = false, Engine = IsOfflineOpus?TranslationEngine.DirectML:UsesDeepL ? TranslationEngine.DeepL : TranslationEngine.Gemini
                };
                comparisonSession=Guid.NewGuid().ToString("N");comparisonEngine=(engineChoice.SelectedItem?.ToString()??"unknown")+(UsesDeepL?" / "+(LiveServices.DeepLModelType??"automatic"):(cloudModel.Visibility==Visibility.Visible?" / "+SelectedCloudModel:""));comparisonGame=LiveServices.DialogueGame;comparisonLatest=controller.PreferLatestDialogue;
                await controller.StartAsync();
            }
            catch (Exception e) { controller.Stop(); status.Text = "تعذر بدء القراءة: " + e.Message; }
            finally { start.IsEnabled = true; }
        };
        Closed += (_, _) =>
        {
            localEngineProcess?.Dispose();
            xboxPlayer?.Close();
            updateCancel.Cancel();
            controller.AreasCleared-=AreaOverlayWindow.ClearAll;
            controller.AreaCaptionShown-=desktopCard;DesktopSubtitleOverlay.PlayerTarget=null;AreaOverlayWindow.ClearAll();
            controller.LiveCoverShown-=DesktopSubtitleOverlay.Cover;controller.LiveSubtitleRenewed-=renewOverlay;controller.LiveSubtitleShown -= overlay; controller.SubtitlesCleared -= DesktopSubtitleOverlay.Clear;
            controller.PropertyChanged -= Changed; DesktopSubtitleOverlay.Clear(); controller.Dispose(); comparison.DisposeAsync().AsTask().GetAwaiter().GetResult();
        };
        RefreshWindows();
    }
    private void ImportPhoneCorrections()
    {
        var picker=new Microsoft.Win32.OpenFileDialog{Title="اختر الحزمة المراجعة المصدّرة من Dex على الجوال",Filter="JSON|*.json"};
        if(picker.ShowDialog(this)!=true)return;
        try{
            var file=new System.IO.FileInfo(picker.FileName);
            if(file.Length>2_000_000)throw new System.IO.InvalidDataException();
            int added=CommunityCorrections.ImportReviewedPhonePack(System.IO.File.ReadAllText(file.FullName));
            status.Text=$"أُضيف {added} تصحيحًا من حزمة الجوال.";
        }catch{
            status.Text="تعذر الاستيراد. صدّر «السطور التي صححتها فقط» من سجل Dex على الجوال.";
        }
    }

    private async Task CheckForUpdate(bool recovery = false)
    {
        if(checkingUpdate||readyInstaller!=null)return;
        if(controller.IsRunning||controller.IsStarting){updateLabel.Text="فحص وتنزيل التحديث مؤجلان إلى ما بعد جلسة اللعب.";if(recovery)restoreLabel.Text="أوقف جلسة الترجمة قبل البحث عن نسخة الاستعادة.";return;}
        if(string.IsNullOrWhiteSpace(ArabicRelease.Repository)){updateLabel.Text="قناة GitHub غير مرتبطة بعد.";return;}
        checkingUpdate=true;updateButton.IsEnabled=true;updateButton.Content="إلغاء الفحص / التنزيل";
        using var operation=CancellationTokenSource.CreateLinkedTokenSource(updateCancel.Token);activeUpdateDownload=operation;
        var previewSelected=controller.PreviewUpdates;
        try {
            updateLabel.Text=recovery?"جارٍ فحص نسخة الاستعادة الموقعة…":"جارٍ فحص توقيع تحديثات Dex…";
            if(recovery)restoreLabel.Text=updateLabel.Text;
            var client=SignedGitHubUpdateClient.ForInstalled(ArabicRelease.Repository,Version.Parse(ArabicRelease.Version),previewSelected,recovery);
            var release=await client.CheckAsync(operation.Token);
            if(release==null){updateLabel.Text=recovery?"لا توجد نسخة استعادة موقعة متوافقة حاليًا؛ إعداداتك محفوظة.":"لا يوجد تحديث أحدث من نسختك — "+ArabicRelease.Version;if(recovery)restoreLabel.Text=updateLabel.Text;return;}
            updateLabel.Text="يتوفر "+release.Version+"؛ جارٍ تنزيل الحزمة الموقعة…";
            var folder=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ArabicGamesLauncher","downloads",release.Version+"-"+Guid.NewGuid().ToString("N"));
            var zip=System.IO.Path.Combine(folder,"update.zip");
            await client.DownloadAsync(release,zip,new Progress<double>(value=>updateLabel.Text=$"تنزيل التحديث {release.Version}: {(int)(value*100)}%"),operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if(previewSelected!=controller.PreviewUpdates)return;
            readyInstaller=new(client,release,zip,previewSelected,recovery);
            updateLabel.Text=recovery?"نسخة الاستعادة "+release.Version+" جاهزة ومتحقق من توقيعها.":"التحديث "+release.Version+" جاهز ومتحقق من توقيعه. ثبته عندما تنتهي من اللعب.";
            if(recovery)restoreLabel.Text=updateLabel.Text;
            updateButton.Content=recovery?"تثبيت نسخة الاستعادة وإعادة التشغيل":"تثبيت التحديث وإعادة التشغيل";
        }
        catch(OperationCanceledException){if(!updateCancel.IsCancellationRequested){updateLabel.Text="أُلغي الفحص أو التنزيل؛ النسخة الحالية محفوظة.";if(recovery)restoreLabel.Text=updateLabel.Text;}}
        catch { updateLabel.Text="تعذر التحقق من توقيع الحزمة أو تنزيلها. لم يُشغّل أي مثبت.";if(recovery)restoreLabel.Text=updateLabel.Text; }
        finally{activeUpdateDownload=null;checkingUpdate=false;updateButton.IsEnabled=true;if(readyInstaller==null)updateButton.Content="فحص التحديث";}
    }

    private string DescribePreviousWindows()
    {
        try{
            var root=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGamesLauncher");
            var pointer=System.IO.Path.Combine(root,"previous.json");
            if(!System.IO.File.Exists(pointer))return "لا توجد نسخة سابقة مسجّلة على هذا الجهاز.";
            using var data=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(pointer));
            if(data.RootElement.TryGetProperty("version",out var version)&&Version.TryParse(version.GetString(),out var parsed))
                return "الإصدار السابق المسجّل: "+parsed;
        }catch{}
        return "توجد نسخة سابقة مسجّلة؛ يتحقق برنامج الاستعادة من صلاحيتها قبل الرجوع.";
    }

    private async Task RestorePreviousWindows(bool demo)
    {
        if(demo){restoreLabel.Text="فحص يدوي لنسخة استعادة موقعة؛ تبقى الإعدادات محفوظة.";return;}
        if(checkingUpdate){restoreLabel.Text="انتظر الفحص الحالي أو ألغِه من زر التحديث.";return;}
        if(readyInstaller is { Recovery:true }){restoreLabel.Text="نسخة الاستعادة الموقعة جاهزة؛ اضغط زر التثبيت.";return;}
        // Only an explicit recovery action can switch a downloaded standard update to recovery.
        readyInstaller=null;
        updateButton.Content="فحص التحديث";
        await CheckForUpdate(recovery:true);
    }

    private void OpenPlayStationPlayer()
    {
        bool currentNative=controller.PreferPlayStation&&controller.NativePlayStationEnabled&&controller.Settings.VideoSource==VideoSourceType.RemotePlay;
        if((controller.IsRunning||controller.IsStarting)&&!currentNative){status.Text="أوقف ترجمة المصدر الحالي أولًا لفتح بث PS5.";return;}
        if(playStationPlayer is {} existing&&currentNative&&controller.HasAccount&&controller.Console is not null){
            existing.WindowState=WindowState.Normal;existing.Activate();return;
        }
        if(!controller.HasAccount||controller.Console is null||!controller.NativePlayStationEnabled)
            if(!TryConfigurePlayStation())return;
        if(!controller.HasAccount||controller.Console is null||!controller.NativePlayStationEnabled)return;
        controller.PreferPlayStation=true;
        if(controller.Settings.VideoSource!=VideoSourceType.RemotePlay)controller.Settings=controller.Settings with{VideoSource=VideoSourceType.RemotePlay};
        try {
            if(!controller.IsRunning&&!controller.IsStarting)controller.StartSourcePreview();
            if(playStationPlayer is null){
                playStationPlayer=new PlayStationPlayerWindow(controller,()=>{WindowState=WindowState.Normal;Activate();}){Owner=this,CaptionsEnabled=controller.DesktopOverlayEnabled};
                playStationPlayer.Closed+=(_,_)=>playStationPlayer=null;playStationPlayer.Show();
            }else{playStationPlayer.WindowState=WindowState.Normal;playStationPlayer.Activate();}
            UpdateConsoleHelp();
        }catch{status.Text="تعذر بدء فيديو PS5؛ تحقق من الاقتران والاتصال من زر PS5 المباشر.";}
    }
    private async Task ClearXboxLogin()
    {
        if(xboxPlayer is not {} player){status.Text="افتح نافذة Xbox أولًا، ثم اختر مسح جلسة Xbox المحلية.";return;}
        if(MessageBox.Show(this,"يتم مسح جلسة Microsoft المحفوظة في متصفح Xbox داخل Dex فقط. ستحتاج إلى تسجيل الدخول مجددًا.","مسح جلسة Xbox",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        controller.Stop();controller.StopSourcePreview();controller.ClearLastFrame();
        status.Text=await player.ClearXboxLoginAsync()?"تم مسح جلسة Xbox المحلية.":"تعذر تأكيد مسح الجلسة؛ أغلق نافذة تسجيل الدخول ثم أعد المحاولة.";
    }

    private void OpenXboxPlayer()
    {
        playStationPlayer?.Close();controller.Stop();controller.PreferPlayStation=false;controller.NativePlayStationEnabled=false;
        if(xboxPlayer is null){xboxPlayer=new XboxPlayerWindow{RecordingSound=replay.Active&&replay.WithSound};xboxPlayer.Closed+=(_,_)=>{xboxPlayer=null;DesktopSubtitleOverlay.PlayerTarget=null;DesktopSubtitleOverlay.Clear();AreaOverlayWindow.ClearAll();};
            xboxPlayer.Deactivated+=(_,_)=>{if(DesktopSubtitleOverlay.PlayerTarget is not null){DesktopSubtitleOverlay.Clear();AreaOverlayWindow.ClearAll();}};
            xboxPlayer.Show();}
        else {xboxPlayer.ResumeAfterRecording();xboxPlayer.WindowState=WindowState.Normal;xboxPlayer.Activate();}
        controller.Settings=controller.Settings with {DesktopWindowName="window:"+XboxPlayerWindow.PlayerTitle,VideoSource=VideoSourceType.DesktopScreen};
        resetWindowPreference=false;RefreshWindows();UpdateConsoleHelp();
    }

    private void OpenReplay(){
        if(replayWindow is {} existing){existing.Activate();return;}
        var panel=new StackPanel{Margin=new Thickness(18),FlowDirection=FlowDirection.RightToLeft};var enabled=new CheckBox{Content="تفعيل حفظ آخر دقيقتين · يبدأ من وقت التفعيل",IsChecked=replay.Active,Foreground=Brushes.White,Margin=new Thickness(4),MinHeight=44};var sound=new CheckBox{Content="تسجيل الفيديو مع صوت الكمبيوتر والبث",IsChecked=!replay.Active||replay.WithSound,IsEnabled=!replay.Active,Foreground=Brushes.White,Margin=new Thickness(4)};var duration=new ComboBox{ItemsSource=new[]{"آخر 30 ثانية","آخر دقيقة","آخر دقيقتين"},SelectedIndex=0,MinHeight=40,Margin=new Thickness(4)};var quality=new ComboBox{ItemsSource=new[]{"1080p","4K · رفع الدقة إذا كان البث أقل"},SelectedIndex=0,MinHeight=40,Margin=new Thickness(4)};var state=Label("شغّل البث أو المعاينة، ثم فعّل الحفظ.",14);var save=Button("حفظ آخر لقطة MP4",()=>{});save.Tag="replay-save";
        enabled.Checked+=(_,_)=>{try{state.Tag=false;replay.CaptureMaxDimension=quality.SelectedIndex==1?3840:1920;replay.Start(sound.IsChecked==true);if(xboxPlayer is {} player)player.RecordingSound=replay.WithSound;DesktopCaptureStreamSession.ReplayCaptureEnabled=true;sound.IsEnabled=false;}catch{enabled.IsChecked=false;state.Text="تعذر بدء مخزن التسجيل. تحقق من المساحة المتاحة.";}};enabled.Unchecked+=(_,_)=>{replay.Stop();if(xboxPlayer is {} player)player.RecordingSound=false;DesktopCaptureStreamSession.ReplayCaptureEnabled=false;sound.IsEnabled=true;};
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};timer.Tick+=(_,_)=>{if(save.IsEnabled&&state.Tag is not true)state.Text=(replay.Active?$"التسجيل مفعّل · المتوفر تقريبًا {replay.BufferedSeconds:0} ثانية.":"التسجيل موقوف.")+(replay.Active&&replay.WithSound&&!replay.AudioCaptured&&replay.BufferedSeconds>3?"\nلم تصل إشارة صوت بعد؛ تأكد من صوت المصدر على الكمبيوتر.":"")+(replay.AudioError is {} error?"\n"+error:"")+(replay.CaptureError is {} captureError?"\n"+captureError:"");};timer.Start();
        save.Click+=async(_,_)=>{var dialog=new Microsoft.Win32.SaveFileDialog{Filter="MP4 video (*.mp4)|*.mp4",DefaultExt=".mp4",FileName="ArabicGames-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",System.Globalization.CultureInfo.InvariantCulture)+".mp4",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),OverwritePrompt=true};if(dialog.ShowDialog()!=true)return;save.IsEnabled=false;state.Tag=true;try{state.Text="جارٍ تجهيز الفيديو…";double seconds=await replay.SaveAsync(dialog.FileName,new[]{30,60,120}[Math.Max(0,duration.SelectedIndex)],quality.SelectedIndex==1,replayLifetime.Token);state.Text=$"حُفظ المقطع · {seconds:0.0} ثانية.";}catch(OperationCanceledException){state.Text="أُلغي حفظ المقطع.";}catch(Exception error){state.Text="تعذر حفظ المقطع: "+error.Message;}finally{save.IsEnabled=true;}};
        panel.Children.Add(Label("تسجيل فيديو Remote Play",23));panel.Children.Add(enabled);panel.Children.Add(sound);panel.Children.Add(Label("يشغّل صوت Xbox المدمج أثناء التسجيل ويعيد الكتم بعد إيقافه. للمصادر الخارجية، يجب أن يصل صوت البث إلى الكمبيوتر. التسجيل لا يستخدم الميكروفون.",13));panel.Children.Add(duration);panel.Children.Add(quality);panel.Children.Add(Label("احفظ 30 ثانية أو دقيقة أو دقيقتين من الفيديو الذي وصل بعد التفعيل. جودة الإخراج لا تضيف تفاصيل غير موجودة في البث. إيقاف الحفظ يعيد معدل الالتقاط السابق.",14));panel.Children.Add(save);panel.Children.Add(state);
        var window=new Window{Title="تسجيل البث",Owner=this,Width=510,Height=510,Content=panel,Background=new SolidColorBrush(Color.FromRgb(22,28,40)),WindowStartupLocation=WindowStartupLocation.CenterOwner};replayWindow=window;window.Closed+=(_,_)=>{timer.Stop();replayWindow=null;};window.Show();
    }
    private async Task PauseXboxForRecording(){if(xboxPlayer is null){status.Text="إن كان المصدر متصفحًا خارجيًا، أغلق جلسة Remote Play هناك ثم جرّب زر المشاركة. هذا الخيار يحرر البث المدمج فقط.";return;}controller.Stop();controller.StopSourcePreview();controller.ClearLastFrame();await xboxPlayer.PauseForRecordingAsync();xboxPlayer.Close();xboxPlayer=null;status.Text="تحرير Remote Play للتسجيل (تجريبي): جرّب زر المشاركة في Xbox الآن. الترجمة متوقفة لغياب المصدر. للعودة اضغط فتح البث داخل التطبيق ثم ابدأ الترجمة. للتسجيل والترجمة معًا استخدم مصدر كرت التقاط/OBS دون Remote Play.";}

    private async Task InstallReadyUpdate()
    {
        if(checkingUpdate||controller.IsRunning||controller.IsStarting||readyInstaller is not {} pending)return;
        if(pending.PreviewSelected!=controller.PreviewUpdates){readyInstaller=null;updateButton.Content="فحص التحديث";return;}
        checkingUpdate=true;updateButton.IsEnabled=true;updateButton.Content="إلغاء التحقق والتثبيت";
        using var operation=CancellationTokenSource.CreateLinkedTokenSource(updateCancel.Token);activeUpdateDownload=operation;
        try{
            // Keep the exact archive locked against writes while it is reverified and extracted.
            await using var held=new System.IO.FileStream(pending.Zip,System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.Read);
            await pending.Client.VerifyArchiveAsync(pending.Release,pending.Zip,operation.Token);
            var folder=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(pending.Zip)!,"stage-"+Guid.NewGuid().ToString("N"));
            await Task.Run(()=>GitHubUpdateClient.Extract(pending.Zip,folder),operation.Token);
            var small=pending.Release.Artifact.Asset.EndsWith("-Update.zip",StringComparison.Ordinal);
            var installer=System.IO.Path.Combine(folder,small?"Reading-Fix.ps1":"Install.ps1");
            if(!System.IO.File.Exists(installer))throw new System.IO.InvalidDataException("Signed installer missing.");
            operation.Token.ThrowIfCancellationRequested();
            if(!ReferenceEquals(readyInstaller,pending)||pending.PreviewSelected!=controller.PreviewUpdates||controller.IsRunning||controller.IsStarting)return;
            RunUpdateInstaller(installer);
        }
        catch(OperationCanceledException){updateLabel.Text="أُلغي تثبيت التحديث: النسخة الحالية محفوظة.";}
        catch{readyInstaller=null;updateLabel.Text="تعذر إعادة التحقق من الحزمة الموقعة أو تشغيل المثبت. أعد الفحص؛ النسخة الحالية محفوظة.";}
        finally{activeUpdateDownload=null;checkingUpdate=false;updateButton.IsEnabled=true;if(readyInstaller==null)updateButton.Content="فحص التحديث";}
    }

    private void RunUpdateInstaller(string installer)
    {
        var process=new System.Diagnostics.ProcessStartInfo("powershell.exe"){UseShellExecute=false};
        foreach(var argument in new[]{"-NoProfile","-ExecutionPolicy","Bypass","-File",installer})process.ArgumentList.Add(argument);
        if(System.IO.Path.GetFileName(installer)=="Reading-Fix.ps1"){
            process.ArgumentList.Add("-BasePath");process.ArgumentList.Add(AppContext.BaseDirectory);
        }
        using var launched=System.Diagnostics.Process.Start(process)??throw new InvalidOperationException("Installer did not start.");
        Close();
    }

    private void ChooseEngine()
    { engineTestPassed=false;engineProbe=ProbeState.Untested;lastEngineCheck="لم يُختبر المحرك المختار بعد.";key.Clear();controller.Stop();UpdateConnectionBar();controller.ArabicEngineChoice=UsesDeepL?1:engineChoice.SelectedIndex;controller.DeepLRaceEnabled=UsesDeepLRace;controller.DeepLRaceWithGemini=engineChoice.SelectedIndex==DeepLGeminiRaceEngine;LiveServices.GeminiModel=engineChoice.SelectedIndex==5?"gemini-3.5-flash-lite":null;controller.SessionTranslator=null;controller.Settings=controller.Settings with {Engine=IsOfflineOpus?TranslationEngine.DirectML:UsesDeepL?TranslationEngine.DeepL:TranslationEngine.Gemini};RefreshCloudModels(); }
    private bool IsLocalModel => engineChoice.SelectedIndex is >=2 and <=4 or 6 or OfflineOpusEngine;
    private string LocalModel => engineChoice.SelectedIndex==6?"hy-mt": engineChoice.SelectedIndex==3?"jisr-msa":engineChoice.SelectedIndex==4?"jisr-saudi":"quickmt";
    private static string LocalTokenPath()=>System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".arabicgames","local-token.txt");
    private ITextTranslator LocalTranslator()=>IsOfflineOpus?OfflineArabicModel.Default.CreateTranslator():new LocalBridgeTranslator(LocalModel,System.IO.File.ReadAllText(LocalTokenPath()).Trim());
    private static ITextTranslator? ConfiguredQuickMt()
    {
        try {
            var token=System.IO.File.ReadAllText(LocalTokenPath()).Trim();
            return token.Length>0?new LocalBridgeTranslator("quickmt",token):null;
        }
        catch(Exception error) when(error is System.IO.IOException or UnauthorizedAccessException){return null;}
    }
    private static string LocalError(Exception error) => error switch {
        System.Net.Http.HttpRequestException {StatusCode:System.Net.HttpStatusCode.BadRequest} => "اسم النموذج لا يطابق الخادم. أغلق نافذة المحرك السابق وشغّل المحرك المختار من البرنامج.",
        System.Net.Http.HttpRequestException {StatusCode:System.Net.HttpStatusCode.Unauthorized} => "رمز الربط المحلي لا يطابق الخادم. أعد تشغيل المحرك والبرنامج تحت مستخدم Windows نفسه.",
        System.Net.Http.HttpRequestException {StatusCode:System.Net.HttpStatusCode.InternalServerError} => "المحرك متصل لكن توليد الترجمة فشل. جرّب جملة أقصر أو محركًا آخر.",
        System.Net.Http.HttpRequestException {StatusCode:System.Net.HttpStatusCode.ServiceUnavailable} => "المحرك ينفذ طلبًا سابقًا. انتظر ثم أعد الاختبار.",
        OperationCanceledException => "تجاوزت الترجمة مهلة الانتظار. انتظر انتهاء الطلب ثم جرّب؛ قد يكون النموذج أثقل على جهازك.",
        System.IO.FileNotFoundException => "ملف الربط المحلي غير موجود. شغّل المحرك أولًا وانتظر Ready.",
        _ => "تعذر الاتصال بالمحرك المحلي. اترك نافذته مفتوحة وتأكد من ظهور Ready." };
    private void StartLocalModel()
    {
        if(testingKey||controller.IsStarting||controller.IsRunning){
            status.Text="أوقف جلسة الترجمة قبل تغيير المحرك المحلي.";
            return;
        }
        if(IsOfflineOpus){
            var dialog=new OfflineArabicModelDialog(this);
            if(dialog.ShowDialog()==true&&dialog.Sample is {} sample){
                EngineSuccess(sample);UpdateConnectionBar();
            }
            return;
        }
        var launcher=System.IO.Path.Combine(AppContext.BaseDirectory,"local-engine","Start-Local.cmd");
        if(!System.IO.File.Exists(launcher)){
            status.Text="ملفات المحرك المحلي غير مكتملة. استخدم مثبت Dex الكامل.";
            return;
        }
        var model=IsLocalModel?LocalModel:"quickmt";
        try{
            if(localEngineProcess is {HasExited:false}){
                status.Text=runningLocalModel==model
                    ?$"{model} يعمل أو جارٍ تجهيزه. اضغط بدء الترجمة عند ظهور Ready."
                    :$"المحرك {runningLocalModel} يعمل. أغلق نافذته قبل تشغيل {model}.";
                return;
            }
            localEngineProcess?.Dispose();
            localEngineProcess=null;
            var options=new System.Diagnostics.ProcessStartInfo(launcher,model)
                {UseShellExecute=true,WorkingDirectory=System.IO.Path.GetDirectoryName(launcher)!};
            localEngineProcess=System.Diagnostics.Process.Start(options)
                ??throw new InvalidOperationException("Local engine did not start.");
            runningLocalModel=model;
            if(!IsLocalModel&&!(engineChoice.SelectedIndex==1&&SecureStore.Default.Load<bool>("deepl-quickmt-fallback")))engineChoice.SelectedIndex=2;
            status.Text=$"بدأ تشغيل {model}. عند ظهور Ready اضغط بدء الترجمة. قد ينزّل التشغيل الأول ملفات النموذج.";
        }catch{
            status.Text="تعذر تشغيل المحرك المحلي. تحقق من ملفات مثبت Dex.";
        }
    }
    private bool HasSavedQuickEngine()=>UsesDeepL?controller.HasDeepLKey&&(engineChoice.SelectedIndex!=DeepLGeminiRaceEngine||controller.HasGeminiKey)
        :engineChoice.SelectedIndex is 0 or 5?controller.HasGeminiKey
        :IsOfflineOpus?false
        :engineChoice.SelectedIndex>=8?!string.IsNullOrWhiteSpace(SecureStore.Default.Load<string>(ProviderKeyId))
        :engineChoice.SelectedIndex==7;
    private void MarkProbeRejection(OnlineKeyState state)
    {
        if(state is OnlineKeyState.Invalid or OnlineKeyState.ModelRejected)engineProbe=ProbeState.Rejected;
    }

    private async Task SaveKey(){
        if(testingKey)return;engineTestPassed=false;testingKey=true;engineProbe=ProbeState.Running;lastEngineCheck="جارٍ اختبار المحرك…";UpdateConnectionBar();start.IsEnabled=false;testEngine.IsEnabled=false;azureRegion.IsEnabled=false;engineChoice.IsEnabled=false;cloudModel.IsEnabled=false;deepLMode.IsEnabled=false;key.IsEnabled=false;
        try{await SaveKeyCore();}finally{
            if(engineProbe==ProbeState.Running)engineProbe=ProbeState.Failed;
            testingKey=false;UpdateConnectionBar();start.IsEnabled=true;testEngine.IsEnabled=true;azureRegion.IsEnabled=true;engineChoice.IsEnabled=true;cloudModel.IsEnabled=true;deepLMode.IsEnabled=true;key.IsEnabled=true;}
    }
    private void EngineSuccess(string? sample=null){
        if(sample!=null&&!ArabicOutputQuality.Accepts("Open the door.",sample)){engineTestPassed=false;engineProbe=ProbeState.Rejected;lastEngineCheck="وصل رد من المحرك لكنه ليس ترجمة عربية صالحة. أعد الاختبار أو اختر محركًا آخر.";return;}
        engineTestPassed=true;engineProbe=ProbeState.Passed;lastEngineCheck="✓ نجح اختبار محرك الترجمة — أصبح جاهزًا لترجمة نص اللعبة. هذا لا يختبر ظهور النص على الشاشة."+(sample is null?"":"\nالعينة: «"+sample.Trim()+"»");
    }
    private ITextTranslator MicrosoftTranslator(string credential)
    {
        var microsoft=new AzureTranslator(credential,azureRegion.Text);
        return engineChoice.SelectedIndex==AzureRaceEngine?new FirstArabicTranslator(microsoft,new GoogleGtxTranslator()):microsoft;
    }

    private FirstArabicTranslator DeepLRaceTranslator() =>
        engineChoice.SelectedIndex==DeepLGeminiRaceEngine
            ?new(controller.CreateSavedDeepLTranslator(),controller.CreateSavedGeminiTranslator(),"DeepL","Gemini Flash")
            :new(controller.CreateSavedDeepLTranslator(),new GoogleGtxTranslator(),"DeepL");

    private async Task TestRaceAsync(FirstArabicTranslator race)
    {
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var result=await race.TranslateWithProviderAsync("Open the door.");
        EngineSuccess(result.Text);
        if(engineTestPassed)lastEngineCheck+=$" · أول رد صالح: {result.Provider} ({watch.ElapsedMilliseconds} ms)";
    }

    private async Task SaveKeyCore()
    {
        if(UsesAzure){
            try {
                var value=string.IsNullOrWhiteSpace(key.Password)?SecureStore.Default.Load<string>(ProviderKeyId):key.Password.Trim();
                if(string.IsNullOrWhiteSpace(value)){lastEngineCheck="أدخل مفتاح مورد Azure Translator مرة واحدة.";return;}
                var translator=MicrosoftTranslator(value);
                SecureStore.Default.Save(ProviderKeyId,value);SecureStore.Default.Save("arabic-azure-region",azureRegion.Text.Trim());key.Clear();
                lastEngineCheck="مفتاح Azure محفوظ؛ جارٍ اختبار الترجمة…";
                if(translator is FirstArabicTranslator race)await TestRaceAsync(race);
                else EngineSuccess(await translator.TranslateAsync("Open the door."));
            }catch(TranslatorException error){if(error.Status is TranslatorStatus.KeyRejected or TranslatorStatus.ModelRejected or TranslatorStatus.OutputRejected)engineProbe=ProbeState.Rejected;lastEngineCheck="المفتاح محفوظ. اختبار المحرك: "+error.Status+". عند الرفض تأكد من مفتاح مورد Translator ومنطقته؛ عند الحصة أو تعذر الخدمة أعد المحاولة لاحقًا.";}
             catch(ArgumentException){lastEngineCheck="تحقق من المفتاح ومنطقة Azure: حروف إنجليزية وأرقام وشرطة فقط، أو فارغة للمورد العالمي.";}
             catch{lastEngineCheck="تعذر حفظ أو اختبار Azure. لا تعاود إدخال المفتاح إن كان محفوظًا.";}return;
        }
        if(IsOfflineOpus){
            try{
                if(!OfflineArabicModel.Default.Installed){lastEngineCheck="اختر تنزيل وتجهيز OPUS-MT أولًا (242.4 MB). لا ينزّل التطبيق النموذج تلقائيًا.";return;}
                EngineSuccess(await LocalTranslator().TranslateAsync("Open the door."));
            }catch(TranslatorException error) when(error.Status==TranslatorStatus.NeedsDownload){lastEngineCheck="ملفات OPUS-MT غير مكتملة أو تالفة. اختر تنزيل / إصلاح النموذج.";}
             catch{lastEngineCheck="تعذر اختبار OPUS-MT محليًا. جرّب التحقق من الملفات وإصلاحها، ثم أعد الاختبار.";}
            return;
        }
        if(engineChoice.SelectedIndex>=8&&!UsesDeepL){
            try {
                var value=string.IsNullOrWhiteSpace(key.Password)?SecureStore.Default.Load<string>(ProviderKeyId):key.Password.Trim();
                if(string.IsNullOrWhiteSpace(value)){lastEngineCheck="أدخل مفتاح هذا المزوّد مرة واحدة.";return;}
                SecureStore.Default.Save(ProviderKeyId,value);key.Clear();lastEngineCheck="حُفظ المفتاح بتشفير Windows؛ جارٍ اختبار النموذج…";
                var result=await AiTranslator.TestAsync(CloudProvider,value,SelectedCloudModel);
                if(result.State==OnlineKeyState.Valid)EngineSuccess(result.Sample);
                else {MarkProbeRejection(result.State);lastEngineCheck="لم ينجح اختبار المحرك: "+result.State+". المفتاح محفوظ؛ تحقق من الحصة والاتصال واسم النموذج.";}
            }catch{lastEngineCheck="تعذر حفظ المفتاح أو اختبار النموذج؛ تحقق من الاتصال والمزوّد.";}return;
        }
        if(engineChoice.SelectedIndex==7){lastEngineCheck="جارٍ اختبار Google بدون مفتاح…";try{EngineSuccess(await new GoogleGtxTranslator().TranslateAsync("Open the door."));}catch{lastEngineCheck="تعذر اختبار Google. تحقق من الإنترنت أو جرّب لاحقًا.";}return;}
        if(IsLocalModel){try{var sample=await LocalTranslator().TranslateAsync("Open the door.");EngineSuccess(sample);}catch(Exception error){lastEngineCheck=LocalError(error);}return;}
        if (string.IsNullOrWhiteSpace(key.Password) && !(UsesDeepL?controller.HasDeepLKey:controller.HasGeminiKey)) { lastEngineCheck = "أدخل المفتاح مرة واحدة؛ لا يوجد مفتاح محفوظ لهذا المحرك."; return; }
        lastEngineCheck = "جارٍ اختبار المفتاح؛ قد يستغرق الطلب الأول حتى 25 ثانية…";
        try
        {
            var result = UsesDeepL ? (string.IsNullOrWhiteSpace(key.Password)?await controller.CheckDeepLKeyAsync():await controller.SetDeepLKeyAsync(key.Password)) : (string.IsNullOrWhiteSpace(key.Password)?await controller.TestSavedGeminiKeyAsync():await controller.SetGeminiKeyAsync(key.Password,persistUnverified:true));
            MarkProbeRejection(result.State);
            bool saved=result.State==OnlineKeyState.Valid;
            if(saved)key.Clear();
            if(saved&&UsesDeepL){
                try{
                    if(engineChoice.SelectedIndex==DeepLGeminiRaceEngine&&!controller.HasGeminiKey){
                        lastEngineCheck="حُفظ مفتاح DeepL. احفظ مفتاح Gemini من خيار Gemini، ثم ارجع واختبر السباق.";return;
                    }
                    if(UsesDeepLRace)await TestRaceAsync(DeepLRaceTranslator());
                    else EngineSuccess(await controller.TestSavedDeepLTranslationAsync());
                }
                catch(TranslatorException error){if(error.Status is TranslatorStatus.KeyRejected or TranslatorStatus.ModelRejected or TranslatorStatus.OutputRejected)engineProbe=ProbeState.Rejected;lastEngineCheck="المفتاح محفوظ لكن اختبار وضع DeepL فشل: "+error.Status+". إذا كان الوضع غير مدعوم اختر تلقائيًا وأعد الاختبار.";}
                catch{lastEngineCheck="مفتاح DeepL محفوظ؛ تعذر اختبار الترجمة الآن. جرّب الوضع التلقائي أو أعد المحاولة لاحقًا.";}
                return;
            }
            if(saved){EngineSuccess();return;}
            if(UsesDeepL){lastEngineCheck=result.State switch{
                OnlineKeyState.QuotaExceeded=>"DeepL: وصل الحساب إلى حد الحصة أو الإنفاق."+(result.Limit>0?$" الاستخدام: {result.Used:N0} / {result.Limit:N0} حرف.":" راجع Usage وحد الإنفاق في DeepL API.")+(result.DetailCode is {} code?$" ({code})":""),
                OnlineKeyState.RateLimited=>"DeepL: طلبات كثيرة مؤقتًا (429)، لا يعني نفاد الحصة. انتظر قليلًا ثم أعد الاختبار.",
                OnlineKeyState.Invalid=>"DeepL: المفتاح مرفوض. تحقق من مفتاح DeepL API للحساب الصحيح.",
                _=>"تعذر الاتصال بـDeepL: "+result.State+(result.DetailCode is {} detail?$" ({detail})":"")};return;}
            lastEngineCheck= (controller.HasGeminiKey && !UsesDeepL?"المفتاح محفوظ. نتيجة الاتصال: ":"نتيجة الاختبار: ")+result.State+(!UsesDeepL?"\n"+LiveServices.LastKeyCheckDetail:"");
        }
        catch { lastEngineCheck = "تعذر الاتصال بالمحرك المختار. المفتاح ما زال في الخانة."; }
    }
    private void UpdateConsoleHelp()
    {
        if(capturePicker!=null)capturePicker.Visibility=DirectPs5?Visibility.Collapsed:Visibility.Visible;
        sourceInstruction.Text=DirectPs5?"PS5 مباشر: أكمل الاقتران ثم اختر المحرك وابدأ الترجمة؛ لا تختار نافذة فيديو.":"فعّل النص الإنجليزي في اللعبة، وافتح البث ثم اختر نافذته.";
        consoleHelp.Text=DirectPs5?"PS5 مباشر: تسجيل Sony بالثانوي، اكتشاف الجهاز ورمز الاقتران داخل المترجم. الأساسي للعبة واليد؛ لا تحتاج فتح Sony Remote Play أو نافذة فيديو خارجية.":controller.PreferPlayStation
            ? "مصدر PS5: فعّل Settings > System > Remote Play > Enable Remote Play في الجهاز. افتح PS Remote Play على Windows وسجّل الدخول بحسابك الرسمي، ثم اختر PS5 وانتظر الفيديو. اضغط تحديث النوافذ إذا لم تُحدّد نافذته. ربط التلفزيون والمحركات كما هما؛ هذا ليس اتصالًا أصليًا داخل المترجم."
            : "مصدر Xbox: افتح جلسة Remote Play الرسمية واختر نافذة الفيديو. العب على HDMI مباشرة واجعل البث للقراءة فقط إذا رغبت.";
    }
    private void ConfigurePlayStation()=>TryConfigurePlayStation();
    private bool TryConfigurePlayStation()
    {
        if(controller.IsRunning||controller.IsStarting){status.Text="أوقف الترجمة أولًا قبل تغيير اقتران PS5.";return false;}
        // The wizard may be cancelled. Don't stop another preview or select PS5
        // until the explicit use-PS5 confirmation returns true.
        if(new NativePlayStationWindow(controller){Owner=this}.ShowDialog()!=true)return false;
        controller.StopSourcePreview();controller.PreferPlayStation=true;controller.NativePlayStationEnabled=true;UpdateConsoleHelp();
        return true;
    }
    private void LaunchPlayStation()
    {
        controller.Stop();controller.PreferPlayStation=true;controller.NativePlayStationEnabled=false;resetWindowPreference=true;UpdateConsoleHelp();
        var paths=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)}
            .Select(root=>System.IO.Path.Combine(root,"Sony","PS Remote Play","RemotePlay.exe"));
        var installed=paths.FirstOrDefault(System.IO.File.Exists);
        try {
            if(installed!=null)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(installed){UseShellExecute=true});
            else OpenUrl("https://www.playstation.com/en-us/remote-play/");
        }catch{status.Text="افتح PS Remote Play يدويًا ثم اضغط تحديث النوافذ.";}
        RefreshWindows();
        var retry=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        retry.Tick+=(_,_)=>{retry.Stop();if(!controller.IsRunning)RefreshWindows();};retry.Start();
    }
    private void RefreshWindows()
    {
        var old=resetWindowPreference?null:(windows.SelectedItem as ComboBoxItem)?.Tag as string??controller.Settings.DesktopWindowName;
        resetWindowPreference=false;windows.Items.Clear();
        var titles=WindowCaptureService.GetTopLevelWindowTitles();string? detected=null;
        if(controller.PreferPlayStation)foreach(var processName in new[]{"RemotePlay","chiaki","chiaki-ng"}){
            foreach(var process in System.Diagnostics.Process.GetProcessesByName(processName)){
                using(process){try{if(!string.IsNullOrWhiteSpace(process.MainWindowTitle)){detected=process.MainWindowTitle;break;}}catch{}}
            }
            if(detected!=null)break;
        }
        var preferred=ConsoleWindowSelection.Pick(titles,controller.PreferPlayStation,detected);
        foreach(var title in titles){
            var item=new ComboBoxItem{Content=title,Tag="window:"+title};windows.Items.Add(item);
            if((string)item.Tag==old||old==null&&title==preferred)windows.SelectedItem=item;
        }
        foreach(var monitor in WindowCaptureService.GetDisplayMonitors()){
            var item=new ComboBoxItem{Content="الشاشة كاملة: "+monitor.Name,Tag="monitor:"+monitor.Index};windows.Items.Add(item);if((string)item.Tag==old)windows.SelectedItem=item;
        }
    }
    private static string EngineStatus(TranslatorStatus value)=>value switch{TranslatorStatus.OutputRejected=>"لم تُقبل ترجمة آخر نص حوار؛ حالة البطاقات أسفل كل بطاقة",TranslatorStatus.ServiceBusy=>"المحرك مشغول",TranslatorStatus.EngineFailed=>"خطأ في تشغيل المحرك",TranslatorStatus.ServiceUnreachable=>"الخدمة غير متاحة / انتهت المهلة",TranslatorStatus.ModelRejected=>"النموذج الجاري لا يطابق الاختيار",TranslatorStatus.KeyRejected=>"المفتاح أو رمز الربط مرفوض",_=>value.ToString()};
    private void SetReadCard(string? name)
    {
        if(string.IsNullOrWhiteSpace(name)||name==readCard)return;
        readCard=name;
        PaintState(readState,"آخر بطاقة قرأت: "+name,Color.FromRgb(151,195,255),Color.FromRgb(26,47,68));
    }

    private static void PaintState(TextBlock text,string value,Color foreground,Color background)
    {
        if(text.Text==value&&text.Background is SolidColorBrush existing&&existing.Color==background)return;
        text.Text=value;
        text.Foreground=new SolidColorBrush(foreground);
        text.Background=new SolidColorBrush(background);
        text.Padding=new Thickness(1,3,1,3);
        text.MaxWidth=260;
        text.FontWeight=FontWeights.SemiBold;
        text.ToolTip=value;
    }

    private void ShowFirstRunGuide(TabControl tabs,TabItem readingTab,Action openXbox,Action openPs,Action verifySource,Func<bool?> showsDesktop,Action<bool> setDesktop)
    {
        var window=new Window{Owner=this,Title="أهلًا في Dex",Width=1000,Height=615,MinWidth=670,MinHeight=480,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,FlowDirection=FlowDirection.RightToLeft,
            Background=Background,Foreground=Foreground,FontFamily=FontFamily};
        window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});
        var basePanel=new DockPanel{Margin=new Thickness(16)};window.Content=basePanel;
        var steps=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
        DockPanel.SetDock(steps,Dock.Top);basePanel.Children.Add(steps);
        var stageLabels=new[]{Label("١ اختر المصدر"),Label("٢ اربط الجهاز"),Label("٣ اختر مكان العرض")};
        foreach(var item in stageLabels){item.TextAlignment=TextAlignment.Center;steps.Children.Add(item);}
        var panels=new Grid{Margin=new Thickness(0,10,0,6)};
        panels.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star)});
        panels.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        basePanel.Children.Add(panels);
        var picker=new StackPanel{Margin=new Thickness(14)};
        var backdrop=new SolidColorBrush(Color.FromRgb(19,37,49));var border=new SolidColorBrush(Color.FromRgb(48,76,92));
        Border Frame(UIElement child)=>new(){Child=child,Background=backdrop,BorderBrush=border,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14)};
        panels.Children.Add(Frame(new ScrollViewer{Content=picker,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
        var identity=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(18)};
        identity.Children.Add(new Image{Source=Icon,Width=94,Height=94,Margin=new Thickness(0,0,0,15)});
        var name=Label("من اللعبة إلى العربي",22);name.TextAlignment=TextAlignment.Center;identity.Children.Add(name);
        var box=Frame(identity);box.Margin=new Thickness(10,0,0,0);Grid.SetColumn(box,1);panels.Children.Add(box);
        var platforms=new[]{"إكس بوكس","بلايستيشن","ويندوز ونافذة خارجية"};
        int selected=0,stage=0;long frameCheckAfter=0;
        var ready=Label("بانتظار وصول الصورة",15);
        var advance=new Button{Content="متابعة لمكان العرض",Margin=new Thickness(4),MinHeight=42};
        advance.Click+=(_,_)=>{stage=2;Render();};
        var ticker=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
        ticker.Tick+=(_,_)=>{
            bool hasImage=frameCheckAfter>0&&controller.LastFrame is not null&&frameObservedAt>=frameCheckAfter;
            ready.Text=hasImage?"متصل · وصلت الصورة من المصدر":"بانتظار وصول الصورة · افتح البث ثم ارجع";
            advance.IsEnabled=hasImage;
        };
        window.Closed+=(_,_)=>ticker.Stop();ticker.Start();
        Button Step(string text,Action click)=>Button(text,click);
        void Render(){
            picker.Children.Clear();
            for(int i=0;i<stageLabels.Length;i++)stageLabels[i].Foreground=i==stage?new SolidColorBrush(Color.FromRgb(159,234,180)):Brushes.LightSlateGray;
            if(stage==0){
                picker.Children.Add(Label("وش مصدر اللعبة؟",24));
                picker.Children.Add(Label("اختر جهازك، وبعدها نعرض خطوات الربط الخاصة فيه فقط.",15));
                var options=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
                for(int i=0;i<platforms.Length;i++){
                    int index=i;var tile=Step(platforms[i],()=>{selected=index;Render();});tile.MinHeight=78;
                    if(index==selected){tile.Background=new SolidColorBrush(Color.FromRgb(28,71,55));tile.BorderBrush=new SolidColorBrush(Color.FromRgb(102,174,139));}
                    options.Children.Add(tile);
                }
                picker.Children.Add(options);
                picker.Children.Add(Step("متابعة الربط",()=>{stage=1;Render();}));
            }else if(stage==1){
                picker.Children.Add(Label("اربط مصدر اللعبة · "+platforms[selected],24));
                picker.Children.Add(Label("١ افتح الربط أو نافذة اللعب. ٢ تحقق من وصول الصورة.",15));
                picker.Children.Add(Step(selected==2?"اختيار النافذة في صفحة مصدر اللعبة":"فتح الربط والبث",()=>{
                    tabs.SelectedIndex=0;
                    if(selected==2){window.Close();return;}
                    frameCheckAfter=Environment.TickCount64;
                    if(selected==0)openXbox();else openPs();
                }));
                picker.Children.Add(Step("تحقق من الصورة دون بدء الترجمة",()=>{frameCheckAfter=Environment.TickCount64;verifySource();}));
                picker.Children.Add(ready);advance.IsEnabled=false;picker.Children.Add(advance);
                picker.Children.Add(Step("اختيار مكان العرض الآن، والربط لاحقًا",()=>{stage=2;Render();}));
            }else{
                picker.Children.Add(Label("وين تبي تظهر الترجمة؟",24));
                var screen=new CheckBox{Content="إظهار الترجمة على الكمبيوتر",IsChecked=showsDesktop(),Margin=new Thickness(6),MinHeight=40};
                picker.Children.Add(screen);
                picker.Children.Add(Step("حفظ وفتح منطقة القراءة",()=>{setDesktop(screen.IsChecked==true);tabs.SelectedItem=readingTab;window.Close();}));
                picker.Children.Add(Step("خيارات التلفزيون أو الجوال",()=>{setDesktop(screen.IsChecked==true);tabs.SelectedIndex=3;window.Close();}));
            }
            if(stage>0)picker.Children.Add(Step("رجوع",()=>{stage--;Render();}));
            picker.Children.Add(Step("تخطي الإعداد الآن",window.Close));
        }
        Render();window.Show();
    }

    private void UpdateConnectionBar()
    {
        var ok=Color.FromRgb(159,234,180);var okBg=Color.FromRgb(25,51,43);
        var neutral=Color.FromRgb(190,206,218);var neutralBg=Color.FromRgb(30,47,60);
        var warn=Color.FromRgb(255,213,152);var warnBg=Color.FromRgb(56,43,31);
        var bad=Color.FromRgb(255,173,171);var badBg=Color.FromRgb(57,36,44);
        bool recent=controller.LastFrame is not null&&Environment.TickCount64-frameObservedAt<=3000;
        bool sourceFailed=controller.IsRunning&&hasObservedFrame&&!recent;
        PaintState(sourceState,recent?"المصدر: الصورة تصل":sourceFailed?"المصدر: توقفت الصورة":"المصدر: بانتظار الصورة",recent?ok:sourceFailed?bad:warn,recent?okBg:sourceFailed?badBg:warnBg);
        bool tv=controller.TvClients>0;
        PaintState(targetState,tv?$"الشاشة: متصلة ({controller.TvClients})":"الشاشة: غير متصلة",tv?ok:warn,tv?okBg:warnBg);
        bool pc=controller.DesktopOverlayEnabled;
        PaintState(overlayState,pc?"الكمبيوتر: الطبقة مفعّلة":"الكمبيوتر: الطبقة غير مفعّلة",pc?ok:neutral,pc?okBg:neutralBg);
        if(readCard is null)PaintState(readState,"آخر بطاقة قرأت: لا توجد",neutral,neutralBg);
        var engineState = !controller.IsRunning ? "متوقف" : controller.TranslatorStatus==TranslatorStatus.Ready ? "يعمل" : EngineStatus(controller.TranslatorStatus);
        bool failed=controller.IsRunning&&controller.TranslatorStatus!=TranslatorStatus.Ready;
        PaintState(connectionBar,$"الترجمة: {engineState}",failed?bad:controller.IsRunning?ok:neutral,failed?badBg:controller.IsRunning?okBg:neutralBg);
        var (probe,fg,bg)=engineProbe switch{
            ProbeState.Running=>("المحرك: جارٍ الاختبار",Color.FromRgb(170,213,255),Color.FromRgb(26,47,68)),
            ProbeState.Passed=>("المحرك: نجح الاختبار",ok,okBg),
            ProbeState.Rejected=>("المحرك: رُفض الاختبار",bad,badBg),
            ProbeState.Failed=>("المحرك: تعذّر الاختبار",warn,warnBg),
            _=>("اختبار المحرك",neutral,neutralBg)
        };
        PaintState(probeChip,probe,fg,bg);
        probeChip.ToolTip=lastEngineCheck;
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if(e.PropertyName==nameof(AppController.LastFrame)){
            if(controller.LastFrame is not null){frameObservedAt=Environment.TickCount64;hasObservedFrame=true;}
            return;
        }
        if(e.PropertyName==nameof(AppController.IsRunning)) {
            if(controller.IsRunning)activeUpdateDownload?.Cancel();
            else if(readyInstaller==null&&controller.AutoUpdateEnabled)_=CheckForUpdate();
        }
        connectionInfo.Text=$"عنوان الكمبيوتر: {controller.ComputerAddress ?? "غير متصل"} | المنفذ: {controller.ServerPort} | شاشات: {controller.TvClients}";
        UpdateConnectionBar();
        start.Content = controller.IsRunning ? "■ إيقاف الترجمة" : "▶ بدء الترجمة";
        source.Text = controller.LastOcrSource.Length>0?controller.LastOcrSource:controller.LastSource;
        translated.Text = controller.LastTranslation;
        if (controller.LastLineMetrics is { } m)
            timing.Text = m.Origin==LineOrigin.Cache?$"ترجمة من الذاكرة المحلية | الإجمالي: {m.TotalMs} ms":m.Origin==LineOrigin.Pack ? $"ترجمة من قاموس المراجعة — بدون طلب للمحرك | الإجمالي: {m.TotalMs} ms" : $"القراءة: {m.OcrMs} ms | الترجمة: {m.TranslationMs} ms | الإجمالي داخل البرنامج: {m.TotalMs} ms";
        if(controller.LastLineMetrics is {FirstObservedTotalMs:{} total} measured)timing.Text+=$" | من أول قراءة: {total} ms | قبل الطلب: {measured.BeforeRequestMs} ms | انتظار داخلي: {measured.PipelineWaitMs} ms | الالتقاط: {measured.CaptureBackend??"غير مقاس"} {measured.CaptureMs} ms";
        if(controller.LastLineMetrics is {} stages){
            if(stages.QualityHoldMs is {} hold)timing.Text+=$" | تثبّت جودة القراءة: {hold} ms";
            if(stages.QueueWaitMs is {} wait)timing.Text+=$" | الطابور: {wait} ms";
            if(stages.ProviderMs is {} provider)timing.Text+=$" | المزوّد: {provider} ms";
        }
        status.Text = controller.OcrMissing ? "حزمة قراءة الإنجليزية مفقودة: ثبّت English من إعدادات لغات Windows."
            : controller.IsRunning ? "الترجمة تعمل — "+(controller.TranslatorStatus switch {
                TranslatorStatus.ServiceUnreachable=>"تعذر الاتصال بخدمة الترجمة أو انتهت المهلة؛ المفتاح لم يُحذف.",
                TranslatorStatus.KeyRejected=>"خدمة الترجمة رفضت المفتاح.",
                TranslatorStatus.QuotaExceeded=>"رفض DeepL الطلب بسبب حد الحصة أو الإنفاق. راجع Usage في حساب DeepL API.",
                TranslatorStatus.ModelRejected=>"الخدمة رفضت اسم النموذج المختار. جرّب Gemini Flash-Lite.",
                TranslatorStatus.EngineFailed=>"تعذر تشغيل محرك الترجمة.",
                TranslatorStatus.OutputRejected=>"المحرك أعاد إنجليزية أو صياغة عامية؛ تُعاد المحاولة دون حذف النموذج. راجع سجل النصوص.",
                TranslatorStatus.ServiceBusy=>"المحرك مشغول؛ الحوار له أولوية وتُؤجّل رسائل الجوال.",
                _=>controller.ReadingDiagnostics.Length>0?controller.ReadingDiagnostics:"حالة الترجمة: "+controller.TranslatorStatus }) : "متوقف";
    }
    private static void OpenUrl(string url)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});
    internal static StackPanel BuildSupportPage(Action<string> openLink)
    {
        const string contactUrl="https://x.com/tq_110";
        const string reportUrl="https://github.com/Tariq-220/ArabicGamesTranslator/issues/new?template=dex-bug.yml";
        var panel=new StackPanel{Tag="dex-support-page",Margin=new Thickness(12)};
        panel.Children.Add(Label("الدعم والتواصل",20));
        panel.Children.Add(Label("تواصل للاستفسارات، أو بلّغ عن مشكلة في Dex للترجمة.",15));
        var contact=Button("تواصل عبر X — @tq_110",()=>openLink(contactUrl));
        contact.Tag="dex-support-x";contact.ToolTip=contactUrl;panel.Children.Add(contact);
        var report=Button("أبلغ عن مشكلة · نموذج GitHub العربي",()=>openLink(reportUrl));
        report.Tag="dex-support-report";report.ToolTip=reportUrl;panel.Children.Add(report);
        var privacy=Label("بلاغات GitHub علنية. اذكر إصدار Dex ونوع جهازك ووصف المشكلة فقط. لا ترفق مفاتيح API أو كلمات المرور أو رموز الاقتران أو سجلات وصورًا تحتوي بيانات خاصة. لا يرسل التطبيق أي سجل أو بيانات تلقائيًا عند فتح هذه الروابط.",13);
        privacy.Tag="dex-support-public-privacy";privacy.Foreground=Brushes.LightSteelBlue;panel.Children.Add(privacy);
        return panel;
    }

    private void ShowActivationSteps()
    {
        var tabs=new TabControl{Tag="dex-help-tabs",Margin=new Thickness(12)};
        void Page(string title,string text){tabs.Items.Add(new TabItem{Header=title,Content=new ScrollViewer{Content=Label(text,17),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});}
        Page("Xbox","1. فعّل الميزات البعيدة في Xbox.\n2. من مصدر اللعبة اضغط فتح البث داخل التطبيق، وسجّل الدخول في صفحة Microsoft الرسمية ثم افتح كونسولك.\n3. ارجع للمترجم واضغط معاينة المصدر؛ افتح مناطق القراءة لضبط المربعات. نافذة البث تبقى شغالة عند التنقل.\n4. يمكنك بدلًا من ذلك اختيار نافذة Xbox أو متصفح خارجي من القائمة.\n5. اختر المحرك واختبره، واربط الشاشة ثم ابدأ الترجمة. للعب الأقل تأخرًا استخدم صورة HDMI الأصلية.");
        Page("PS5","1. أضف حساب PSN ثانويًا مجانيًا على PS5 وفعّل اللعب عن بُعد وأنت به.\n2. اضغط PS5 — اقتران مباشر في مترجمنا وسجّل بالحساب الثانوي نفسه في صفحة Sony.\n3. اكتشف PS5 تلقائيًا، وافتح ربط جهاز على الكونسول واكتب رمز الـ8 أرقام هنا.\n4. ارجع للأساسي من يد PS5 وافتح لعبتك، واترك الثانوي للبث.\n5. اختر المحرك وابدأ الترجمة؛ لا تحتاج نافذة Sony أو مشاركة الشاشة. أغلق جلسات Remote Play الخارجية.\nيحفظ الحساب والربط مشفّرًا؛ لا نحتفظ بكلمة مرور Sony.");
        Page("الشاشة","Google TV / Android TV: ثبّت تطبيق الشاشة، واضغط اكتشاف الجوال أو الكمبيوتر ثم اختر جهازك. زر إصلاح الاتصال يعيد الربط دون مسح الإعدادات.\nالمدخل: اختر HDMI واضغط عرض اللعبة؛ العودة للعب تخفي الواجهة، وOK أو رجوع يُظهرها.\nإذا نقلتك الشاشة إلى تطبيق HDMI آخر، أوقف HDMI-CEC من إعدادات التلفزيون؛ HDR لا نغيره. إصلاح الصورة منفصل عن إصلاح الاتصال.\nLG/Samsung يحتاجان تثبيت حزمهما الخاصة. المونيتور العادي لا يعرض طبقة تلقائيًا فوق HDMI؛ استخدم عرض الكمبيوتر أو صفحة شاشة ثانية بجهاز آخر.\nاسمح للمترجم في جدار حماية Windows على الشبكة الخاصة. الإدخال اليدوي يقبل IP أو IP:منفذ، كما هو ظاهر في الكمبيوتر.");
        Page("المحرك والمناطق","1. اختر QuickMT ثم تنزيل/تشغيل وانتظر Ready، أو اختر مزودًا سحابيًا وافتح رابط API بجانبه.\n2. اضغط حفظ واختبار المحرك؛ المفتاح الفارغ يبقي المحفوظ. نموذج التنزيل المحلي يبقى محفوظًا، ولا تحذفه عند تحديث التطبيق.\n3. في مناطق القراءة: الحوار مستقل. الأزرق للقراءة والبنفسجي لموضع ظهور العربية؛ لكل منهما يسار/أعلى/عرض/ارتفاع بالأرقام. أضف جوالًا أو قائمة أو بطاقة مهام، وحدد الخط والخلفية والإطار والمدة. احفظ التخطيط وشاركه من التصدير.\n4. يمكن ضبط المناطق أثناء المعاينة أو اللعب. أوقف المنطقة غير اللازمة لتخفيف الحمل.\n5. 429 حصة/معدل طلبات، و503 خدمة غير متاحة مؤقتًا؛ تغيير المفتاح وحده لا يعالج حد المشروع.\n6. السجل محلي، ويمكن تصديره من صفحة السجل والتحديث.");
        var support=BuildSupportPage(url=>{
            try{OpenUrl(url);}
            catch{MessageBox.Show(this,"تعذر فتح المتصفح. استخدم الرابط التالي يدويًا:\n"+url,"الدعم والتواصل",MessageBoxButton.OK,MessageBoxImage.Information);}
        });
        tabs.Items.Add(new TabItem{Tag="dex-help-support-tab",Header="الدعم والتواصل",Content=new ScrollViewer{Content=support,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}});
        var guide=new Window{Tag="dex-help-window",Title="التفعيل خطوة بخطوة",Owner=this,Width=760,Height=630,Content=tabs,Background=Background,Foreground=Foreground,FlowDirection=FlowDirection.RightToLeft,FontFamily=FontFamily};
        guide.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative) });
        guide.ShowDialog();
    }
    private void RefreshCloudModels()
    {
        credentialPanel.Visibility=IsLocalModel||engineChoice.SelectedIndex==7?Visibility.Collapsed:Visibility.Visible;
        foreach(var element in credentialPanel.Children.OfType<FrameworkElement>())if(Equals(element.Tag,"azure-region-group"))element.Visibility=UsesAzure?Visibility.Visible:Visibility.Collapsed;
        testEngine.Content=IsLocalModel?"اختبار النموذج المحلي":engineChoice.SelectedIndex==7?"اختبار Google بدون مفتاح":"حفظ واختبار المحرك";
        localLauncher.Content=IsOfflineOpus?"تنزيل / إصلاح OPUS-MT":"تشغيل المحرك المحلي";
        engineHint.Text=engineChoice.SelectedIndex switch{
            OfflineOpusEngine=>"OPUS-MT: محرك محلي مدمج، إنجليزي إلى عربي، بلا مفتاح أو Python. تنزيل اختياري بنحو 242.4 MB مرة واحدة؛ يعمل بعدها دون إنترنت. لا تُرسل نصوص هذا المحرك إلى الذاكرة السحابية. اختبر جودة اللعبة قبل الاعتماد عليه.",
            2=>"QuickMT: نقطة المقارنة المحلية الأسرع في سجلك السابق. اختبر نفس الحوارات؛ ليس مضمونًا أن يترجم كل تعبير بدقة.",
            3 or 4=>"Jisr: محلي وخفيف؛ قارن اللهجة والمعنى على المشهد نفسه.",
            6=>"HY-MT: محلي وتجريبي، أثقل على المعالج. لا يُنصح به كخيار سرعة لهذا اللابتوب دون قياس.",
            1=>"DeepL: جرّب تلقائيًا أولًا؛ يمكنك مقارنة وضع السرعة ووضع الجودة. اسم اللعبة والحوار السابق يساعدان في السياق.",
            7=>"Google بدون مفتاح: خدمة إنترنت تجريبية، وليست Google Cloud API الرسمي. يرسل نص الحوار فقط وقد يحدد الطلبات.",
            DeepLGeminiRaceEngine=>"يعرض أول ترجمة عربية صالحة من DeepL وGemini Flash. احفظ مفتاح Gemini من خياره أولًا، ومفتاح DeepL هنا. قد يحتسب المزوّدان الطلب نفسه ضمن الحصة.",
            DeepLRaceEngine=>"يستخدم مفتاح DeepL ووضعه المحفوظين. إذا احتاج طلبًا جديدًا، يرسل النص أيضًا إلى Google ويعرض أول ترجمة عربية صالحة. قد يُحسب الطلب في حصة DeepL حتى عند إلغائه.",
            AzureRaceEngine=>"يرسل النص إلى Google وMicrosoft Azure معًا ويأخذ أول ترجمة عربية صالحة. يحتاج مفتاح Azure، وقد يحتسب المزوّد الطلب حتى عند إلغائه.",
            10=>"Azure: خيار رسمي جديد للمقارنة؛ يحتاج مفتاح مورد Translator ومنطقته إن كان إقليميًا. لا يوجد إثبات أنه أدق من DeepL على لعبتك بعد.",
            _=>"AI: يرسل نص الحوار وسياقه للمزوّد. اختر النموذج ثم اختبر؛ حصة API مستقلة عن اشتراك تطبيق المحادثة. لا نبدّل المحرك تلقائيًا عند الخطأ."};
        engineHelp.Content=IsOfflineOpus?"إدارة ملفات OPUS-MT":IsLocalModel?"تنزيل / تشغيل النموذج":engineChoice.SelectedIndex==7?"بدون مفتاح — التفاصيل ↗":"كيف تحصل على API؟ ↗";
        deepLMode.Visibility=UsesDeepL?Visibility.Visible:Visibility.Collapsed;
        cloudModel.Items.Clear();
        cloudModel.Visibility=engineChoice.SelectedIndex is 0 or 5 or 8 or 9?Visibility.Visible:Visibility.Collapsed;
        if(cloudModel.Visibility!=Visibility.Visible)return;
        var provider=CloudProvider;
        foreach(var model in provider.Models())cloudModel.Items.Add(model.Id);
        var saved=SecureStore.Default.Load<string>("arabic-cloud-model:"+provider.Id());
        var preferred=engineChoice.SelectedIndex==5?"gemini-3.5-flash-lite":saved??provider.DefaultModel().Id;
        cloudModel.SelectedItem=preferred;
        if(cloudModel.SelectedIndex<0)cloudModel.SelectedIndex=0;
    }
    private void OpenEnginePage()
    {
        var url=engineChoice.SelectedIndex switch {
            1 or DeepLRaceEngine or DeepLGeminiRaceEngine=>"https://www.deepl.com/your-account/keys",
            10 or AzureRaceEngine=>"https://learn.microsoft.com/azure/ai-services/translator/create-translator-resource",
            8=>"https://platform.openai.com/api-keys",
            9=>"https://platform.claude.com/settings/keys",
            2=>"https://huggingface.co/quickmt",
            3 or 4=>"https://huggingface.co/models?search=Jisr",
            6=>"https://huggingface.co/tencent/HY-MT1.5-1.8B",
            7=>"https://cloud.google.com/translate",
            _=>"https://aistudio.google.com/apikey"};
        if(IsLocalModel){StartLocalModel();return;}
        OpenUrl(url);
    }
    private void ShowTvCodePairing(){
        var panel=new StackPanel{Margin=new Thickness(20)};panel.Children.Add(Label("على الشاشة اضغط عرض رمز الشاشة، ثم أدخل الأرقام الثمانية هنا. الجهازان على الشبكة المحلية نفسها؛ الاكتشاف والإصلاح القديمان باقيان."));
        var code=new InputBox{MaxLength=8,FontSize=26,FlowDirection=FlowDirection.LeftToRight,TextAlignment=TextAlignment.Center,Margin=new Thickness(4)};panel.Children.Add(code);var message=Label("");panel.Children.Add(message);Button? pair=null;
        panel.Children.Add(Button("الربط الآمن التجريبي (شاشة تدعم V2)",ShowSecureLanEnrollment));
        panel.Children.Add(Button("السماح مؤقتًا لشاشة قديمة (غير مشفر)",ShowTrustedLegacyLan));
        pair=Button("ربط بهذه الشاشة",async()=>{pair!.IsEnabled=false;message.Text="جارٍ التحقق من رمز الشاشة…";try{var host=await controller.PairScreenCodeAsync(code.Text);message.Text=host is null?"لم يكتمل الربط. افتح رمزًا جديدًا وتأكد من نفس الشبكة وإذن جدار الحماية، أو استخدم الاكتشاف / العنوان اليدوي.":"✓ تم الربط بالشاشة "+host;}catch(ArgumentException error){message.Text=error.Message;}catch{message.Text="تعذر الربط بالكود؛ الاكتشاف والربط اليدوي متاحان.";}finally{pair.IsEnabled=true;}});panel.Children.Add(pair);
        var window=new Window{Title="رمز الشاشة",Owner=this,Width=540,Height=360,Content=panel,Background=Background,Foreground=Foreground,FlowDirection=FlowDirection.RightToLeft};window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});window.Show();
    }
    private void ShowTvConnections(TvBrand brand)
    {
        bool lg=brand==TvBrand.Lg;
        string platform=lg?"LG webOS":"Samsung Tizen";
        var panel=new StackPanel{Margin=new Thickness(20)};
        panel.Children.Add(Label(platform+" · الربط التجريبي",20));
        panel.Children.Add(Label(lg
            ?"1. ثبّت حزمة Dex للشاشة عبر Developer Mode.\n2. افتح Dex على التلفزيون واضغط عرض رمز الشاشة. أدخل الأرقام الثمانية هنا."
            :"1. ثبّت حزمة Tizen للمطوّر الموقّعة بشهادة شاشة Samsung.\n2. افتح Dex على التلفزيون واضغط زر الاقتران الأزرق. أدخل الأرقام الستة هنا.",14));
        panel.Children.Add(Button(lg?"تحميل حزمة LG وتعليمات التثبيت":"تحميل حزمة Samsung وتعليمات التثبيت",
            ()=>OpenUrl("https://github.com/Tariq-220/ArabicGamesTranslator/releases")));
        panel.Children.Add(Label("التحديث يدوي من الحزمة الخاصة بالشاشة؛ لا يوجد OTA أو استعادة تلقائية لهذا النظام.",12));
        var code=new InputBox{MaxLength=lg?8:6,FontSize=26,FlowDirection=FlowDirection.LeftToRight,TextAlignment=TextAlignment.Center,Margin=new Thickness(4),Tag="experimental-tv-code"};
        panel.Children.Add(code);
        var message=Label("الكمبيوتر والتلفزيون على نفس الشبكة المحلية. الأرقام تخص التلفزيون، وليست كلمة مرور حسابك.");
        panel.Children.Add(message);
        panel.Children.Add(Label("هذا الربط التجريبي غير مشفر. قبل Samsung أدخل عنوان الشاشة واسمح مؤقتًا؛ لـ LG يمكنك السماح بعد التحقق من الرمز.",13));
        panel.Children.Add(Button("اتصال منزلي مؤقت لشاشة محددة",ShowTrustedLegacyLan));
        Button? pair=null;
        var lifetime=new CancellationTokenSource();
        pair=Button("تحقق واربط الشاشة",async()=>{
            pair!.IsEnabled=false;message.Text="جارٍ التحقق من الرمز…";
            try {
                var host=lg?await controller.PairScreenCodeAsync(code.Text,lifetime.Token,TvBrand.Lg)
                    :await controller.PairTizenCodeAsync(code.Text,lifetime.Token);
                message.Text=host is null?"لم يكتمل الربط. اعرض رمزًا جديدًا على التلفزيون وراجع الشبكة وإذن جدار الحماية."
                    :"✓ تم التحقق من رمز الشاشة "+host+" — فعّل الاتصال المنزلي المؤقت لهذه الشاشة إذا لم تسمح به بعد.";
            }catch(OperationCanceledException){message.Text="أُلغي الربط.";}
            catch(ArgumentException error){message.Text=error.Message;}
            catch(InvalidOperationException error){message.Text=error.Message;}
            catch{message.Text="تعذر الربط. افتح رمزًا جديدًا، أو استخدم العرض في المتصفح كبديل.";}
            finally{pair.IsEnabled=true;}
        });
        pair.Tag="experimental-tv-pair";panel.Children.Add(pair);
        panel.Children.Add(Label("تجريبي: هذا المسار لم يُختبر على شاشة فعلية. قد تختلف صلاحية وضع المطوّر حسب الموديل؛ اختبار وصول العربية مطلوب.",12));
        var info=Label("");panel.Children.Add(info);
        var found=new StackPanel();panel.Children.Add(found);
        panel.Children.Add(Button("اكتشاف قديم / ربط يدوي (بديل)",async()=>{
            found.Children.Clear();info.Text="جارٍ البحث عن "+platform+" على الشبكة المحلية…";
            try {
                var tvs=(await controller.DiscoverTvsAsync()).Where(tv=>tv.Brand==brand).ToArray();
                if(lifetime.IsCancellationRequested)return;
                info.Text=tvs.Length==0?"لم نجد شاشة "+platform+". تحقق من الشبكة.":"اختر الشاشة ووافق على طلب التلفزيون إن ظهر.";
                foreach(var tv in tvs)found.Children.Add(Button(tv.Name+" — "+tv.Host,async()=>{
                    try{await controller.PairAsync(tv);info.Text="حُفظ اختيار الشاشة. افتح Dex عليها واختبر وصول العربية؛ الحفظ وحده لا يؤكد الاتصال.";}
                    catch{info.Text="تعذر الاقتران. تحقق من إذن الشاشة وتثبيت التطبيق والشبكة.";}
                }));
            }catch{info.Text="تعذر البحث؛ تحقق من الشبكة الخاصة وإذن جدار الحماية.";}
        }));
        panel.Children.Add(Button("بديل · عرض الترجمة في متصفح شاشة ثانية (QR)",ShowSecondScreen));
        var window=new Window{Title="ربط "+platform,Owner=this,Width=650,Height=650,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Background=Background,Foreground=Foreground,FlowDirection=FlowDirection.RightToLeft};
        window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});
        window.Closed+=(_,_)=>{lifetime.Cancel();};
        window.Show();
    }
    private void ShowSecondScreen()
    {
        var url=$"http://{controller.ComputerAddress??"127.0.0.1"}:{controller.ServerPort}/screen";
        using var generator=new QRCoder.QRCodeGenerator();using var data=generator.CreateQrCode(url,QRCoder.QRCodeGenerator.ECCLevel.M);using var code=new QRCoder.PngByteQRCode(data);
        using var stream=new System.IO.MemoryStream(code.GetGraphic(8));var bitmap=new System.Windows.Media.Imaging.BitmapImage();bitmap.BeginInit();bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
        var content=new StackPanel{Margin=new Thickness(20)};content.Children.Add(Label("امسح من جهاز على الشبكة نفسها. اللابتوب يبقى يعمل؛ هذه صفحة تعرض النص فقط."));content.Children.Add(new Image{Source=bitmap,Width=300,Height=300});content.Children.Add(new InputBox{Text=url,IsReadOnly=true,FlowDirection=FlowDirection.LeftToRight});content.Children.Add(Label("هذا رابط غير مشفر. لا يعمل إلا على الجهاز المحلي أو عنوان شاشة وافقت عليه لمدة 30 دقيقة. لا تستخدم شبكة عامة."));
        content.Children.Add(Button("السماح لعنوان شاشة محددة",ShowTrustedLegacyLan));
        var window=new Window{Title="شاشة ثانية",Owner=this,Width=470,Height=610,Content=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Background=Background,Foreground=Foreground,FlowDirection=FlowDirection.RightToLeft};window.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});window.ShowDialog();
    }
    private void ShowSecureLanEnrollment()
    {
        // This physical ticket includes a one-use secret. Never present it while text
        // capture/translation is active, put it in a provider request, or auto-copy it.
        if(controller.IsRunning||controller.IsStarting){MessageBox.Show(this,"أوقف الترجمة أولاً ثم افتح الربط الآمن حتى لا يقرأ التقاط اللعبة رمز الاقتران.","ربط آمن");return;}
        controller.StopSourcePreview();
        var panel=new StackPanel{Margin=new Thickness(18)};
        panel.Children.Add(Label("ربط آمن تجريبي · Android TV يدعم V2",20));
        panel.Children.Add(Label("من إعدادات شبكة الشاشة أدخل عنوانها هنا. يبدأ اتصال مشفر بهوية مؤقتة، ويوقف السماح القديم. الرمز صالح لدقيقتين ولمرة واحدة. لا ترسله في محادثة أو تحفظه في صورة."));
        var address=new InputBox{Text=controller.Tv?.Host??"",MaxLength=15,FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(4)};panel.Children.Add(address);
        var status=Label("");panel.Children.Add(status);
        var secret=Label("",12);secret.FlowDirection=FlowDirection.LeftToRight;secret.FontFamily=new System.Windows.Media.FontFamily("Consolas");panel.Children.Add(secret);
        var qr=new Image{Width=230,Height=230,Visibility=Visibility.Collapsed};panel.Children.Add(qr);
        SecureLanServer.EnrollmentOffer? offer=null;
        SecureLanServer? offerServer=null;
        string? offerPeer=null;
        bool closed=false;int ticketEpoch=0;
        void ClearOffer()
        {
            ticketEpoch++;
            if(offerPeer is not null)offerServer?.CancelPendingEnrollment(offerPeer);
            offer?.Dispose();offer=null;offerPeer=null;offerServer=null;
            secret.Text="";qr.Source=null;qr.Visibility=Visibility.Collapsed;
        }
        var expiry=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMinutes(2)};
        expiry.Tick+=(_,_)=>{expiry.Stop();ClearOffer();status.Text="انتهت صلاحية الرمز؛ أنشئ رمزًا جديدًا.";} ;
        panel.Children.Add(Button("إنشاء رمز للشاشة المحددة",async()=>{
            ClearOffer();int generation=ticketEpoch;
            string peer=address.Text.Trim();
            if(!SecureLanServer.IsPrivatePeerAddress(peer)){status.Text="أدخل عنوان IPv4 خاصًا صحيحًا للشاشة.";return;}
            string? local=AppController.LocalAddress(peer);
            if(local is null){status.Text="لم نجد عنوان الكمبيوتر على نفس الشبكة الخاصة.";return;}
            try
            {
                await controller.ListenForSavedScreenAsync();
                if(closed||generation!=ticketEpoch)return;
                var secure=controller.Server.SecureReceiver;
                if(secure is not null&&secure.LocalAddress!=local){status.Text="تغيّر عنوان الكمبيوتر؛ أوقف الربط الآمن وأنشئه مجددًا.";return;}
                secure??=controller.Server.StartSecureReceiver(local);
                offer=secure.PrepareLocallyApprovedEnrollment(peer);offerPeer=peer;offerServer=secure;
                string text=offer.EncodeLocalCode();
                secret.Text=text;
                using var generator=new QRCoder.QRCodeGenerator();using var data=generator.CreateQrCode(text,QRCoder.QRCodeGenerator.ECCLevel.M);using var pixels=new QRCoder.PngByteQRCode(data);
                using var stream=new System.IO.MemoryStream(pixels.GetGraphic(6));var bitmap=new System.Windows.Media.Imaging.BitmapImage();bitmap.BeginInit();bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
                qr.Source=bitmap;qr.Visibility=Visibility.Visible;expiry.Start();
                status.Text="افتح (ربط آمن بالكمبيوتر) على الشاشة، وأدخل الرمز المحلي عبر لوحة المفاتيح. لا تستخدم إصدار شاشة قديمًا مع هذا الرمز.";
            }catch(ArgumentException){ClearOffer();status.Text="أدخل عنوان IPv4 خاصًا صحيحًا للشاشة.";}
            catch{ClearOffer();status.Text="تعذر بدء الاتصال الآمن؛ لم نعد إلى الاتصال القديم تلقائيًا.";}
        }));
        panel.Children.Add(Button("إلغاء الرمز الجاري",()=>{expiry.Stop();ClearOffer();status.Text="أُلغي الرمز."; }));
        panel.Children.Add(Button("إلغاء ربط عنوان الشاشة",()=>{expiry.Stop();ClearOffer();controller.Server.SecureReceiver?.RevokeSelectedPeer(address.Text.Trim());status.Text="تم إلغاء ربط العنوان وإغلاق اتصاله."; }));
        panel.Children.Add(Button("إيقاف الربط الآمن بالكامل",()=>{expiry.Stop();ClearOffer();bool cleaned=controller.Server.StopSecureReceiver();status.Text=cleaned?"تم فصل الشاشات الآمنة. لم يُفعّل الاتصال القديم.":"توقف الاتصال، لكن تعذر تأكيد تنظيف مفتاح الجلسة المؤقت. أعد تشغيل التطبيق وأبلغنا دون مشاركة أي رمز.";}));
        var dialog=new Window{Title="ربط Dex الآمن",Owner=this,Width=590,Height=680,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Background=Background,Foreground=Foreground,FlowDirection=FlowDirection.RightToLeft};
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});
        dialog.Closed+=(_,_)=>{closed=true;expiry.Stop();ClearOffer();};
        dialog.ShowDialog();
    }
    // This is the only explicit UI authorization for a legacy peer, apart from the
    // default-off checkbox in the existing TV code form. It never persists consent.
    private void ShowTrustedLegacyLan()
    {
        var panel=new StackPanel{Margin=new Thickness(20)};
        panel.Children.Add(Label("الاتصال المنزلي المؤقت · غير مشفر",20));
        panel.Children.Add(Label("للشاشات القديمة فقط: قد يتمكن شخص على نفس الشبكة من قراءة النص والصوت. استخدم شبكة منزلية موثوقة. السماح لعنوان شاشة واحد ولمدة 30 دقيقة فقط؛ لا ينتقل إلى عنوان آخر."));
        var address=new InputBox{Text=controller.Tv?.Host??"",MaxLength=15,FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(4)};
        panel.Children.Add(address);
        var status=Label("");panel.Children.Add(status);
        panel.Children.Add(Button("أوافق على الاتصال غير المشفر لمدة 30 دقيقة",()=>{
            status.Text=controller.Server.EnableTemporaryTrustedLegacyLan(address.Text.Trim())
                ?"تم السماح مؤقتًا لهذا العنوان. افتح التطبيق على الشاشة أو أعد الاتصال."
                :controller.Server.SecureReceiver is not null?"أوقف الربط الآمن أولاً إذا أردت اختيار الاتصال غير المشفر."
                :"اكتب عنوان IPv4 خاصًا صحيحًا للشاشة (مثل 192.168.1.20).";
        }));
        panel.Children.Add(Button("إيقاف السماح الآن",()=>{controller.Server.RevokeTemporaryTrustedLegacyLan();status.Text="تم إيقاف السماح وفصل الاتصالات القديمة.";}));
        var dialog=new Window{Title="اتصال منزلي مؤقت",Owner=this,Width=560,SizeToContent=SizeToContent.Height,Content=panel,Background=Background,Foreground=Foreground,FlowDirection=FlowDirection.RightToLeft};
        dialog.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});
        dialog.ShowDialog();
    }
    private static TextBlock Label(string text, double size = 14) => new() { Text = text, FontSize = size, Margin = new Thickness(4, 6, 4, 6), TextWrapping = TextWrapping.Wrap };
    private static WrapPanel Row() => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 5) };
    private static Button Button(string text, Action action)
    {
        var b = new Button { MinHeight=48, FontSize=16, Content = text, Foreground = Brushes.White, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(4) };
        b.Click += (_, _) => action(); return b;
    }
    private static Border Card(UIElement child) => new() { Child = child, Padding = new Thickness(10), Margin = new Thickness(0, 6, 0, 6), Background = new SolidColorBrush(Color.FromRgb(30, 40, 56)), CornerRadius = new CornerRadius(8) };
}
