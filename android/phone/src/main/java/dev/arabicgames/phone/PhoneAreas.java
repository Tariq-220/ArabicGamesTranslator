// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.Context;import android.graphics.*;import android.os.SystemClock;
import com.google.mlkit.vision.text.*;import com.google.mlkit.vision.text.latin.TextRecognizerOptions;
import org.json.*;import java.util.*;import java.util.concurrent.*;import java.util.concurrent.atomic.AtomicBoolean;import java.util.function.*;
/** Independent auxiliary channels: one OCR, one pending translation per card, no shared dialogue candidate. */
final class PhoneAreas implements AutoCloseable {
 static final class Row {String source,text="",background,foreground;RectF box;boolean heading,glyph,description,detailTitle;int proposedColor,colorVotes;float sourceGlyphHeight;Row(String s,RectF b,String bg,String fg,boolean h){source=s;box=b;background=bg;foreground=fg;heading=h;sourceGlyphHeight=b.height();}}
 private static final class State {JSONObject card,lastPayload;List<Row> rows=new ArrayList<>();String candidate="",page="",rendered="";List<RectF> labelBoxes=Collections.emptyList();List<Row> labelEvidence=Collections.emptyList();final Set<String> missedLabels=new HashSet<>();long lastPublish;boolean translationScheduled;CompletableFuture<?> activeRequest;Runnable scheduledTranslation,missingClear;long missingSince;final Map<String,Long> firstRead=new HashMap<>();String pendingPage="",visualFallback="";long pendingPageAt;List<CaptionWitness> witnesses=Collections.emptyList(),detailWitnesses=Collections.emptyList();int visualMisses,detailMisses;boolean detailMenu,awaitingVisual;long imageReadAt,lastVisualMatchAt,visualEpoch;long since,readAt,seen,generation,revision,retryAt;int failures,missedFrames;boolean busy,visible,reading;String sourceImage="",imageKey="";int captureWidth=400,captureHeight=800,frameWidth=1920,frameHeight=1080;List<RectF> glyphs=Collections.emptyList();RectF layout;final Map<String,Long> rowSeen=new HashMap<>();final Set<String> failedPass=new HashSet<>();State(JSONObject c){card=c;}}
 private static final java.util.concurrent.atomic.AtomicLong REVISIONS=new java.util.concurrent.atomic.AtomicLong(System.currentTimeMillis()*1000L);
 private final android.os.Handler main=new android.os.Handler(android.os.Looper.getMainLooper());private final Context context;private final Function<String,CompletableFuture<String>> translate;private final Consumer<JSONObject> output;
 private Function<String,String> saved=text->null;
 private BiConsumer<String,String> save;
 private Function<String,CompletableFuture<String>> translateTip;
 synchronized void sessionMemory(Function<String,String> lookup,BiConsumer<String,String> remember,
     Function<String,CompletableFuture<String>> urgent){saved=lookup;save=remember;translateTip=urgent;}
 private Function<List<String>,CompletableFuture<List<String>>> batch;private BooleanSupplier canBatch=()->false;
 synchronized void batch(Function<List<String>,CompletableFuture<List<String>>> provider,BooleanSupplier available){batch=provider;canBatch=available;}
 private String memoryKey="";
 private final Paint labelPaint=new Paint(Paint.ANTI_ALIAS_FLAG);
 private final ExecutorService analysisWorker=Executors.newSingleThreadExecutor(r->{Thread t=new Thread(r,"card-image-analysis");t.setDaemon(true);return t;});
 private final TextRecognizer reader;private final AtomicBoolean readingMl=new AtomicBoolean(),readingPaddle=new AtomicBoolean();private final List<State> states=new ArrayList<>();private final Map<String,String> cache=new LinkedHashMap<>();private State phoneOwner;private boolean legacyCleared;private volatile boolean closed;
 PhoneAreas(Context c,Function<String,CompletableFuture<String>> translate,Consumer<JSONObject> output){this(c,translate,output,TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS));}
 PhoneAreas(Context c,Function<String,CompletableFuture<String>> translate,Consumer<JSONObject> output,TextRecognizer reader){context=c.getApplicationContext();this.translate=translate;this.output=output;this.reader=reader;reload();}
 synchronized void reload(){String key=AiPreferences.game(context)+"|"+AiPreferences.provider(context);try{key+="|"+AiPreferences.read(context).model;}catch(Exception ignored){}if(!memoryKey.equals(key)){for(State old:states)clear(old);states.clear();clearMapEvidence();memoryKey=key;cache.clear();try{JSONObject saved=new JSONObject(context.getSharedPreferences("area-memory",0).getString(memoryKey,"{}"));Iterator<String> keys=saved.keys();while(keys.hasNext()&&cache.size()<128){String k=keys.next(),value=saved.optString(k);if(!value.isEmpty()&&!FormalArabic.needsRephrase(k,value))cache.put(k,value);}}catch(JSONException ignored){}}List<State> updated=new ArrayList<>();JSONArray cards=ReadingCards.load(context);String scene=ReadingCards.phoneScene(context);for(int i=0;i<cards.length();i++){JSONObject c=cards.optJSONObject(i);if(ReadingOptions.onlyDialogue(context)||c==null||!c.optBoolean("enabled")||"dialogue".equals(c.optString("kind")))continue;if("phone".equals(c.optString("kind"))&&!ReadingCards.matchesPhoneScene(c,scene))continue;State same=null;for(State old:states)if(old.card.optString("id").equals(c.optString("id"))&&old.card.toString().equals(c.toString())){same=old;break;}updated.add(same==null?new State(c):same);}for(State old:states)if(!updated.contains(old))clear(old);states.clear();states.addAll(updated);}

 private static final long MAP_EVIDENCE_MS=2300;
 private long mapSeen=-1;
 private State mapObserver;
 private int mapMisses;
 private static boolean suppressedOnMap(String kind){
  return switch(kind){case "phone","notification","tip","instructions","text" -> true;default -> false;};
 }
 private boolean mapVisible(long now){return mapSeen>=0&&now-mapSeen<=MAP_EVIDENCE_MS;}
 private void confirmMap(State observer,long now){
  mapSeen=now;
  mapObserver=observer;
  mapMisses=0;
  for(State other:states)if(suppressedOnMap(other.card.optString("kind"))&&!other.rows.isEmpty())clear(other);
 }
 private void clearMapEvidence(){mapSeen=-1;mapObserver=null;mapMisses=0;}
 private void missingMap(State observer){
  if(observer==mapObserver&&++mapMisses>=2)clearMapEvidence();
 }
 private boolean eligible(State state,long now){
  return phoneOwner==null||state==phoneOwner||!"phone".equals(state.card.optString("kind"))
      ||state.card.optBoolean("independent")||phoneOwner.missingSince>0||now-phoneOwner.seen>1000
      ||phonePriority(state)<phonePriority(phoneOwner);
 }
 private long lastVisualCheck;
 private boolean needsVisualCheck(long now,boolean includePhone){
  return now-lastVisualCheck>=(ReadingOptions.thermalStatus(context)>=android.os.PowerManager.THERMAL_STATUS_MODERATE?260:175)
      &&states.stream().anyMatch(s->!s.witnesses.isEmpty()&&!s.rows.isEmpty()
          &&(includePhone||!"phone".equals(s.card.optString("kind"))));
 }
 private void verifyVisibleCards(Bitmap frame,long now){
  lastVisualCheck=now;
  for(State s:states){
   if(s.rows.isEmpty()||s.witnesses.isEmpty())continue;
   long changed=s.witnesses.stream().filter(witness->witness.changed(frame)).count();
   if(changed*2<s.witnesses.size()+1){
    boolean waiting=s.awaitingVisual||now-s.lastVisualMatchAt>650;
    s.lastVisualMatchAt=now;s.awaitingVisual=false;s.visualMisses=0;
    // Matching a few pixels cannot cancel negative OCR evidence on scene-bound cards.
    String kind=s.card.optString("kind");
    boolean negativeSceneRead=s.missingSince>0&&(LabelPlacement.applies(kind)||"map".equals(kind)||"instructions".equals(kind)||"phone".equals(kind));
    if(!negativeSceneRead){
     s.missedFrames=0;cancelMissing(s);
     if(s==mapObserver&&"map".equals(kind)){mapSeen=now;mapMisses=0;}
    }
    if(!s.detailWitnesses.isEmpty()){
     boolean detailChanged=s.detailWitnesses.stream().allMatch(witness->witness.changed(frame));
     s.detailMisses=detailChanged?s.detailMisses+1:0;
     if(detailChanged&&s.detailMisses==1){
      s.visualEpoch++;
      s.awaitingVisual=true;
      s.readAt=0;
      continue;
     }
     if(s.detailMisses>=2){
      if("map".equals(s.card.optString("kind"))){clear(s);s.readAt=0;continue;}
      s.rows.removeIf(row->row.description||row.detailTitle);
      s.detailWitnesses=Collections.emptyList();s.readAt=0;
      publish(s);
     }
    }
    if(negativeSceneRead)continue;
    if(waiting)publish(s);
    if(!"phone".equals(kind)&&s.visible&&s.lastPayload!=null&&now-s.lastPublish>=1450)renew(s,now);
    continue;
   }
   s.awaitingVisual=true;
   if(++s.visualMisses<2){
    String kind=s.card.optString("kind");
    if(boundedSceneExit(kind)||"phone".equals(kind)){
     s.visualEpoch++;
     // The prior crop is no longer trustworthy. Let this card recheck on the next available lane.
     s.readAt=0;
    }
    continue;
   }
   if("phone".equals(s.card.optString("kind"))){
    // A verified header change can start exit detection even if OCR is busy.
    // Keep the phone card's configured absence grace and require positive OCR to cancel it.
    missing(s,now);
    continue;
   }
   if(s==mapObserver&&"map".equals(s.card.optString("kind")))clearMapEvidence();
   clear(s);s.readAt=0;
  }
 }
 private AtomicBoolean lane(State state){
  return OcrReaders.paddle(state.card)&&OcrReaders.paddleAvailable(context)?readingPaddle:readingMl;
 }
 private State due(long now){
  if(closed||reader==null)return null;
  if(readingMl.get()&&readingPaddle.get())return null;
  State selected=null;
  long longest=Long.MIN_VALUE;
  for(State candidate:states){
   if(candidate.reading||lane(candidate).get()||!eligible(candidate,now)||mapVisible(now)&&suppressedOnMap(candidate.card.optString("kind"))&&!"phone".equals(candidate.card.optString("kind")))continue;
   long overdue=now-candidate.readAt-readInterval(candidate,now);
   if(overdue<0)continue;
   String kind=candidate.card.optString("kind");
   boolean spatial="map".equals(kind)||LabelPlacement.applies(kind);
   long weight=overdue+(candidate.missingSince>0?(spatial?1600:620):candidate==phoneOwner?260:
       "tip".equals(kind)?1700:"notification".equals(kind)?950:candidate.awaitingVisual&&candidate.witnesses.isEmpty()?1500:candidate.visible?(spatial?850:140):spatial&&candidate.readAt==0?420:0);
   if(selected==null||weight>longest){selected=candidate;longest=weight;}
  }
  return selected;
 }
 synchronized boolean needsFrame(){long now=SystemClock.elapsedRealtime();return due(now)!=null||needsVisualCheck(now,false);}
 synchronized boolean needsVisualFrame(){return needsVisualCheck(SystemClock.elapsedRealtime(),false);}
 synchronized void verifyFrame(Bitmap frame){
  long now=SystemClock.elapsedRealtime();
  if(needsVisualCheck(now,true))verifyVisibleCards(frame,now);
 }
 void offer(Bitmap full){offer(full,()->{});}
 boolean offer(Bitmap full,Runnable finished){
  long now=SystemClock.elapsedRealtime();State s;AtomicBoolean reading;long generation,visualEpoch;
  synchronized(this){
   if(needsVisualCheck(now,true))verifyVisibleCards(full,now);
   s=due(now);
   if(s==null)return false;
   reading=lane(s);
   if(!reading.compareAndSet(false,true))return false;
   s.reading=true;s.readAt=now;generation=s.generation;visualEpoch=s.visualEpoch;
  }
  Bitmap crop=null;
  try{float[] b=readBounds(s);int x=Math.min(full.getWidth()-1,(int)(b[0]*full.getWidth())),y=Math.min(full.getHeight()-1,(int)(b[1]*full.getHeight()));crop=Bitmap.createBitmap(full,x,y,Math.max(1,Math.min(full.getWidth()-x,(int)(b[2]*full.getWidth()))),Math.max(1,Math.min(full.getHeight()-y,(int)(b[3]*full.getHeight()))));if(crop==full)crop=full.copy(Bitmap.Config.ARGB_8888,false);Bitmap image=crop;s.captureWidth=image.getWidth();s.captureHeight=image.getHeight();s.frameWidth=full.getWidth();s.frameHeight=full.getHeight();
   OcrReaders.read(context,s.card.optString("id"),OcrReaders.paddle(s.card),reader,image,reading==readingPaddle).addOnSuccessListener(Runnable::run,result->{try{analysisWorker.execute(()->{try{String kind=s.card.optString("kind");List<Row> rows=LabelPlacement.applies(kind)?extractLabels(result,image,"controls".equals(kind)):extract(result,image);if(SystemClock.elapsedRealtime()-now<=1800)accept(s,generation,rows,image,visualEpoch);}finally{image.recycle();finishRead(s,reading,finished);}});}catch(RejectedExecutionException stopped){image.recycle();finishRead(s,reading,finished);}}).addOnFailureListener(Runnable::run,error->{image.recycle();finishRead(s,reading,finished);});
   return true;
  }catch(RuntimeException e){if(crop!=null&&crop!=full)crop.recycle();finishRead(s,reading,()->{});return false;}
 }
 private void finishRead(State state,AtomicBoolean reading,Runnable finished){
  synchronized(this){state.reading=false;reading.set(false);}
  finished.run();
 }
 static List<Row> extract(Text result,Bitmap image){List<Row> rows=new ArrayList<>();for(Text.TextBlock block:result.getTextBlocks())for(Text.Line line:block.getLines()){Rect r=line.getBoundingBox();String text=MessageText.clean(line.getText()).trim();if(r==null||text.length()<2||text.length()>1500)continue;RectF box=new RectF(r.left/(float)image.getWidth(),r.top/(float)image.getHeight(),r.right/(float)image.getWidth(),r.bottom/(float)image.getHeight());int color=sample(image,r);int red=Color.red(color),g=Color.green(color),blue=Color.blue(color);String bg=String.format(Locale.ROOT,"#%06X",color&0xffffff),fg=(red*.299+g*.587+blue*.114)>155?"#20232A":"#FFFFFF";rows.add(new Row(text,box,bg,fg,false));}rows.sort(Comparator.comparingDouble(r->r.box.top));return rows.size()>64?new ArrayList<>(rows.subList(0,64)):rows;}
 private static final java.util.regex.Pattern CONTROL_LABEL=java.util.regex.Pattern.compile(
    "(?i)\\b(?:photo studio|remove destination|set destination|remove marker|add marker|close menu|invite lucia|adjust cue|recenter|2[d0] view|select|back|exit|quit|send|scroll|aim)\\b");
 private static final java.util.regex.Pattern BUTTON = java.util.regex.Pattern.compile(
    "(?:[ABXYLR]|LB|RB|LT|RT|L[123]|R[123]|[○◯●⊗×✕□△▲◀▶])");
 private static List<Row> extractLabels(Text result,Bitmap image,boolean controls){
  List<Row> rows=new ArrayList<>();
  for(Text.TextBlock block:result.getTextBlocks())for(Text.Line line:block.getLines()){
   Rect bounds=new Rect();StringBuilder phrase=new StringBuilder();
   List<Text.Element> elements=line.getElements();
   for(Text.Element word:elements){
    Rect rect=word.getBoundingBox();if(rect==null||rect.isEmpty())continue;
    String token=word.getText().trim();
    String glyph=token;
    if(token.length()>2&&(token.charAt(0)=='('&&token.endsWith(")")||
        token.charAt(0)=='['&&token.endsWith("]")))glyph=token.substring(1,token.length()-1);
    boolean button=controls&&BUTTON.matcher(glyph).matches()&&(!"ALR".contains(glyph)
        ||word==elements.get(0)||word==elements.get(elements.size()-1)||readyLabel(phrase.toString())!=null);
    button=button||!controls&&MenuEvidence.menuGlyph(glyph);
    if(button||!bounds.isEmpty()&&rect.left-bounds.right>Math.max(rect.height(),bounds.height())*1.6f){
     addLabel(rows,image,phrase.toString(),bounds,false,controls);phrase.setLength(0);bounds.setEmpty();
    }
    if(button){addLabel(rows,image,glyph,rect,true,controls);continue;}
    if(phrase.length()>0)phrase.append(' ');
    phrase.append(token);bounds.union(rect);
   }
   addLabel(rows,image,phrase.toString(),bounds,false,controls);
  }
  return rows.size()>64?new ArrayList<>(rows.subList(0,64)):rows;
 }
 private static void addLabel(List<Row> rows,Bitmap image,String source,Rect rect,boolean glyph,boolean controls){
  String text=MessageText.clean(source).trim();
  if(rect.isEmpty()||!glyph&&(text.length()<2||text.length()>120||!text.matches(".*[A-Za-z].*")))return;
  if(!glyph&&controls){
   List<int[]> parts=controlParts(text);
   if(parts.size()>=2){
    for(int[] part:parts){
     Rect span=new Rect(rect.left+rect.width()*part[0]/text.length(),rect.top,
         rect.left+rect.width()*part[1]/text.length(),rect.bottom);
     addLabel(rows,image,text.substring(part[0],part[1]),span,false,false);
    }
    return;
   }
  }
  int color=glyph?Color.BLACK:sample(image,rect);
  String background=String.format(Locale.ROOT,"#%06X",color&0xffffff);
  String foreground=(Color.red(color)*.299+Color.green(color)*.587+Color.blue(color)*.114)>154?"#17202D":"#FFFFFF";
  Row row=new Row(text,new RectF(rect.left/(float)image.getWidth(),rect.top/(float)image.getHeight(),
      rect.right/(float)image.getWidth(),rect.bottom/(float)image.getHeight()),background,foreground,false);
  row.glyph=glyph;rows.add(row);
 }
 static List<int[]> controlParts(String text){
  var matcher=CONTROL_LABEL.matcher(text);
  List<int[]> parts=new ArrayList<>();
  int end=0;
  while(matcher.find()){
   if(!text.substring(end,matcher.start()).matches("[\\s|/·○◯●⊗×✕□△▲◀▶()\\[\\]ABXYLR123abxylr]*"))return List.of();
   parts.add(new int[]{matcher.start(),matcher.end()});
   end=matcher.end();
  }
  return text.substring(end).matches("[\\s|/·○◯●⊗×✕□△▲◀▶()\\[\\]ABXYLR123abxylr]*")?parts:List.of();
 }
 static boolean controlPosition(RectF box,float configuredLeft,String source){
  if(box.centerX()>=configuredLeft)return true;
  return readyLabel(source)!=null&&box.centerX()>=.72f&&
      (box.centerY()>=.87f||box.centerY()>=.64f&&MapCardPolicy.isControl(source));
 }
 private static int sample(Bitmap image,Rect r){int[] colors=new int[5];int[][] points={{r.left-4,r.centerY()},{r.right+4,r.centerY()},{r.centerX(),r.top-4},{r.centerX(),r.bottom+4},{r.left-4,r.top-4}};for(int i=0;i<5;i++)colors[i]=image.getPixel(Math.max(0,Math.min(image.getWidth()-1,points[i][0])),Math.max(0,Math.min(image.getHeight()-1,points[i][1])));Arrays.sort(colors);return colors[2];}
 static boolean dialogue(String source){String text=CaptionPolicy.canonical(source.trim().replaceFirst("(?i)^[psefvic]\\s+",""));int colon=text.indexOf(':');return colon>0&&colon<45&&CaptionPolicy.name(text.substring(0,colon))!=null;}

 static boolean control(String text){return text.trim().matches("(?i)(?:(?:EXIT|BACK|BICK|SELECT|SELEC|SELEI|PHOTO STUDIO|PHOTO MODE|SURFACE|O|X|LB|RB|LT|RT)(?:\\s+|$))+|[+\\s\\d.,]+\\s*(?:m|km|mi|ft)");}
 static boolean navigation(String text){String t=text.toUpperCase(Locale.ROOT);return t.contains("BRIEF")&&t.contains("PROGRESS")||t.contains("MAP")&&(t.contains("BRIEF")||t.contains("PROGRESS"));}
 static List<Row> groupRows(List<Row> source){return groupRows(source,false);}
 private static List<Row> groupRows(List<Row> source,boolean thread){List<Row> grouped=new ArrayList<>();for(Row row:source){Row previous=grouped.isEmpty()?null:grouped.get(grouped.size()-1);boolean same=false;try{int a=previous==null?0:Color.parseColor(previous.background),b=Color.parseColor(row.background);same=previous!=null&&Math.abs(Color.red(a)-Color.red(b))<35&&Math.abs(Color.green(a)-Color.green(b))<35&&Math.abs(Color.blue(a)-Color.blue(b))<35;}catch(IllegalArgumentException ignored){}if(previous!=null&&!previous.heading&&!row.heading&&same&&row.box.top>=previous.box.top&&row.box.top-previous.box.bottom<(thread?Math.max(previous.sourceGlyphHeight,row.sourceGlyphHeight)*.65:Math.min(previous.box.height(),row.box.height())*.45)&&Math.min(previous.box.right,row.box.right)>Math.max(previous.box.left,row.box.left)){previous.source+=" "+row.source;previous.box.union(row.box);}else grouped.add(row);}return grouped;}
 private static int bubbleColor(String value){try{int c=Color.parseColor(value),r=Color.red(c),g=Color.green(c),b=Color.blue(c);return b>150&&g>75&&b-r>45?1:Math.min(r,Math.min(g,b))>125?2:0;}catch(IllegalArgumentException e){return 0;}}
 private static String key(String s){return CaptionPolicy.key(s);}
 private static boolean surface(Row row){return CaptionPolicy.surface(row.background);}
 private int readInterval(State s,long now){
  String kind=s.card.optString("kind");
  int interval=ReadingOptions.areaMs(context,s.card.optInt("intervalMs",450));
  boolean warm=ReadingOptions.thermalStatus(context)>=android.os.PowerManager.THERMAL_STATUS_MODERATE;
  if("tip".equals(kind))return warm?850:Math.min(interval,650);
  if("notification".equals(kind))return warm?650:Math.min(interval,260);
  // Retry one doubtful scene read within its grace period, not at the stable 1.4s cadence.
  if(boundedSceneExit(kind)&&s.missingSince>0&&s.missedFrames==1)return Math.min(interval,warm?400:200);
  if(!"phone".equals(kind)&&s.visible&&!s.awaitingVisual&&!s.witnesses.isEmpty()&&now-s.lastVisualMatchAt<=450
      &&s.rows.stream().allMatch(row->!row.text.isEmpty()))return Math.max(interval,1400);
  if(warm)return Math.max(interval,650);
  if(s==phoneOwner&&interval==450)return 280;
  if(!s.visible||s.awaitingVisual)return Math.min(interval,400);
  return interval;
 }
 private void accept(State s,long generation,List<Row> found){accept(s,generation,found,null);}
 private synchronized void accept(State s,long generation,List<Row> found,Bitmap image){accept(s,generation,found,image,s.visualEpoch);}
 private synchronized void accept(State s,long generation,List<Row> found,Bitmap image,long visualEpoch){if(closed||!states.contains(s)||s.generation!=generation||visualEpoch!=s.visualEpoch)return;long now=SystemClock.elapsedRealtime();String kind=s.card.optString("kind");boolean phone="phone".equals(kind),message=phone||"notification".equals(kind);
  if(LabelPlacement.applies(kind)){
   s.glyphs=new ArrayList<>();List<Row> labels=new ArrayList<>();
   for(Row row:found){if(row.glyph)s.glyphs.add(row.box);else labels.add(row);}
   found=labels;
  }
  CardDiagnostics.read(s.card.optString("id"),found.size());String all=String.join("\n",found.stream().map(r->r.source).toArray(String[]::new));PipelineLog.event(s.card.optString("id"),"card_ocr","النص الخام للبطاقة",all);
  boolean mapCard="map".equals(kind);
  boolean mapAnchors=MapCardPolicy.scene(found,row->absolute(s,row.box));
  if(!mapAnchors&&found.stream().anyMatch(row->MapCardPolicy.missionHeading(row.source)&&MapCardPolicy.dark(row)))
   mapAnchors=MapCardPolicy.proof(found);
  if(mapAnchors)confirmMap(s,now);
  else if(LabelPlacement.applies(kind))missingMap(s);
  if(phone&&PhoneMessageEvidence.inbox(found)){clear(s);return;}
  Row thread=phone?PhoneMessageEvidence.threadHeader(found):null;
  boolean coherent=phone&&(thread!=null||PhoneMessageEvidence.coherent(found,s.captureWidth,s.captureHeight));
  if(phone&&coherent&&!mapAnchors&&mapVisible(now)&&now-mapSeen>350){
   clearMapEvidence();
   for(State other:states)if("map".equals(other.card.optString("kind"))&&!other.rows.isEmpty())clear(other);
  }
  if(mapVisible(now)&&suppressedOnMap(kind))return;
  if(mapCard&&PhoneMessageEvidence.coherent(found,s.captureWidth,s.captureHeight)){
   if(!mapAnchors){
    if(s==mapObserver)clearMapEvidence();
    clear(s);s.readAt=0;
   }else missing(s,now);
   return;
  }
  long shared=found.stream().filter(r->CaptionPolicy.body(r.source)&&s.rows.stream().anyMatch(old->key(old.source).equals(key(r.source))&&Math.abs(old.box.top-r.box.top)<.06)).count();
  boolean verified="notification".equals(kind)&&PhoneMessageEvidence.notification(found)||phone&&(coherent||shared>=2&&now-s.seen<=1800||found.stream().anyMatch(r->r.box.top<.22&&CaptionPolicy.name(r.source)!=null&&surface(r))&&found.stream().filter(r->r.box.top>=.16&&surface(r)).count()>=2);
  if(message&&(!coherent&&(navigation(all)||CaptionPolicy.inventory(all))||!verified&&found.stream().anyMatch(r->dialogue(r.source)))){
   missing(s,now);return;
  }
  if(!message&&all.contains("Third Party Notices")&&all.contains("Privacy & Cookies")){clear(s);return;}
  List<Row> rows=new ArrayList<>();for(Row r:found){if("map".equals(kind))r.source=CaptionPolicy.cleanMap(r.source);
   if("controls".equals(kind)||"instructions".equals(kind))r.source=MenuEvidence.canonical(r.source);
   if("instructions".equals(kind)&&MapCardPolicy.isControl(r.source))continue;
   if("controls".equals(kind)&&r.source.replaceAll("[^A-Za-z]","").length()<3)continue;
   if("controls".equals(kind)&&!controlPosition(absolute(s,r.box),ReadingCards.bounds(s.card,"source")[0],r.source))continue;
   if((mapCard||"menu".equals(kind)&&!"photo studio".equals(key(r.source)))&&MapCardPolicy.isControl(r.source))continue;
   if(!LabelPlacement.applies(kind)&&control(r.source)||(!message&&dialogue(r.source)))continue;if(!mapCard&&(!message||"notification".equals(kind))&&ownedByOther(r.box,s,now)){PipelineLog.event(s.card.optString("id"),"card_rejected","النص داخل مربع بطاقة رسائل مؤكدة",r.source);continue;}rows.add(r);}
  if("tip".equals(kind)){
   Row tip=GameTip.select(rows);
   if(tip==null){missing(s,now);return;}
   if(!s.rows.isEmpty()&&!key(tip.source).equals(key(s.rows.get(0).source))){
    Row old=s.rows.get(0);
    if(sameMapLine(tip,old))tip=old;
    else clear(s);
   }
   rows=new ArrayList<>(List.of(tip));
  }
  if("menu".equals(kind)){
   rows=MenuEvidence.splitTabs(rows,row->absolute(s,row.box));
   if(MenuEvidence.robberiesSidebar(rows,row->absolute(s,row.box))){
    if(s.rows.stream().anyMatch(row->absolute(s,row.box).centerY()>=.13f))clear(s);
    s.labelEvidence=new ArrayList<>(s.labelEvidence);
    s.labelEvidence.removeIf(row->absolute(s,row.box).centerY()>=.13f);
   }
   boolean cheats=MenuEvidence.cheats(rows,row->absolute(s,row.box));
   List<Row> normal=cheats?Collections.emptyList():MenuEvidence.select(rows,row->absolute(s,row.box));
   if(!cheats&&s.detailMenu&&s.visible&&normal.isEmpty()&&!s.awaitingVisual
       &&s.lastVisualMatchAt>0&&now-s.lastVisualMatchAt<=450)cheats=true;
   if(s.detailMenu!=cheats&&s.visible)clear(s);
   s.detailMenu=cheats;
   rows=cheats?MenuEvidence.cheatRows(rows,row->absolute(s,row.box)):normal;
  }
  if("menu".equals(kind)&&(s.detailMenu||MapCardPolicy.pauseMenu(rows))){
   clearMapEvidence();
   for(State other:states)if("map".equals(other.card.optString("kind"))&&!other.rows.isEmpty())clear(other);
  }
  if(phone&&!ownsPhonePosition(s,rows,coherent,now)){missing(s,now);return;}
  if(phone){boolean header=rows.stream().anyMatch(r->r.box.top<.22&&CaptionPolicy.heading(r.source)&&surface(r));boolean body=rows.stream().anyMatch(r->surface(r)&&(CaptionPolicy.body(r.source)||header&&r.box.top>=.16&&r.source.matches("[A-Z][A-Z ]{1,60}")));float[] roi=ReadingCards.bounds(s.card,"source");boolean single=(s!=phoneOwner||s.rows.size()<=1)&&rows.size()==1&&roi[2]*roi[3]<=.2&&CaptionPolicy.body(rows.get(0).source);
   if(!verified&&((rows.size()<2&&!single)||!body||!header&&!single&&rows.stream().filter(r->surface(r)&&CaptionPolicy.body(r.source)).count()<2)){missing(s,now);return;}
   Row contact=thread!=null?thread:PhoneMessageEvidence.contact(rows);for(Row row:rows)row.heading=(row==contact||row.box.top<.18)&&CaptionPolicy.heading(row.source)&&!row.source.matches("(?i)(?:Hey|Hi|Hello|Okay|OK|Thanks|Yes|No|Sure|Fine|Sorry|Agreed|Maybe|Wait|Done)");
   if(coherent){Row headerRow=thread!=null?thread:PhoneMessageEvidence.contact(rows);if(headerRow!=null){float center=headerRow.box.centerX();float radius=(float)Math.max(.16,Math.min(.43,headerRow.box.height()*s.captureHeight/Math.max(1.,s.captureWidth)*11));rows.removeIf(r->r!=headerRow&&Math.abs(r.box.centerX()-center)>radius);}}rows=groupRows(rows,thread!=null);
  }
  if("notification".equals(kind)&&!verified){PipelineLog.event(s.card.optString("id"),"card_rejected","لم تتأكد هوية التنبيه من النص والخلفية",all);missing(s,now);return;}
  if("notification".equals(kind)&&!s.rows.isEmpty()){
   // A single validated game notice is its own identity; it has no separate body.
   // Do not emit a clear and redraw on every OCR scan of the same notice.
   boolean singleton=rows.size()==1&&s.rows.size()==1;
   if(rows.stream().filter(row->singleton||CaptionPolicy.body(row.source))
       .noneMatch(row->s.rows.stream().anyMatch(old->sameMapLine(row,old))))clear(s);
   else for(Row row:rows)for(Row old:s.rows)if(sameRow(row,old)){
    row.box=new RectF(old.box);row.background=old.background;row.foreground=old.foreground;break;
   }
  }
  if("notification".equals(kind)){Row contact=PhoneMessageEvidence.contact(rows);for(Row row:rows)row.heading=rows.size()>1&&(row==contact||row.box.top<.18)&&CaptionPolicy.heading(row.source);rows=groupRows(rows);}
  if(mapCard){
   rows.removeIf(r->!MapCardPolicy.dark(r));
   rows=MapCardPolicy.missionPanel(rows);
   String previousTitle=MapCardPolicy.panelTitle(s.rows),nextTitle=MapCardPolicy.panelTitle(rows);
   if(!previousTitle.isEmpty()&&!nextTitle.isEmpty()&&!previousTitle.equals(nextTitle)
       &&MapCardPolicy.proof(rows))clear(s);
   if(!MapCardPolicy.proof(rows)){
    if(s.visible&&rows.stream().filter(row->s.rows.stream().anyMatch(old->sameMapLine(row,old))).count()>=2){
     confirmMap(s,now);s.seen=now;s.missedFrames=0;cancelMissing(s);publish(s);
    }else{if(!mapAnchors)missingMap(s);missing(s,now);}
    return;
   }
   confirmMap(s,now);
  }
  if(rows.isEmpty()){s.labelEvidence=Collections.emptyList();missing(s,now);return;}
  if(s.detailMenu&&s.visible)MenuEvidence.retainCheatLabels(s.rows,rows,row->absolute(s,row.box));
  if(image!=null&&(mapCard||LabelPlacement.applies(kind))){
   rememberWitnesses(s,rows,image);
   if(s.witnesses.isEmpty()){
    String fallback=String.join("|",rows.stream().limit(4).map(row->key(row.source)).toArray(String[]::new));
    s.awaitingVisual=mapCard&&!s.visible&&!fallback.equals(s.visualFallback);
    s.visualFallback=fallback;
   }else{
    s.awaitingVisual=!s.visible&&mapCard;
    if(!s.awaitingVisual)s.lastVisualMatchAt=now;
    s.visualFallback="";
   }
   s.imageReadAt=now;
  }
  if(LabelPlacement.applies(kind)&&!s.detailMenu){
   List<Row> observed=rows;
   rows=stableLabels(s,rows);
   // Exact preset labels are safe to show on the first frame; unseen OCR waits for geometry confirmation.
   for(Row row:observed)if(readyLabel(row.source)!=null&&rows.stream().noneMatch(peer->RectF.intersects(peer.box,row.box)))rows.add(row);
   if("menu".equals(kind))completeGrid(s,rows,new String[]{"Map","Game","Store","Help","Photo Studio","Settings"},false);
   if("controls".equals(kind))completeGrid(s,rows,new String[]{"Recenter","2D View","Add Marker","Set Destination"},true);
   if(!rows.isEmpty()&&rows.stream().filter(row->s.rows.stream().anyMatch(old->sameRow(row,old))).count()*2>=s.rows.size())
    retainLabels(s,rows);
   rows.sort(Comparator.comparingDouble((Row row)->row.box.top).thenComparingDouble(row->row.box.left));
   if(rows.isEmpty()){missing(s,now);return;}
  }
  if(mapCard){
   List<Row> originalRows=rows;
   rows=MapCardPolicy.paragraphs(rows);
   if(s.visible&&mapPartial(rows,s.rows)){
    s.seen=now;s.missedFrames=0;cancelMissing(s);publish(s);return;
   }
   if(image!=null&&"formatted".equals(MapCardPolicy.style(s.card))){
    String imageKey=String.join("|",originalRows.stream().map(row->key(row.source)).toArray(String[]::new));
    if(!imageKey.equals(s.imageKey)){s.sourceImage=CardSourceImage.make(image,originalRows);s.imageKey=imageKey;}
   }
  }
  String page=phone&&rows.get(0).heading?key(rows.get(0).source):"";
  if("instructions".equals(kind)&&s.visible&&rows.stream().noneMatch(row->
      s.rows.stream().anyMatch(old->sameMapLine(row,old))))clear(s);
  if(!s.page.isEmpty()&&!page.isEmpty()&&!s.page.equals(page)){
   if(thread==null){
    if(!page.equals(s.pendingPage)){s.pendingPage=page;s.pendingPageAt=now;return;}
    if(now-s.pendingPageAt<60)return;
   }
   clear(s);
  }
  s.pendingPage="";s.pendingPageAt=0;
  if(!page.isEmpty())s.page=page;
  s.seen=now;s.missedFrames=0;cancelMissing(s);
  if(phone)for(Row row:rows)for(Row old:s.rows){String a=key(row.source),b=key(old.source);boolean same=a.equals(b);boolean partial=Math.min(a.length(),b.length())>=12&&(a.startsWith(b)||b.startsWith(a))&&Math.min(a.split(" ").length,b.split(" ").length)>=3&&a.replaceAll("[^0-9]","").equals(b.replaceAll("[^0-9]",""))&&a.matches(".*\\b(?:not|no|never|don't|can't|won't)\\b.*")==b.matches(".*\\b(?:not|no|never|don't|can't|won't)\\b.*");if((same||partial||CaptionPolicy.partial(a,b))&&Math.max(Math.abs(row.box.top-old.box.top),Math.abs(row.box.left-old.box.left))<.06){if(a.length()<b.length())row.source=old.source;int before=bubbleColor(old.background),after=bubbleColor(row.background);boolean adopt=false;if(before!=0&&after!=0&&before!=after){row.proposedColor=after;row.colorVotes=old.proposedColor==after?old.colorVotes+1:1;adopt=row.colorVotes>=2;}if(!adopt){row.background=old.background;row.foreground=old.foreground;}row.box=new RectF(old.box);break;}}
  if(phone&&rows.stream().noneMatch(r->r.heading)&&rows.stream().anyMatch(r->s.rows.stream().anyMatch(old->key(old.source).equals(key(r.source)))))for(Row old:s.rows)if(old.heading)rows.add(0,old);
  if(phone){s.rowSeen.entrySet().removeIf(e->now-e.getValue()>4500);for(Row r:rows)s.rowSeen.put(key(r.source),now);if(shared>=1)for(Row old:s.rows)if(!old.heading&&now-s.rowSeen.getOrDefault(key(old.source),0L)<=4000&&!rows.stream().anyMatch(r->RectF.intersects(r.box,old.box)))rows.add(old);s.layout=PhoneMessageEvidence.layout(rows);}
  if(phone&&!ownPhone(s,now,coherent))return;
  if(phone&&image!=null){
   // Track the coherent conversation header, never scrolling message bubbles.
   Row header=coherent?rows.stream().filter(r->r.heading).findFirst().orElse(null):null;
   if(header!=null){
    CaptionWitness witness=CaptionWitness.from(image,header.box,absolute(s,header.box));
    s.witnesses=witness==null?Collections.emptyList():List.of(witness);
   }else s.witnesses=Collections.emptyList();
   s.awaitingVisual=false;s.visualMisses=0;s.lastVisualMatchAt=now;
  }
  String candidate=String.join("\n",rows.stream().map(r->r.source).toArray(String[]::new));PipelineLog.event(s.card.optString("id"),"card_selected","قُبل نص البطاقة",candidate);if(!key(candidate).equals(key(s.candidate))){s.candidate=candidate;s.since=now;s.retryAt=0;s.failures=0;}s.rows=rows;
  Status.cardActivity=s.card.optString("name");
  Status.cardActivityAt=now;
  for(Row r:rows){String known=LabelPlacement.applies(kind)?readyLabel(r.source):
      "tip".equals(kind)?GameTip.known(r.source):"map".equals(kind)?MapCardPolicy.ready(r.source):"notification".equals(kind)?readyNotice(r.source):r.heading?CaptionPolicy.name(r.source):null;
   if(known==null&&s.detailMenu)known=MenuEvidence.readyCheat(r.source);
   if(known==null&&(mapCard||"instructions".equals(kind)))known=CommunityCorrections.find(context,AiPreferences.game(context),r.source);
   if(known==null)known=saved.apply(r.source);
   if(known==null&&!AiPreferences.memoryOnly(context))known=cache.get(key(r.source));
   r.text=known==null?"":known;
  }publish(s);
  s.firstRead.entrySet().removeIf(e->now-e.getValue()>6000);for(Row row:rows)s.firstRead.putIfAbsent(key(row.source),now);
  scheduleTranslation(s);
 }
 private static void completeGrid(State state,List<Row> rows,String[] names,boolean controls){
  float[] positions=new float[names.length];Arrays.fill(positions,Float.NaN);
  Row[] anchors=new Row[names.length];
  for(Row row:rows){
   RectF screen=absolute(state,row.box);
   if(controls?(screen.centerX()<.72f||screen.centerY()<.60f):screen.centerX()>.30f)continue;
   for(int i=0;i<names.length;i++)if(key(names[i]).equals(key(row.source))){
    positions[i]=row.box.centerY();anchors[i]=row;break;
   }
  }
  if(rows.isEmpty())return;
  float scale=readBounds(state)[3];
  FixedLabelGrid grid=FixedLabelGrid.identify(positions,(controls?.022:.035)/scale,(controls?.075:.12)/scale);
  if(grid==null)return;
  for(int i=0;i<names.length;i++){
   if(anchors[i]!=null)continue;
   Row neighbor=null;int distance=names.length;
   for(int j=0;j<anchors.length;j++)if(anchors[j]!=null&&Math.abs(i-j)<distance){
    neighbor=anchors[j];distance=Math.abs(i-j);
   }
   float y=(float)grid.center(i);
   RectF box=new RectF(neighbor.box);
   box.offset(0,y-box.centerY());
   float estimated=box.width()*names[i].length()/neighbor.source.length();
   if(controls)box.left=Math.max(0,box.right-estimated);
   else box.right=Math.min(1,box.left+estimated);
   if(box.top>=0&&box.bottom<=1&&rows.stream().noneMatch(row->RectF.intersects(row.box,box)))
    rows.add(new Row(names[i],box,neighbor.background,neighbor.foreground,false));
  }
 }
 private static boolean mapPartial(List<Row> rows,List<Row> previous){
  return rows.stream().allMatch(row->previous.stream().anyMatch(old->sameMapLine(row,old)))
      &&(rows.size()<previous.size()||rows.stream().anyMatch(row->previous.stream()
          .anyMatch(old->sameMapLine(row,old)&&row.source.length()+4<old.source.length())));
 }
 private static boolean sameMapLine(Row row,Row old){
  if(sameRow(row,old))return true;
  return row.source.length()>12&&Math.abs(row.box.left-old.box.left)<.10f
      &&row.box.top>=old.box.top-.025f&&row.box.bottom<=old.box.bottom+.025f
      &&(" "+key(old.source)+" ").contains(" "+key(row.source)+" ");
 }
 private static boolean sameRow(Row a,Row b){
  return Math.abs(a.box.centerY()-b.box.centerY())<.06&&Math.abs(a.box.centerX()-b.box.centerX())<.10
      &&key(a.source).equals(key(b.source));
 }
 private static void retainLabels(State s,List<Row> rows){
  Set<String> missed=new HashSet<>();
  if(rows.stream().anyMatch(row->s.rows.stream().anyMatch(old->sameRow(row,old)))){
   for(Row old:s.rows){
    String key=key(old.source);
    if(!s.missedLabels.contains(key)&&rows.stream().noneMatch(row->sameRow(row,old)||RectF.intersects(row.box,old.box))){
     rows.add(old);missed.add(key);
    }
   }
  }
  s.missedLabels.clear();s.missedLabels.addAll(missed);
 }
 private static List<Row> stableLabels(State s,List<Row> found){
  List<Row> stable=new ArrayList<>();
  for(Row row:found){
   for(Row previous:s.labelEvidence){
    if(key(row.source).equals(key(previous.source))&&
       Math.abs(row.box.centerX()-previous.box.centerX())<=.025f&&
       Math.abs(row.box.centerY()-previous.box.centerY())<=.025f){
     if(stable.stream().noneMatch(other->RectF.intersects(other.box,row.box))){
      for(Row old:s.rows)if(key(old.source).equals(key(row.source))&&
          Math.abs(old.box.centerX()-row.box.centerX())<.008f&&Math.abs(old.box.centerY()-row.box.centerY())<.008f){
       row.box=new RectF(old.box);break;
      }
      stable.add(row);
     }
     break;
    }
   }
  }
  s.labelEvidence=found;
  return stable;
 }
 private void startTranslation(State s,long generation){if(closed||s.generation!=generation||!states.contains(s)||s.busy||SystemClock.elapsedRealtime()<s.retryAt)return;if(s.scheduledTranslation!=null)main.removeCallbacks(s.scheduledTranslation);s.scheduledTranslation=null;s.translationScheduled=false;s.busy=true;s.failedPass.clear();s.rows.sort(Comparator.comparingInt(r->r.heading?1:0));CardDiagnostics.state(s.card.optString("id"),"جارٍ الترجمة");translateNext(s,generation,0);}
 private void scheduleTranslation(State s){if(s.rows.stream().noneMatch(r->r.text.isEmpty())||s.busy||SystemClock.elapsedRealtime()<s.retryAt)return;int settle=settleFor(s);long now=SystemClock.elapsedRealtime();boolean ready=s.rows.stream().anyMatch(r->r.text.isEmpty()&&now-s.firstRead.getOrDefault(key(r.source),now)>=settle);if(ready){startTranslation(s,s.generation);return;}if(s.translationScheduled)return;long generation=s.generation;s.translationScheduled=true;s.scheduledTranslation=()->{synchronized(PhoneAreas.this){startTranslation(s,generation);}};main.postDelayed(s.scheduledTranslation,settle);}
 private int settleFor(State state){
  String kind=state.card.optString("kind");
  if(LabelPlacement.applies(kind)||"tip".equals(kind)||"notification".equals(kind))return 0;
  return Math.min(120,ReadingOptions.settleMs(context));
 }
 private static boolean boundedSceneExit(String kind){return "map".equals(kind)||"menu".equals(kind);}
 private void cancelMissing(State s){if(s.missingClear!=null)main.removeCallbacks(s.missingClear);s.missingClear=null;s.missingSince=0;}
 private void missing(State s,long now){
  CardDiagnostics.state(s.card.optString("id"),"بانتظار تأكيد البطاقة");
  String kind=s.card.optString("kind");
  if(s.rows.isEmpty())return;
  boolean phone="phone".equals(kind);
  boolean brief="notification".equals(kind)||"tip".equals(kind);
  boolean verifiedImage=!s.witnesses.isEmpty()&&!s.awaitingVisual&&now-s.lastVisualMatchAt<=450;
  long grace="notification".equals(kind)?(s.visible?shortLease(s):2400):brief?shortLease(s):phone?Math.max(300,ReadingCards.phoneGoneMs(s.card)):
      "menu".equals(kind)&&verifiedImage?450:LabelPlacement.applies(kind)?250:"instructions".equals(kind)?350:500;
  if("tip".equals(kind)){
   if(s.visible&&now<s.lastPublish+tipLease(s))return;
   if(!s.visible&&now-s.seen<3000)return;
  }
  long missingFor=brief?now-("notification".equals(kind)&&s.visible?s.lastPublish:s.seen):0;
  if(brief&&missingFor>=grace){clear(s);return;}
  if(s.missedFrames++==0)s.missingSince=now;
  if(s.missedFrames<2&&s.visible&&!brief&&!phone&&verifiedImage&&!boundedSceneExit(kind))return;
  if(s.missingClear!=null)return;
  long generation=s.generation;
  s.missingClear=()->{synchronized(PhoneAreas.this){
   if(!closed&&states.contains(s)&&s.generation==generation&&s.missingSince>0){
    List<Row> evidence=s.labelEvidence;
    // The expired owner must stop suppressing dialogue, too. Leave another card’s proof intact.
    if(boundedSceneExit(kind)&&s==mapObserver)clearMapEvidence();
    clear(s);s.labelEvidence=evidence;
   }
  }};
  main.postDelayed(s.missingClear,Math.max(0,grace-(brief?missingFor:now-s.missingSince)));
 }
 private boolean ownPhone(State candidate,long now,boolean confirmed){
  if(phoneOwner==candidate)return true;
  if(candidate.card.optBoolean("independent"))return true;
  if(phoneOwner!=null&&(!confirmed||phonePriority(candidate)>=phonePriority(phoneOwner))&&phoneOwner.missingSince==0&&now-phoneOwner.seen<=1000)return false;
  if(phoneOwner!=null)clear(phoneOwner);
  phoneOwner=candidate;
  return true;
 }
 private static int phonePriority(State state){
  return switch(ReadingCards.phoneVariant(state.card)){case "car-phone"->1;case "bike-phone"->2;default->0;};
 }
 private static float[] readBounds(State state){
  float[] crop=ReadingCards.bounds(state.card,"source");
  if("phone".equals(state.card.optString("kind"))&&"car-phone".equals(ReadingCards.phoneVariant(state.card))){
   float left=Math.max(0,crop[0]-.035f),right=Math.min(1,crop[0]+crop[2]+.035f);
   crop[0]=left;crop[2]=right-left;
  }
  if("controls".equals(state.card.optString("kind"))&&crop[1]+crop[3]>=.87f&&crop[0]>.62f){
   crop[2]+=crop[0]-.62f;crop[0]=.62f;
  }
  return crop;
 }
 private static RectF absolute(State state,RectF row){
  float[] crop=readBounds(state);
  return new RectF(crop[0]+row.left*crop[2],crop[1]+row.top*crop[3],crop[0]+row.right*crop[2],crop[1]+row.bottom*crop[3]);
 }
 private boolean ownsPhonePosition(State candidate,List<Row> rows,boolean confirmed,long now){
  if(rows.isEmpty()||candidate.card.optBoolean("independent"))return true;
  List<Row> body=rows.stream().filter(row->CaptionPolicy.body(row.source)).collect(java.util.stream.Collectors.toList());
  if(body.isEmpty())body=rows;
  if(!confirmed&&phonePriority(candidate)>0&&PhoneMessageEvidence.clipped(body.stream().map(row->row.box).collect(java.util.stream.Collectors.toList())))return false;
  for(State other:states){
   if(!"phone".equals(other.card.optString("kind"))||other.card.optBoolean("independent")
       ||other.rows.isEmpty()||other.missingSince>0||now-other.seen>1000||phonePriority(other)>=phonePriority(candidate))continue;
   long shared=body.stream().filter(row->{RectF box=absolute(candidate,row.box);
    return other.rows.stream().anyMatch(read->key(read.source).equals(key(row.source))&&coverage(box,absolute(other,read.box))>=.46);
   }).count();
   if(shared*2>=body.size())return false;
  }
  return true;
 }
 private static double coverage(RectF box,RectF other){
  RectF overlap=new RectF(box);
  return overlap.intersect(other)?overlap.width()*overlap.height()/Math.max(.000001,box.width()*box.height()):0;
 }
 private synchronized boolean owned(RectF local,float[] source,long now){RectF absolute=new RectF(source[0]+local.left*source[2],source[1]+local.top*source[3],source[0]+local.right*source[2],source[1]+local.bottom*source[3]);for(State phone:states){if(!Arrays.asList("phone","notification").contains(phone.card.optString("kind"))||now-phone.seen>1800||phone.rows.isEmpty())continue;float[] p=readBounds(phone);for(Row row:phone.rows){RectF b=row.box;RectF overlap=new RectF(absolute);if(overlap.intersect(p[0]+b.left*p[2],p[1]+b.top*p[3],p[0]+b.right*p[2],p[1]+b.bottom*p[3])&&overlap.width()*overlap.height()>=absolute.width()*absolute.height()*.5)return true;}}return false;}
 private boolean ownedByOther(RectF local,State candidate,long now){
  RectF box=absolute(candidate,local);
  for(State owner:states){
   if(owner==candidate||now-owner.seen>3000||owner.rows.isEmpty())continue;
   if(!Arrays.asList("phone","notification","tip").contains(owner.card.optString("kind")))continue;
   if(owner.rows.stream().anyMatch(row->coverage(box,absolute(owner,row.box))>=.50))return true;
  }
  return false;
 }
 private void remember(String source,String value){
  cache.put(key(source),value);
  if(save!=null){
   while(cache.size()>128)cache.remove(cache.keySet().iterator().next());
   save.accept(source,value);
  }
 }
 private void persist(){if(save!=null)return;while(cache.size()>128)cache.remove(cache.keySet().iterator().next());context.getSharedPreferences("area-memory",0).edit().putString(memoryKey,new JSONObject(cache).toString()).apply();}
 private synchronized boolean batchNext(State s,long generation){
  if(closed||s.generation!=generation||s.missingSince>0||batch==null||!canBatch.getAsBoolean()||!Arrays.asList("phone","map","menu","controls").contains(s.card.optString("kind")))return false;
  List<String> texts=new ArrayList<>();for(Row r:s.rows)if(r.text.isEmpty()&&r.source.length()<160&&SystemClock.elapsedRealtime()-s.firstRead.getOrDefault(key(r.source),SystemClock.elapsedRealtime())>=settleFor(s)&&!s.failedPass.contains(key(r.source))&&!texts.contains(r.source)&&texts.size()<4)texts.add(r.source);if(texts.size()<2)return false;
  CompletableFuture<List<String>> pending;try{pending=batch.apply(texts);}catch(Exception error){pending=CompletableFuture.failedFuture(error);}
  s.activeRequest=pending;
  pending.whenComplete((values,error)->{synchronized(PhoneAreas.this){if(closed||s.generation!=generation)return;s.activeRequest=null;if(error!=null)PipelineLog.event(s.card.optString("id"),"request_failed","فشل طلب دفعة الفقاعات",String.join("\n",texts),"",PipelineLog.failure(error));for(int i=0;i<texts.size();i++){String value=error==null&&values!=null&&values.size()==texts.size()?values.get(i):"";String k=key(texts.get(i));if(value!=null&&!value.isEmpty()){remember(texts.get(i),value);for(Row r:s.rows)if(key(r.source).equals(k))r.text=value;}else s.failedPass.add(k);}persist();publish(s);translateNext(s,generation,0);}});return true;
 }
 private void translateNext(State s,long generation,int index){Row row;if(index==0&&batchNext(s,generation))return;synchronized(this){if(closed||s.generation!=generation||!states.contains(s))return;if(s.missingSince>0){s.busy=false;return;}if(index>=s.rows.size()){s.busy=false;boolean partial=s.rows.stream().anyMatch(r->r.text.isEmpty()&&s.failedPass.contains(key(r.source)));if(partial){s.failures=Math.min(4,s.failures+1);s.retryAt=SystemClock.elapsedRealtime()+Math.min(8000,1000*(1<<(s.failures-1)));}else scheduleTranslation(s);return;}row=s.rows.get(index);if(!row.text.isEmpty()||s.failedPass.contains(key(row.source))||SystemClock.elapsedRealtime()-s.firstRead.getOrDefault(key(row.source),SystemClock.elapsedRealtime())<settleFor(s)){translateNext(s,generation,index+1);return;}}
  Function<String,CompletableFuture<String>> provider=translateTip!=null&&Set.of("tip","notification").contains(s.card.optString("kind"))?translateTip:translate;
  synchronized(this){
   if(closed||s.generation!=generation)return;
   CompletableFuture<String> pending;
   try{pending=provider.apply(row.source);}catch(RuntimeException error){pending=CompletableFuture.failedFuture(error);}
   s.activeRequest=pending;
   pending.whenComplete((value,error)->{synchronized(PhoneAreas.this){if(closed||s.generation!=generation)return;s.activeRequest=null;if(error!=null||value==null||value.trim().isEmpty()){s.failedPass.add(key(row.source));PipelineLog.event(s.card.optString("id"),"request_failed","لم تكتمل ترجمة البطاقة",row.source,"",error==null?null:PipelineLog.failure(error));}if(error==null&&value!=null&&!value.trim().isEmpty()){remember(row.source,value);persist();for(Row current:s.rows)if(key(current.source).equals(key(row.source)))current.text=value;publish(s);}translateNext(s,generation,error==null?0:index+1);}});
  }
 }
 private void publish(State s){
  String cardKind=s.card.optString("kind");
  if(("instructions".equals(cardKind)||"phone".equals(cardKind))&&SystemClock.elapsedRealtime()-s.seen>1750)return;
  if(s.awaitingVisual||s.imageReadAt>0&&SystemClock.elapsedRealtime()-(s.witnesses.isEmpty()?s.imageReadAt:s.lastVisualMatchAt)>950)return;
  if(("phone".equals(cardKind)&&s!=phoneOwner&&!s.card.optBoolean("independent"))||s.missingSince>0&&!"notification".equals(cardKind))return;
  if(s.rows.stream().noneMatch(r->!r.text.isEmpty()&&!r.heading)){
   // Positive OCR has replaced the old menu rows but none of the new ones are ready.
   // Do not renew the outgoing menu with a witness sampled from the incoming page.
   if("menu".equals(cardKind))hideLabels(s);
   return;
  }
  try{
   String kind=s.card.optString("kind");boolean phone="phone".equals(kind),notice="notification".equals(kind);String mapStyle="map".equals(kind)?MapCardPolicy.style(s.card):"";int font=s.card.optInt("fontSize",28);
   if(mapVisible(SystemClock.elapsedRealtime())&&suppressedOnMap(kind))return;
   if("map".equals(kind)&&s.rows.stream().anyMatch(row->row.source.matches(".*[a-z].*")&&row.text.isEmpty())){
    CardDiagnostics.state(s.card.optString("id"),"بانتظار ترجمة وصف الخريطة");
    if(s.rows.stream().noneMatch(row->row.source.matches(".*[a-z].*")&&!row.text.isEmpty()))return;
   }
   JSONObject appearance=new JSONObject().put("font",s.card.optString("font","noto")).put("matchSize",(phone||notice)&&s.card.optBoolean("matchSize",true)).put("phoneStyle",s.card.optString("phoneStyle","panel")).put("align",s.card.optString("align","instructions".equals(kind)?"center":"right")).put("backdrop",s.card.optString("backdrop",phone||notice?"source":"game")).put("accent",s.card.optBoolean("accent")).put("accentOpacity",s.card.optInt("accentOpacity",100)).put("accentStrength",s.card.optInt("accentStrength",100)).put("fadeMs",s.card.optInt("fadeMs",100)).put("vertical",s.card.optString("vertical","top")).put("position",s.card.optString("position","custom")).put("outline",s.card.optBoolean("outline",true));
   if(LabelPlacement.applies(kind)){publishLabels(s,appearance,font);return;}
   if("tip".equals(kind)){if(SystemClock.elapsedRealtime()-s.seen<=3000)publishTip(s,appearance);return;}
   if(notice){if(SystemClock.elapsedRealtime()-s.seen<=2400)publishNotice(s,appearance,font);return;}
   if("map".equals(kind))appearance.put("align","right");
   JSONArray cells=new JSONArray();List<Row> ordered=new ArrayList<>(s.rows);ordered.sort(Comparator.comparingDouble(r->r.box.top));
   int width=Math.max(1,s.captureWidth),height=Math.max(1,s.captureHeight);if(phone){width=400;height=800;}double cursor=.02;List<double[]> boxes=new ArrayList<>();float[] outputBox=ReadingCards.bounds(s.card,"output");double actualFont=font*400/Math.max(160,outputBox[2]*1920);
   for(Row row:ordered){double left=row.box.left,right=row.box.right,top=row.box.top,bottom=row.box.bottom;if(phone&&s.layout!=null){left=(left-s.layout.left)/s.layout.width();right=(right-s.layout.left)/s.layout.width();top=(top-s.layout.top)/s.layout.height();bottom=(bottom-s.layout.top)/s.layout.height();}
    if(phone){
     double desired=Math.max(right-left,Math.min(.94,((row.text.isEmpty()?row.source:row.text).length()*actualFont*.55/Math.max(1,(bottom-top)*800/(actualFont*1.55))+actualFont)/400));
     if(bubbleColor(row.background)==1)left=Math.max(.02,right-desired);else right=Math.min(.98,left+desired);
     double chars=Math.max(3,((right-left)*400-actualFont)/(actualFont*.55)),rows=Math.max(1,Math.ceil((row.text.isEmpty()?row.source:row.text).length()/chars));double h=Math.max((bottom-top),((rows*1.6+.55)*actualFont)/800);
     top=Math.max(top,cursor);bottom=top+h;cursor=bottom+actualFont*.38/800;
    }boxes.add(new double[]{left,top,right,bottom});
   }
   double extent=phone?Math.max(1,cursor):1;if(phone)height=(int)Math.ceil(800*extent);
   for(int i=0;i<ordered.size();i++){
    Row row=ordered.get(i);double[] b=boxes.get(i);String text=row.text;if("map".equals(kind)&&row.source.matches("[0-9$£€%,./ ?+–—-]+")&&!s.sourceImage.isEmpty())text="";
    if(text.isEmpty()&&row.heading&&CaptionPolicy.heading(row.source))text=row.source;
    cells.put(new JSONObject().put("source",row.source).put("text",text).put("box",ReadingCards.box(b[0],b[1]/extent,b[2],b[3]/extent)).put("background",row.background).put("foreground",row.foreground).put("lineHeight",phone?actualFont/height:Math.max(.01,row.sourceGlyphHeight)).put("bubble",phone&&!row.heading).put("heading",row.heading));
   }
   JSONObject output=new JSONObject(s.card.getJSONObject("output").toString());JSONObject panel=new JSONObject().put("kind",phone?kind:"menu".equals(kind)?"menu":"map".equals(kind)?"map":"spatial").put("width",width).put("height",height).put("cells",cells).put("fontComputed",false);
   String translated=String.join("\n",ordered.stream().map(r->r.text).filter(t->!t.isEmpty()).toArray(String[]::new));
   if("instructions".equals(kind)){JSONObject objective=CaptionPolicy.objective(s.card,s.candidate,translated);panel=objective.getJSONObject("panel");output=objective.getJSONObject("output");appearance.put("matchSize",true);}
   if("classic".equals(mapStyle))panel=null;
   else if("overlay".equals(mapStyle)){
    JSONArray overlay=new JSONArray();
    for(int i=0;i<cells.length();i++){
     JSONObject cell=cells.getJSONObject(i);
     if(!cell.optString("text").isEmpty()&&!cell.optString("source").matches("[0-9$£€%,./ ?+–—-]+"))
      overlay.put(cell);
    }
    if(overlay.length()==0)return;
    panel.put("cells",overlay);
    output=s.card.getJSONObject("source");
    appearance.put("backdrop","source").put("outline",false).put("accent",false).put("vertical","center");
   }else if("formatted".equals(mapStyle)&&cells.length()>0){
    double l=1,t=1,r=0,b=0;
    for(int i=0;i<cells.length();i++){
     JSONObject box=cells.getJSONObject(i).getJSONObject("box");
     l=Math.min(l,box.getDouble("left"));t=Math.min(t,box.getDouble("top"));
     r=Math.max(r,box.getDouble("right"));b=Math.max(b,box.getDouble("bottom"));
    }
    l=Math.max(0,l-.10);r=Math.min(1,r+.07);t=Math.max(0,t-.035);b=Math.min(1,b+.055);
    if(r<=l||b<=t)return;
    for(int i=0;i<cells.length();i++){
     JSONObject cell=cells.getJSONObject(i),box=cell.getJSONObject("box");
     cell.put("box",ReadingCards.box((box.getDouble("left")-l)/(r-l),(box.getDouble("top")-t)/(b-t),(box.getDouble("right")-l)/(r-l),(box.getDouble("bottom")-t)/(b-t)));
     cell.put("lineHeight",cell.getDouble("lineHeight")/(b-t));
    }
    panel.put("width",Math.max(1,Math.round((r-l)*width))).put("height",Math.max(1,Math.round((b-t)*height)));
    String art=CardSourceImage.crop(s.sourceImage,l,t,r,b);
    if(!art.isEmpty())panel.put("image",art);
    appearance.put("backdrop","source").put("accent",false);
   }
   String signature=String.valueOf(panel)+output+appearance+font+s.card.optInt("background",72);long now=SystemClock.elapsedRealtime();if(signature.equals(s.rendered)&&now-s.lastPublish<(phone?500:1100))return;s.rendered=signature;s.lastPublish=now;
   int duration=liveLease(kind,s.card.optInt("durationMs",5000));
   if(phone&&!legacyCleared){
    legacyCleared=true;
    for(String oldId:new String[]{"car-phone","bike-phone"})
     this.output.accept(new JSONObject().put("id",oldId).put("revision",REVISIONS.incrementAndGet()).put("clear",true));
   }
   JSONObject value=new JSONObject().put("id",ReadingCards.displayId(s.card)).put("sourceCard",s.card.getString("id")).put("revision",REVISIONS.incrementAndGet()).put("text",translated).put("duration",duration).put("output",output).put("fontSize",font).put("background",s.card.optInt("background",72)).put("appearance",appearance).put("panel",panel);s.visible=true;PipelineLog.event(s.card.optString("id"),"card_displayed","أُرسلت ترجمة البطاقة",s.candidate,translated,null);CardDiagnostics.state(s.card.optString("id"),"أُرسلت الترجمة للعرض");s.lastPayload=value;this.output.accept(value);
  }catch(JSONException ignored){}
 }
 private void publishTip(State state,JSONObject appearance)throws JSONException{
  Row row=state.rows.get(0);
  RectF original=absolute(state,row.box);
  double glyphHeight=Math.max(.007,Math.min(.018,row.sourceGlyphHeight*state.captureHeight/state.frameHeight));
  double left=Math.max(.004,original.left-.004),right=Math.min(.99,original.right+.004);
  double width=right-left;
  double height=Math.min(.105,original.height()+glyphHeight*.55);
  double top=GameTip.top(original.top,original.bottom,height,.006,GameTip.above(state.card));
  if(top<0)return;
  appearance.put("font","noto").put("boldLabels",false).put("backdrop","source").put("align","right")
      .put("vertical","center").put("outline",false).put("accent",false);
  JSONObject cell=new JSONObject().put("text",row.text).put("box",ReadingCards.box(.025,.025,.975,.975))
      .put("lineHeight",glyphHeight/height).put("background",GameTip.darkBackdrop(row.background)).put("foreground","#FFFFFF");
  JSONObject panel=new JSONObject().put("kind","map").put("width",Math.round(width*state.frameWidth))
      .put("height",Math.round(height*state.frameHeight)).put("cells",new JSONArray().put(cell));
  JSONObject position=ReadingCards.box(left,top,right,top+height);
  publishAdjacent(state,appearance,position,panel,row.text,24);
 }
 private void publishNotice(State state,JSONObject appearance,int font)throws JSONException{
  List<Row> rows=new ArrayList<>(state.rows);
  rows.sort(Comparator.comparingDouble(row->row.box.top));
  RectF original=absolute(state,rows.get(0).box);
  for(Row row:rows)original.union(absolute(state,row.box));
  List<Row> translated=rows.stream().filter(row->!row.text.isEmpty()).collect(java.util.stream.Collectors.toList());
  boolean match=state.card.optBoolean("matchSize",true),legible=ScreenCaptionStyle.enabled(state.card);
  double width=legible?Math.min(.43,Math.max(.25,original.width()+.035)):Math.min(.32,original.width()+.016);
  double right=legible?Math.min(.996,Math.max(width+.004,original.right+.006)):Math.min(.996,original.right+.006);
  double left=Math.max(.004,right-width);width=right-left;
  double padding=.003,height=padding;
  List<Double> heights=new ArrayList<>();
  for(Row row:translated){
   double glyph=noticeGlyph(row,state,match,font,legible);
   double lineCount=Math.max(1,Math.ceil(row.text.length()*glyph*.54*state.frameHeight/(Math.max(.01,width-.016)*state.frameWidth)));
   double lineHeight=glyph*(lineCount*1.30+.38);
   heights.add(lineHeight);height+=lineHeight;
  }
  height+=padding;
  double fittedHeight=legible?Math.min(.205,height):Math.min(.11,Math.min(height,original.height()+.013));
  double verticalScale=fittedHeight/height;
  double top=GameTip.top(original.top,original.bottom,fittedHeight,.008,true);
  if(top<0)return;
  JSONArray cells=new JSONArray();double y=padding;
  String background=rows.get(0).background,foreground=rows.get(0).foreground;
  for(int i=0;i<translated.size();i++){
   Row row=translated.get(i);double end=y+heights.get(i);
   cells.put(new JSONObject().put("text",row.text).put("box",ReadingCards.box(.018,(i==0?0:y)/height,.982,(i+1==translated.size()?height:end)/height))
       .put("lineHeight",noticeGlyph(row,state,match,font,legible)*verticalScale/fittedHeight).put("background",background)
       .put("foreground",foreground).put("heading",row.heading)
       .put("bubble",legible&&translated.size()==1));y=end;
  }
  appearance.put("font","noto").put("backdrop","source").put("align","right").put("vertical","center")
      .put("outline",false).put("accent",false);
  JSONObject panel=new JSONObject().put("kind","map").put("width",Math.round(width*state.frameWidth))
      .put("height",Math.round(fittedHeight*state.frameHeight)).put("cells",cells);
  String text=String.join("\n",translated.stream().map(row->row.text).collect(java.util.stream.Collectors.toList()));
  publishAdjacent(state,appearance,ReadingCards.box(left,top,right,top+fittedHeight),panel,text,font);
 }
 private static double noticeGlyph(Row row,State state,boolean match,int font,boolean legible){
  double source=Math.max(.008,Math.min(.020,row.sourceGlyphHeight*state.captureHeight/state.frameHeight));
  return legible?Math.max(.022,Math.min(.033,source*1.25)):match?source:Math.min(source*1.25,font/1080d);
 }
 private static int shortLease(State state){
  return Math.max(1800,Math.min(3200,state.card.optInt("notificationHoldMs",2200)));
 }
 private static int tipLease(State state){
  return Math.max(2400,Math.min(5000,state.card.optInt("durationMs",2800)));
 }
 private void publishAdjacent(State state,JSONObject appearance,JSONObject position,JSONObject panel,String caption,int font)throws JSONException{
  String signature=panel.toString()+position+appearance;
  long now=SystemClock.elapsedRealtime();
  int duration="tip".equals(state.card.optString("kind"))?tipLease(state):shortLease(state);
  if(signature.equals(state.rendered)&&now-state.lastPublish<duration/2)return;
  boolean lateNotice="notification".equals(state.card.optString("kind"))&&state.missingSince>0;
  state.rendered=signature;state.lastPublish=now;state.visible=true;
  if(lateNotice){cancelMissing(state);state.missedFrames=0;missing(state,now);}
  this.output.accept(new JSONObject().put("id",state.card.getString("id")).put("revision",REVISIONS.incrementAndGet())
      .put("output",position).put("text",caption).put("panel",panel).put("appearance",appearance)
      .put("fontSize",font).put("background",100).put("duration",duration));
 }
 private static String readyNotice(String source){
  return switch(key(source)){
   case "map updated"->"تم تحديث الخريطة";
   case "mission passed"->"اكتملت المهمة";
   case "transaction complete"->"اكتملت المعاملة";
   default->CaptionPolicy.name(source);
  };
 }
 private static String readyLabel(String source){
  String garage=MenuEvidence.readyGarage(source);
  if(garage!=null)return garage;
  switch(key(source)){
   case "select": return "اختيار";
   case "exit", "quit": return "خروج";
   case "scroll": return "تمرير";
   case "send": return "إرسال";
   case "remove destination": return "إزالة الوجهة";
   case "remove marker": return "إزالة العلامة";
   case "aim": return "تصويب";
   case "adjust cue": return "ضبط العصا";
   case "statistics", "stats": return "الإحصاءات";
   case "vehicles": return "المركبات";
   case "weapons": return "الأسلحة";
   case "animals": return "الحيوانات";
   case "challenges": return "التحديات";
   case "story recap": return "ملخص القصة";
   case "cheats": return "رموز الغش";
   case "invite lucia": return "دعوة لوسيا";
   case "map": return "الخريطة";
   case "game": return "اللعبة";
   case "store": return "المتجر";
   case "help": return "المساعدة";
   case "photo studio": return "استوديو التصوير";
   case "settings": return "الإعدادات";
   case "brief": return "الموجز";
   case "progress": return "التقدم";
   case "story": return "القصة";
   case "optional": return "اختياري";
   case "robberies": return "عمليات السطو";
   case "activities": return "الأنشطة";
   case "robbery opportunity": return "فرصة سطو";
   case "sunrise rv park": return "منتزه سانرايز للمركبات الترفيهية";
   case "jason lucia": return "جيسون ولوسيا";
   default:
    String known=MapCardPolicy.ready(source);
    return known==null?MenuEvidence.readyCheat(source):known;
  }
 }
 private void publishLabels(State s,JSONObject appearance,int font)throws JSONException{
  float[] roi=readBounds(s);
  int width=s.frameWidth,height=s.frameHeight;
  boolean overlay=!s.detailMenu&&LabelPlacement.overlay(s.card);
  String side="above".equals(s.card.optString("labelPlacement"))?"above":s.card.optString("labelSide","auto");
  List<RectF> obstacles=new ArrayList<>();
  List<RectF> sources=new ArrayList<>();
  for(State other:states){
   if(other==s||!other.visible)continue;
   for(RectF box:other.labelBoxes)
    obstacles.add(new RectF(box.left*width,box.top*height,box.right*width,box.bottom*height));
  }
  List<RectF> placed=new ArrayList<>();
  for(RectF glyph:s.glyphs)obstacles.add(labelBox(glyph,roi,s));
  for(Row row:s.rows){RectF box=labelBox(row.box,roi,s);sources.add(box);obstacles.add(box);}
  boolean horizontal="controls".equals(s.card.optString("kind"))&&(LabelPlacement.horizontalControls(sources,height)
      ||s.rows.stream().anyMatch(row->absolute(s,row.box).centerY()>.89f
          &&List.of("photo studio","select").contains(key(row.source))));
  boolean upperTabs="menu".equals(s.card.optString("kind"))&&s.rows.stream().anyMatch(row->
      absolute(s,row.box).centerY()<.145f&&List.of("brief","progress").contains(key(row.source)));
  if(horizontal){overlay=false;side="above";}
  labelPaint.setTypeface(Typeface.create(CaptionVisual.font(context,appearance.optString("font")),Typeface.BOLD));
  JSONArray cells=new JSONArray();StringBuilder translated=new StringBuilder();
  float detailsEnd=s.rows.stream().filter(row->row.description).map(row->absolute(s,row.box).bottom)
      .max(Float::compareTo).orElse(.45f);
  float descriptionTop=Math.max(.52f,detailsEnd+.075f);
  List<Row> details=s.rows.stream().filter(row->row.description&&!row.text.isEmpty())
      .sorted(Comparator.comparingDouble(row->row.box.top)).collect(java.util.stream.Collectors.toList());
  if(!details.isEmpty()&&descriptionTop<.79f){
   String detailText=String.join("\n",details.stream().map(row->row.text).collect(java.util.stream.Collectors.toList()));
   cells.put(new JSONObject().put("text",detailText)
       .put("box",ReadingCards.box(.61,descriptionTop,.977,.82)).put("lineHeight",.022));
   translated.append(detailText);
  }
  for(int i=0;i<s.rows.size();i++){
   Row row=s.rows.get(i);
   if(row.text.isEmpty()||row.heading)continue;
   if(row.description)continue;
   RectF source=sources.get(i);
   float size=Math.max(10,s.card.optBoolean("matchSize",true)?source.height()*(overlay?1.18f:1.13f):font*height/1080f);
   labelPaint.setTextSize(size);
   float textWidth=labelPaint.measureText(row.text)+Math.max(5,size*.45f);
   if(horizontal){
    float slot=(float)LabelPlacement.horizontalSlot(source,sources,width);
    if(textWidth>slot&&slot>0){size=Math.max(8,size*slot/textWidth);textWidth=slot;}
   }
   float labelWidth=overlay?Math.max(textWidth,source.width()):textWidth;
   boolean garageSlot="menu".equals(s.card.optString("kind"))&&MenuEvidence.garageOption(row.source)
       &&source.right<width*.20f&&source.centerY()<height*.64f;
   if(garageSlot)obstacles.add(new RectF(width*.202f,source.top-size*.4f,width*.28f,source.bottom+size*.4f));
   boolean belowTab=upperTabs&&source.centerY()<height*.145f;
   RectF box=LabelPlacement.fit(source,labelWidth,size*1.6f,width,height,overlay&&!belowTab,belowTab?"below":s.detailMenu?"right":side,obstacles);
   // On a narrow garage row the translated label can sit just beyond the lock/status slot.
   if(box==null&&garageSlot&&!overlay&&!"above".equals(side)){
    RectF beyondLock=new RectF(source.left,source.top,width*.28f,source.bottom);
    box=LabelPlacement.fit(beyondLock,labelWidth,size*1.6f,width,height,false,"right",obstacles);
   }
   if(box==null&&"controls".equals(s.card.optString("kind"))){
    size*=.83f;
    box=LabelPlacement.fit(source,Math.min(labelWidth*.83f,width*.18f),size*1.6f,width,height,false,"above",obstacles);
   }
   if(box==null)continue;
   obstacles.add(box);
   placed.add(new RectF(box.left/width,box.top/height,box.right/width,box.bottom/height));
   if(translated.length()>0)translated.append('\n');
   translated.append(row.text);
   cells.put(new JSONObject().put("source",row.source).put("text",row.text)
       .put("box",ReadingCards.box(box.left/width,box.top/height,box.right/width,box.bottom/height))
       .put("lineHeight",size/height).put("background",row.background).put("foreground",row.foreground));
  }
  if(cells.length()==0){
   if("menu".equals(s.card.optString("kind")))hideLabels(s);
   CardDiagnostics.state(s.card.optString("id"),"لم تُرسل ترجمة؛ لا توجد مساحة مناسبة للنص");
   return;
  }
  appearance.put("backdrop",overlay?"source":"none").put("outline",true).put("accent",false)
      .put("align",s.detailMenu?"right":"center").put("vertical",s.detailMenu?"top":"center").put("strongOutline",!overlay).put("boldLabels",true);
  JSONObject panel=new JSONObject().put("kind","map").put("width",width).put("height",height).put("cells",cells);
  String signature=panel.toString()+appearance;
  long now=SystemClock.elapsedRealtime();
  if(signature.equals(s.rendered)&&now-s.lastPublish<1100)return;
  s.rendered=signature;s.lastPublish=now;s.visible=true;s.labelBoxes=placed;
  PipelineLog.event(s.card.optString("id"),"card_displayed","أُرسلت التسميات للعرض",s.candidate,translated.toString(),null);
  s.lastPayload=new JSONObject().put("id",s.card.getString("id")).put("revision",REVISIONS.incrementAndGet())
      .put("text",translated.toString()).put("duration",liveLease(s.card.optString("kind"),3100))
      .put("output",ReadingCards.box(0,0,1,1)).put("fontSize",font).put("background",overlay?94:0)
      .put("appearance",appearance).put("panel",panel);
  output.accept(s.lastPayload);
  CardDiagnostics.state(s.card.optString("id"),"أُرسلت الترجمة للعرض");
 }
 static int liveLease(String kind,int configured){
  return switch(kind){
   case "instructions" -> Math.min(2100,Math.max(1600,configured));
   case "phone","map","menu","controls" -> Math.min(3200,Math.max(2400,configured));
   default -> Math.min(15000,Math.max(1200,configured));
  };
 }
 private void renew(State state,long now){
  try{
   List<String> fields=new ArrayList<>();
   state.lastPayload.keys().forEachRemaining(fields::add);
   JSONObject payload=new JSONObject(state.lastPayload,fields.toArray(new String[0]));
   payload.put("revision",REVISIONS.incrementAndGet());
   state.lastPublish=now;
   output.accept(payload);
  }catch(JSONException ignored){}
 }
 private static void rememberWitnesses(State state,List<Row> rows,Bitmap image){
  List<CaptionWitness> witnesses=new ArrayList<>();
  boolean focused="map".equals(state.card.optString("kind"))||state.detailMenu;
  String title=focused&&!state.detailMenu?MapCardPolicy.panelTitle(rows):"";
  for(Row row:rows){
   if(focused&&(state.detailMenu?row.description||row.detailTitle:!title.isEmpty()&&!key(row.source).equals(title)))continue;
   CaptionWitness witness=CaptionWitness.from(image,row.box,absolute(state,row.box));
   if(witness!=null)witnesses.add(witness);
   if(witnesses.size()==4)break;
  }
  if(witnesses.isEmpty()&&focused){
   for(Row row:rows){
    CaptionWitness witness=CaptionWitness.from(image,row.box,absolute(state,row.box));
    if(witness!=null){witnesses.add(witness);break;}
   }
  }
  state.witnesses=witnesses;
  state.visualMisses=0;
  if(state.detailMenu||"map".equals(state.card.optString("kind"))){
   List<CaptionWitness> details=new ArrayList<>();
   for(Row row:rows)if(row.detailTitle||row.description||!state.detailMenu&&!key(row.source).equals(title)&&row.source.split("\\s+").length>=4){
    CaptionWitness witness=CaptionWitness.from(image,row.box,absolute(state,row.box));
    if(witness!=null)details.add(witness);
    if(details.size()==3)break;
   }
   state.detailWitnesses=details;state.detailMisses=0;
  }
 }
 private static RectF labelBox(RectF box,float[] roi,State state){
  // Crop offsets are rounded in offer(), so use the same origin and actual crop dimensions.
  int x=(int)(roi[0]*state.frameWidth),y=(int)(roi[1]*state.frameHeight);
  return new RectF(x+box.left*state.captureWidth,y+box.top*state.captureHeight,
      x+box.right*state.captureWidth,y+box.bottom*state.captureHeight);
 }
 private void clear(State s){if(phoneOwner==s)phoneOwner=null;cancelMissing(s);s.generation++;if(s.activeRequest!=null){s.activeRequest.cancel(true);s.activeRequest=null;}if(s.scheduledTranslation!=null)main.removeCallbacks(s.scheduledTranslation);s.scheduledTranslation=null;s.translationScheduled=false;s.firstRead.clear();s.rows.clear();s.rowSeen.clear();s.layout=null;s.page="";s.pendingPage="";s.pendingPageAt=0;s.candidate="";s.missedFrames=0;s.labelBoxes=Collections.emptyList();s.labelEvidence=Collections.emptyList();s.missedLabels.clear();s.witnesses=Collections.emptyList();s.detailWitnesses=Collections.emptyList();s.visualMisses=0;s.detailMisses=0;s.awaitingVisual=false;s.visualFallback="";s.imageReadAt=0;s.lastVisualMatchAt=0;s.detailMenu=false;s.rendered="";s.busy=false;s.seen=0;s.sourceImage="";s.imageKey="";hide(s);}
 private void hideLabels(State s){s.labelBoxes=Collections.emptyList();hide(s);}
 private void hide(State s){
  if(!s.visible)return;
  s.visible=false;s.rendered="";s.lastPayload=null;
  CardDiagnostics.state(s.card.optString("id"),"أزيلت الترجمة السابقة");
  try{output.accept(new JSONObject().put("id",ReadingCards.displayId(s.card)).put("revision",REVISIONS.incrementAndGet()).put("clear",true));}
  catch(JSONException ignored){}
 }
 synchronized void sourceUnavailable(){clearMapEvidence();for(State s:states)clear(s);}
 synchronized boolean blocksDialogue(){return mapVisible(SystemClock.elapsedRealtime());}
 synchronized boolean ownsSource(String source){if(dialogue(source))return false;String k=key(source);long now=SystemClock.elapsedRealtime();return k.length()>=6&&states.stream().anyMatch(s->Arrays.asList("phone","notification").contains(s.card.optString("kind"))&&now-s.seen<=1800&&s.rows.stream().anyMatch(r->!r.heading&&key(r.source).equals(k)));}
 synchronized String dialogueText(Text result,int w,int h,float[] source){return selectDialogue(result,w,h,source,false).text;}
 synchronized DialogueRegion.Selection selectDialogue(Text result,int w,int h,float[] source,boolean strict){long now=SystemClock.elapsedRealtime();DialogueRegion.Selection selection=DialogueRegion.select(result,w,h,source,strict,(text,box)->{if(dialogue(CaptionPolicy.canonical(text)))return false;if(owned(box,source,now))return true;return states.stream().anyMatch(s->"instructions".equals(s.card.optString("kind"))&&now-s.seen<900&&s.rows.stream().anyMatch(row->key(row.source).equals(key(text))));});return mapVisible(now)&&!selection.labelled?new DialogueRegion.Selection("","map_scene",0,0,null,false):selection;}


 @Override public synchronized void close(){closed=true;for(State s:states)clear(s);states.clear();main.removeCallbacksAndMessages(null);if(reader!=null)reader.close();analysisWorker.shutdown();}
}
