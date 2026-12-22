// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using GameTranslator.Core;
using GameTranslator.App.Services;
using GameTranslator.Shell;
using Frame=GameTranslator.Core.Frame;
using InputBox=System.Windows.Controls.TextBox;
namespace GameTranslator.App.Controls;

/// <summary>Two-colour source/output editor with numeric geometry and portable layouts.</summary>
public sealed class ReadingAreaEditor : UserControl
{
    private readonly AppController controller;private readonly List<ReadingArea> areas;
    private readonly TextBlock selectedTitle=new(){FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3,1,3,3)};
    private readonly WrapPanel shortcuts=new(){Margin=new Thickness(0,0,0,6)};
    public bool IsExpandedPreview {get;private set;}
    public event Action<bool>? ExpandedPreviewChanged;
    private readonly Dictionary<string,string> dirtyCoordinates=new(StringComparer.Ordinal);
    private readonly Dictionary<string,long> latestRevisions=new(StringComparer.Ordinal);
    private Action<bool>? changeAppearance;
    private Action? scrollToInspectorTop;
    public void SetAppearancePage(bool visible)=>changeAppearance?.Invoke(visible);
    private Action<bool>? changePreview;
    public void SetExpandedPreview(bool expanded)=>changePreview?.Invoke(expanded);
    private Border? sampleBadgeHolder;
    private readonly Canvas canvas=new(){Width=1280,Height=720,Background=new SolidColorBrush(Color.FromRgb(34,40,51)),ClipToBounds=true,FlowDirection=FlowDirection.LeftToRight};
    private readonly Image image=new(){Width=1280,Height=720,Stretch=Stretch.Fill,IsHitTestVisible=false};
    private readonly ComboBox list=new(){Tag="reading-area-choice",MinHeight=46,FontSize=16,Margin=new Thickness(3)};
    private readonly InputBox name=Input(),sample=Input();
    private readonly CheckBox enabled=Check("تفعيل البطاقة"),demo=Check("عرض نص تجريبي"),match=Check("مطابقة حجم نص اللعبة"),outline=Check("ظل / حدود لتحسين الوضوح"),speaker=Check("تلوين اسم الشخصية"),autoDetect=Check("كشف اللوحة تلقائيًا · أوقفه لاستخدام مربعك مباشرة"),structured=Check("الحفاظ على مواضع الخلايا والألوان"),accent=Check("إطار فايس سيتي · حواف ملوّنة"),coverMin=Check("التغطية لا تقل عن حجم نص اللعبة"),early=Check("إظهار التغطية قبل اكتمال الترجمة"),stack=Check("قراءة الأسطر المتصلة فوق السطر السفلي"),ride=Check("الظهور فوق أعلى الأسطر المتصلة"),reviewed=Check("الترجمات المراجعة فقط · قد يخفي غير المطابق"),centerOnly=Check("للحوار: النص المتوسط في الصورة فقط");
    private readonly ComboBox ocrReader=Choice(["قارئ Windows","PaddleOCR · تجريبي للإنجليزية"]);
    private readonly ComboBox spatialStyle=Choice(["بجانب الإنجليزي · بلا خلفية","يغطي الإنجليزي · بخلفية","العرض السابق · مربع الإخراج"]);
    private readonly StackPanel spatialOptions=new(),manualAppearance=new(),speakerOptions=new();
    private readonly ComboBox mapStyle=Choice(["منسّق · عنوان وفقرات وقيم ورموز","الشكل القديم · نص عربي بسيط","يغطي نص الخريطة · بخلفية"]);
    private readonly ComboBox phoneStyle=Choice(["لوحة محادثة بخلفية · مثل VI","فقاعات عائمة فقط · بلا لوحة"]);
    private readonly ComboBox font=Choice(["Noto Sans Arabic · متوسط مثل اللعبة","Tajawal · واضح","Cairo","Changa","Lalezar"]),back=Choice(["بدون خلفية","مربع اللعبة · مستطيل","مربع مستدير","مربع مستطيل","ألوان القائمة الأصلية"]),align=Choice(["وسط","يمين","يسار"]),vertical=Choice(["أسفل","وسط","أعلى"]),placement=Choice(["موضع مخصص · مربع الإخراج","فوق نص اللعبة","يغطي نص اللعبة","تحت نص اللعبة"]),palette=Choice(["تلقائي · حسب الشخصية","تركوازي","وردي","أصفر","أبيض"]);
    private readonly StackPanel phoneOptions=new(){Tag="phone-style-options"},mapOptions=new(),outputOptions=new(),timingOptions=new(),notificationOptions=new();
    private readonly StackPanel cardIdentity=new();
    private readonly TextBlock sourcePositionNote=new(){TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(4,1,4,7)};
    private readonly TextBlock cardPauseNote=new(){Text="إعدادات البطاقة محفوظة.",TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(3,1,3,3)};
    private readonly Button editOutput;
    private readonly StackPanel dialoguePresets=new(){Tag="dialogue-style-templates"};
    private readonly CheckBox quickDialogue=Check("استجابة أسرع للحوار · تجريبي");
    private readonly Slider accentOpacity=Slide(0,100),accentStrength=Slide(0,100);
    private readonly Slider size=Slide(14,48),opacity=Slide(0,100),duration=Slide(1200,30000),fade=Slide(0,300),interval=Slide(16,2000),notificationHold=Slide(0,5000);
    private readonly TextBlock areaState=new(){TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightCyan,FontSize=12,Margin=new Thickness(3,2,3,3),Tag="reading-area-status"};
    private readonly Border selectionCard=new(){CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(7),Margin=new Thickness(2,0,2,4),Background=new SolidColorBrush(Color.FromRgb(22,34,47)),Tag="reading-selection-card"};
    private static readonly Brush[] CardColors=[Brushes.Turquoise,Brushes.HotPink,Brushes.Gold,Brushes.LightGreen,Brushes.Coral,Brushes.Violet,Brushes.SkyBlue,Brushes.Khaki,Brushes.Salmon];
    private Brush CardColor(ReadingArea a)=>CardColors[Math.Max(0,areas.IndexOf(a))%CardColors.Length];
    private readonly Dictionary<string,InputBox[]> coordinates=new();private readonly TextBlock note=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
    private readonly DispatcherTimer frames=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(100)},saveTimer=new(){Interval=TimeSpan.FromMilliseconds(450)};
    private bool updating,dragging,draw,dragOutput;private int handle=-1;private Point anchor;private CropRegion original=new();private Frame? last;private WriteableBitmap? previewBitmap;
    private readonly Dictionary<string,(AreaCaption Caption,long Until)> live=new();private readonly Dictionary<string,(AreaCaption Caption,FrameworkElement Visual)> rendered=new();private string liveDialogue="";private GameTranslator.Core.TextBox? liveBox;private long dialogueUntil;private bool subscribed;
    private ReadingArea? Selected=>list.SelectedIndex>=0&&list.SelectedIndex<areas.Count?areas[list.SelectedIndex]:null;
    private static readonly string[] H=["center","right","left"],V=["bottom","center","top"],Colors=["auto","#70DDE7","#F39ABA","#F2D87A","#FFFFFF"];
    public ReadingAreaEditor(AppController controller)
    {
        this.controller=controller;_ =controller.ReadingBaseline;var style=controller.Settings.Style;
        areas=[new ReadingArea("dialogue","الحوار",ReadingAreaKind.Dialogue,controller.Settings.Region,controller.DialogueOutput,FontSize:style.FontSize,Background:style.Background,Appearance:style.Appearance,OcrReader:controller.DialogueOcrReader).Validate(),..controller.ReadingAreas.Select(a=>a.Validate())];
        if(controller.DialogueStyles.Original is null&&!controller.HasLegacyDialogueStyle)
            controller.KeepOriginalDialogueStyle(DialogueStyleSnapshot.From(areas[0]));
        var root=new Grid{FlowDirection=FlowDirection.RightToLeft};
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        root.RowDefinitions.Add(new RowDefinition());
        var editorHeader=new StackPanel{Tag="reading-card-strip"};
        var dialogueOnly=Check("ترجمة الحوارات فقط");
        dialogueOnly.Tag="dialogue-only";
        dialogueOnly.IsChecked=controller.DialogueCardsOnly;
        dialogueOnly.Checked+=(_,_)=>{controller.DialogueCardsOnly=true;UpdateEnabled();};
        dialogueOnly.Unchecked+=(_,_)=>{controller.DialogueCardsOnly=false;UpdateEnabled();};

        list.ToolTip="اختر بطاقة لتعديلها";
        System.Windows.Automation.AutomationProperties.SetName(list,"البطاقة المختارة");
        list.MinHeight=32;list.Width=155;list.FontSize=13;list.Tag="reading-card-picker";
        shortcuts.Children.Add(list);
        var headerRow=new WrapPanel();
        headerRow.Children.Add(shortcuts);
        editorHeader.Children.Add(headerRow);
        root.Children.Add(editorHeader);



        var body=new Grid{FlowDirection=FlowDirection.LeftToRight};
        var editorColumn=new ColumnDefinition{Width=new GridLength(285)};
        body.ColumnDefinitions.Add(editorColumn);
        body.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetRow(body,1);
        root.Children.Add(body);
        var settings=new StackPanel{FlowDirection=FlowDirection.RightToLeft,Margin=new Thickness(8)};
        var readingSettings=new StackPanel();
        var appearanceSettings=new StackPanel{Visibility=Visibility.Collapsed};
        var timingSettings=new StackPanel{Visibility=Visibility.Collapsed};
        var managementSettings=new StackPanel{Visibility=Visibility.Collapsed};
        var sectionTabs=new UniformGrid{Tag="reading-sections",Rows=1,Margin=new Thickness(2,4,2,6)};
        var sectionButtons=new List<Button>();
        int editingSection=0;
        void SelectSection(int selected){
            editingSection=selected;
            foreach(var (panel,index) in new[]{readingSettings,appearanceSettings,timingSettings,managementSettings}.Select((panel,index)=>(panel,index)))
                panel.Visibility=index==selected?Visibility.Visible:Visibility.Collapsed;
            for(int i=0;i<sectionButtons.Count;i++){
                sectionButtons[i].Background=new SolidColorBrush(i==selected?Color.FromRgb(24,59,51):Color.FromRgb(23,38,53));
                sectionButtons[i].Foreground=i==selected?new SolidColorBrush(Color.FromRgb(159,234,180)):Brushes.White;
            }
        }

        bool appearanceActive=false;
        var appearanceSampleTitle=new TextBlock{Text="معاينة الترجمة · مشهد توضيحي عند عدم وصول البث",FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Margin=new Thickness(7,5,7,9),Visibility=Visibility.Collapsed};
        settings.Children.Add(headingForCards());
        for(int i=0;i<4;i++){
            int idx=i;
            var item=Action(new[]{"المكان","المظهر","التوقيت","إدارة"}[idx],()=>{
                SetAppearancePage(idx==1);
                SelectSection(idx);
                scrollToInspectorTop?.Invoke();
            });
            item.FontSize=13;item.Padding=new Thickness(4,2,4,2);item.MinHeight=34;item.Margin=new Thickness(2);
            // The standard text-only template would stringify a TextBlock.
            var label=(string)item.Content;
            item.ContentTemplate=null;
            item.Content=new TextBlock{Text=label,TextWrapping=TextWrapping.NoWrap};
            System.Windows.Automation.AutomationProperties.SetName(item,label);
            sectionTabs.Children.Add(item);sectionButtons.Add(item);
        }
        TextBlock headingForCards()=>new(){Text="تعديل البطاقة",Foreground=new SolidColorBrush(Color.FromRgb(175,202,220)),FontSize=13,Margin=new Thickness(3,0,3,5)};
        var scroll=new ScrollViewer{Content=settings,Tag="setup-scroll",FlowDirection=FlowDirection.LeftToRight,VerticalScrollBarVisibility=ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly};
        scrollToInspectorTop=scroll.ScrollToTop;
        long lastScroll=0;
        scroll.PreviewMouseWheel+=(_,e)=>{
            lastScroll=Environment.TickCount64;
            scroll.ScrollToVerticalOffset(Math.Clamp(scroll.VerticalOffset-e.Delta*.4,0,scroll.ScrollableHeight));
            e.Handled=true;
        };
        scroll.ScrollChanged+=(_,e)=>{if(e.VerticalChange!=0)lastScroll=Environment.TickCount64;};
        pausePreview=()=>Environment.TickCount64-lastScroll<150;
        list.PreviewMouseWheel+=(_,e)=>{if(!list.IsDropDownOpen)e.Handled=true;};
        Border PanelSurface(UIElement child)=>new(){Child=child,Background=new SolidColorBrush(Color.FromRgb(18,28,40)),BorderBrush=new SolidColorBrush(Color.FromRgb(40,57,73)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
        var editorSurface=PanelSurface(scroll);editorSurface.Margin=new Thickness(0,0,10,0);
        editorSurface.Tag="reading-inspector";body.Children.Add(editorSurface);
        void ResizeEditor(){
            editorColumn.Width=new GridLength(IsExpandedPreview?0:Math.Clamp(body.ActualWidth*.29,205,324));
            // Keep headings and hit targets full width: the inspector is narrow even on a large display.
            sectionTabs.Rows=2;
            UpdateShortcutDensity(body.ActualWidth);
        }
        body.SizeChanged+=(_,_)=>ResizeEditor();

        var exampleBrush=new ImageBrush(new BitmapImage(new Uri("pack://application:,,,/GameTranslator;component/Assets/dex-preview-scene.jpg"))){Stretch=Stretch.Fill};
        var sampleBadge=new Border{Background=new SolidColorBrush(Color.FromRgb(18,38,55)),BorderBrush=new SolidColorBrush(Color.FromRgb(65,104,133)),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(10,3,10,3),IsHitTestVisible=false,
            Child=new TextBlock{Text="مشهد توضيحي · بانتظار البث",Foreground=new SolidColorBrush(Color.FromRgb(196,226,249)),FontSize=23}};
        Canvas.SetTop(sampleBadge,22);Canvas.SetLeft(sampleBadge,26);
        canvas.Background=exampleBrush;sampleBadgeHolder=sampleBadge;
        var picture=new DockPanel{Tag="reading-preview",Margin=new Thickness(6),FlowDirection=FlowDirection.RightToLeft};
        var commands=new WrapPanel{Tag="reading-preview-toolbar",Margin=new Thickness(4,0,4,5),VerticalAlignment=VerticalAlignment.Center};
        commands.Children.Add(previewRate);
        commands.Children.Add(new TextBlock{Text="معاينة المصدر",FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,0)});
        var enlarge=new Button{Tag="expand-reading-preview",Content="تكبير المعاينة",MinHeight=32,Padding=new Thickness(8,4,8,4),Margin=new Thickness(3)};
        changePreview=expanded=>{
            IsExpandedPreview=expanded;
            editorSurface.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;
            commands.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;
            refreshDialoguePreviewControls?.Invoke();

            editorHeader.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;
            note.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;

            enlarge.Content=expanded?"إظهار إعدادات البطاقة":"تكبير المعاينة";
            if(expanded){draw=false;dragging=false;canvas.ReleaseMouseCapture();}
            ResizeEditor();
            Render();
            ExpandedPreviewChanged?.Invoke(expanded);
        };
        enlarge.Click+=(_,_)=>SetExpandedPreview(!IsExpandedPreview);
        commands.Children.Add(enlarge);
        demo.IsChecked=false;
        commands.Children.Add(demo);
        commands.Children.Add(dialogueOnly);
        DockPanel.SetDock(appearanceSampleTitle,Dock.Top);picture.Children.Add(appearanceSampleTitle);
        headerRow.Children.Add(commands);
        note.Text="اسحب المربع أو مقابضه. الأزرق يحدد القراءة، والبنفسجي يحدد مكان الترجمة.";
        DockPanel.SetDock(note,Dock.Bottom);
        picture.Children.Add(note);
        sample.Text="جيسون: افتح الباب، لوسيا. سنعود إلى المنزل.";
        sample.ToolTip="عدّل نص المعاينة";
        sample.Visibility=Visibility.Collapsed;
        DockPanel.SetDock(sample,Dock.Bottom);
        picture.Children.Add(sample);
        picture.Children.Add(new Viewbox{Tag="reading-preview-image",Stretch=Stretch.Uniform,Child=canvas});
        var pictureSurface=PanelSurface(picture);pictureSurface.Tag="reading-video-panel"; Grid.SetColumn(pictureSurface,1);body.Children.Add(pictureSurface);

        var selection=new StackPanel();
        AddField(cardIdentity,"اسم البطاقة",name);
        enabled.MinHeight=28;
        enabled.Margin=new Thickness(3,0,3,2);
        enabled.FontSize=13;
        enabled.ToolTip="تشغيل قراءة وترجمة هذه البطاقة أو إيقافها فقط.";
        enabled.Tag="area-enabled";
        selection.Children.Add(selectedTitle);
        selection.Children.Add(enabled);
        selection.Children.Add(new Border{Child=areaState,CornerRadius=new CornerRadius(5),Padding=new Thickness(3,1,3,1),Background=new SolidColorBrush(Color.FromRgb(15,25,36))});
        selection.Children.Add(cardPauseNote);
        selectionCard.Child=selection;
        settings.Children.Add(selectionCard);
        settings.Children.Add(sectionTabs);
        settings.Children.Add(readingSettings);
        settings.Children.Add(appearanceSettings);
        settings.Children.Add(timingSettings);
        settings.Children.Add(managementSettings);
        SelectSection(0);
        refreshDialoguePreviewControls=()=>{
            bool dialogue=Selected?.Kind==ReadingAreaKind.Dialogue&&!IsExpandedPreview;
            demo.Visibility=dialogue?Visibility.Visible:Visibility.Collapsed;
            sample.Visibility=dialogue&&demo.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            appearanceSampleTitle.Visibility=dialogue&&appearanceActive?Visibility.Visible:Visibility.Collapsed;
        };
        bool demoBeforeAppearance=false;
        changeAppearance=visible=>{
            if(visible==appearanceActive)return;
            if(visible)demoBeforeAppearance=demo.IsChecked==true;
            appearanceActive=visible;
            demo.IsChecked=visible||demoBeforeAppearance;
            refreshDialoguePreviewControls?.Invoke();
            SelectSection(visible?1:0);
            scroll.ScrollToTop();
        };

        ocrReader.IsEnabled=controller.HasPaddleOcr;
        ocrReader.SelectionChanged+=(_,_)=>Edit(area=>area with{OcrReader=ocrReader.SelectedIndex==1?"paddle":"windows"});
        quickDialogue.IsChecked=controller.QuickDialogue;
        quickDialogue.ToolTip="يقصّر انتظار ثبات نص الحوار. مع تشغيل الحوارات فقط يرفع معدل القراءة إلى 30 إطارًا في الثانية على الأقل.";
        quickDialogue.Checked+=(_,_)=>controller.QuickDialogue=true;
        quickDialogue.Unchecked+=(_,_)=>controller.QuickDialogue=false;
        System.ComponentModel.PropertyChangedEventHandler syncQuick=(_,e)=>{
            if(e.PropertyName==nameof(AppController.QuickDialogue))Dispatcher.InvokeAsync(()=>quickDialogue.IsChecked=controller.QuickDialogue);
        };
        Loaded+=(_,_)=>{controller.PropertyChanged-=syncQuick;controller.PropertyChanged+=syncQuick;quickDialogue.IsChecked=controller.QuickDialogue;};
        Unloaded+=(_,_)=>controller.PropertyChanged-=syncQuick;


        readingSettings.Children.Add(new TextBlock{Text="تعديل المربعات",FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(4,4,4,1)});
        var actionsRow=new UniformGrid{Columns=2,Tag="reading-edit-buttons"};
        var editSource=Action("مربع القراءة",()=>{draw=false;dragOutput=false;note.Text="اسحب مربع القراءة أو مقابضه.";Render();});
        editSource.ToolTip="تعديل مكان قراءة النص (الأزرق)";
        editSource.Tag="reading-edit-source";
        actionsRow.Children.Add(editSource);
        editOutput=Action("مربع الترجمة",()=>{draw=false;dragOutput=true;note.Text="اسحب مربع الترجمة أو مقابضه.";Render();});
        editOutput.ToolTip="تعديل مكان ظهور الترجمة (البنفسجي)";
        editOutput.Tag="reading-edit-output";
        foreach(var item in new[]{editSource,editOutput}){item.FontSize=13;item.MinHeight=40;item.Padding=new Thickness(3,2,3,2);}
        actionsRow.Children.Add(editOutput);
        readingSettings.Children.Add(actionsRow);
        readingSettings.Children.Add(sourcePositionNote);

        var presets=new UniformGrid{Columns=2};
        presets.Children.Add(Action("+ قوائم اللعبة",()=>Add(ReadingArea.Menu())));
        presets.Children.Add(Action("+ وصف مهمة الخريطة",()=>Add(ReadingArea.MapCard() with{MapStyle="overlay"})));
        presets.Children.Add(Action("+ تلميحات اللعبة",()=>Add(ReadingArea.Tip())));
        presets.Children.Add(Action("+ جوال اللعبة",()=>Add(ReadingArea.Phone())));
        var carButton=Action("+ جوال السيارة",()=>Add(ReadingArea.CarPhone()));carButton.Tag="add-car-phone";
        presets.Children.Add(carButton);
        var bikeButton=Action("+ جوال الدباب",()=>Add(ReadingArea.BikePhone()));bikeButton.Tag="add-bike-phone";
        presets.Children.Add(bikeButton);
        presets.Children.Add(Action("+ المهام السفلية",()=>Add(ReadingArea.Instructions())));
        presets.Children.Add(Action("+ رسالة واردة",()=>Add(ReadingArea.Notification())));
        var controlButton=Action("+ تعليمات الأزرار",()=>Add(ReadingArea.Controls()));controlButton.Tag="add-controls";
        presets.Children.Add(controlButton);
        presets.Children.Add(Action("استيراد تخطيط",Import));
        presets.Children.Add(Action("تصدير ومشاركة",Export));
        var addCards=EditorSection("إضافة بطاقة أو استيراد تخطيط",presets);

        var format=new StackPanel();
        void ApplyDialogueLook(DialogueStyleSnapshot snapshot,string message)
        {
            if(Selected is not {Kind:ReadingAreaKind.Dialogue})return;
            Edit(snapshot.ApplyTo);
            LoadSelection();
            saveTimer.Stop();Save();
            note.Text=message;
        }
        void ChooseOriginal()
        {
            var slots=controller.DialogueStyles;
            if(slots.Original is {} original){
                ApplyDialogueLook(original,"رجع التنسيق الأصلي. أماكن المربعات وإعدادات القراءة ما تغيّرت.");
                return;
            }
            var chosen=ChooseOriginalDialogueBackup();
            if(chosen is null)return;
            controller.KeepOriginalDialogueStyle(chosen);
            ApplyDialogueLook(controller.DialogueStyles.Original??chosen,"استُرجع شكل الحوار من النسخة الاحتياطية وثُبّت كتنسيق أصلي.");
        }
        void ApplyDialoguePreset(DialoguePresentationPreset preset)
        {
            if(Selected is not {Kind:ReadingAreaKind.Dialogue} area)return;
            // If an old installation overwrote its original, previews stay usable without
            // claiming that active or custom values are the original.
            var slots=controller.DialogueStyles;
            var basis=(slots.Original??slots.Saved??DialogueStyleSnapshot.From(area)).ApplyTo(area);
            ApplyDialogueLook(DialogueStyleSnapshot.From(area.WithDialoguePresentation(basis,preset)),
                "طُبّق القالب على مظهر الحوار فقط. تنسيقك الأصلي والمحفوظ يبقيان كما هما.");
        }
        var personalActions=new WrapPanel();
        personalActions.Children.Add(Action("التنسيق الأصلي",ChooseOriginal));
        personalActions.Children.Add(Action("تنسيقي المحفوظ",()=>{
            if(controller.DialogueStyles.Saved is {} saved)ApplyDialogueLook(saved,"طُبّق تنسيقك المحفوظ. التنسيق الأصلي باقي كما هو.");
            else note.Text="ما فيه تنسيق إضافي محفوظ. عدّل المظهر واضغط حفظ تنسيق جديد.";
        }));
        personalActions.Children.Add(Action("حفظ تنسيق جديد",()=>{
            if(Selected is {Kind:ReadingAreaKind.Dialogue} area){
                controller.SaveCustomDialogueStyle(DialogueStyleSnapshot.From(area));
                note.Text="حُفظ في «تنسيقي المحفوظ». ما تغيّر التنسيق الأصلي.";
            }
        }));
        dialoguePresets.Children.Add(personalActions);
        var presetOptions=new StackPanel();
        presetOptions.Children.Add(Action("تغطية نص اللعبة · خلفية ١٠٠٪",()=>ApplyDialoguePreset(DialoguePresentationPreset.CoverOriginal)));
        presetOptions.Children.Add(Action("فوق النص · خط عريض بلا خلفية",()=>ApplyDialoguePreset(DialoguePresentationPreset.OutlineAbove)));
        presetOptions.Children.Add(Action("فوق النص · خلفية مستديرة",()=>ApplyDialoguePreset(DialoguePresentationPreset.RoundedAbove)));
        dialoguePresets.Children.Add(EditorSection("جرّب قالبًا للحوار",presetOptions));
        format.Children.Add(dialoguePresets);
        AddField(format,"الخط",font);
        AddSlider(format,"حجم الخط",size,"0");
        format.Children.Add(match);
        format.Children.Add(outline);
        AddField(manualAppearance,"الخلفية",back);
        AddSlider(manualAppearance,"عتامة الخلفية %",opacity,"0");
        AddField(manualAppearance,"موضع العرض",placement);
        AddField(manualAppearance,"المحاذاة الأفقية",align);
        AddField(manualAppearance,"المحاذاة الرأسية",vertical);
        format.Children.Add(manualAppearance);
        speakerOptions.Children.Add(speaker);
        AddField(speakerOptions,"لون اسم الشخصية",palette);
        manualAppearance.Children.Add(speakerOptions);
        var frameStyle=new StackPanel();
        frameStyle.Children.Add(accent);
        AddSlider(frameStyle,"شفافية الإطار %",accentOpacity,"0");
        AddSlider(frameStyle,"قوة لون الإطار %",accentStrength,"0");
        manualAppearance.Children.Add(EditorSection("إطار فايس سيتي",frameStyle));
        mapStyle.Tag="map-style";
        mapStyle.ToolTip="اضبط مربع القراءة حول وصف الخريطة ليغطي النص مع بقاء الأرقام والرموز الأصلية.";
        AddField(mapOptions,"عرض ترجمة الخريطة",mapStyle);
        appearanceSettings.Children.Add(mapOptions);
        mapStyle.SelectionChanged+=(_,_)=>{
            if(updating)return;
            Edit(a=>a with{MapStyle=mapStyle.SelectedIndex switch{1=>"classic",2=>"overlay",_=>"formatted"}});
            saveTimer.Stop();
            Save();
            LoadSelection();
        };
        AddField(spatialOptions,"عرض الترجمة",spatialStyle);
        appearanceSettings.Children.Add(spatialOptions);
        spatialStyle.SelectionChanged+=(_,_)=>{
            if(updating)return;
            Edit(a=>a with{SpatialStyle=spatialStyle.SelectedIndex switch{1=>"cover",2=>"legacy",_=>"adjacent"}});
            LoadSelection();
            saveTimer.Stop();
            Save();
        };
        AddField(phoneOptions,"أسلوب جوال اللعبة",phoneStyle);
        appearanceSettings.Children.Add(phoneOptions);
        appearanceSettings.Children.Add(EditorSection("تنسيق النص",format,expanded:true));

        var position=new StackPanel();
        Coordinates(position,"source","مربع القراءة · %");
        Coordinates(outputOptions,"output","مربع الترجمة · %");
        var outputSize=new UniformGrid{Columns=2};
        var growOutput=Action("تكبير مربع الترجمة +",()=>ResizeOutput(1.2));
        growOutput.Tag="grow-area-output";
        outputSize.Children.Add(growOutput);
        outputSize.Children.Add(Action("تصغير مربع الترجمة −",()=>ResizeOutput(1/1.2)));
        outputOptions.Children.Add(outputSize);
        position.Children.Add(outputOptions);
        position.Children.Add(Action("رسم جديد للمربع المختار",()=>{draw=true;note.Text=dragOutput?"اسحب على المعاينة لرسم مربع الترجمة.":"اسحب على المعاينة لرسم مربع القراءة.";Render();}));
        readingSettings.Children.Add(position);
        AddField(readingSettings,"قارئ النص لهذه البطاقة",ocrReader);
        readingSettings.Children.Add(Action("استخدام موضع العرض التلقائي المحفوظ",()=>{
            if(Selected is not {} a||a.Kind==ReadingAreaKind.Dialogue)return;
            Edit(item=>item with{ManualOutput=false});
            LoadSelection();note.Text="عاد الموضع التلقائي لهذه البطاقة. مربع الظهور اليدوي ما زال محفوظًا.";
        }));


        var advanced=new StackPanel();
        advanced.Children.Add(quickDialogue);
        foreach(var option in new[]{structured,autoDetect,coverMin,early,stack,ride,reviewed,centerOnly})advanced.Children.Add(option);
        AddSlider(notificationOptions,"مهلة قراءة التنبيه بعد اختفاء الأصل · ms",notificationHold,"0");
        advanced.Children.Add(notificationOptions);
        AddSlider(advanced,"تدرج الظهور · ms",fade,"0");
        AddSlider(timingOptions,"مدة المنطقة · ms",duration,"0");
        AddSlider(timingOptions,"فاصل قراءة المنطقة · ms",interval,"0");
        advanced.Children.Add(timingOptions);
        timingSettings.Children.Add(advanced);

        var manage=new StackPanel();
        var extra=Action("+ منطقة قراءة إضافية بنفس التنسيق",AddAdditional);
        extra.Tag="add-additional-area";
        manage.Children.Add(extra);
        manage.Children.Add(Action("استعادة إعداداتي الأساسية لهذه البطاقة",()=>{if(Selected is {} a){var saved=controller.ReadingBaseline.Areas.FirstOrDefault(x=>x.Id==a.Id);areas[list.SelectedIndex]=saved??ReadingArea.Restore(a);LoadSelection();Save();}}));
        manage.Children.Add(Action("اعتماد الإعدادات الحالية كأساسية",()=>{Save();controller.SaveReadingBaseline(new ReadingLayout(1,areas.ToArray()));note.Text="حُفظ تخطيط البطاقات للاستعادة.";}));
        manage.Children.Add(Action("مواضع البرنامج الافتراضية لهذه البطاقة",()=>{if(Selected is {} a){areas[list.SelectedIndex]=ReadingArea.Restore(a);LoadSelection();Save();}}));
        manage.Children.Add(Action("حذف البطاقة",Remove));
        managementSettings.Children.Add(cardIdentity);
        managementSettings.Children.Add(addCards);
        managementSettings.Children.Add(manage);
        Content=root;
        list.SelectionChanged+=(_,_)=>{
            dirtyCoordinates.Clear();
            scrollToInspectorTop?.Invoke();
            dragging=false;
            draw=false;
            dragOutput=false;
            canvas.ReleaseMouseCapture();
            scroll.ScrollToTop();
            LoadSelection();
        };name.TextChanged+=(_,_)=>{
            Edit(a=>a with{Name=name.Text});
            if(!updating&&Selected is {} a&&list.SelectedItem is ComboBoxItem item){item.Content=a.Name;UpdateSelectionVisual(a);}
        };
        void SetEnabled(bool value){if(updating)return;Edit(a=>a with{Enabled=value});saveTimer.Stop();Save();UpdateEnabled();}
        enabled.Checked+=(_,_)=>SetEnabled(true);enabled.Unchecked+=(_,_)=>SetEnabled(false);
        foreach(var c in new[]{font,back,align,vertical,placement,palette,phoneStyle})c.SelectionChanged+=(_,_)=>AppearanceChanged();
        foreach(var c in new[]{match,outline,speaker,structured,autoDetect,accent,coverMin,early,stack,ride,reviewed,centerOnly}){c.Checked+=(_,_)=>AppearanceChanged();c.Unchecked+=(_,_)=>AppearanceChanged();}
        size.ValueChanged+=(_,_)=>{if(updating)return;Edit(a=>a.WithFontSize((int)size.Value));updating=true;match.IsChecked=false;updating=false;};notificationHold.ValueChanged+=(_,_)=>AppearanceChanged();opacity.ValueChanged+=(_,_)=>Edit(a=>a with{Background=(int)opacity.Value});duration.ValueChanged+=(_,_)=>Edit(a=>a with{DurationMs=(int)duration.Value});interval.ValueChanged+=(_,_)=>Edit(a=>a with{IntervalMs=(int)interval.Value});fade.ValueChanged+=(_,_)=>AppearanceChanged();accentOpacity.ValueChanged+=(_,_)=>AppearanceChanged();accentStrength.ValueChanged+=(_,_)=>AppearanceChanged();
        demo.Checked+=(_,_)=>{refreshDialoguePreviewControls?.Invoke();Render();};demo.Unchecked+=(_,_)=>{refreshDialoguePreviewControls?.Invoke();Render();};sample.TextChanged+=(_,_)=>Render();
        canvas.MouseLeftButtonDown+=(_,e)=>{Begin(e.GetPosition(canvas));if(dragging)canvas.CaptureMouse();e.Handled=true;};canvas.MouseMove+=(_,e)=>{if(dragging)Move(e.GetPosition(canvas));};canvas.MouseLeftButtonUp+=(_,e)=>{End();canvas.ReleaseMouseCapture();};canvas.LostMouseCapture+=(_,_)=>End();
        canvas.TouchDown+=(_,e)=>{Begin(e.GetTouchPoint(canvas).Position);if(dragging)e.TouchDevice.Capture(canvas);e.Handled=true;};canvas.TouchMove+=(_,e)=>{if(dragging)Move(e.GetTouchPoint(canvas).Position);e.Handled=true;};canvas.TouchUp+=(_,e)=>{End();e.TouchDevice.Capture(null);e.Handled=true;};
        saveTimer.Tick+=(_,_)=>{saveTimer.Stop();Save();};frames.Tick+=(_,_)=>Refresh();Loaded+=(_,_)=>{frames.Start();if(!subscribed){subscribed=true;controller.AreaCaptionShown+=LiveArea;controller.LiveSubtitleShown+=LiveDialogue;controller.SubtitlesCleared+=ClearDialogue;controller.AreasCleared+=ClearLive;}};Unloaded+=(_,_)=>{frames.Stop();if(subscribed){subscribed=false;controller.AreaCaptionShown-=LiveArea;controller.LiveSubtitleShown-=LiveDialogue;controller.SubtitlesCleared-=ClearDialogue;controller.AreasCleared-=ClearLive;}if(saveTimer.IsEnabled){saveTimer.Stop();Save();}};
        Rebuild(0);
    }
    private static InputBox Input()=>new(){MinHeight=34,Margin=new Thickness(2),Background=new SolidColorBrush(Color.FromRgb(14,23,34)),Foreground=Brushes.White,Padding=new Thickness(5)};
    private static CheckBox Check(string title)=>new(){Content=title,MinHeight=36,Margin=new Thickness(4),Foreground=Brushes.White};
    private static ComboBox Choice(string[] values){var c=new ComboBox{MinHeight=36,Margin=new Thickness(3)};foreach(var s in values)c.Items.Add(s);return c;}
    private static Slider Slide(int min,int max)=>new(){Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(5)};
    private static Button Action(string title,Action action){var b=new Button{Content=title,MinHeight=40,MinWidth=0,Padding=new Thickness(4),Margin=new Thickness(3)};if(title.StartsWith("حذف",StringComparison.Ordinal)){b.ToolTip="حذف البطاقة المحددة";b.Background=new SolidColorBrush(Color.FromRgb(125,35,55));b.Foreground=Brushes.White;}b.Click+=(_,_)=>action();return b;}
    private static void AddField(Panel panel,string label,Control input)
    {
        var heading=new TextBlock{Text=label,Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap};
        System.Windows.Automation.AutomationProperties.SetLabeledBy(input,heading);
        panel.Children.Add(heading);
        panel.Children.Add(input);
    }

    private static Expander EditorSection(string title,UIElement content,bool expanded=false)
    {
        var section=new Expander{Header=title,Content=content,IsExpanded=expanded,Foreground=Brushes.White,
            Margin=new Thickness(0,4,0,4)};
        section.SetResourceReference(Control.TemplateProperty,"ReadingEditorSectionTemplate");
        return section;
    }

    internal static void AddSlider(StackPanel p,string text,Slider slider,string format){
        p.Children.Add(new TextBlock{Text=text,Margin=new Thickness(4)});
        var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var input=Input();input.Tag="numeric-"+text;input.FlowDirection=FlowDirection.LeftToRight;input.TextAlignment=TextAlignment.Center;
        double step=slider.Maximum>1000?50:slider.Maximum>100?10:1;
        var minus=Action("−",()=>slider.Value=Math.Max(slider.Minimum,slider.Value-step));var plus=Action("+",()=>slider.Value=Math.Min(slider.Maximum,slider.Value+step));
        foreach(var control in new Control[]{minus,input,plus})control.SetBinding(IsEnabledProperty,new Binding("IsEnabled"){Source=slider});
        void Update()=>input.Text=slider.Value.ToString(format,CultureInfo.InvariantCulture);
        void Apply(){var value=new string(input.Text.Trim().Select(c=>char.IsDigit(c)?(char)('0'+char.GetNumericValue(c)):c).ToArray());if(double.TryParse(value,NumberStyles.Number,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n))slider.Value=Math.Clamp(n,slider.Minimum,slider.Maximum);Update();}
        input.LostKeyboardFocus+=(_,_)=>Apply();input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){Apply();e.Handled=true;}};slider.ValueChanged+=(_,_)=>Update();Update();
        Grid.SetColumn(input,1);Grid.SetColumn(plus,2);row.Children.Add(minus);row.Children.Add(input);row.Children.Add(plus);p.Children.Add(row);
    }
    private void Coordinates(StackPanel panel,string key,string title){var grid=new UniformGrid{Columns=4};var inputs=new List<InputBox>();foreach(var label in new[]{"اليسار","الأعلى","العرض","الارتفاع"}){var cell=new StackPanel();cell.Children.Add(new TextBlock{Text=label,FontSize=12,Margin=new Thickness(3)});var input=Input();input.FlowDirection=FlowDirection.LeftToRight;inputs.Add(input);cell.Children.Add(input);grid.Children.Add(cell);input.TextChanged+=(_,_)=>{if(!updating&&Selected is {} edited)dirtyCoordinates[key]=edited.Id;};input.LostKeyboardFocus+=(_,_)=>ApplyCoordinates(key);input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){ApplyCoordinates(key);e.Handled=true;}};}coordinates[key]=inputs.ToArray();panel.Children.Add(new TextBlock{Text=title,Margin=new Thickness(4)});panel.Children.Add(grid);}
    private void ApplyCoordinates(string key){if(updating||Selected is not {} a||!dirtyCoordinates.Remove(key,out var edited)||edited!=a.Id)return;try{var n=coordinates[key].Select(t=>double.Parse(new string(t.Text.Trim().TrimEnd('%','٪').Select(c=>char.IsDigit(c)?(char)('0'+char.GetNumericValue(c)):c).ToArray()).Replace(',','.').Replace('٫','.'),CultureInfo.InvariantCulture)/100).ToArray();if(n.Any(x=>!double.IsFinite(x))||n[2]<.03||n[3]<.03)throw new FormatException();var b=ReadingArea.Bound(new(n[1],n[1]+n[3],n[0],n[0]+n[2]));if(key=="source"?a.Source!=b:a.Output!=b)Edit(x=>key=="source"?x with{Source=b}:x.WithManualOutput(b));LoadSelection();}catch(FormatException){note.Text="أدخل نسبًا صحيحة: يسار، أعلى، عرض، ارتفاع. أصغر ضلع 3%.";}}
    private void UpdateCoordinates(){if(Selected is not {} a)return;bool old=updating;updating=true;foreach(var key in new[]{"source","output"}){var b=key=="source"?a.Source:a.Output;var n=new[]{b.Left,b.Top,b.Right-b.Left,b.Bottom-b.Top};for(int i=0;i<4;i++){coordinates[key][i].Text=(n[i]*100).ToString("0.0",CultureInfo.InvariantCulture);coordinates[key][i].IsReadOnly=false;}}updating=old;}
    private void ResizeOutput(double factor){Edit(a=>a.ResizeOutput(factor));LoadSelection();note.Text="تغيّر مربع الترجمة للبطاقة المختارة فقط؛ مربع القراءة محفوظ.";}
    private void AppearanceChanged(){if(updating)return;Edit(a=>a with{Structured=structured.IsChecked==true,AutoDetect=autoDetect.IsChecked==true,Appearance=new(Font:CaptionAppearance.Fonts[Math.Max(0,font.SelectedIndex)],Backdrop:CaptionAppearance.Backdrops[Math.Max(0,back.SelectedIndex)],Align:H[Math.Max(0,align.SelectedIndex)],Vertical:V[Math.Max(0,vertical.SelectedIndex)],Position:CaptionAppearance.Positions[Math.Max(0,placement.SelectedIndex)],MatchSize:match.IsChecked==true,SpeakerColors:speaker.IsChecked==true,SpeakerColor:Colors[Math.Max(0,palette.SelectedIndex)],Outline:outline.IsChecked==true,FadeMs:(int)fade.Value,Accent:accent.IsChecked==true,CoverMinimum:coverMin.IsChecked==true,CoverEarly:early.IsChecked==true,StackUp:stack.IsChecked==true,Ride:ride.IsChecked==true,ReviewedOnly:reviewed.IsChecked==true,CenterOnly:centerOnly.IsChecked==true,AccentOpacity:(int)accentOpacity.Value,AccentStrength:(int)accentStrength.Value,PhoneStyle:phoneStyle.SelectedIndex==1?"floating":"panel",NotificationHoldMs:(int)notificationHold.Value,BoldLabels:a.Appearance?.BoldLabels==true)});}
    private void Add(ReadingArea area){var existing=areas.FindIndex(a=>a.SamePreset(area));if(existing>=0){list.SelectedIndex=existing;note.Text="البطاقة موجودة واختيرت للتعديل. الحذف ضمن إدارة البطاقة.";return;}if(areas.Count>=25){note.Text="يمكن حفظ 24 منطقة قراءة.";return;}areas.Add(area.Validate());Rebuild(areas.Count-1);Save();}
    private void AddAdditional(){if(Selected is not {} a)return;if(areas.Count>=25){note.Text="وصلت إلى حد المناطق المحفوظة.";return;}areas.Add(a.Additional());Rebuild(areas.Count-1);Save();draw=true;dragOutput=false;note.Text="انسخنا التنسيق فقط. ارسم مكان القراءة ثم اضبط الظهور وفعّل المنطقة؛ الأصل محفوظ.";}
    private void Remove(){if(list.SelectedIndex<=0)return;var i=list.SelectedIndex;areas.RemoveAt(i);Rebuild(Math.Min(i,areas.Count-1));Save();}
    private void Rebuild(int index){updating=true;list.Items.Clear();foreach(var a in areas)list.Items.Add(new ComboBoxItem{Content=a.Name,Foreground=CardColor(a)});updating=false;list.SelectedIndex=index;LoadSelection();}
    private void UpdateSelectionVisual(ReadingArea area)
    {
        selectedTitle.Text=area.Name;
        selectedTitle.ToolTip="البطاقة المحددة: "+area.Name;
        shortcuts.Children.Clear();
        shortcuts.Children.Add(list);
        shortcuts.ToolTip="هذه اختصارات البطاقات الأولى؛ القائمة أعلى منها تعرض كل البطاقات.";
        for(int i=0;i<Math.Min(6,areas.Count);i++){
            var index=i;var item=areas[i];bool current=index==list.SelectedIndex;
            var card=Action(item.Name+(current?" · قيد التعديل":""),()=>list.SelectedIndex=index);
            card.MinHeight=32;card.Padding=new Thickness(9,3,9,3);card.ToolTip=item.Name;
            if(current){card.Background=new SolidColorBrush(Color.FromRgb(25,60,48));card.BorderBrush=new SolidColorBrush(Color.FromRgb(123,211,159));}
            shortcuts.Children.Add(card);
        }
        UpdateShortcutDensity(shortcutWidth);
    }
    private double shortcutWidth;
    private void UpdateShortcutDensity(double width)
    {
        shortcutWidth=width;
        // On a laptop the duplicate shortcut row can consume the height the video needs.
        // The card picker remains available and includes every saved reading area.
        var narrow=width>0&&width<1010;
        list.Width=narrow?220:155;
        foreach(var card in shortcuts.Children.OfType<Button>())
            card.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;
    }
    private Action? refreshDialoguePreviewControls;
    private void LoadSelection()
    {
        if(updating||Selected is not {} a)return;
        UpdateSelectionVisual(a);
        updating=true;
        ocrReader.SelectedIndex=a.OcrReader=="paddle"?1:0;
        quickDialogue.Visibility=dialoguePresets.Visibility=a.Kind==ReadingAreaKind.Dialogue?Visibility.Visible:Visibility.Collapsed;
        enabled.Visibility=a.Kind==ReadingAreaKind.Dialogue?Visibility.Collapsed:Visibility.Visible;
        spatialOptions.Visibility=a.Kind is ReadingAreaKind.Menu or ReadingAreaKind.Controls?Visibility.Visible:Visibility.Collapsed;
        spatialStyle.SelectedIndex=a.SpatialStyle switch{"cover"=>1,"legacy"=>2,_=>0};
        mapOptions.Visibility=a.Kind==ReadingAreaKind.MapCard?Visibility.Visible:Visibility.Collapsed;
        mapStyle.SelectedIndex=a.MapStyle switch{"classic"=>1,"overlay"=>2,_=>0};
        phoneOptions.Visibility=a.Kind==ReadingAreaKind.Phone?Visibility.Visible:Visibility.Collapsed;
        notificationOptions.Visibility=a.Kind==ReadingAreaKind.Notification?Visibility.Visible:Visibility.Collapsed;
        timingOptions.Visibility=a.Id=="dialogue"?Visibility.Collapsed:Visibility.Visible;
        bool followsSource=a.UsesMapOverlay||a.UsesSpatialLabels;
        outputOptions.Visibility=Visibility.Visible;
        manualAppearance.Visibility=followsSource?Visibility.Collapsed:Visibility.Visible;
        speakerOptions.Visibility=a.Kind==ReadingAreaKind.Dialogue?Visibility.Visible:Visibility.Collapsed;
        outline.Visibility=a.UsesMapOverlay||a.UsesSpatialLabels&&a.SpatialStyle=="cover"?Visibility.Collapsed:Visibility.Visible;
        editOutput.Visibility=Visibility.Visible;
        sourcePositionNote.Text="تعديل الظهور لا يغيّر القراءة. يمكنك العودة للوضع التلقائي.";
        sourcePositionNote.ToolTip="مربع الظهور المحفوظ لا يغيّر القراءة. تعديله يفعّل الظهور اليدوي، مع بقاء إعداد التلقائي.";
        sourcePositionNote.Visibility=followsSource?Visibility.Visible:Visibility.Collapsed;
        cardIdentity.Visibility=a.Kind==ReadingAreaKind.Dialogue?Visibility.Collapsed:Visibility.Visible;

        foreach(var option in new[]{coverMin,early,stack,ride,centerOnly})option.Visibility=a.Kind==ReadingAreaKind.Dialogue?Visibility.Visible:Visibility.Collapsed;
        structured.Visibility=a.Id!="dialogue"&&a.Kind!=ReadingAreaKind.Controls&&!followsSource?Visibility.Visible:Visibility.Collapsed;
        autoDetect.Visibility=a.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification or ReadingAreaKind.Menu?Visibility.Visible:Visibility.Collapsed;
        selectionCard.BorderBrush=CardColor(a);areaState.Foreground=Brushes.LightSteelBlue;name.Text=a.Name;name.IsEnabled=a.Id!="dialogue";enabled.IsChecked=a.Enabled;enabled.IsEnabled=a.Id!="dialogue";size.Value=a.FontSize;notificationHold.Value=a.Appearance?.NotificationHoldMs??1200;notificationHold.IsEnabled=a.Kind==ReadingAreaKind.Notification;opacity.Value=a.Background;duration.Value=a.DurationMs;duration.IsEnabled=a.Id!="dialogue";interval.Value=a.IntervalMs;interval.IsEnabled=a.Id!="dialogue";structured.IsEnabled=a.Id!="dialogue"&&a.Kind!=ReadingAreaKind.Controls;structured.IsChecked=a.Structured;autoDetect.IsChecked=a.AutoDetect;autoDetect.IsEnabled=a.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification or ReadingAreaKind.Menu;var s=a.Appearance??new();phoneStyle.IsEnabled=a.Kind==ReadingAreaKind.Phone;phoneStyle.SelectedIndex=s.PhoneStyle=="floating"?1:0;font.SelectedIndex=Array.IndexOf(CaptionAppearance.Fonts,s.Font);back.SelectedIndex=Array.IndexOf(CaptionAppearance.Backdrops,s.Backdrop);align.SelectedIndex=Array.IndexOf(H,s.Align);vertical.SelectedIndex=Array.IndexOf(V,s.Vertical);placement.SelectedIndex=Array.IndexOf(CaptionAppearance.Positions,s.Position);palette.SelectedIndex=Array.IndexOf(Colors,s.SpeakerColor);match.IsChecked=s.MatchSize;outline.IsChecked=s.Outline;speaker.IsChecked=s.SpeakerColors;fade.Value=s.FadeMs;accent.IsChecked=s.Accent;accentOpacity.Value=s.AccentOpacity;accentStrength.Value=s.AccentStrength;coverMin.IsChecked=s.CoverMinimum;early.IsChecked=s.CoverEarly;stack.IsChecked=s.StackUp;ride.IsChecked=s.Ride;reviewed.IsChecked=s.ReviewedOnly;centerOnly.IsChecked=s.CenterOnly;foreach(var option in new[]{coverMin,early,stack,ride,centerOnly})option.IsEnabled=a.Kind==ReadingAreaKind.Dialogue;reviewed.IsEnabled=true;
        updating=false;
        refreshDialoguePreviewControls?.Invoke();
        UpdateEnabled();
        UpdateCoordinates();
        Render();
    }
    private void UpdateEnabled()
    {
        if(Selected is not {} area)return;
        enabled.Content=area.Enabled?"القراءة مفعّلة":"القراءة موقوفة";
        enabled.Foreground=area.Enabled?Brushes.PaleGreen:Brushes.LightGray;
        enabled.IsEnabled=area.Kind!=ReadingAreaKind.Dialogue;
        cardPauseNote.Visibility=area.Kind!=ReadingAreaKind.Dialogue&&controller.DialogueCardsOnly
            ?Visibility.Visible:Visibility.Collapsed;
        areaState.Text=controller.ReadingAreaStatus(area.Id);
    }
    private void Edit(Func<ReadingArea,ReadingArea> change){if(updating||Selected is not {} a)return;var changed=change(a).Validate();areas[list.SelectedIndex]=changed;saveTimer.Stop();saveTimer.Start();UpdateCoordinates();Render();}
    private DialogueStyleSnapshot? ChooseOriginalDialogueBackup()
    {
        var backups=DialogueStyleBackups.Read();
        if(backups.Count==0){
            note.Text="ما لقينا نسخة قديمة للتنسيق. ما استبدلنا أي شيء وما اعتبرنا التنسيق الحالي أصليًا.";
            return null;
        }
        var picker=new Window{Title="استرجاع شكل الحوار الأصلي",Owner=Window.GetWindow(this),Width=570,
            SizeToContent=SizeToContent.Height,MaxHeight=560,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=new SolidColorBrush(Color.FromRgb(18,28,40)),Foreground=Brushes.White,
            FlowDirection=FlowDirection.RightToLeft};
        picker.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});
        var body=new StackPanel{Margin=new Thickness(18)};
        body.Children.Add(new TextBlock{Text="اختر نسخة تسبق الحفظ بالغلط. بيتغير شكل الحوار فقط، بدون مربعات القراءة أو الربط أو السجل.",
            Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)});
        var list=new ComboBox{ItemsSource=backups,SelectedIndex=-1,Margin=new Thickness(5),MinHeight=41};
        body.Children.Add(list);
        var samplePlate=new Border{Background=new SolidColorBrush(Color.FromRgb(77,96,107)),Padding=new Thickness(12),MinHeight=90,
            CornerRadius=new CornerRadius(7),Margin=new Thickness(5)};
        body.Children.Add(samplePlate);
        DialogueStyleSnapshot? selected=null;
        var restore=Action("ثبّت هذا كالتنسيق الأصلي",()=>{if(selected is not null)picker.DialogResult=true;});
        restore.IsEnabled=false;
        var row=new WrapPanel();row.Children.Add(restore);row.Children.Add(Action("إلغاء",picker.Close));body.Children.Add(row);
        list.SelectionChanged+=(_,_)=>{
            selected=(list.SelectedItem as DialogueStyleBackups.Option)?.Style;
            restore.IsEnabled=selected is not null;
            if(selected is not {} choice)return;
            var preview=CaptionVisual.Text("جيسون: افتح الباب يا لوسيا. سنعود إلى المنزل.",choice.Appearance,
                Math.Clamp(choice.FontSize,14,48),choice.Background);
            preview.HorizontalAlignment=HorizontalAlignment.Center;preview.VerticalAlignment=VerticalAlignment.Center;
            samplePlate.Child=preview;
        };
        picker.Content=body;
        return picker.ShowDialog()==true?selected:null;
    }
    private void Save(){controller.DialogueOcrReader=areas[0].OcrReader;controller.DialogueOutput=areas[0].Output;controller.Settings=controller.Settings with{Region=areas[0].Source,Style=controller.Settings.Style with{FontSize=areas[0].FontSize,Background=areas[0].Background,Appearance=areas[0].Appearance,StackPrevious=false}};controller.ReadingAreas=areas.Skip(1).ToArray();}
    private void Export(){Save();var dialog=new Microsoft.Win32.SaveFileDialog{Filter="ArabicGames layout (*.json)|*.json",FileName="ArabicGames-GTA6-Layout.json"};if(dialog.ShowDialog()==true)System.IO.File.WriteAllText(dialog.FileName,new ReadingLayout(1,areas.ToArray()).Export());}
    private void Import(){var dialog=new Microsoft.Win32.OpenFileDialog{Filter="ArabicGames layout (*.json)|*.json"};if(dialog.ShowDialog()!=true)return;try{var imported=ReadingLayout.Import(System.IO.File.ReadAllText(dialog.FileName));areas.Clear();var dialogue=imported.Areas.Single(a=>a.Kind==ReadingAreaKind.Dialogue) with{Id="dialogue"};areas.Add(dialogue);areas.AddRange(imported.Areas.Where(a=>a.Kind!=ReadingAreaKind.Dialogue));Rebuild(0);Save();}catch(Exception e)when(e is ArgumentException or System.Text.Json.JsonException or System.IO.IOException){note.Text="لم نستورد الملف: "+e.Message;}}
    private void LiveArea(AreaCaption caption)
    {
        if(latestRevisions.TryGetValue(caption.Id,out var previousRevision)&&previousRevision>=caption.Revision)return;
        latestRevisions[caption.Id]=caption.Revision;
        if(caption.Clear){if(!live.Remove(caption.Id))return;rendered.Remove(caption.Id);}
        else{
            bool unchanged=live.TryGetValue(caption.Id,out var prior)&&prior.Caption.Text==caption.Text&&
                ReferenceEquals(prior.Caption.Panel,caption.Panel)&&prior.Caption.Output==caption.Output&&
                prior.Caption.Appearance==caption.Appearance&&prior.Caption.FontSize==caption.FontSize&&prior.Caption.Background==caption.Background;
            live[caption.Id]=(unchanged?prior.Caption:caption,Environment.TickCount64+caption.DurationMs);
            if(unchanged)return;
        }
        Render();
    }
    private void LiveDialogue(string text,int ms,GameTranslator.Core.TextBox? box){liveDialogue=text;liveBox=box;dialogueUntil=Environment.TickCount64+ms;Render();}
    private void ClearDialogue(){liveDialogue="";dialogueUntil=0;Render();}
    private void ClearLive(){live.Clear();rendered.Clear();latestRevisions.Clear();Render();}
    private readonly TextBlock previewRate=new(){FontSize=11,Foreground=Brushes.LightSteelBlue,Margin=new Thickness(6,4,6,4),VerticalAlignment=VerticalAlignment.Center,ToolTip="معدل رسم المعاينة فقط؛ ليس زمن القراءة أو الترجمة أو بث Xbox."};
    private long lastPreviewRateAt;
    private int previewPainted;
    private int previewBusy;
    private readonly Func<bool> pausePreview;
    private async void Refresh(){
        if(!IsVisible)return;
        if(controller.LastFrame is null&&last is not null){image.Source=null;previewBitmap=null;last=null;Render();}
        if(Selected is {} selected){var status=controller.ReadingAreaStatus(selected.Id);if(areaState.Text!=status)areaState.Text=status;}frames.Interval=TimeSpan.FromMilliseconds(1000d/controller.Timing.PreviewFps);
        if(!pausePreview()&&controller.LastFrame is {} f&&!ReferenceEquals(last,f)&&Interlocked.Exchange(ref previewBusy,1)==0){try{var picture=controller.Timing.FullResolutionPreview||Math.Max(f.Width,f.Height)<=1280?f:await Task.Run(()=>f.Fit(1280));if(!IsVisible||pausePreview()||controller.LastFrame is null)return;bool first=last is null;last=f;if(previewBitmap is null||previewBitmap.PixelWidth!=picture.Width||previewBitmap.PixelHeight!=picture.Height){previewBitmap=new WriteableBitmap(picture.Width,picture.Height,96,96,PixelFormats.Bgr32,null);image.Source=previewBitmap;RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.LowQuality);}previewBitmap.WritePixels(new Int32Rect(0,0,picture.Width,picture.Height),picture.Pixels,picture.Stride,0);previewPainted++;if(first)Render();}finally{Volatile.Write(ref previewBusy,0);}}
        var timeNow=Environment.TickCount64;
        if(lastPreviewRateAt==0)lastPreviewRateAt=timeNow;
        else if(timeNow-lastPreviewRateAt>=1250){
            var shown=Math.Round(previewPainted*1000d/(timeNow-lastPreviewRateAt));
            previewRate.Text=$"المعاينة {shown:0}/{controller.Timing.PreviewFps} إطار/ث";
            lastPreviewRateAt=timeNow;previewPainted=0;
        }
        var expired=live.Where(x=>Environment.TickCount64>=x.Value.Until).Select(x=>x.Key).ToArray();foreach(var id in expired){live.Remove(id);rendered.Remove(id);}if(expired.Length>0||dialogueUntil>0&&Environment.TickCount64>=dialogueUntil){dialogueUntil=0;Render();}
    }
    private void RenderLive(){
        foreach(var (id,state) in live){if(Environment.TickCount64>=state.Until)continue;var c=state.Caption;var area=areas.FirstOrDefault(x=>x.Id==id);if(area is null)continue;
            if(!rendered.TryGetValue(id,out var cached)||!ReferenceEquals(cached.Caption,c)){
                var visual=c.Panel is {} panel?CaptionVisual.Panel(panel,area with{Output=c.Output,Appearance=c.Appearance??area.Appearance,FontSize=c.FontSize,Background=c.Background},1280,720):CaptionVisual.Text(c.Text,c.Appearance,c.FontSize*1280d/1920,c.Background);
                cached=(c,visual);rendered[id]=cached;
            }
            var v=cached.Visual;v.Width=(c.Output.Right-c.Output.Left)*1280;v.Height=(c.Output.Bottom-c.Output.Top)*720;v.IsHitTestVisible=false;Canvas.SetLeft(v,c.Output.Left*1280);Canvas.SetTop(v,c.Output.Top*720);canvas.Children.Add(v);
        }
        if(Environment.TickCount64<dialogueUntil&&!string.IsNullOrWhiteSpace(liveDialogue))DrawPreview(areas[0],liveDialogue,liveBox);
    }
    private void DrawPreview(ReadingArea area,string text,GameTranslator.Core.TextBox? source=null){
        var a=area.ManualOutput?(area.Appearance??new()) with{Position="custom"}:area.Appearance??new();var box=area.UsesMapOverlay?area.Source:a.Position=="custom"?area.Output:source is {} b?new CropRegion(b.Top,b.Bottom,b.Left,b.Right):area.Source;
        var visual=CaptionVisual.Text(text,a,CaptionSizing.FontPixels(area.FontSize,1280,720,a.MatchSize,source is not null?controller.LastCaptionLineHeight:null),area.Background);visual.MaxWidth=(box.Right-box.Left)*1280;visual.IsHitTestVisible=false;
        if(a.Position=="cover"&&a.CoverMinimum){visual.MinHeight=(box.Bottom-box.Top)*720;visual.MinWidth=visual.MaxWidth;}
        visual.Measure(new Size(visual.MaxWidth,double.PositiveInfinity));
        double w=visual.DesiredSize.Width,h=visual.DesiredSize.Height,x=box.Left*1280+(a.Align=="right"?(box.Right-box.Left)*1280-w:a.Align=="left"?0:((box.Right-box.Left)*1280-w)/2),y=box.Top*720;
        y=a.Position switch{"above"=>y-h-4,"below"=>box.Bottom*720+4,"cover"=>y+((box.Bottom-box.Top)*720-h)/2,_=>y+(a.Vertical=="top"?0:a.Vertical=="center"?((box.Bottom-box.Top)*720-h)/2:(box.Bottom-box.Top)*720-h)};
        Canvas.SetLeft(visual,Math.Clamp(x,0,Math.Max(0,1280-w)));Canvas.SetTop(visual,Math.Clamp(y,0,Math.Max(0,720-h)));canvas.Children.Add(visual);
    }
    private void Render(){canvas.Children.Clear();canvas.Children.Add(image);if(last is null)canvas.Children.Add(sampleBadgeHolder!);if(IsExpandedPreview||demo.IsChecked!=true||Selected?.Kind!=ReadingAreaKind.Dialogue)RenderLive();if(IsExpandedPreview)return;foreach(var a in areas.Where(a=>a.Id==Selected?.Id)){Draw(a,a.Source,false);Draw(a,a.Output,true);}if(demo.IsChecked==true&&Selected is {Kind:ReadingAreaKind.Dialogue} selectedArea)DrawPreview(selectedArea,sample.Text);}
    private void Draw(ReadingArea area,CropRegion bounds,bool output)
    {
        bool active=output==dragOutput;
        Brush color=new SolidColorBrush(!area.Enabled?Color.FromRgb(129,146,163):output?Color.FromRgb(200,187,255):Color.FromRgb(168,202,255));
        double x=bounds.Left*1280,y=bounds.Top*720,w=(bounds.Right-bounds.Left)*1280,h=(bounds.Bottom-bounds.Top)*720;
        void Outline(Brush stroke,double thickness,Brush fill)
        {
            var rect=new Rectangle{Width=w,Height=h,Stroke=stroke,StrokeThickness=thickness,
                StrokeDashArray=output?new DoubleCollection{4,3}:null,Fill=fill,IsHitTestVisible=false};
            Canvas.SetLeft(rect,x);Canvas.SetTop(rect,y);canvas.Children.Add(rect);
        }
        Outline(Brushes.Black,active?12:7,Brushes.Transparent);
        Outline(color,active?6:3,new SolidColorBrush(Color.FromArgb(active?(byte)24:(byte)0,30,130,165)));
        var label=new Border{Background=Brushes.Black,BorderBrush=color,BorderThickness=new Thickness(2),
            CornerRadius=new CornerRadius(6),Padding=new Thickness(8,3,8,3),IsHitTestVisible=false,
            Child=new TextBlock{Text=area.Name+" · "+(output?"الظهور اليدوي المحفوظ":"القراءة")+(active?" · قيد التعديل":""),Foreground=Brushes.White,
                FontSize=23,FontWeight=active?FontWeights.Bold:FontWeights.Normal,FlowDirection=FlowDirection.RightToLeft}};
        Canvas.SetLeft(label,x+4);Canvas.SetTop(label,y>=40?y-38:y+5);canvas.Children.Add(label);
        if(!active)return;
        foreach(var p in Handles(bounds)){
            var square=new Rectangle{Width=19,Height=19,Fill=color,Stroke=Brushes.Black,StrokeThickness=3,IsHitTestVisible=false};
            Canvas.SetLeft(square,p.X-9.5);Canvas.SetTop(square,p.Y-9.5);canvas.Children.Add(square);
        }
    }
    private static Point[] Handles(CropRegion b){double l=b.Left*1280,r=b.Right*1280,t=b.Top*720,d=b.Bottom*720;return [new(l,t),new((l+r)/2,t),new(r,t),new(r,(t+d)/2),new(r,d),new((l+r)/2,d),new(l,d),new(l,(t+d)/2)];}
    private void Begin(Point p){if(IsExpandedPreview||Selected is not {} a)return;anchor=p;handle=-1;if(!draw){bool found=false;foreach(var output in new[]{dragOutput}){var b=output?a.Output:a.Source;var handles=Handles(b);for(int i=0;i<8;i++)if((handles[i]-p).Length<17){handle=i;found=true;break;}if(found){dragOutput=output;break;}}if(!found){foreach(var output in new[]{dragOutput}){var b=output?a.Output:a.Source;if(p.X>=b.Left*1280&&p.X<=b.Right*1280&&p.Y>=b.Top*720&&p.Y<=b.Bottom*720){dragOutput=output;found=true;break;}}if(!found)return;}}original=dragOutput?a.Output:a.Source;dragging=true;}
    private void Move(Point p){if(Selected is not {} a)return;double dx=(p.X-anchor.X)/1280,dy=(p.Y-anchor.Y)/720;CropRegion b;if(draw)b=new(Math.Min(anchor.Y,p.Y)/720,Math.Max(anchor.Y,p.Y)/720,Math.Min(anchor.X,p.X)/1280,Math.Max(anchor.X,p.X)/1280);else if(handle>=0){b=original;if(handle is 0 or 6 or 7)b=b with{Left=original.Left+dx};if(handle is 2 or 3 or 4)b=b with{Right=original.Right+dx};if(handle is 0 or 1 or 2)b=b with{Top=original.Top+dy};if(handle is 4 or 5 or 6)b=b with{Bottom=original.Bottom+dy};}else{dx=Math.Clamp(dx,-original.Left,1-original.Right);dy=Math.Clamp(dy,-original.Top,1-original.Bottom);b=new(original.Top+dy,original.Bottom+dy,original.Left+dx,original.Right+dx);}b=ReadingArea.Bound(b);areas[list.SelectedIndex]=dragOutput?a.WithManualOutput(b):a with{Source=b};UpdateCoordinates();Render();}
    private void End(){if(!dragging)return;dragging=false;draw=false;Save();LoadSelection();}
}
