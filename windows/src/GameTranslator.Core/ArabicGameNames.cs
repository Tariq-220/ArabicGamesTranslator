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
        ["Passenger"]="الراكب",["Automated Voice"]="الصوت الآلي",["Flamingo Man"]="رجل الفلامنغو",["Eddie"]="إدي",["Valentina"]="فالنتينا",["Santino"]="سانتينو",["Tomas"]="توماس",
        ["Jason"]="جيسون",["Lucia"]="لوسيا",["Mia"]="ميا",["Yago"]="ياغو",["Marta"]="مارتا",["Marta \"Bebé\""]="مارتا «بيبي»",["Tyrone"]="تايرون",["Dook"]="دوك",["Rex Byers"]="ريكس بايرز",["Winners Do"]="وينرز دو",["Terro"]="تيرو",["Noah"]="نوح",["Dodos Rising"]="دودوز رايزينغ",["Donnie"]="دوني",["Leonida"]="ليونيدا",
        ["Vicki"]="فيكي",["Kyle"]="كايل",["Raul"]="راؤول",["Dre'Quan"]="دري كوان",["Karim"]="كريم",["Boobie"]="بوبي",
        ["Wade"]="وايد",["Billy"]="بيلي",["Kenton"]="كينتون",["Andy"]="آندي",["Shirley"]="شيرلي",["Brian"]="براين",
        ["John"]="جون",["Arthur"]="آرثر",["Marston"]="مارستون",["Atreus"]="أتريوس",["Kratos"]="كريتوس",["Mimir"]="ميمير",
        ["Andrea"]="أندريا",["Felipe"]="فيليبي",["Nicole"]="نيكول",["Sinfrontera"]="سينفرونتيرا",
        ["Randy"]="راندي",["Manuel"]="مانويل",["Nate"]="نيت",["Owner's Girlfriend"]="صديقة المالك",["Guardia Brother"]="شقيق غوارديا",
        ["DWNPLY"]="داونبلاي",["San4San"]="سان فور سان",["Only Raw Records"]="أونلي راو ريكوردز",["WhatUp"]="وات أب",["Dre'Quån"]="دري كوان",["Jack of Hearts"]="جاك أوف هارتس",["Bayside Apartments"]="شقق بايسايد",["Cellerica"]="سيليريكا",["Ammu-Nation"]="أمو نيشن"
    };
    // Label-only OCR variants recorded in 0.5.15. Never apply these to dialogue bodies.
    private static readonly IReadOnlyDictionary<string,string> LabelAliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        ["Liason"]="Jason",["Oason"]="Jason",["Nason"]="Jason",["ason"]="Jason",["•son"]="Jason",
        ["ucia"]="Lucia",["iucia"]="Lucia",["Aucia"]="Lucia",["OLucia"]="Lucia",["VI-ucia"]="Lucia",["-Lucia"]="Lucia",["ILocal"]="Local",["[Local"]="Local",
        ["جايسون"]="Jason",["Sintrontera"]="Sinfrontera",["S intron tera"]="Sinfrontera",
        ["iGuardia Brother"]="Guardia Brother",["aff Member"]="Staff Member",["r Manuel"]="Manuel",["r Nate"]="Nate",["ft.. Nate"]="Nate",["r I Lucia"]="Lucia",["•zz Raul"]="Raul",["lßocal"]="Local"
    };
    // Screen terminology is not a list of people: it must not qualify a map
    // heading or vehicle model as a phone contact.
    private static readonly IReadOnlyDictionary<string,string> ScreenTerms=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        ["Family Savings"]="مدخرات العائلة",["BUCKME"]="باك مي",["KG"]="كي جي",["PG"]="بي جي",["Leaf Links"]="ليف لينكس",["Mamba GT"]="مامبا جي تي",["Auto World"]="أوتو وورلد",["Pay 'N' Sprays"]="باي إن سبرايز",["G T"]="جي تي",["DWNPLYs"]="داونبلاي",["BBL"]="بي بي إل",["Pfft"]="أفّ"
    };
    private static readonly Regex[] PreservedTerms=new[]{"NINEININE","GT King","Buckin' Set"}.Select(t=>new Regex(@"(?<![A-Za-z0-9])"+string.Join(@"\s+",t.Split(' ').Select(w=>Regex.Escape(w).Replace("'","['’]")))+@"(?![A-Za-z0-9])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)).ToArray();
    internal static string WithoutGroundedTerms(string source,string translated){foreach(var term in PreservedTerms)if(term.IsMatch(source))translated=term.Replace(translated,"");return translated;}
    private static readonly Dictionary<string,string> SpeakerKeys=Names.Select(p=>new KeyValuePair<string,string>(p.Key,p.Key)).Concat(Names.Select(p=>new KeyValuePair<string,string>(p.Value,p.Key))).Concat(LabelAliases).GroupBy(p=>p.Key,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First().Value,StringComparer.OrdinalIgnoreCase);
    private static readonly string[] OrderedNames=Names.Keys.OrderByDescending(k=>k.Length).ToArray();
    private static readonly HashSet<string> ArabicLabels=Names.Values.ToHashSet(StringComparer.Ordinal);
    // Do not churn Regex's small global cache for every term on every caption/cache lookup.
    private static readonly (string Arabic,Regex Pattern,Regex? Declaration)[] Terms=Names.Concat(ScreenTerms).OrderByDescending(p=>p.Key.Length).Select(p=>(p.Value,new Regex(@"(?<![A-Za-z])"+Regex.Escape(p.Key)+@"(?![A-Za-z])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant),p.Key is "Local" or "Locals" or "Driver"?new Regex(@"(?im)^\s*"+Regex.Escape(p.Key)+@"\s*[:：]"):p.Key=="Randy"?new Regex(@"(?<![A-Za-z])Randy(?![A-Za-z])"):p.Key is "KG" or "PG" or "BBL"?new Regex(@"(?<![A-Za-z0-9])"+Regex.Escape(p.Key)+@"(?![A-Za-z0-9])"):null)).ToArray();
    private static readonly Regex LabelPattern=new(@"(?m)^(?<label>[^:\r\n]{1,40})(?<colon>[:：])");
    public static string CanonicalSpeaker(string name){var value=name.Trim();if(SpeakerKeys.TryGetValue(value,out var key))return key;var plain=string.Concat(value.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)).Normalize(NormalizationForm.FormC);if(SpeakerKeys.TryGetValue(plain,out key))return key;
        // Strip only short OCR fragments before an exact known speaker label.
        // Unknown names and normal prefixes remain intact.
        foreach(var known in OrderedNames){
            if(!plain.EndsWith(" "+known,StringComparison.OrdinalIgnoreCase))continue;
            var prefix=plain[..^(known.Length+1)].Trim();
            if(prefix.Length<=6&&Regex.Matches(prefix,@"[A-Za-z]+").All(m=>Regex.IsMatch(m.Value,@"^(?:[psefvicglou]|ji|jj|li|di|ea)$",RegexOptions.IgnoreCase)))return known;
        }
        return value;}
    public static string? Speaker(string name)=>Names.GetValueOrDefault(CanonicalSpeaker(name));
    public static string NormalizeSpeakerLabels(string source)=>LabelPattern.Replace(source,m=>CanonicalSpeaker(m.Groups["label"].Value)+m.Groups["colon"].Value);
    public static string Dialogue(string source,string output)
    {
        output=Localize(source,output);
        var originalRows=ArabicOutputQuality.DialogueInput(NormalizeSpeakerLabels(source)).Split('\n').Where(r=>r.Trim().Length>0).Select(CaptionAppearance.SplitSpeaker).ToArray();
        var translatedRows=output.Split('\n').Where(r=>r.Trim().Length>0).ToArray();
        var wrappedTurn=originalRows.Length==1&&originalRows[0].Name.Length>0&&translatedRows.Skip(1).All(r=>CaptionAppearance.SplitSpeaker(r).Name.Length==0);
        // A damaged, partly transliterated unknown label is not an English
        // sentence. Keep each Arabic turn without inventing or printing an author.
        if(originalRows.Length==translatedRows.Length||wrappedTurn)output=string.Join('\n',translatedRows.Select((row,i)=>{
            if(wrappedTurn&&i>0)return row;
            var original=originalRows[i];var target=CaptionAppearance.SplitSpeaker(row);
            return original.Name.Length>0&&Speaker(original.Name.TrimEnd(':','：').Trim()) is null&&target.Name.Any(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z')&&target.Body.Any(c=>c is >= '\u0600' and <= '\u06ff')?target.Body:row;
        }));
        return output;
    }
    public static string Localize(string source,string output)
    {
        source=NormalizeSpeakerLabels(source);
        output=ArabicRegister.RepairSourceGreeting(source,output);
        foreach(var term in Terms)
        {
            if(term.Declaration is not null&&!term.Declaration.IsMatch(source))continue;
            if(term.Pattern.IsMatch(source))output=term.Pattern.Replace(output,term.Arabic);
        }
        // A confirmed source label is metadata. A provider must not rename its author.
        // Align multiple turns only when both sides expose the same number of labels.
        var authors=source.Split('\n').Select(row=>CaptionAppearance.SplitSpeaker(row).Name.TrimEnd(':','：').Trim()).Where(name=>name.Length>0&&Speaker(name) is not null).ToArray();
        if(authors.Length>0&&output.Any(c=>c is >= '\u0600' and <= '\u06ff')){
            var rows=output.Split('\n');var labelled=Enumerable.Range(0,rows.Length).Where(i=>CaptionAppearance.SplitSpeaker(rows[i]).Name.Length>0).ToArray();
            if(labelled.Length==authors.Length)for(int i=0;i<authors.Length;i++)rows[labelled[i]]=Speaker(authors[i])+": "+CaptionAppearance.SplitSpeaker(rows[labelled[i]]).Body;
            output=string.Join('\n',rows);
        }
        return string.Join('\n',output.Split('\n').Select(row=>{
            var (label,body)=CaptionAppearance.SplitSpeaker(row);if(label.Length==0)return row;
            var name=label.TrimEnd(':','：').Trim();if(!ArabicLabels.Contains(name))return row;
            var (again,rest)=CaptionAppearance.SplitSpeaker(body);
            return again.TrimEnd(':','：').Trim()==name?label+" "+rest:row;
        }));
    }
}
