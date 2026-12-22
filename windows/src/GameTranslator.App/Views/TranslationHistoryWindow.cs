// SPDX-License-Identifier: AGPL-3.0-only
using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Text.Json;using GameTranslator.Translation;using GameTranslator.App.Services;
namespace GameTranslator.App.Views;
public sealed class TranslationHistoryWindow:Window {
 private sealed record Row(ComparisonEntry Entry)
 {
  public string Game=>Entry.Game??"";
  public string English=>Entry.English??"";
  public string Engine=>Entry.Engine??"";
  public string Arabic=>Entry.Arabic??"";
  public string Card=>Entry.AreaName??"الحوار";
  public string Clock=>Entry.Time.ToLocalTime().ToString("HH:mm:ss");
  public string Session=>Entry.Session??"";
  public string Display=>$"{Entry.Time.ToLocalTime():HH:mm:ss} · {Card} · {English[..Math.Min(100,English.Length)]}";
  public EngineComparison.Entry Compare()=>new(Game,Engine,English,Arabic,Entry.Metrics?.TotalMs??0,Entry.Metrics?.TranslationMs??0);
 }
 private static List<Row> ReadRetainedHistory(string path)
 {
  var result=new List<Row>();
  foreach(var file in new[]{path+".previous",path}){
   try{
    using var stream=new System.IO.FileStream(file,System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.ReadWrite|System.IO.FileShare.Delete);
    using var reader=new System.IO.StreamReader(stream);
    long remaining=stream.Length;
    if(remaining>12_000_000)continue;
    while(reader.ReadLine() is {} line){
     if(line.Length>32_000)continue;
     try{
      var row=JsonSerializer.Deserialize<ComparisonEntry>(line);
      if(row is not null&&!string.IsNullOrWhiteSpace(row.English)&&!string.IsNullOrWhiteSpace(row.Arabic)
         &&row.Method is not ("rejected_output" or "failed" or "discarded" or "rejected_untranslated")) result.Add(new(row));
     }catch(JsonException){}
    }
   }catch(System.IO.FileNotFoundException){}catch(System.IO.DirectoryNotFoundException){}
  }
  result.Reverse();return result;
 }
 public TranslationHistoryWindow(string path, IReadOnlyList<TextBlock>? statusItems=null){
  var bg=new SolidColorBrush(Color.FromRgb(11,20,30));var pane=new SolidColorBrush(Color.FromRgb(19,35,47));var edge=new SolidColorBrush(Color.FromRgb(47,72,87));var mint=new SolidColorBrush(Color.FromRgb(159,234,180));
  Title="سجل الترجمات";Width=1060;Height=720;MinWidth=690;MinHeight=530;WindowStartupLocation=WindowStartupLocation.CenterOwner;
  FlowDirection=FlowDirection.RightToLeft;Background=bg;Foreground=Brushes.White;
  FontFamily=new FontFamily("pack://application:,,,/GameTranslator;component/Assets/Fonts/#Noto Sans Arabic");
  Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});
  TextBlock Text(string text,int size=16)=>new(){Text=text,FontSize=size,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
  Border Surface(UIElement value)=>new(){Child=value,Padding=new Thickness(10),Background=pane,CornerRadius=new CornerRadius(12),BorderBrush=edge,BorderThickness=new Thickness(1)};
  var layout=new DockPanel{Margin=new Thickness(14)};Content=layout;
  var head=new DockPanel();DockPanel.SetDock(head,Dock.Top);layout.Children.Add(head);
  var headActions=new WrapPanel();DockPanel.SetDock(headActions,Dock.Right);head.Children.Add(headActions);
  var back=new Button{Content="رجوع للعرض",Margin=new Thickness(5)};back.Click+=(_,_)=>Close();headActions.Children.Add(back);
  head.Children.Add(Text("سجل الترجمات",26));
  if(statusItems is {Count:>0}){
   var states=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};
   foreach(var item in statusItems){
    var stateLabel=Text("",12);
    foreach(var pair in new[]{(TextBlock.TextProperty,"Text"),(TextBlock.ForegroundProperty,"Foreground"),(TextBlock.BackgroundProperty,"Background")})
     stateLabel.SetBinding(pair.Item1,new System.Windows.Data.Binding(pair.Item2){Source=item});
    states.Children.Add(stateLabel);
   }
   var footer=Surface(states);footer.Margin=new Thickness(0,8,0,0);DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
  }
  var work=new Grid{Margin=new Thickness(0,8,0,0)};layout.Children.Add(work);
  work.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star),MinWidth=250});
  work.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(4,GridUnitType.Star),MinWidth=360});
  var fix=new StackPanel();fix.Children.Add(Text("تصحيح الترجمة",21));
  var fixPanel=Surface(new ScrollViewer{Content=fix,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});fixPanel.Margin=new Thickness(0,0,10,0);work.Children.Add(fixPanel);
  var listPanel=new DockPanel();var listSurface=Surface(listPanel);Grid.SetColumn(listSurface,1);work.Children.Add(listSurface);
  var filters=new StackPanel();DockPanel.SetDock(filters,Dock.Top);listPanel.Children.Add(filters);filters.Children.Add(Text("كل الترجمات",19));
  var root=new StackPanel();
  var tools=new Expander{Header="خيارات السجل والتصحيحات العامة",Content=root,Foreground=Brushes.White,Margin=new Thickness(3)};
  DockPanel.SetDock(tools,Dock.Bottom);listPanel.Children.Add(tools);
  var auto=new CheckBox{Content="تنزيل التصحيحات العامة المراجعة تلقائيًا",IsChecked=CommunityCorrections.Automatic,Foreground=Brushes.White,MinHeight=44};auto.Checked+=(_,_)=>{CommunityCorrections.Automatic=true;_=CommunityCorrections.RefreshAsync();_=LiveServices.RefreshSiteReviewedAsync();};auto.Unchecked+=(_,_)=>CommunityCorrections.Automatic=false;root.Children.Add(auto);
  var refreshState=Text("");var refresh=new Button{Content="تحديث التصحيحات المراجعة الآن",MinHeight=48,Margin=new Thickness(5)};refresh.Click+=async(_,_)=>{refresh.IsEnabled=false;try{refreshState.Text=(await CommunityCorrections.RefreshAsync(force:true))+"\n"+(await LiveServices.RefreshSiteReviewedAsync(force:true));}finally{refresh.IsEnabled=true;}};root.Children.Add(refresh);root.Children.Add(refreshState);
  var exportState=Text("");var export=new Button{Content="تصدير السجل",MinHeight=48,Margin=new Thickness(5)};export.Click+=(_,_)=>ComparisonExportDialog.Save(this,path,text=>exportState.Text=text);headActions.Children.Add(export);root.Children.Add(exportState);
  var records=new List<Row>();int page=0;const int pageSize=150;
  var search=new TextBox{MinHeight=42,Margin=new Thickness(5),ToolTip="ابحث في النص الأصلي أو الترجمة أو اسم البطاقة"};
  var filterRow=new DockPanel();filters.Children.Add(filterRow);
  var cardFilter=new ComboBox{MinWidth=98,Margin=new Thickness(3),ToolTip="فلتر البطاقة"};
  var sessionFilter=new ComboBox{MinWidth=102,Margin=new Thickness(3),ToolTip="فلتر الجلسة"};
  DockPanel.SetDock(cardFilter,Dock.Left);filterRow.Children.Add(cardFilter);DockPanel.SetDock(sessionFilter,Dock.Left);filterRow.Children.Add(sessionFilter);filterRow.Children.Add(search);
  var paging=new WrapPanel();var older=new Button{Content="صفحة أقدم",Margin=new Thickness(5)};var newer=new Button{Content="صفحة أحدث",Margin=new Thickness(5)};
  var count=Text("جارٍ قراءة السجل المحفوظ…",12);paging.Children.Add(older);paging.Children.Add(newer);paging.Children.Add(count);filters.Children.Add(paging);
  var choice=new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,CanUserReorderColumns=false,
   SelectionMode=DataGridSelectionMode.Single,SelectionUnit=DataGridSelectionUnit.FullRow,HeadersVisibility=DataGridHeadersVisibility.Column,
   RowBackground=bg,AlternatingRowBackground=pane,Background=bg,Foreground=Brushes.White,BorderBrush=edge,GridLinesVisibility=DataGridGridLinesVisibility.None};
  System.Windows.Automation.AutomationProperties.SetName(choice,"جدول سجل الترجمات");
  choice.Resources[SystemColors.HighlightBrushKey]=new SolidColorBrush(Color.FromRgb(30,74,59));
  choice.Resources[SystemColors.InactiveSelectionHighlightBrushKey]=new SolidColorBrush(Color.FromRgb(30,60,54));
  var headerStyle=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
  headerStyle.Setters.Add(new Setter(Control.BackgroundProperty,pane));headerStyle.Setters.Add(new Setter(Control.ForegroundProperty,mint));
  headerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(7)));
  choice.ColumnHeaderStyle=headerStyle;
  void Col(string title,string property,double width,bool english=false){
   var visual=new Style(typeof(TextBlock));visual.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.Wrap));
   visual.Setters.Add(new Setter(TextBlock.MarginProperty,new Thickness(5,7,5,7)));
   if(english)visual.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty,FlowDirection.LeftToRight));
   choice.Columns.Add(new DataGridTextColumn{Header=title,Binding=new System.Windows.Data.Binding(property),Width=new DataGridLength(width,DataGridLengthUnitType.Star),ElementStyle=visual});
  }
  Col("الوقت",nameof(Row.Clock),.8,true);Col("البطاقة",nameof(Row.Card),1);Col("النص الأصلي",nameof(Row.English),2.1,true);Col("الترجمة",nameof(Row.Arabic),2.1);
  listPanel.Children.Add(choice);
  void RenderHistory(){
   var q=search.Text.Trim();
   var filtered=q.Length==0?records:records.Where(r=>r.English.Contains(q,StringComparison.OrdinalIgnoreCase)||r.Arabic.Contains(q,StringComparison.OrdinalIgnoreCase)||r.Card.Contains(q,StringComparison.OrdinalIgnoreCase)).ToList();
   if(cardFilter.SelectedIndex>0&&cardFilter.SelectedItem is string card)filtered=filtered.Where(r=>r.Card==card).ToList();
   if(sessionFilter.SelectedIndex>0&&sessionFilter.SelectedItem is ComboBoxItem {Tag:string session})filtered=filtered.Where(r=>r.Session==session).ToList();
   int pages=Math.Max(1,(filtered.Count+pageSize-1)/pageSize);page=Math.Clamp(page,0,pages-1);
   choice.ItemsSource=filtered.Skip(page*pageSize).Take(pageSize).ToArray();choice.SelectedIndex=choice.Items.Count>0?0:-1;
   count.Text=$"{filtered.Count} ترجمة محلية • صفحة {page+1} من {pages}";
   older.IsEnabled=page+1<pages;newer.IsEnabled=page>0;
  }
  search.TextChanged+=(_,_)=>{page=0;RenderHistory();};
  cardFilter.SelectionChanged+=(_,_)=>{page=0;RenderHistory();};
  sessionFilter.SelectionChanged+=(_,_)=>{page=0;RenderHistory();};
  older.Click+=(_,_)=>{page++;RenderHistory();};newer.Click+=(_,_)=>{page--;RenderHistory();};
  bool closed=false;Closed+=(_,_)=>closed=true;
  Loaded+=async(_,_)=>{
   try{var loaded=await Task.Run(()=>ReadRetainedHistory(path));if(closed)return;records=loaded;
    cardFilter.Items.Clear();cardFilter.Items.Add("كل البطاقات");
    foreach(var card in records.Select(r=>r.Card).Distinct())cardFilter.Items.Add(card);
    sessionFilter.Items.Clear();sessionFilter.Items.Add(new ComboBoxItem{Content="كل الجلسات"});
    foreach(var set in records.Where(r=>r.Session.Length>0).GroupBy(r=>r.Session))sessionFilter.Items.Add(new ComboBoxItem{Tag=set.Key,Content=set.First().Entry.Time.ToLocalTime().ToString("dd/MM HH:mm")});
    cardFilter.SelectedIndex=0;sessionFilter.SelectedIndex=0;RenderHistory();}
   catch(Exception error)when(error is System.IO.IOException or UnauthorizedAccessException){if(!closed)count.Text="تعذر قراءة السجل المحلي.";}
  };
  var english=Text("");english.FlowDirection=FlowDirection.LeftToRight;fix.Children.Add(Text("النص الأصلي",13));fix.Children.Add(english);var original=Text("");fix.Children.Add(Text("الترجمة الحالية",13));fix.Children.Add(original);var corrected=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=90,MaxLength=3000,Margin=new Thickness(5)};fix.Children.Add(Text("التصحيح العربي المقترح",13));fix.Children.Add(corrected);var state=Text("");
  Row? selected=null;choice.SelectionChanged+=(_,_)=>{selected=choice.SelectedItem as Row;english.Text=selected?.English??"";original.Text=selected?.Arabic??"";corrected.Text=selected?.Arabic??"";};
  void Button(string title,Action task,bool primary=false){var button=new Button{Content=title,MinHeight=48,Margin=new Thickness(5)};button.Click+=(_,_)=>task();if(primary){button.Background=mint;button.Foreground=bg;fix.Children.Add(button);}else root.Children.Add(button);}
  Button("تصدير التصحيحات إلى Dex على الجوال",()=>{
   if(selected is null){state.Text="اختر سطرًا لتحديد اللعبة.";return;}
   try{
    var json=CommunityCorrections.ExportReviewedPhonePack(selected.Game);
    var picker=new Microsoft.Win32.SaveFileDialog{FileName="Dex-Reviewed.json",Filter="JSON|*.json"};
    if(picker.ShowDialog(this)==true){
     System.IO.File.WriteAllText(picker.FileName,json);
     state.Text="حُفظت التصحيحات الشخصية للعبة. افتح «استيراد تصحيحات Dex من ويندوز» في سجل الجوال.";
    }
   }catch{state.Text="تعذر التصدير. تأكد من وجود تصحيحات شخصية معتمدة لهذه اللعبة.";}
  });
  Button("مقارنة QuickMT وDeepL على الحوار نفسه",()=>{var rows=records.Select(r=>r.Compare()).Select(r=>r with{Rating=EngineComparison.Rating(r)});MessageBox.Show(this,EngineComparison.Summary(rows),"مقارنة المحركين");});
  Button("تقييم: ترجمة صحيحة",()=>{if(selected==null)return;try{EngineComparison.Rate(selected.Compare(),1);state.Text="حُفظ تقييم الدقة محليًا؛ لا يُعتمد كتصحيح عام.";}catch{state.Text="تعذر حفظ التقييم.";}});
  Button("تقييم: فيها خطأ",()=>{if(selected==null)return;try{EngineComparison.Rate(selected.Compare(),-1);state.Text="حُفظ تقييم الخطأ؛ يمكنك تصحيح السطر أو إرساله للمراجعة.";}catch{state.Text="تعذر حفظ التقييم.";}});
  Button("اعتماد التصحيح على جهازي",()=>{if(selected==null)return;try{CommunityCorrections.SavePersonal(selected.Game,selected.English,corrected.Text);state.Text="حُفظ التصحيح محليًا؛ سيُستخدم للجملة نفسها قبل طلب المحرك.";}catch{state.Text="تعذر حفظ التصحيح؛ تحقق أن النص غير فارغ.";}},true);
  Button("الإبلاغ عن خطأ لغوي للمراجعة",()=>{if(selected==null)return;var body=JsonSerializer.Serialize(new{game=selected.Game,engine=selected.Engine,source=selected.English,arabic=selected.Arabic,proposed=corrected.Text},new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
   if(MessageBox.Show(this,body+"\n\nسيُنسخ هذا السطر فقط وتُفتح صفحة GitHub. الصقه وراجعه ثم أرسله من حسابك. لا توجد بيانات مفاتيح أو ربط.","مراجعة البلاغ",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   try{var folder=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGames","Quality","reports");System.IO.Directory.CreateDirectory(folder);System.IO.File.WriteAllText(System.IO.Path.Combine(folder,Guid.NewGuid().ToString("N")+".json"),body);Clipboard.SetText(body);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/Tariq-220/ArabicGamesTranslator/issues/new?template=translation-error.yml"){UseShellExecute=true});state.Text="حُفظ البلاغ ونُسخ. الصقه في GitHub وأرسله؛ لم يُنشر تلقائيًا.";}catch{state.Text="تعذر فتح صفحة البلاغ؛ المحفوظ محليًا لا يُرفع تلقائيًا.";}});
  fix.Children.Add(state);Button("إغلاق",Close);older.IsEnabled=newer.IsEnabled=false;
 }
}
