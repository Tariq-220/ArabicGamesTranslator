// SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices.WindowsRuntime;
using GameTranslator.Core;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace GameTranslator.App.Services;

/// <summary>
/// Windows'un cihaz üstü yazı tanıması. Oyun dilinin OCR paketi yoksa kullanıcının yüklü dillerinden
/// biri kullanılır (Latin alfabeli diller İngilizce altyazıyı da okuyabilir). Satırlar yukarıdan aşağı sıralanır.
/// </summary>
public sealed class WindowsOcrReader : ITextReader
{
    private readonly OcrEngine engine;
    private readonly object recognizeGate = new();
    private readonly SpellScoring spelling=new(WindowsSpellDictionary.Shared);
    public static string SelectedLanguage {get;private set;}="unavailable";

    private WindowsOcrReader(OcrEngine engine) => this.engine = engine;

    /// <summary>Hiçbir OCR dili yüklü değilse null.</summary>
    public static WindowsOcrReader? Create(string language)
    {
        var wanted=language.Split('-')[0];
        var selected=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(x=>x.LanguageTag.Equals(language,StringComparison.OrdinalIgnoreCase))
            ??OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(x=>x.LanguageTag.Split('-')[0].Equals(wanted,StringComparison.OrdinalIgnoreCase));
        var engine=selected is null?null:OcrEngine.TryCreateFromLanguage(selected);
        SelectedLanguage=engine?.RecognizerLanguage.LanguageTag??"unavailable";
        return engine is null?null:new WindowsOcrReader(engine);
    }

    public static bool HasLanguage(string language)=>OcrEngine.AvailableRecognizerLanguages.Any(x=>x.LanguageTag.Split('-')[0].Equals(language.Split('-')[0],StringComparison.OrdinalIgnoreCase));

    public string Read(Frame image) => Read(image, deep: true);

    public string Read(Frame image, bool deep) => string.Join(' ', ReadLines(image, deep).Lines.Select(line => line.Text));

    public Reading ReadLines(Frame image, bool deep) => deep ? ReadingFallback.FirstLines(image, Recognize) : Recognize(image);

    /// <summary>
    /// Kare hem olduğu gibi hem de yalnız beyaz yazısı bırakılarak okunur; daha sözcüğe benzeyen okuma seçilir.
    /// Parlak sahnelerde ikincisi, renkli altyazılarda birincisi kazanır.
    /// </summary>
    public Reading ReadSpatial(Frame image){if(image.Width<1||image.Height<1)return Reading.Empty;image=image.Fit((int)OcrEngine.MaxImageDimension);int factor=Math.Max(1,(int)Math.Ceiling(40d/Math.Min(image.Width,image.Height)));return factor>4?Reading.Empty:RecognizeOnce(factor>1?image.Scaled(factor):image);}

    internal Action<string>? MapDiagnostic {get;set;}

    public Reading ReadMap(Frame image)
    {
        var raw=MapFieldText.Split(ReadSpatial(image));var rows=raw.Lines.ToList();
        foreach(var label in raw.Lines.Where(l=>l.Box is not null&&MapFieldText.Labels.ContainsKey(l.Text.Trim())).Take(4)){
            var b=label.Box!.Value;bool goal=label.Text.Trim().Equals("GOAL",StringComparison.OrdinalIgnoreCase);
            bool SameRow(TextLine value)=>value!=label&&value.Box is {} vb&&Math.Abs((b.Top+b.Bottom-vb.Top-vb.Bottom)/2)<Math.Max(b.Bottom-b.Top,vb.Bottom-vb.Top)*.8;
            var existing=raw.Lines.Where(v=>SameRow(v)&&MapFieldText.NumericToken(v.Text)).ToArray();
            if(raw.Lines.Any(v=>SameRow(v)&&MapFieldText.Role(v.Text)=="field-value"&&(!goal||v.Text.Contains('/')&&MapFieldText.Value(v.Text))))continue;
            double h=b.Bottom-b.Top,left=existing.Length>0?Math.Max(0,existing.Min(v=>v.Box!.Value.Left)-.025):Math.Max(.3,b.Right+.02);
            var box=new GameTranslator.Core.TextBox(Math.Min(.9,left),Math.Max(0,b.Top-h*.65),.995,Math.Min(1,b.Bottom+h*.65));var crop=RegionCropper.Crop(image,new(box.Top,box.Bottom,box.Left,box.Right));
            Reading Recover(Frame input,int scale=2){var observed=ReadSpatial(input.Scaled(scale));MapDiagnostic?.Invoke($"Field {label.Text} scale {scale}: {observed.Text}");return MapFieldText.Split(new Reading(new[]{new TextLine(label.Text,new(0,0,.001,1))}.Concat(observed.Lines.Select(l=>l with{Text=MapFieldText.RepairValue(l.Text)}))));}
            var recovered=Recover(crop);
            if(!recovered.Lines.Any(l=>MapFieldText.Role(l.Text)=="field-value"&&(!goal||l.Text.Contains('/')))){
                var ink=Frame.Blank(crop.Width,crop.Height);for(int n=0;n<ink.Pixels.Length;n+=4){int r=crop.Pixels[n+2],g=crop.Pixels[n+1],blue=crop.Pixels[n];byte c=(byte)(Math.Min(r,Math.Min(g,blue))>175||Math.Max(r,Math.Max(g,blue))>150&&Math.Max(r,Math.Max(g,blue))-Math.Min(r,Math.Min(g,blue))>65?255:0);ink.Pixels[n]=ink.Pixels[n+1]=ink.Pixels[n+2]=c;ink.Pixels[n+3]=255;}recovered=Recover(ink);
            }
            if(goal){
                int Score(Reading value)=>value.Lines.Where(l=>MapFieldText.Value(l.Text)&&l.Text.Contains('/')).Select(l=>l.Text.Count(char.IsDigit)).DefaultIfEmpty(0).Max();
                var alternate=Recover(crop,3);if(Score(alternate)>Score(recovered))recovered=alternate;
                var contrast=Recover(TextImage.WhiteTextOnly(crop,2),3);if(Score(contrast)>Score(recovered))recovered=contrast;
            }
            var values=recovered.Lines.Where(l=>MapFieldText.Role(l.Text)=="field-value"&&l.Box is not null&&(!goal||l.Text.Contains('/'))).ToArray();
            if(values.Length>0){rows.RemoveAll(v=>SameRow(v)&&MapFieldText.NumericToken(v.Text));foreach(var value in values)rows.Add(value with{Box=value.Box!.Value.PlacedIn(box),LineHeight=(value.LineHeight??value.Box.Value.Bottom-value.Box.Value.Top)*(box.Bottom-box.Top),Words=value.Words?.Select(w=>w with{Box=w.Box.PlacedIn(box)}).ToArray()});}
        }
        return MapFieldText.Split(new Reading(rows.OrderBy(l=>l.Box?.Top??0)));
    }

    private Reading Recognize(Frame image)
    {
        var raw = RecognizeOnce(image);
        if (image.Width < 40 || image.Height < 40) return raw;
        var whiteText = RecognizeOnce(TextImage.WhiteTextOnly(image));
        // Prefer actual English/slang over a longer but corrupt high-contrast OCR reading.
        // Dictionary availability only affects ranking, never whether dialogue is allowed.
        var english=engine.RecognizerLanguage.LanguageTag.StartsWith("en",StringComparison.OrdinalIgnoreCase);
        var score=english && WindowsSpellDictionary.Shared.IsWorking ? (Func<string,int>)(t=>spelling.Score(t)) : OcrNoise.Score;
        var best=score(whiteText.Text)>score(raw.Text)?SpeakerMerge.WithSpeakerFrom(whiteText,raw):SpeakerMerge.WithSpeakerFrom(raw,whiteText);
        if(SpeakerMerge.HasBody(raw)!=SpeakerMerge.HasBody(whiteText))best=SpeakerMerge.HasBody(raw)?raw:whiteText;
        best=SpeakerMerge.AttachStandaloneLabels(best);
        // A damaged reading gets one alternate shadow radius. No six-pass OCR on every frame.
        if(english && WindowsSpellDictionary.Shared.IsWorking && spelling.IsMisread(best.Text) && score(best.Text)<8)
        {
            var alternate=RecognizeOnce(TextImage.WhiteTextOnly(image,3));
            if(SpeakerMerge.HasBody(alternate)&&score(alternate.Text)>score(best.Text))best=SpeakerMerge.AttachStandaloneLabels(alternate);
        }
        if(english&&WindowsSpellDictionary.Shared.IsWorking)best=new Reading(best.Lines.Select(line=>line with{Text=OcrGlyphRepair.Repair(line.Text,WindowsSpellDictionary.Shared)}));
        return best;
    }

    private Reading RecognizeOnce(Frame image)
    {
        // OCR motoru çok küçük ya da çok büyük görüntüyü reddeder.
        if (image.Width < 40 || image.Height < 40 || image.Width > OcrEngine.MaxImageDimension || image.Height > OcrEngine.MaxImageDimension)
            return Reading.Empty;
        using var bitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Ignore);
        bitmap.CopyFromBuffer(image.Pixels.AsBuffer());
        Windows.Media.Ocr.OcrResult result;
        lock (recognizeGate) result = engine.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult();
        double width = image.Width, height = image.Height;
        var lines = result.Lines
            .SelectMany(line => Split(line, width, height))
            .OrderBy(line => line.Box?.Top ?? 0);
        return new Reading(lines);
    }

    /// <summary>
    /// Satırın kutusu sözcük kutularının birleşimidir; görüntünün kenarlarına oranla verilir. Windows aynı hizadaki
    /// uzak yazıları (soldaki menü, sağdaki gösterge) bazen tek satır sayar; aradaki boşluk bir sözcük boşluğu olamayacak
    /// kadar genişse satır orada ayrı satırlara bölünür (<see cref="Reading.IsSeparateText"/>).
    /// </summary>
    private static IEnumerable<TextLine> Split(OcrLine line, double width, double height)
    {
        var words = line.Words.ToList();
        if (words.Count == 0) yield break;
        var lineHeight = words.Max(word => word.BoundingRect.Height);
        var start = 0;
        for (var index = 1; index <= words.Count; index++)
        {
            var end = index == words.Count;
            if (!end && !Reading.IsSeparateText(words[index].BoundingRect.X - (words[index - 1].BoundingRect.X + words[index - 1].BoundingRect.Width), lineHeight, width))
                continue;
            var part = words.GetRange(start, index - start);
            TextBox? box = null;
            foreach (var word in part)
            {
                var r = word.BoundingRect;
                var wordBox = new TextBox(r.X / width, r.Y / height, (r.X + r.Width) / width, (r.Y + r.Height) / height);
                box = box?.Union(wordBox) ?? wordBox;
            }
            // Bölünmeyen satırın metni Windows'un verdiği gibi kalır (boşluksuz yazılan dillerde sözcükler birleşik).
            var text = start == 0 && end ? line.Text : string.Join(' ', part.Select(word => word.Text));
            // A tilted phone line has a tall union box. Individual word height tracks the actual font.
            var glyphHeight=part.Select(w=>w.BoundingRect.Height).Order().ElementAt(part.Count/2)/height;
            yield return new TextLine(text.Trim(), box,LineHeight:glyphHeight,Words:part.Select(w=>new TextWord(w.Text,new(w.BoundingRect.X/width,w.BoundingRect.Y/height,(w.BoundingRect.X+w.BoundingRect.Width)/width,(w.BoundingRect.Y+w.BoundingRect.Height)/height))).ToArray());
            start = index;
        }
    }
}
