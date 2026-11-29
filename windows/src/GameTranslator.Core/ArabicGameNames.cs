// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
using System.Text;
using System.Globalization;
namespace GameTranslator.Core;
/// <summary>Character names are terminology, not broken dialogue. Some providers deliberately
/// preserve speaker labels in Latin script. Only names actually present in the source are localized.</summary>
public static class ArabicGameNames
{
    private static readonly IReadOnlyDictionary<string,string> Names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        ["In Spanish"]="بالإسبانية",["Staff Member"]="الموظف",["Cops"]="رجال الشرطة",["Pilot"]="الطيار",["Vagrants"]="المتشردون",["Vagrant"]="المتشرد",["Worker"]="العامل",["Security Guard"]="حارس الأمن",["Security Guards"]="حراس الأمن",
        ["Local"]="أحد السكان",["Locals"]="السكان",["Driver"]="السائق",["Stranger"]="الغريب",["Cop"]="الشرطي",["Tourist"]="السائح",["Tourists"]="السياح",["Officer"]="الشرطي",["Man"]="الرجل",["Woman"]="المرأة",
        ["Jason"]="جيسون",["Lucia"]="لوسيا",["Mia"]="ميا",["Terro"]="تيرو",["Noah"]="نوح",["Dodos Rising"]="دودوز رايزينغ",["Donnie"]="دوني",["Leonida"]="ليونيدا",
        ["Vicki"]="فيكي",["Kyle"]="كايل",["Raul"]="راؤول",["Dre'Quan"]="دري كوان",["Karim"]="كريم",["Boobie"]="بوبي",
        ["Wade"]="وايد",["Billy"]="بيلي",["Kenton"]="كينتون",["Andy"]="آندي",["Shirley"]="شيرلي",["Brian"]="براين",
        ["John"]="جون",["Arthur"]="آرثر",["Marston"]="مارستون",["Atreus"]="أتريوس",["Kratos"]="كريتوس",["Mimir"]="ميمير",
        ["Andrea"]="أندريا",["Felipe"]="فيليبي",["Nicole"]="نيكول",["Sinfrontera"]="سينفرونتيرا",
        ["DWNPLY"]="داونبلاي",["San4San"]="سان فور سان",["Only Raw Records"]="أونلي راو ريكوردز",["WhatUp"]="وات أب",["Dre'Quån"]="دري كوان",["Jack of Hearts"]="جاك أوف هارتس",["Bayside Apartments"]="شقق بايسايد",["Cellerica"]="سيليريكا"
    };
    // Label-only OCR variants recorded in 0.5.15. Never apply these to dialogue bodies.
    private static readonly IReadOnlyDictionary<string,string> LabelAliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        ["Liason"]="Jason",["Oason"]="Jason",["Nason"]="Jason",["ason"]="Jason",["•son"]="Jason",
        ["ucia"]="Lucia",["iucia"]="Lucia",["Aucia"]="Lucia",["OLucia"]="Lucia",["VI-ucia"]="Lucia",["-Lucia"]="Lucia",["ILocal"]="Local",["[Local"]="Local",
        ["جايسون"]="Jason",["Sintrontera"]="Sinfrontera",["S intron tera"]="Sinfrontera"
    };
    public static string CanonicalSpeaker(string name){var value=name.Trim();if(Names.ContainsKey(value))return Names.Keys.First(k=>k.Equals(value,StringComparison.OrdinalIgnoreCase));if(LabelAliases.TryGetValue(value,out var alias))return alias;foreach(var entry in Names)if(entry.Value==value)return entry.Key;var plain=string.Concat(value.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)).Normalize(NormalizationForm.FormC);if(Names.ContainsKey(plain))return plain;
        // Strip only short OCR fragments before an exact known speaker label.
        // Unknown names and normal prefixes remain intact.
        foreach(var known in Names.Keys.OrderByDescending(k=>k.Length)){
            if(!plain.EndsWith(" "+known,StringComparison.OrdinalIgnoreCase))continue;
            var prefix=plain[..^(known.Length+1)].Trim();
            if(prefix.Length<=6&&Regex.Matches(prefix,@"[A-Za-z]+").All(m=>Regex.IsMatch(m.Value,@"^(?:[psefvicglou]|ji)$",RegexOptions.IgnoreCase)))return known;
        }
        return value;}
    public static string? Speaker(string name)=>Names.GetValueOrDefault(CanonicalSpeaker(name));
    public static string NormalizeSpeakerLabels(string source)=>Regex.Replace(source,@"(?m)^(?<label>[^:\r\n]{1,40})(?<colon>[:：])",m=>CanonicalSpeaker(m.Groups["label"].Value)+m.Groups["colon"].Value);
    public static string Dialogue(string source,string output)
    {
        output=Localize(source,output);
        var (label,_)=CaptionAppearance.SplitSpeaker(source);var name=label.TrimEnd(':','：').Trim();
        // Keep the Arabic sentence when OCR has only an unverified Latin author.
        // Do not invent a character or print the OCR fragment as an English name.
        if(!source.Contains('\n')&&name.Length>0&&Speaker(name) is null){
            var (translatedLabel,body)=CaptionAppearance.SplitSpeaker(output);
            if(translatedLabel.TrimEnd(':','：').Trim().Equals(name,StringComparison.OrdinalIgnoreCase)&&name.Any(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z')&&body.Any(c=>c is >= '\u0600' and <= '\u06ff'))return body;
        }
        return output;
    }
    public static string Localize(string source,string output)
    {
        source=NormalizeSpeakerLabels(source);
        foreach(var (name,arabic) in Names)
        {
            if(name is "Local" or "Locals" or "Driver" && !Regex.IsMatch(source,@"(?im)^\s*"+Regex.Escape(name)+@"\s*[:：]"))continue;
            var pattern=@"(?<![A-Za-z])"+Regex.Escape(name)+@"(?![A-Za-z])";
            if(Regex.IsMatch(source,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                output=Regex.Replace(output,pattern,arabic,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }
        // A confirmed source label is metadata. A provider must not rename its author.
        // Align multiple turns only when both sides expose the same number of labels.
        var authors=source.Split('\n').Select(row=>CaptionAppearance.SplitSpeaker(row).Name.TrimEnd(':','：').Trim()).Where(name=>name.Length>0&&Speaker(name) is not null).ToArray();
        if(authors.Length>0&&output.Any(c=>c is >= '\u0600' and <= '\u06ff')){
            var rows=output.Split('\n');var labelled=Enumerable.Range(0,rows.Length).Where(i=>CaptionAppearance.SplitSpeaker(rows[i]).Name.Length>0).ToArray();
            if(labelled.Length==authors.Length)for(int i=0;i<authors.Length;i++)rows[labelled[i]]=Speaker(authors[i])+": "+CaptionAppearance.SplitSpeaker(rows[labelled[i]]).Body;
            else if(authors.Length==1&&labelled.Length==0)rows[0]=Speaker(authors[0])+": "+rows[0];
            output=string.Join('\n',rows);
        }
        return string.Join('\n',output.Split('\n').Select(row=>{
            var (label,body)=CaptionAppearance.SplitSpeaker(row);if(label.Length==0)return row;
            var name=label.TrimEnd(':','：').Trim();if(!Names.Values.Contains(name))return row;
            var (again,rest)=CaptionAppearance.SplitSpeaker(body);
            return again.TrimEnd(':','：').Trim()==name?label+" "+rest:row;
        }));
    }
}
