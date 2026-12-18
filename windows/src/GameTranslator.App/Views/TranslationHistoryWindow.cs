// SPDX-License-Identifier: AGPL-3.0-only
using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Text.Json;using GameTranslator.Translation;
namespace GameTranslator.App.Views;
public sealed class TranslationHistoryWindow:Window {
 private sealed record Row(ComparisonEntry Entry)
 {
  public string Game=>Entry.Game??"";
  public string English=>Entry.English??"";
  public string Engine=>Entry.Engine??"";
  public string Arabic=>Entry.Arabic??"";
  public string Card=>Entry.AreaName??"الحوار";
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
 public TranslationHistoryWindow(string path){Title="سجل الترجمة وتصحيح الأخطاء";Width=760;Height=720;MinWidth=500;MinHeight=500;FlowDirection=FlowDirection.RightToLeft;Background=new SolidColorBrush(Color.FromRgb(18,24,35));Foreground=Brushes.White;
  Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/GameTranslator;component/Theme/ArabicTestStyles.xaml",UriKind.Relative)});var root=new StackPanel{Margin=new Thickness(18)};Content=new ScrollViewer{Content=root,PanningMode=PanningMode.VerticalOnly,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
  TextBlock Text(string text,int size=16)=>new(){Text=text,FontSize=size,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5)};
  root.Children.Add(Text("الأخطاء والتصحيحات",25));root.Children.Add(Text("اعتمادك يصحح الجملة نفسها في اللعبة نفسها على جهازك. إرسال البلاغ يفتح GitHub لتراجعه وترسله من حسابك؛ لا نرفع السجل كاملًا. التصحيح العام لا يُوزع قبل المراجعة."));
  var auto=new CheckBox{Content="تنزيل التصحيحات العامة المراجعة تلقائيًا",IsChecked=CommunityCorrections.Automatic,Foreground=Brushes.White,MinHeight=44};auto.Checked+=(_,_)=>{CommunityCorrections.Automatic=true;_=CommunityCorrections.RefreshAsync();};auto.Unchecked+=(_,_)=>CommunityCorrections.Automatic=false;root.Children.Add(auto);
  var refreshState=Text("");var refresh=new Button{Content="تحديث التصحيحات المراجعة الآن",MinHeight=48,Margin=new Thickness(5)};refresh.Click+=async(_,_)=>{refresh.IsEnabled=false;try{refreshState.Text=await CommunityCorrections.RefreshAsync(force:true);}finally{refresh.IsEnabled=true;}};root.Children.Add(refresh);root.Children.Add(refreshState);
  var exportState=Text("");var export=new Button{Content="تصدير السجل لإرساله بالمحادثة — JSONL",MinHeight=48,Margin=new Thickness(5)};export.Click+=(_,_)=>ComparisonExportDialog.Save(this,path,text=>exportState.Text=text);root.Children.Add(export);root.Children.Add(exportState);
  var records=new List<Row>();int page=0;const int pageSize=150;
  var search=new TextBox{MinHeight=42,Margin=new Thickness(5),ToolTip="ابحث في النص الأصلي أو الترجمة أو اسم البطاقة"};
  root.Children.Add(Text("بحث في كل الترجمات المحتفظ بها محليًا"));root.Children.Add(search);
  var paging=new WrapPanel();var older=new Button{Content="صفحة أقدم",Margin=new Thickness(5)};var newer=new Button{Content="صفحة أحدث",Margin=new Thickness(5)};
  var count=Text("جارٍ قراءة السجل المحفوظ…");paging.Children.Add(older);paging.Children.Add(newer);paging.Children.Add(count);root.Children.Add(paging);
  var choice=new ComboBox{MinHeight=48,Margin=new Thickness(5),DisplayMemberPath=nameof(Row.Display)};root.Children.Add(choice);
  void RenderHistory(){
   var q=search.Text.Trim();
   var filtered=q.Length==0?records:records.Where(r=>r.English.Contains(q,StringComparison.OrdinalIgnoreCase)||r.Arabic.Contains(q,StringComparison.OrdinalIgnoreCase)||r.Card.Contains(q,StringComparison.OrdinalIgnoreCase)).ToList();
   int pages=Math.Max(1,(filtered.Count+pageSize-1)/pageSize);page=Math.Clamp(page,0,pages-1);
   choice.ItemsSource=filtered.Skip(page*pageSize).Take(pageSize).ToArray();choice.SelectedIndex=choice.Items.Count>0?0:-1;
   count.Text=$"{filtered.Count} ترجمة محلية • صفحة {page+1} من {pages}";
   older.IsEnabled=page+1<pages;newer.IsEnabled=page>0;
  }
  search.TextChanged+=(_,_)=>{page=0;RenderHistory();};
  older.Click+=(_,_)=>{page++;RenderHistory();};newer.Click+=(_,_)=>{page--;RenderHistory();};
  bool closed=false;Closed+=(_,_)=>closed=true;
  Loaded+=async(_,_)=>{
   try{var loaded=await Task.Run(()=>ReadRetainedHistory(path));if(closed)return;records=loaded;RenderHistory();}
   catch(Exception error)when(error is System.IO.IOException or UnauthorizedAccessException){if(!closed)count.Text="تعذر قراءة السجل المحلي.";}
  };
  var english=Text("");english.FlowDirection=FlowDirection.LeftToRight;root.Children.Add(english);var original=Text("");root.Children.Add(original);var corrected=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=90,MaxLength=3000,Margin=new Thickness(5)};root.Children.Add(Text("التصحيح العربي المقترح"));root.Children.Add(corrected);var state=Text("");
  Row? selected=null;choice.SelectionChanged+=(_,_)=>{selected=choice.SelectedItem as Row;english.Text=selected?.English??"";original.Text=selected?.Arabic??"";corrected.Text=selected?.Arabic??"";};
  void Button(string title,Action task){var button=new Button{Content=title,MinHeight=48,Margin=new Thickness(5)};button.Click+=(_,_)=>task();root.Children.Add(button);}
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
  Button("اعتماد التصحيح على جهازي",()=>{if(selected==null)return;try{CommunityCorrections.SavePersonal(selected.Game,selected.English,corrected.Text);state.Text="حُفظ التصحيح محليًا؛ سيُستخدم للجملة نفسها قبل طلب المحرك.";}catch{state.Text="تعذر حفظ التصحيح؛ تحقق أن النص غير فارغ.";}});
  Button("الإبلاغ عن خطأ لغوي للمراجعة",()=>{if(selected==null)return;var body=JsonSerializer.Serialize(new{game=selected.Game,engine=selected.Engine,source=selected.English,arabic=selected.Arabic,proposed=corrected.Text},new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
   if(MessageBox.Show(this,body+"\n\nسيُنسخ هذا السطر فقط وتُفتح صفحة GitHub. الصقه وراجعه ثم أرسله من حسابك. لا توجد بيانات مفاتيح أو ربط.","مراجعة البلاغ",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
   try{var folder=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGames","Quality","reports");System.IO.Directory.CreateDirectory(folder);System.IO.File.WriteAllText(System.IO.Path.Combine(folder,Guid.NewGuid().ToString("N")+".json"),body);Clipboard.SetText(body);System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/Tariq-220/ArabicGamesTranslator/issues/new?template=translation-error.yml"){UseShellExecute=true});state.Text="حُفظ البلاغ ونُسخ. الصقه في GitHub وأرسله؛ لم يُنشر تلقائيًا.";}catch{state.Text="تعذر فتح صفحة البلاغ؛ المحفوظ محليًا لا يُرفع تلقائيًا.";}});
  root.Children.Add(state);Button("إغلاق",Close);older.IsEnabled=newer.IsEnabled=false;
 }
}
