// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>Pause UI and map cards are not street labels or dialogue. Geometry stays in source coordinates.</summary>
public static class MenuReading
{
    private static string Label(string text)=>string.Join(' ',text.ToUpperInvariant().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)).Trim(' ',':');
    private static readonly HashSet<string> Headers=new(["HELP","SETTINGS","OPTIONS","MAP","AUDIO","DISPLAY","GRAPHICS","CONTROLS","ACCESSIBILITY","BRIEF","PROGRESS","GAME","ONLINE","PAUSE"]);
    private static readonly Dictionary<string,string> Arabic = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MAP"]="الخريطة", ["GAME"]="اللعبة", ["STORE"]="المتجر", ["HELP"]="المساعدة",
        ["PHOTO STUDIO"]="استوديو التصوير", ["SETTINGS"]="الإعدادات", ["BRIEF"]="الموجز",
        ["PROGRESS"]="التقدّم", ["STORY RECAP"]="ملخّص القصة", ["CHALLENGES"]="التحدّيات", ["STATS"]="الإحصائيات", ["CHEATS"]="رموز الغش", ["PLAYER"]="اللاعب",
        ["COMBAT"]="القتال", ["SPAWN VEHICLE"]="استدعاء مركبة", ["ENVIRONMENT"]="البيئة",
        ["SCREEN FILTERS"]="مرشّحات الشاشة", ["STORY"]="القصة", ["OPTIONAL"]="اختياري",
        ["ACTIVITIES"]="الأنشطة", ["STATISTICS"]="الإحصائيات", ["VEHICLES"]="المركبات",
        ["WEAPONS"]="الأسلحة", ["ANIMALS"]="الحيوانات", ["GOLDEN HOUR"]="الساعة الذهبية",
        ["POWDERED SUGAR"]="سكّر ناعم", ["PINHOLE"]="الثقب الدقيق", ["DARK MIRROR"]="المرآة المعتمة",
        ["NEON JUNGLE"]="غابة النيون", ["VIDEOTAPE"]="شريط فيديو", ["MIGRAINE"]="الصداع النصفي",
        ["YESTERYEAR"]="أيام زمان", ["CATACLYSM"]="الكارثة", ["DOLLHOUSE"]="بيت الدمى",
        ["JASON & LUCIA"]="جيسون ولوسيا", ["ROBBERIES"]="عمليات السطو", ["TARGETS"]="الأهداف"
    };

    public static string? Ready(string text)=>Arabic.GetValueOrDefault(Label(text));

    private static readonly HashSet<string> CheatTabs=new(["PLAYER","COMBAT","SPAWN VEHICLE","ENVIRONMENT","SCREEN FILTERS"]);
    internal static bool IsCheats(Reading reading)
    {
        var upper=reading.Lines.Where(line=>line.Box is {} box&&box.Top<.15).Select(line=>Label(line.Text)).ToArray();
        return upper.Any(line=>Regex.IsMatch(line,@"(^|\W)CHEATS($|\W)"))||upper.Count(CheatTabs.Contains)>=3;
    }

    // The Robberies page has a left list and an independent map card to its right.
    // A bright focused row is still a list item, so colour is not a reliable gate.
    private const double SidebarRight = .36;
    private static bool LeftHeading(TextLine line)=>line.Box is {Left:<.18,Right:<.32};
    internal static bool IsRobberies(Reading reading)=>
        reading.Lines.Any(l=>LeftHeading(l)&&l.Box is {Top:<.18}&&Label(l.Text)=="ROBBERIES")||
        reading.Lines.Any(l=>LeftHeading(l)&&l.Box is {Top:<.18}&&Label(l.Text) is "OBBERIES" or "BBERIES")&&
        reading.Lines.Any(l=>LeftHeading(l)&&l.Box is {Top:>=.18 and <.78}&&Label(l.Text)=="TARGETS");

    private static Reading RobberyRows(Reading reading)
    {
        var result=new List<TextLine>();
        foreach(var row in reading.Lines)
        {
            if(row.Box is not {} b)continue;
            var label=Label(row.Text);
            if(b.Bottom<.13&&label is "MAP" or "BRIEF" or "PROGRESS" or "JASON & LUCIA"){result.Add(row);continue;}
            if(LeftHeading(row)&&b.Top<.18&&label is "ROBBERIES" or "OBBERIES" or "BBERIES"){
                result.Add(label=="ROBBERIES"?row:row with{Text="ROBBERIES"});continue;
            }
            if(b.Left>=.18||b.Top<.145||b.Bottom>.90||b.Bottom-b.Top>.07)continue;
            var item=row;
            if(row.Words is {Count:>0} words){
                var left=words.Where(w=>w.Box.Right<=SidebarRight).ToList();
                // Keep the measured letters, not arrow/icon shapes or words on the far pane.
                while(left.Count>0&&!left[0].Text.Any(char.IsLetterOrDigit))left.RemoveAt(0);
                while(left.Count>0&&!left[^1].Text.Any(char.IsLetterOrDigit))left.RemoveAt(left.Count-1);
                if(left.Count==0)continue;
                var text=string.Join(' ',left.Select(w=>w.Text)).TrimEnd(' ','>','›','»');
                item=row with{Text=text,Box=left.Select(w=>w.Box).Aggregate((a,c)=>a.Union(c)),Words=left};
            }else if(b.Right>SidebarRight)continue;
            else item=row with{Text=row.Text.Trim().TrimEnd(' ','>','›','»')};
            if(item.Text.Count(char.IsLetter)<3||item.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>9||
               item.Text.EndsWith('.')||PhoneReadingEvidence.IsDialogue(item.Text)||ControlPrompts.Ready(item.Text) is not null)continue;
            result.Add(item);
        }
        return new(result);
    }

    private static bool IsMenuChrome(TextLine line)
    {
        if(line.Box is not {} b)return false;
        var label=Label(line.Text);
        if(b.Top<.12&&label is "XBOX" or "ARABICGAMES")return true;
        return b.Top>.82&&(ControlPrompts.Ready(line.Text) is not null||
            Regex.IsMatch(label,@"\bSELECT\b.*\b(?:BACK|EXIT)\b",RegexOptions.CultureInvariant));
    }

    private static TextLine CleanHelpTab(TextLine line)
    {
        if(line.Box is not {Top:<.15}||Label(line.Text)!="O HELP")return line;
        if(line.Words is {Count:2} words&&Label(words[1].Text)=="HELP")return line with{
            Text=words[1].Text,Box=words[1].Box,Words=[words[1]]
        };
        return line with{Text="HELP"};
    }

    public static bool SettingsPage(Reading reading)=>reading.Lines.Any(l=>l.Box is {} b&&b.Top<.16&&System.Text.RegularExpressions.Regex.IsMatch(Label(l.Text),@"\b(?:SETTINGS|HELP|AUDIO|DISPLAY|GRAPHICS|CONTROLS|ACCESSIBILITY)\b"));
    public static Reading Select(Frame frame,Reading reading,bool includeDescription=true)
    {
        reading=new Reading(reading.Lines.Where(line=>!IsMenuChrome(line)).Select(CleanHelpTab).SelectMany(line=>{
            if(line.Box is not {Top:<.15}||line.Words is not {Count:>1} words||
               !words.Any(word=>Label(word.Text)=="MAP")||!words.Any(word=>Label(word.Text) is "BRIEF" or "PROGRESS"))return [line];
            var tabs=words.Where(word=>Label(word.Text) is "MAP" or "BRIEF" or "PROGRESS")
                .Select(word=>line with{Text=word.Text,Box=word.Box,Words=[word]}).ToList();
            var names=words.Where(word=>Label(word.Text) is "JASON" or "LUCIA").ToArray();
            if(names.Length==2)tabs.Add(line with{Text="JASON & LUCIA",Box=names[0].Box.Union(names[1].Box),Words=names});
            return tabs;
        }));
        var labels=reading.Lines.Select(l=>Label(l.Text)).ToArray();
        bool Term(string text,string term)=>System.Text.RegularExpressions.Regex.IsMatch(text,@"(?<![A-Z])"+term+@"(?![A-Z])");
        bool topHeader=reading.Lines.Any(l=>l.Box is {} b&&b.Top<.15&&Headers.Any(h=>Term(Label(l.Text),h)));
        if(IsRobberies(reading))return RobberyRows(reading);
        if(IsCheats(reading)){
            var rows=reading.Lines.Where(l=>l.Box is {} b&&b.Top<.82&&l.Text.Any(char.IsLetter)&&ControlPrompts.Ready(l.Text) is null).ToArray();
            return new(rows.Select(l=>{
                if(l.Box is not {} b||b.Left>=.5||b.Top<.15)return l;
                var prefix=Regex.Match(l.Text,@"^[6aAgG]\s+(?=[A-Z])");
                return prefix.Success?l with{Text=l.Text[prefix.Length..],Box=b with{Left=b.Left+(b.Right-b.Left)*prefix.Length/l.Text.Length}}:l;
            }));
        }
        if(!topHeader&&!labels.Any(Headers.Contains))return Reading.Empty;
        bool map=labels.Any(x=>Term(x,"MAP"))&&(labels.Any(x=>x.Contains("RECENTER")||x.Contains("ADD MARKER")||x.Contains("WAYPOINT"))||labels.Any(x=>Term(x,"BRIEF")||Term(x,"PROGRESS")));
        if(!map)return reading;
        return new(reading.Lines.Where(l=>l.Box is {} b&&(b.Bottom<.13 || b.Top>.88 || includeDescription&&b.Left<.5&&b.Bottom<.57&&SpatialText.HasDarkBackground(frame,b))));
    }
}
