// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.graphics.RectF;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.function.Function;
import java.util.regex.Pattern;

/** The supported layouts require matching UI anchors in their screen positions. */
final class MenuEvidence {
    private static final Pattern PAUSE_ITEM = Pattern.compile(
            "(?:map|game|store|help|photo studio|settings)", Pattern.CASE_INSENSITIVE);
    private static final Pattern MAP_TAB = Pattern.compile(
            "(?:map|brief|progress|jason (?:[&+]|and) lucia)", Pattern.CASE_INSENSITIVE);
    private static final Pattern STORY_HEADER = Pattern.compile("(?:story|optional)", Pattern.CASE_INSENSITIVE);
    private static final Set<String> CHEAT_TABS=Set.of("player","combat","spawn vehicle","environment","screen filters");
    private static final Set<String> PROGRESS_CARDS=Set.of("statistics","vehicles","weapons","animals","cheats");
    private static final Pattern TAB_WORDS=Pattern.compile(
        "(?i)\\b(?:screen filters|spawn vehicle|environment|combat|player|jason (?:and|&) lucia|map|brief|progress)\\b");
    private static final Pattern LOCK = Pattern.compile("^[6aAgG]\\s+(?=[A-Z])");
    private static final Pattern TAB_BUTTON = Pattern.compile("(?i)\\s+(?:RB|LB|L1|R1)$");
    private static final Map<String,String> EXTRA=Map.ofEntries(
        Map.entry("progress cheats","التقدّم / رموز الغش"),Map.entry("cheats","رموز الغش"),
        Map.entry("player","اللاعب"),Map.entry("combat","القتال"),Map.entry("spawn vehicle","استدعاء مركبة"),
        Map.entry("environment","البيئة"),Map.entry("screen filters","مرشّحات الشاشة"),
        Map.entry("drunk","الثمالة"),Map.entry("raise heat level","رفع مستوى الملاحقة"),
        Map.entry("raise wanted level","رفع مستوى المطلوبية"),Map.entry("unlimited focus","تركيز غير محدود"),
        Map.entry("no fall damage","إلغاء ضرر السقوط"),Map.entry("parachute","مظلّة"),
        Map.entry("body armor","درع واقٍ"),Map.entry("repair vehicle","إصلاح المركبة"),
        Map.entry("unlimited nitrous","نيتروس غير محدود"),Map.entry("completed","مكتمل"),
        Map.entry("unavailable","غير متاح"),Map.entry("statistics","الإحصائيات"),
        Map.entry("vehicles","المركبات"),Map.entry("weapons","الأسلحة"),Map.entry("animals","الحيوانات"),
        Map.entry("golden hour","الساعة الذهبية"),Map.entry("powdered sugar","سكّر ناعم"),
        Map.entry("pinhole","الثقب الدقيق"),Map.entry("neon jungle","غابة النيون"),
        Map.entry("yesteryear","أيام زمان"),Map.entry("cataclysm","الكارثة"),
        Map.entry("videotape","شريط فيديو"),Map.entry("dark mirror","المرآة المعتمة"),
        Map.entry("migraine","الصداع النصفي"),Map.entry("dollhouse","بيت الدمى"),
        Map.entry("applies a golden filter with a widescreen aspect ratio","يُضفي لونًا ذهبيًا على الصورة بنسبة عرض عريضة."),
        Map.entry("to unlock spend 4 hours holding hands","للفتح: اقضِ أربع ساعات وأنت تمسك بيد شريكك."),
        Map.entry("raises your level of heat across the map","يرفع مستوى ملاحقتك في جميع أنحاء الخريطة."),
        Map.entry("raises your wanted level across the map","يرفع مستوى مطلوبيتك في جميع أنحاء الخريطة."),
        Map.entry("to unlock lose a 3 star wanted level 50 times","للفتح: تخلّص من مطاردة بثلاث نجوم 50 مرة."));

    static String readyCheat(String source){
        if(source.matches("(?i)instantly gives you \\$[\\d,.]+[.]?"))
            return "يمنحك فورًا "+source.substring(source.indexOf('$')).replaceFirst("\\.$","")+".";
        return EXTRA.get(key(source));
    }

    private static String key(String source){return CaptionPolicy.key(source);}
    private static final Set<String> GARAGE_OPTIONS=Set.of("repair","respray","register","sell");
    private static final Set<String> GARAGE_TABS=Set.of("services","stolen vehicles");
    private static final Map<String,String> GARAGE=Map.ofEntries(
        Map.entry("services","الخدمات"),Map.entry("stolen vehicles","المركبات المسروقة"),
        Map.entry("repair","إصلاح"),Map.entry("respray","إعادة الطلاء"),Map.entry("register","تسجيل"),
        Map.entry("sell","بيع"),Map.entry("repaired","تم الإصلاح"),
        Map.entry("repairs engine and collision damage","يصلح أضرار المحرك والتصادم"),
        Map.entry("repair engine and collision damage","إصلاح أضرار المحرك والتصادم"));
    static boolean garageOption(String source){return GARAGE_OPTIONS.contains(key(source));}
    static String readyGarage(String source){return GARAGE.get(key(source));}
    private static final Pattern GARAGE_TAB_WORDS=Pattern.compile("(?i)\\b(?:services|stolen vehicles)\\b");
    private static final Pattern GARAGE_GLYPHS=Pattern.compile("(?i)(?:L1|R1|LB|RB|[✓✔🔒])");
    static boolean menuGlyph(String token){return GARAGE_GLYPHS.matcher(token).matches();}
    private static List<PhoneAreas.Row> garageRows(List<PhoneAreas.Row> rows,Function<PhoneAreas.Row,RectF> position){
        boolean title=false,tab=false;
        List<PhoneAreas.Row> options=new ArrayList<>(),matched=new ArrayList<>();
        for(var row:rows){
            RectF box=position.apply(row);
            String name=key(row.source);
            float y=box.centerY();
            if(box.left>.24f||box.centerX()>=.31f)continue;
            if(y<.19f&&"leonida auto world".equals(name))title=true;
            if(y<.24f&&GARAGE_TABS.contains(name)){tab=true;matched.add(row);}
            if(y>=.15f&&y<.64f&&GARAGE_OPTIONS.contains(name))options.add(row);
            if(y>=.66f&&GARAGE.containsKey(name)&&!GARAGE_OPTIONS.contains(name)&&!GARAGE_TABS.contains(name))matched.add(row);
        }
        long distinct=options.stream().map(row->key(row.source)).distinct().count();
        if(distinct<(title&&tab?1:title||tab?2:4)||!aligned(options,position))return List.of();
        matched.addAll(options);
        return matched;
    }


    static List<PhoneAreas.Row> splitTabs(List<PhoneAreas.Row> rows,Function<PhoneAreas.Row,RectF> position){
        List<PhoneAreas.Row> separated=new ArrayList<>();
        for(var row:rows){
            row.source=canonical(row.source);
            if(position.apply(row).centerY()<=.15f){
                String label=TAB_BUTTON.matcher(row.source).replaceFirst("");
                if(!label.equals(row.source)&&CHEAT_TABS.contains(key(label))){
                    row.box.right=row.box.left+row.box.width()*label.length()/row.source.length();
                    row.source=label;
                }
            }
            var garageTabs=GARAGE_TAB_WORDS.matcher(row.source);
            if(position.apply(row).centerY()<.24f&&position.apply(row).centerX()<.31f&&garageTabs.find()){
                String rest=GARAGE_GLYPHS.matcher(garageTabs.replaceAll("")).replaceAll("").trim();
                if(rest.isEmpty()){
                    garageTabs.reset();
                    while(garageTabs.find()){
                        RectF box=new RectF(row.box);
                        box.left=row.box.left+row.box.width()*garageTabs.start()/row.source.length();
                        box.right=row.box.left+row.box.width()*garageTabs.end()/row.source.length();
                        separated.add(new PhoneAreas.Row(garageTabs.group(),box,row.background,row.foreground,false));
                    }
                    continue;
                }
            }
            var matches=TAB_WORDS.matcher(row.source);
            if(position.apply(row).centerY()>.15f||key(row.source).contains("cheats")||!matches.find()){
                separated.add(row);
                continue;
            }
            int matchesFound=0;
            List<PhoneAreas.Row> tabs=new ArrayList<>();
            do {
                RectF box=new RectF(row.box);
                box.left=row.box.left+row.box.width()*matches.start()/row.source.length();
                box.right=row.box.left+row.box.width()*matches.end()/row.source.length();
                tabs.add(new PhoneAreas.Row(matches.group(),box,row.background,row.foreground,false));
                matchesFound++;
            }while(matches.find());
            if(matchesFound>=2)separated.addAll(tabs);else separated.add(row);
        }
        return separated;
    }

    static boolean cheats(List<PhoneAreas.Row> rows,Function<PhoneAreas.Row,RectF> position){
        boolean heading=false;
        java.util.Set<String> tabs=new java.util.HashSet<>();
        for(var row:rows){
            if(position.apply(row).centerY()>.15f)continue;
            String key=key(row.source);
            heading|=key.equals("progress cheats")||key.equals("cheats");
            if(CHEAT_TABS.contains(key))tabs.add(key);
        }
        return heading&&!tabs.isEmpty()||tabs.size()>=3;
    }

    static List<PhoneAreas.Row> cheatRows(List<PhoneAreas.Row> rows,Function<PhoneAreas.Row,RectF> position){
        List<PhoneAreas.Row> labels=new ArrayList<>(),details=new ArrayList<>();
        for(var row:rows){
            RectF box=position.apply(row);
            if(!row.source.matches(".*[A-Za-z].*"))continue;
            float y=box.centerY();
            String label=key(row.source);
            if(y<=.15f){if(CHEAT_TABS.contains(label)||label.equals("progress cheats")||label.equals("cheats"))labels.add(row);continue;}
            if(box.left>.57f&&y>=.16f&&y<.25f&&!label.equals("completed")){
                row.detailTitle=true;labels.add(row);continue;
            }
            if(box.left>.57f&&y>=.25f&&y<.56f){
                if(row.source.split("\\s+").length>=3||!details.isEmpty())details.add(row);
                continue;
            }
            if(box.left<.44f&&box.centerX()<.55f&&y<.84f){
                var lock=LOCK.matcher(row.source);
                if(lock.find()){
                    row.box.left+=row.box.width()*lock.end()/row.source.length();
                    row.source=row.source.substring(lock.end());
                }
                labels.add(row);
            }
        }
        for(var row:MapCardPolicy.paragraphs(details)){row.description=true;labels.add(row);}
        return labels;
    }

    static void retainCheatLabels(List<PhoneAreas.Row> before,List<PhoneAreas.Row> after,Function<PhoneAreas.Row,RectF> position){
        List<PhoneAreas.Row> prior=before.stream().filter(row->cheatListLabel(row,position)).collect(java.util.stream.Collectors.toList());
        List<PhoneAreas.Row> current=after.stream().filter(row->cheatListLabel(row,position)).collect(java.util.stream.Collectors.toList());
        long anchors=prior.stream().filter(row->current.stream().anyMatch(next->sameCheatLabel(row,next))).count();
        if(anchors<2)return;
        for(var old:prior)if(current.stream().noneMatch(row->Math.abs(row.box.centerY()-old.box.centerY())<.023f))
            after.add(old);
    }

    private static boolean cheatListLabel(PhoneAreas.Row row,Function<PhoneAreas.Row,RectF> position){
        RectF box=position.apply(row);
        return box.centerX()<.55f&&box.centerY()>.15f&&box.centerY()<.84f;
    }

    private static boolean sameCheatLabel(PhoneAreas.Row one,PhoneAreas.Row two){
        return key(one.source).equals(key(two.source))&&Math.abs(one.box.centerY()-two.box.centerY())<.023f;
    }

    static boolean robberiesSidebar(List<PhoneAreas.Row> input,Function<PhoneAreas.Row,RectF> position){
        return input.stream().anyMatch(row->{
            RectF box=position.apply(row);
            return box.centerX()<.28f&&box.centerY()<.18f&&key(row.source).equals("robberies");
        });
    }

    static List<PhoneAreas.Row> select(List<PhoneAreas.Row> input, Function<PhoneAreas.Row, RectF> screenBox) {
        List<PhoneAreas.Row> garage=garageRows(input,screenBox);
        if(!garage.isEmpty())return garage;
        List<PhoneAreas.Row> sidebar = new ArrayList<>();
        List<PhoneAreas.Row> tabs = new ArrayList<>();
        List<PhoneAreas.Row> story = new ArrayList<>();
        boolean mapSidebar=false;
        for (PhoneAreas.Row row : input) {
            RectF box = screenBox.apply(row);
            String text = canonical(row.source);
            if (!text.equals(row.source.trim())) row.source = text;
            if (box.centerX() < .30f && box.centerY() >= .18f && box.centerY() < .77f
                    && PAUSE_ITEM.matcher(text).matches()) sidebar.add(row);
            if (box.centerY() < .13f && MAP_TAB.matcher(text).matches()) tabs.add(row);
            if(box.centerX()<.28f&&box.centerY()<.18f
                    &&Set.of("robberies","activities").contains(key(text))){
                mapSidebar=true;
            }
            if (box.left < .30f && box.right < .37f && box.centerY() >= .035f && box.centerY() < .72f
                    && row.source.split("\\s+").length <= 8) story.add(row);
        }
        long uniqueSidebar = sidebar.stream().map(row -> row.source.trim().toLowerCase(java.util.Locale.ROOT))
                .distinct().count();
        if (uniqueSidebar >= 3 && aligned(sidebar, screenBox)) return sidebar;
        long uniqueTabs = tabs.stream().map(row -> row.source.trim().toLowerCase(java.util.Locale.ROOT))
                .distinct().count();
        if(robberiesSidebar(input,screenBox))return tabs;
        if(mapSidebar&&story.size()>=2){tabs.addAll(story);return tabs;}
        List<PhoneAreas.Row> cards=new ArrayList<>();
        for(var row:input)if(screenBox.apply(row).centerY()>.62f&&PROGRESS_CARDS.contains(key(row.source)))cards.add(row);
        if(cards.size()>=3||cards.size()>=2&&tabs.stream().anyMatch(row->key(row.source).equals("progress"))){
            tabs.addAll(cards);
            return tabs;
        }
        long storyHeaders = story.stream().map(row -> row.source.trim().toLowerCase(java.util.Locale.ROOT))
                .filter(text -> STORY_HEADER.matcher(text).matches()).distinct().count();
        if (storyHeaders >= 2 && story.size() >= 4) {
            tabs.addAll(story);
            return tabs;
        }
        if (uniqueTabs < 2) return List.of();
        if (storyHeaders > 0) {
            tabs.addAll(story);
        }
        return tabs;
    }

    static String canonical(String text) {
        String value=text.trim();
        return switch(value.toLowerCase(java.util.Locale.ROOT)) {
            case "photo studi", "photo studic" -> "Photo Studio";
            case "20 view", "2dview" -> "2D View";
            case "selec", "selei" -> "Select";
            case "bick" -> "Back";
            case "setting", "setting s" -> "Settings";
            case "progres" -> "Progress";
            case "stats" -> "Statistics";
            case "mapbrief" -> "Map Brief";
            case "jason&lucia", "jason and lucia" -> "Jason & Lucia";
            case "addmarker" -> "Add Marker";
            case "closedmenu", "closemenu" -> "Close Menu";
            case "setdestination" -> "Set Destination";
            case "set destinatio" -> "Set Destination";
            default -> value;
        };
    }

    private static boolean aligned(List<PhoneAreas.Row> rows, Function<PhoneAreas.Row, RectF> screenBox) {
        double min = rows.stream().mapToDouble(row -> screenBox.apply(row).left).min().orElse(0);
        double max = rows.stream().mapToDouble(row -> screenBox.apply(row).left).max().orElse(1);
        return max - min <= .065;
    }
}
