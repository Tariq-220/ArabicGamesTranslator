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
        ["PROGRESS"]="التقدّم", ["CHEATS"]="رموز الغش", ["PLAYER"]="اللاعب",
        ["COMBAT"]="القتال", ["SPAWN VEHICLE"]="استدعاء مركبة", ["ENVIRONMENT"]="البيئة",
        ["SCREEN FILTERS"]="مرشّحات الشاشة", ["STORY"]="القصة", ["OPTIONAL"]="اختياري",
        ["ACTIVITIES"]="الأنشطة", ["STATISTICS"]="الإحصائيات", ["VEHICLES"]="المركبات",
        ["WEAPONS"]="الأسلحة", ["ANIMALS"]="الحيوانات", ["GOLDEN HOUR"]="الساعة الذهبية",
        ["POWDERED SUGAR"]="سكّر ناعم", ["PINHOLE"]="الثقب الدقيق", ["DARK MIRROR"]="المرآة المعتمة",
        ["NEON JUNGLE"]="غابة النيون", ["VIDEOTAPE"]="شريط فيديو", ["MIGRAINE"]="الصداع النصفي",
        ["YESTERYEAR"]="أيام زمان", ["CATACLYSM"]="الكارثة", ["DOLLHOUSE"]="بيت الدمى",
        ["JASON & LUCIA"]="جيسون ولوسيا"
    };

    public static string? Ready(string text)=>Arabic.GetValueOrDefault(Label(text));

    public static bool SettingsPage(Reading reading)=>reading.Lines.Any(l=>l.Box is {} b&&b.Top<.16&&System.Text.RegularExpressions.Regex.IsMatch(Label(l.Text),@"\b(?:SETTINGS|HELP|AUDIO|DISPLAY|GRAPHICS|CONTROLS|ACCESSIBILITY)\b"));
    public static Reading Select(Frame frame,Reading reading,bool includeDescription=true)
    {
        var labels=reading.Lines.Select(l=>Label(l.Text)).ToArray();
        bool Term(string text,string term)=>System.Text.RegularExpressions.Regex.IsMatch(text,@"(?<![A-Z])"+term+@"(?![A-Z])");
        bool topHeader=reading.Lines.Any(l=>l.Box is {} b&&b.Top<.15&&Headers.Any(h=>Term(Label(l.Text),h)));
        bool robberies=reading.Lines.Any(l=>l.Box is {} b&&b.Left<.28&&b.Top<.18&&Label(l.Text)=="ROBBERIES");
        if(robberies)return new(reading.Lines.Where(l=>l.Box is {} b&&b.Bottom<.13&&
            (Label(l.Text) is "MAP" or "BRIEF" or "PROGRESS" or "JASON & LUCIA")));
        bool cheats=reading.Lines.Any(l=>l.Box is {} b&&b.Top<.15&&Term(Label(l.Text),"CHEATS"));
        if(cheats)return new(reading.Lines.Where(l=>l.Box is {} b&&b.Top<.82&&ControlPrompts.Ready(l.Text) is null)
            .Select(l=>l.Box is {} b&&b.Left<.5&&b.Top>=.15
                ? l with{Text=Regex.Replace(l.Text,@"^[6aAgG]\s+(?=[A-Z])","")} : l));
        if(!topHeader&&!labels.Any(Headers.Contains))return Reading.Empty;
        bool map=labels.Any(x=>Term(x,"MAP"))&&(labels.Any(x=>x.Contains("RECENTER")||x.Contains("ADD MARKER")||x.Contains("WAYPOINT"))||labels.Any(x=>Term(x,"BRIEF")||Term(x,"PROGRESS")));
        if(!map)return reading;
        return new(reading.Lines.Where(l=>l.Box is {} b&&(b.Bottom<.13 || b.Top>.88 || includeDescription&&b.Left<.5&&b.Bottom<.57&&SpatialText.HasDarkBackground(frame,b))));
    }
}
