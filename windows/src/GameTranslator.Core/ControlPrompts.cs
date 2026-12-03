// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;
/// <summary>Translate only recognized instructions. Never turn a timer, HUD number or scene text into a prompt.</summary>
public static class ControlPrompts
{
 private static readonly IReadOnlyDictionary<string,string> Labels=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){["RECENTER"]="إعادة التوسيط",["2D VIEW"]="عرض ثنائي الأبعاد",["3D VIEW"]="عرض ثلاثي الأبعاد",["ADD MARKER"]="إضافة علامة",["REMOVE MARKER"]="إزالة العلامة",["SET DESTINATION"]="تعيين الوجهة",["CLOSE MENU"]="إغلاق القائمة",["PUSH/PULL"]="دفع / سحب",["BEND"]="ثني",["RESET"]="إعادة الضبط",["EXIT"]="خروج",["BACK"]="رجوع",["SELECT"]="اختيار",["ZOOM"]="تكبير / تصغير"};
 public static string? Ready(string text){var value=text.Trim();foreach(var pair in Labels.OrderByDescending(p=>p.Key.Length)){if(value.Equals(pair.Key,StringComparison.OrdinalIgnoreCase))return pair.Value;if(value.StartsWith(pair.Key+" ",StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(value[(pair.Key.Length+1)..],@"^[\s()\[\]○◯△□✕×↑↓←→+\-/]*(?:(?:A|B|X|Y|O|L|R|LS|RS|L3|R3|LT|RT|LB|RB)[\s()\[\]○◯△□✕×↑↓←→+\-/]*)?$",RegexOptions.IgnoreCase))return pair.Value;}return null;}
 public static Reading Select(Reading reading)=>new(reading.Lines.Where(l=>Ready(l.Text) is not null));
 public static PanelLayout Build(Frame frame,Reading reading)=>new(frame.Width,frame.Height,"controls",null,reading.Lines.Where(l=>l.Box is not null&&Ready(l.Text) is not null).Take(20).Select(l=>new PanelCell(l.Text,"",new(.03,l.Box!.Value.Top,.97,l.Box.Value.Bottom),"#161C28","#FFFFFF",l.LineHeight??l.Box.Value.Bottom-l.Box.Value.Top,Heading:true)).ToArray());
}
