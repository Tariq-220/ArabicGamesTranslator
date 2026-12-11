// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import java.util.*;
final class MapCardPolicy {
 static final Map<String,String> READY=new LinkedHashMap<>();static{String[] en={"GOAL","FEATURES","SECURITY","TAKE VALUE","KEY VALUABLES","CASH DRAWER","VAULT","SELL VALUE","REGISTRATION FEE","PARKING SPOTS","STYLE","HIGH","MEDIUM","LOW","FORMAL","CASUAL","SPORT","LUXURY","NOLA - OCEAN BEACH","SABER SHIPPING FACILITY","ALL KEY VALUABLES FOUND","ROCKRIDGE LAB","TAKE OUT KITTY LITTER","SAVE FOR THE FUTURE","RECENTER","2D VIEW","ADD MARKER","SET DESTINATION","CLOSE MENU","BACK","SEND","SCROLL"};String[] ar={"الهدف","المزايا","الحراسة","قيمة الغنيمة","المقتنيات الثمينة","صندوق النقود","الخزنة","قيمة البيع","رسوم التسجيل","مواقف المركبات","الطراز","مرتفعة","متوسطة","منخفضة","رسمي","غير رسمي","رياضي","فاخر","نولا – شاطئ المحيط","منشأة سيبر للشحن","تم العثور على جميع المقتنيات الثمينة","مختبر روكريدج","التخلّص من «كيتي ليتر»","ادّخر للمستقبل","إعادة التمركز","عرض ثنائي الأبعاد","إضافة علامة","تعيين الوجهة","إغلاق القائمة","رجوع","إرسال","تمرير"};for(int i=0;i<en.length;i++)READY.put(en[i],ar[i]);}
 static String ready(String text){String key=text.trim().toUpperCase(Locale.ROOT).replace('–','-');if(READY.containsKey(key))return READY.get(key);if(key.matches("[0-9$£€%,./ ?+–—-]+"))return "\u2066"+text.trim()+"\u2069";return null;}
 static boolean isControl(String text){
  return text.trim().matches("(?i)(?:recenter|2d view|add marker|set destination|close menu|exit|back|send|scroll)(?:[.!])?");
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
