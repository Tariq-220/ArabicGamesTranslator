// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.List;

final class AiClient {
 static final class Failure extends Exception {
  final int status;final long retryMs;final boolean fastRetry;final String detail;
  Failure(String safeMessage){this(safeMessage,0,1000);}
  Failure(String safeMessage,int code,long wait){this(safeMessage,code,wait,false,"http_"+code);}
  Failure(String message,int code,long wait,boolean retry,String detail){super(message+" ["+detail+"]");status=code;retryMs=wait;fastRetry=retry;this.detail=detail;}
 }
 static String translateLive(AiPreferences.Config config,String source,List<String> context)throws Failure{
  return translate(config,source,context,true);
 }
 static String translate(AiPreferences.Config config,String source,List<String> context)throws Failure{
  return translate(config,source,context,false);
 }
 private static String translate(AiPreferences.Config config,String source,List<String> context,boolean live)throws Failure{
  if(AiPreferences.GOOGLE.equals(config.provider)){if(!config.cloud())throw new Failure("وافق على إرسال نص الحوار إلى Google أولًا.");if(source.length()>1200)throw new Failure("ضيّق منطقة القراءة.");return GoogleGtx.translate(source);}
  if(!config.cloud()||config.key.isEmpty())throw new Failure("اختر المحرك وأدخل مفتاحه ووافق على إرسال نص الحوار.");
  if(source.length()>1200)throw new Failure("النص المقروء طويل جدًا. اضبط منطقة الترجمة بدل القوائم.");
  try{return send(config,source,context,endpoint(config),live&&AiPreferences.DEEPL.equals(config.provider));}catch(IllegalArgumentException e){throw new Failure("عنوان خادم الكمبيوتر غير صالح. راجع العنوان المحلي والمنفذ.");}
 }
 static String translateIndependent(AiPreferences.Config config,String source)throws Failure{if(!AiPreferences.DEEPL.equals(config.provider))return translate(config,source,java.util.Collections.emptyList());if(source.length()>5000)throw new Failure("نص البطاقة أطول من الحد.");if(!config.cloud()||config.key.isEmpty())throw new Failure("اختر المحرك ومفتاحه أولًا.");return sendOnce(config,source,java.util.Collections.emptyList(),endpoint(config),0);}
 static String endpoint(AiPreferences.Config config){
  if(AiPreferences.LAN.equals(config.provider))return LocalEndpoint.validate(config.endpoint)+"/translate";
  if(AiPreferences.DEEPL.equals(config.provider))return config.key.endsWith(":fx")?"https://api-free.deepl.com/v2/translate":"https://api.deepl.com/v2/translate";
  return AiPreferences.OPENAI.equals(config.provider)?"https://api.openai.com/v1/chat/completions":"https://generativelanguage.googleapis.com/v1beta/models/"+config.model+":generateContent";
 }
 // Endpoint injection is package-private for local HTTP tests; UI only exposes official providers.
 static String send(AiPreferences.Config config,String source,List<String> context,String endpoint)throws Failure{
  return send(config,source,context,endpoint,false);
 }
 private static String send(AiPreferences.Config config,String source,List<String> context,String endpoint,boolean live)throws Failure{
  long started=System.nanoTime();try{return sendOnce(config,source,context,endpoint,live?started+3_500_000_000L:0);}catch(Failure error){
   if(!AiPreferences.DEEPL.equals(config.provider)||!error.fastRetry||System.nanoTime()-started>=1_000_000_000L||Thread.currentThread().isInterrupted())throw error;
   try{Thread.sleep(150);}catch(InterruptedException cancelled){Thread.currentThread().interrupt();throw new Failure("أُلغي الطلب.",0,1000,false,"cancelled");}
   return sendOnce(config,source,context,endpoint,started+1_500_000_000L);
  }
 }
 private static int remaining(long deadline)throws Failure{long ms=(deadline-System.nanoTime())/1_000_000;if(ms<=0)throw new Failure("انتهت مهلة محاولة التعافي.",0,1000,false,"deepl_recovery_timeout");return(int)Math.min(3500,ms);}
 private static String sendOnce(AiPreferences.Config config,String source,List<String> context,String endpoint,long deadline)throws Failure{
  String response=exchange(config,source,context,endpoint,deadline,null);try{return AiRequest.parse(config.provider,response);}catch(Exception error){throw new Failure("أعاد المحرك ردًا غير صالح.",0,1000,false,"invalid_response");}
 }
 static java.util.List<String> sendManyIndependent(AiPreferences.Config config,java.util.List<String> texts,String endpoint)throws Failure{
  if(!AiPreferences.DEEPL.equals(config.provider)||texts.isEmpty()||texts.size()>4||texts.stream().anyMatch(t->t.isEmpty()||t.length()>5000))throw new Failure("دفعة نصوص غير صالحة.");
  String raw=exchange(config,texts.get(0),java.util.Collections.emptyList(),endpoint,0,texts);try{
   org.json.JSONArray values=new org.json.JSONObject(raw).getJSONArray("translations");if(values.length()!=texts.size())throw new Exception();java.util.List<String> result=new java.util.ArrayList<>();
   for(int i=0;i<values.length();i++)try{result.add(AiRequest.parse(config.provider,new org.json.JSONObject().put("translations",new org.json.JSONArray().put(values.getJSONObject(i))).toString()));}catch(Exception invalid){result.add("");}return result;
  }catch(Exception error){throw new Failure("عدد نتائج الدفعة غير صالح.",0,1000,false,"invalid_response");}
 }
 private static String exchange(AiPreferences.Config config,String source,List<String> context,String endpoint,long deadline,java.util.List<String> batch)throws Failure{
  HttpURLConnection connection=null;boolean complete=false;
  try{
   connection=(HttpURLConnection)new URL(endpoint).openConnection();connection.setInstanceFollowRedirects(false);
   connection.setConnectTimeout(deadline==0?3000:Math.min(1000,remaining(deadline)));connection.setReadTimeout(deadline==0?5000:remaining(deadline));connection.setRequestMethod("POST");connection.setDoOutput(true);
   connection.setRequestProperty("Content-Type","application/json; charset=utf-8");
   if(AiPreferences.DEEPL.equals(config.provider))connection.setRequestProperty("Authorization","DeepL-Auth-Key "+config.key);
   else connection.setRequestProperty(AiPreferences.OPENAI.equals(config.provider)||AiPreferences.LAN.equals(config.provider)?"Authorization":"x-goog-api-key",AiPreferences.OPENAI.equals(config.provider)||AiPreferences.LAN.equals(config.provider)?"Bearer "+config.key:config.key);
   org.json.JSONObject request=AiRequest.body(config,source,context);if(batch!=null)request.put("text",new org.json.JSONArray(batch)).put("context",request.optString("context","")+"\nIndependent phone messages; translate each item separately.");byte[] body=request.toString().getBytes(StandardCharsets.UTF_8);connection.setFixedLengthStreamingMode(body.length);
   try(OutputStream out=connection.getOutputStream()){out.write(body);}
   if(deadline!=0)connection.setReadTimeout(remaining(deadline));int code=connection.getResponseCode();
   if(code!=200){Failure error=failure(code);String retry=connection.getHeaderField("Retry-After");if(retry!=null&&retry.matches("[0-9]{1,4}"))throw new Failure(error.getMessage(),code,Math.max(error.retryMs,Math.min(86_400_000,Long.parseLong(retry)*1000)),false,"http_"+code+"_retry_after");throw error;}
   ByteArrayOutputStream response=new ByteArrayOutputStream();
   try(InputStream in=connection.getInputStream()){
    byte[] bytes=new byte[4096];int count;while(true){if(deadline!=0)connection.setReadTimeout(remaining(deadline));count=in.read(bytes);if(count==-1)break;if(response.size()+count>65536)throw new Failure("رد المحرك أكبر من المتوقع.");response.write(bytes,0,count);}
   }
   complete=true;return response.toString(StandardCharsets.UTF_8.name());
  }catch(Failure e){throw e;}catch(SocketTimeoutException e){throw new Failure("انتهت مهلة خدمة الترجمة.",0,1000,false,deadline==0?"timeout":"deepl_recovery_timeout");}
   catch(IOException e){throw new Failure("تعذر الاتصال بالمحرك.",0,1000,true,"transport");}
   catch(Exception e){throw new Failure("تعذر الاتصال بالمحرك أو لم يرجع ترجمة عربية كاملة. راجع النموذج والإعدادات.");}
  finally{if(connection!=null&&!complete)connection.disconnect();}
 }
 static Failure failure(int code){
  if(code==401||code==403)return new Failure("الخدمة رفضت صلاحية المفتاح (HTTP "+code+").",code,30000);
  if(code==429||code==402||code==456)return new Failure("حد الاستخدام أو الرصيد (HTTP "+code+"). المفتاح لم يُحذف؛ انتظر مهلة الخدمة.",code,15000);
  if(code==400||code==404)return new Failure("النموذج أو صيغة الطلب غير مقبولين (HTTP "+code+"). في DeepL جرّب تلقائي بدل وضع غير مدعوم.",code,30000);
  return new Failure("الخدمة غير متاحة مؤقتًا (HTTP "+code+"). المفتاح لم يُحذف.",code,1500,code==502||code==503||code==504,"http_"+code);
 }
 static long retryDelay(Failure error,int failures){return Math.max(error.retryMs,Math.min(60_000,error.retryMs*(1L<<Math.min(4,Math.max(0,failures)))));}
 static final class Probe {final String arabic;final long ms;Probe(String a,long time){arabic=a;ms=time;}}
 static Probe probe(AiPreferences.Config config)throws Failure {return probe(config,null);}
 static Probe probe(AiPreferences.Config config,String testEndpoint)throws Failure {long start=System.nanoTime();String arabic=testEndpoint==null?translate(config,"Keep going.",java.util.Collections.emptyList()):sendOnce(config,"Keep going.",java.util.Collections.emptyList(),testEndpoint,0);return new Probe(arabic,(System.nanoTime()-start)/1_000_000);}
}
