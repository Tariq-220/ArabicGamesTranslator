// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.graphics.RectF;
import java.util.*;
import java.util.function.Function;
final class MapCardPolicy {
 private static final Set<String> MAP_CONTROLS=Set.of("recenter","2d view","add marker","set destination","close menu");
 static boolean scene(List<PhoneAreas.Row> rows,Function<PhoneAreas.Row,RectF> position){
  Set<String> sidebar=new HashSet<>(),tabs=new HashSet<>(),buttons=new HashSet<>();
  for(PhoneAreas.Row row:rows){
   String text=CaptionPolicy.key(MenuEvidence.canonical(row.source));RectF box=position.apply(row);
   if(box.centerX()<.29f&&box.centerY()<.70f&&Set.of("story","optional").contains(text))sidebar.add(text);
   if(box.centerY()<.15f&&Set.of("map","brief","progress").contains(text))tabs.add(text);
   if(box.centerX()>.65f&&box.centerY()>.62f&&MAP_CONTROLS.contains(text))buttons.add(text);
  }
  return sidebar.size()==2||tabs.size()>=2&&(tabs.contains("brief")||tabs.contains("progress"))||buttons.size()>=2;
 }
 static boolean missionHeading(String source){
  return missionTranslation(source)!=null;
 }
 static List<PhoneAreas.Row> missionPanel(List<PhoneAreas.Row> input){
  List<PhoneAreas.Row> rows=new ArrayList<>(input);
  rows.sort(Comparator.comparingDouble(row->row.box.top));
  for(PhoneAreas.Row title:rows){
   if(!missionHeading(title.source))continue;
   List<PhoneAreas.Row> panel=new ArrayList<>();panel.add(title);
   PhoneAreas.Row previous=title;
   for(PhoneAreas.Row row:rows){
    if(row.box.top<=previous.box.top||missionHeading(row.source))continue;
    if(row.box.top-previous.box.bottom>Math.max(.035f,previous.box.height()*2f))break;
    if(Math.abs(row.box.left-title.box.left)>.12f||!row.source.matches(".*[A-Za-z].*"))continue;
    panel.add(row);previous=row;
   }
   if(panel.size()>=2&&proof(panel))return panel;
  }
  return input;
 }
 private static String missionTranslation(String source){
  return switch(CaptionPolicy.key(source)){
   case "unfinished business" -> "أعمال غير منتهية";
   case "meet with abe" -> "لقاء آيب";
   case "wait at the cafe" -> "انتظر في المقهى";
   case "help free the orca" -> "ساعد في تحرير الحوت القاتل";
   case "check in with kenton" -> "تواصل مع كينتون";
   case "take out kitty litter" -> "القضاء على «كيتي ليتر»";
   default -> null;
  };
 }
 static String panelTitle(List<PhoneAreas.Row> rows){
  return rows.stream().filter(row->!counter(row.source)&&!isControl(row.source)
       &&(missionHeading(row.source)||row.source.matches("[A-Z][A-Z0-9 '\\-]{5,}")))
      .min(Comparator.comparingDouble(row->row.box.top)).map(row->CaptionPolicy.key(row.source)).orElse("");
 }

 static List<PhoneAreas.Row> paragraphs(List<PhoneAreas.Row> input){
  List<PhoneAreas.Row> rows=new ArrayList<>(input);
  rows.sort(Comparator.comparingDouble(row->row.box.top));
  List<PhoneAreas.Row> blocks=new ArrayList<>();
  PhoneAreas.Row previous=null;
  for(PhoneAreas.Row row:rows){
   PhoneAreas.Row block=blocks.isEmpty()?null:blocks.get(blocks.size()-1);
   if(block!=null&&previous!=null&&prose(previous)&&prose(row)
       &&row.box.top>=previous.box.top&&row.box.top-previous.box.bottom<=Math.max(previous.box.height(),row.box.height())*.95f
       &&Math.abs(row.box.left-previous.box.left)<=.105f
       &&(!previous.source.matches(".*[.!?…]$")||Character.isLowerCase(row.source.charAt(0)))){
    block.source+=" "+row.source;
    block.box.union(row.box);
   }else{
    PhoneAreas.Row copy=new PhoneAreas.Row(row.source,new RectF(row.box),row.background,row.foreground,false);
    copy.sourceGlyphHeight=row.sourceGlyphHeight;
    blocks.add(copy);
   }
   previous=row;
  }
  return blocks;
 }
 private static boolean prose(PhoneAreas.Row row){
  return ready(row.source)==null&&!row.source.matches("(?i)(?:specialist|rating|value)")
      &&row.source.matches(".*[a-z].*");
 }
 private static boolean counter(String source){return source.trim().matches("(?i)\\d+\\s+labs? destroyed[.!]?");}
 static final Map<String,String> READY=new LinkedHashMap<>();static{String[] en={"GOAL","FEATURES","SECURITY","TAKE VALUE","KEY VALUABLES","CASH DRAWER","VAULT","SELL VALUE","REGISTRATION FEE","PARKING SPOTS","STYLE","HIGH","MEDIUM","LOW","FORMAL","CASUAL","SPORT","LUXURY","NOLA - OCEAN BEACH","SABER SHIPPING FACILITY","ALL KEY VALUABLES FOUND","ROCKRIDGE LAB","TAKE OUT KITTY LITTER","SAVE FOR THE FUTURE","RECENTER","2D VIEW","ADD MARKER","SET DESTINATION","CLOSE MENU","BACK","SEND","SCROLL"};String[] ar={"الهدف","المزايا","الحراسة","قيمة الغنيمة","المقتنيات الثمينة","صندوق النقود","الخزنة","قيمة البيع","رسوم التسجيل","مواقف المركبات","الطراز","مرتفعة","متوسطة","منخفضة","رسمي","غير رسمي","رياضي","فاخر","نولا – شاطئ المحيط","منشأة سيبر للشحن","تم العثور على جميع المقتنيات الثمينة","مختبر روكريدج","التخلّص من «كيتي ليتر»","ادّخر للمستقبل","إعادة التمركز","عرض ثنائي الأبعاد","إضافة علامة","تعيين الوجهة","إغلاق القائمة","رجوع","إرسال","تمرير"};for(int i=0;i<en.length;i++)READY.put(en[i],ar[i]);}
 static String ready(String text){String key=text.trim().toUpperCase(Locale.ROOT).replace('–','-');String mission=missionTranslation(text);if(mission!=null)return mission;if(counter(text))return "المختبرات المدمَّرة: "+key.split("\\s+",2)[0];if(READY.containsKey(key))return READY.get(key);if(key.matches("[0-9$£€%,./ ?+–—-]+"))return "\u2066"+text.trim()+"\u2069";return null;}
 static boolean isControl(String text){
  return text.trim().matches("(?i)(?:recenter|2d view|add marker|set destination|remove destination|remove marker|close menu|exit|quit|back|send|scroll|invite lucia|photo studio|select|aim|adjust cue)(?:[.!])?");
 }
 static boolean pauseMenu(List<PhoneAreas.Row> rows){
  return rows.stream().map(row->CaptionPolicy.key(row.source))
      .filter(Set.of("game","store","help","photo studio","settings")::contains).distinct().count()>=3;
 }
 static boolean hasDescription(List<PhoneAreas.Row> rows){
  return rows.stream().anyMatch(row->row.source.matches(".*[a-z]{2,}.*")&&row.source.split("\\s+").length>=3)
      ||rows.stream().filter(row->row.source.matches("(?i)(?:sell value|specialist|style|features|rating|value)")).count()>=2;
 }
 static boolean proof(List<PhoneAreas.Row> rows){
  long fields=rows.stream().filter(r->READY.containsKey(r.source.trim().toUpperCase(Locale.ROOT))||r.source.trim().equalsIgnoreCase("specialist")).count();
  boolean prose=rows.stream().anyMatch(r->r.source.matches(".*[a-z]{2,}.*")&&r.source.split("\\s+").length>=4);
  return fields>=2&&hasDescription(rows)||prose&&(rows.stream().anyMatch(title->
   title.source.matches("[A-Z][A-Z0-9 '\\-]{5,}")&&dark(title)&&rows.stream().anyMatch(body->
    body!=title&&dark(body)&&body.box.top>=title.box.top&&body.box.top-title.box.bottom<.24
    &&Math.abs(body.box.left-title.box.left)<.15&&body.source.split("\\s+").length>=4)));
 }
 static boolean dark(PhoneAreas.Row row){
  int color=CaptionVisual.color(row.background,android.graphics.Color.WHITE);
  return android.graphics.Color.red(color)*.299+android.graphics.Color.green(color)*.587+android.graphics.Color.blue(color)*.114<118;
 }
 static String style(org.json.JSONObject card){
  String configured=card.optString("mapStyle","formatted");
  return configured.equals("classic")||configured.equals("overlay")?configured:"formatted";
 }
 static void picker(android.app.Activity activity,android.widget.LinearLayout parent,org.json.JSONObject card,Runnable save){
  parent.addView(Ui.text(activity,"موضع ترجمة الخريطة",14));
  String[] values={"classic","overlay","formatted"};
  var picker=new android.widget.Spinner(activity);
  picker.setAdapter(new android.widget.ArrayAdapter<>(activity,android.R.layout.simple_spinner_dropdown_item,new String[]{
   "نص عادي في مربع الظهور","فوق النص الأصلي مع بقاء الرموز","لوحة منفصلة مع الرموز"}));
  picker.setSelection(java.util.Arrays.asList(values).indexOf(style(card)));
  picker.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){
   public void onNothingSelected(android.widget.AdapterView<?> view){}
   public void onItemSelected(android.widget.AdapterView<?> view,android.view.View row,int position,long id){
    if(values[position].equals(style(card)))return;
    try{card.put("mapStyle",values[position]);save.run();}catch(org.json.JSONException ignored){}
   }
  });
  parent.addView(picker);
 }
}
