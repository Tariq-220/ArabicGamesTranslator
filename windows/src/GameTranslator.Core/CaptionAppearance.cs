// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>Portable rendering settings. Same identifiers are understood by desktop and TV.</summary>
public sealed record CaptionAppearance(string Font="noto", string Backdrop="game", string Align="center",
    string Vertical="bottom", string Position="custom", bool MatchSize=true, bool SpeakerColors=true,
    string SpeakerColor="auto", bool Outline=true, int FadeMs=100, bool Accent=false, bool CoverMinimum=true, bool CoverEarly=false, bool StackUp=false, bool Ride=true, bool ReviewedOnly=false, bool CenterOnly=false, int AccentOpacity=100, int AccentStrength=100, string PhoneStyle="panel", int NotificationHoldMs=1200,bool BoldLabels=false)
{
    public CaptionAppearance Validate()=>this with {
        PhoneStyle=PhoneStyle=="floating"?"floating":"panel",Font=Fonts.Contains(Font)?Font:"noto", Backdrop=Backdrops.Contains(Backdrop)?Backdrop:"game",
        Align=Align is "left" or "right" or "center"?Align:"center",
        Vertical=Vertical is "top" or "center" or "bottom"?Vertical:"bottom",
        Position=Positions.Contains(Position)?Position:"custom", SpeakerColor=SpeakerColor=="auto"||IsColor(SpeakerColor)?SpeakerColor:"auto",
        AccentOpacity=Math.Clamp(AccentOpacity,0,100), AccentStrength=Math.Clamp(AccentStrength,0,100), FadeMs=Math.Clamp(FadeMs,0,300),NotificationHoldMs=Math.Clamp(NotificationHoldMs,0,5000) };
    public static readonly string[] Fonts=["noto","tajawal","cairo","changa","lalezar"];
    public static readonly string[] Backdrops=["none","game","rounded","rectangle","source"];
    public static readonly string[] Positions=["custom","above","cover","below"];
    public static bool IsColor(string? color)=>color is not null&&Regex.IsMatch(color,"^#[0-9a-fA-F]{6}$",RegexOptions.CultureInvariant);
    public static string SpeakerAccent(string text,CaptionAppearance? appearance)
    {
        var a=appearance??new();if(!a.SpeakerColors)return "#FFFFFF";
        if(IsColor(a.SpeakerColor))return a.SpeakerColor;
        var name=text.Split(':','：')[0].Trim();
        return name switch { "جيسون" or "جايسون" or "Jason"=>"#F2D87A", "لوسيا" or "لوسيا كامينوس" or "Lucia" or "السائح" or "Tourist"=>"#F39ABA", _=>"#70DDE7" };
    }
    public static (string Name,string Body) SplitSpeaker(string text)
    {
        var i=text.IndexOfAny([':','：']);return i>0&&i<45&&!text[..i].Contains('\n')?(text[..(i+1)],text[(i+1)..].TrimStart()):("",text);
    }
}

/// <summary>Portable region layout; no keys, account names or network addresses are exported.</summary>
public sealed record ReadingLayout(int Schema, ReadingArea[] Areas)
{
    public string Export()=>JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true});
    public static ReadingLayout Import(string json)
    {
        if(json.Length>64000)throw new ArgumentException("ملف التخطيط أكبر من الحد المسموح.");
        var layout=JsonSerializer.Deserialize<ReadingLayout>(json)??throw new ArgumentException("ملف التخطيط فارغ.");
        if(layout.Schema!=1||layout.Areas is null||layout.Areas.Length is <1 or >25||layout.Areas.Any(a=>a is null)||layout.Areas.Count(a=>a.Kind==ReadingAreaKind.Dialogue)!=1)
            throw new ArgumentException("ملف تخطيط غير متوافق؛ يجب وجود منطقة حوار واحدة وحتى 24 منطقة محفوظة.");
        if(layout.Areas.Count(a=>a.Kind!=ReadingAreaKind.Dialogue&&a.Enabled)>8)throw new ArgumentException("يمكن تفعيل 8 مناطق قراءة في الوقت نفسه لحماية سرعة الحوار.");
        if(ReadingArea.Unique(layout.Areas).Count!=layout.Areas.Length)throw new ArgumentException("التخطيط يحتوي بطاقات مكررة بنفس مناطق القراءة والظهور.");
        var ids=new HashSet<string>();return layout with{Areas=layout.Areas.Select(a=>{var v=a.Validate();if(!Enum.IsDefined(v.Kind)||!ids.Add(v.Id))throw new ArgumentException("منطقة غير صالحة أو مكررة.");return v;}).ToArray()};
    }
}

public static class CaptionSizing
{
 public static double? LineHeight(string source,TextBox? box){if(box is not {} b||b.Bottom<=b.Top)return null;int lines=Math.Max(1,source.Split('\n').Count(s=>!string.IsNullOrWhiteSpace(s)));return Math.Clamp((b.Bottom-b.Top)/lines,.006,.12);}
 // On existing TV receivers the cover box is also TextView's height limit, so
 // the measured English row cannot serve as the maximum for wrapped Arabic.
 public static TextBox FitOpaqueCover(TextBox source,string text,SubtitleStyle style,double? lineHeight)
 {
     if(style.Background!=100||style.Appearance is not {Position:"cover",CoverMinimum:true} a||
         source.Left<0||source.Top<0||source.Right>1||source.Bottom>1||
         !(source.Right>source.Left&&source.Bottom>source.Top)||string.IsNullOrWhiteSpace(text))return source;
     double px=FontPixels(style.FontSize,1920,1080,a.MatchSize,lineHeight);
     // Reserve wider, padded space for longer lines before requesting extra height.
     var lengths=text.Split('\n').Select(line=>line.Trim().Length).Where(n=>n>0).Take(16).ToArray();
     if(lengths.Length==0)return source;
     const double maxAutoWidth=.86;
     double width=Math.Max(source.Right-source.Left,Math.Min(maxAutoWidth,Math.Max(.12,(lengths.Max()*.66+1.3)*px/1920)));
     double left=Math.Clamp((source.Left+source.Right-width)/2,0,1-width);
     double usable=Math.Max(1,width*1920-px*1.2);
     int rows=lengths.Sum(n=>Math.Max(1,(int)Math.Ceiling(n*px*.66/usable)));
     double height=Math.Min(1,Math.Max(source.Bottom-source.Top,(rows*1.68+.55)*px/1080));
     double top=Math.Clamp((source.Top+source.Bottom-height)/2,0,1-height);
     return new(left,top,left+width,top+height);
 }

 public static double FontPixels(int configured,double width,double height,bool match,double? lineHeight)=>Math.Clamp(match&&lineHeight is >0?Math.Min(configured*width/1920,lineHeight.Value*height*1.1):configured*width/1920,Math.Min(24,configured*width/1920*.75),80);
}
