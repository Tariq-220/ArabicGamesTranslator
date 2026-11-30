using System.Collections.Concurrent;
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class SceneAndDialogueTests_073
{
    [Theory]
    [InlineData("i Nate: Yeah, Nate. Nate.","i نيت: نعم، نيت. نيت.")]
    [InlineData("r I Lucia: Nate! Of course. Lucia.","r أنا لوسيا: نيت! بالطبع. لوسيا.")]
    [InlineData("r Nate: Hell yeah, let's do it.","r نيت: طبعًا، هيا نفعلها.")]
    [InlineData("ft.. Nate: Okay, that's pretty good!","... Nate: حسنًا، هذا جيد جدًا!")]
    [InlineData("f Nate: Hey. Luce the Juice, that's pretty rad.","f نيت: مرحبًا. لوس ذا جوس، هذا رائع جدًا.")]
    [InlineData("•zz Raul: Lucia, what's going on?","•zz راؤول: لوسيا، ماذا يحدث؟")]
    [InlineData("Andrea: The office is next to the North Gate of VCIA.","أندريا: المكتب يقع بجوار البوابة الشمالية لـ VCIA.")]
    [InlineData("Dre'Quan: KD. Remember the promoter?","دري كوان: KD. أتذكر المنظم؟")]
    [InlineData("Dre'Quan: Pulled up with DWNPLYs niggas.","دري كوان: وصلت مع رفاق DWNPLYs.")]
    public void Latest21LogArabicWithActorFragmentsAndGroundedCodesIsNotDiscarded(string source,string target)
        =>Assert.True(ArabicOutputQuality.Accepts(source,target));

    [Theory]
    [InlineData("Nate: C'mon! Pump it, pump iE","Nate: C'mon! Pump it, pump it")]
    [InlineData("Nate: You gotta respect iV","Nate: You gotta respect it")]
    [InlineData("Lucia: I know, sorry. I'm all over the place. KS.","Lucia: I know, sorry. I'm all over the place.")]
    [InlineData("Lucia: Great for Raul! DS—","Lucia: Great for Raul!")]
    [InlineData("Local: Suck my fucking dick!l","Local: Suck my fucking dick!")]
    [InlineData("fkaul; Nah. no. Hmm.","Raul: Nah. no. Hmm.")]
    [InlineData("Nate: You should respect IV.","Nate: You should respect IV.")]
    [InlineData("Please open file.l","Please open file.l")]
    public void LatestLogTrailingArtifactsAreRepairedWithoutRemovingNumbersOrRealCodes(string source,string expected)
        =>Assert.Equal(expected,DialogueOcrArtifacts.Clean(source));

    [Fact]public void NewCodesMustRemainSourceGroundedAndNeverPermitEnglishSentences()
    {Assert.False(ArabicOutputQuality.Accepts("Move now.","تحرك إلى VCIA."));Assert.False(ArabicOutputQuality.Accepts("Move now.","تحرك مع KD."));Assert.False(ArabicOutputQuality.Accepts("KD, move now.","KD, move now."));}

    [Theory]
    [InlineData("Quinn Friend: We should not bring 3 cars?","صديق Quinn: ألا ينبغي أن نحضر 3 سيارات؟")]
    [InlineData("Quinn Friend: We should not bring\n3 cars?","صديق Quinn: ألا ينبغي أن نحضر 3 سيارات؟")]
    [InlineData("Quinn Friend: We should not bring 3 cars?","صديق Quinn: ألا ينبغي أن نحضر\n3 سيارات؟")]
    [InlineData("Quinn Friend: Stay here.\nNova Friend: Leave now.","صديق Quinn: ابق هنا.\nصديق Nova: غادر الآن.")]
    [InlineData("Quinn Friend: Stay here.\nAndrés: Do not bring 3 cars?","صديق Quinn: ابق هنا.\nأندري Andres: لا تحضر 3 سيارات؟")]
    public void PartlyTransliteratedSpeakerMetadataCannotHideValidArabicTurns(string source,string target)
    {
        Assert.True(ArabicOutputQuality.Accepts(source,target));
        Assert.DoesNotContain(ArabicGameNames.Dialogue(source,target),c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
    }
    [Theory]
    [InlineData("Quinn Friend: Are you ready?","صديق Quinn: هل أنت ready؟")]
    [InlineData("Are you ready?","صديق Quinn: هل أنت مستعد؟")]
    [InlineData("Quinn Friend: Stay here.","صديق Other: ابق هنا.")]
    [InlineData("Quinn Friend: Stay here.","Go now: ابق هنا.")]
    [InlineData("Quinn Friend: Are you ready?","صديق Quinn: هل أنت\nready؟")]
    public void MetadataRecoveryDoesNotAcceptEnglishBodiesOrUngroundedLabels(string source,string target)
        =>Assert.False(ArabicOutputQuality.Accepts(source,target));

    [Theory][InlineData("MAP BRIEF PROGRESS",true)][InlineData("Jason & Lucia MAP BRIEF",true)][InlineData("Map updated",false)][InlineData("Randy Almost there!",false)][InlineData("Check the map and brief me.",false)]
    public void MapNavigationIsRequiredInsteadOfDarkPhoneColours(string source,bool map)=>Assert.Equal(map,MapSceneEvidence.Present(Reading.FromText(source)));
    [Fact]public void APhoneMessageBelowAnUppercaseContactIsNotAMapTabBar()
        =>Assert.False(MapSceneEvidence.Present(new([new("MAP",new(.2,.05,.4,.10)),new("BRIEF",new(.2,.55,.6,.60))])));

    [Fact]public async Task PanningTheMapReusesItsUnchangedNavigationInsteadOfRereadingIt()
    {
        long at=0;var header=new Reader(()=>new([new("MAP BRIEF PROGRESS",new(.2,.05,.8,.15))]));var readers=new Queue<ITextReader>([new Reader(MapText),header]);
        using var s=new ReadingAreaSession([Map()],()=>readers.Dequeue(),new Engine(),()=>at,game:"GTA6");
        for(int i=0;i<5;i++){at=i*150;var frame=Dark(50);frame.Pixels[(200*frame.Width+20)*4]=(byte)(60+i);await s.ProcessAsync(frame);}
        Assert.Equal(1,header.Calls);
    }

    [Fact]
    public async Task APhoneReadByTheMapCardBeforeThePhoneCardCannotStartAMapTranslation()
    {
        long at=0;var engine=new Engine();var captions=new ConcurrentQueue<AreaCaption>();var readers=new Queue<ITextReader>([new Reader(()=>Chat()),new Reader(()=>Chat()),new Reader(()=>Reading.Empty)]);
        var map=Map();var phone=Phone();using var s=new ReadingAreaSession([map,phone],()=>readers.Dequeue(),engine,()=>at,game:"GTA6");s.Caption+=captions.Enqueue;
        for(int i=0;i<4;i++){at=i*150;await s.ProcessAsync(Dark(40));}
        await Wait(()=>captions.Any(c=>c.Id==phone.Id&&!c.Clear));
        Assert.DoesNotContain(captions,c=>c.Id==map.Id&&!c.Clear);
    }

    [Fact]
    public async Task MapNavigationPreventsEvenPlausibleChatTextFromClaimingThePhone()
    {
        long at=0;var engine=new Engine();var captions=new ConcurrentQueue<AreaCaption>();var readers=new Queue<ITextReader>([new Reader(()=>Chat()),new Reader(()=>Reading.FromText("MAP BRIEF PROGRESS"))]);
        var phone=Phone();using var s=new ReadingAreaSession([phone],()=>readers.Dequeue(),engine,()=>at,game:"Grand Theft Auto VI");s.Caption+=captions.Enqueue;
        foreach(var time in new[]{0,150,300}){at=time;await s.ProcessAsync(Dark(50));}
        Assert.Empty(engine.Sources);Assert.DoesNotContain(captions,c=>!c.Clear);
    }

    [Fact]
    public async Task SwitchingToThePhoneCancelsAQueuedMapResultBeforeItCanPublish()
    {
        long at=0;bool phoneOpen=false;var engine=new Engine{HoldMap=true};var captions=new ConcurrentQueue<AreaCaption>();
        var readers=new Queue<ITextReader>([new Reader(()=>phoneOpen?Chat():MapText()),new Reader(()=>Chat()),new Reader(()=>phoneOpen?Reading.Empty:Reading.FromText("MAP BRIEF PROGRESS"))]);
        var map=Map();var phone=Phone();using var s=new ReadingAreaSession([map,phone],()=>readers.Dequeue(),engine,()=>at,game:"GTA6");s.Caption+=captions.Enqueue;
        foreach(var time in new[]{0,150,300}){at=time;await s.ProcessAsync(Dark(50));}
        await engine.MapEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        phoneOpen=true;
        foreach(var time in new[]{450,600,750}){at=time;await s.ProcessAsync(Dark(40));}
        await Wait(()=>captions.Any(c=>c.Id==phone.Id&&!c.Clear));
        engine.MapResult.TrySetResult("وصف قديم للخريطة.");await engine.MapReturned.Task.WaitAsync(TimeSpan.FromSeconds(2));await Task.Delay(30);
        Assert.DoesNotContain(captions,c=>c.Id==map.Id&&!c.Clear);
    }

    static ReadingArea Map()=>ReadingArea.MapCard() with{Source=new(.1,.9,.55,.85),IntervalMs=16};
    static ReadingArea Phone()=>ReadingArea.Phone() with{Source=new(.1,.9,.55,.85),AutoDetect=false,IntervalMs=16};
    static Frame Dark(byte value){var f=Frame.Blank(1000,800);Array.Fill(f.Pixels,value);return f;}
    static Reading Chat()=>new([new("Randy",new(.3,.03,.7,.08)),new("We should leave at dawn.",new(.1,.25,.9,.30)),new("I will come meet you.",new(.1,.48,.9,.53)),new("Do not bring three cars.",new(.1,.71,.9,.76))]);
    static Reading MapText()=>new([new("Venture Apartments",new(.1,.1,.9,.15)),new("A residential building with parking nearby.",new(.1,.3,.9,.4))]);
    static async Task Wait(Func<bool> ready){for(int i=0;i<200&&!ready();i++)await Task.Delay(10);Assert.True(ready());}
    sealed class Reader(Func<Reading> read):ITextReader{public int Calls;public string Read(Frame frame)=>read().Text;public Reading ReadSpatial(Frame frame){Calls++;return read();}}
    sealed class Engine:ITextTranslator
    {
        public bool HoldMap;public readonly ConcurrentQueue<string> Sources=new();
        public readonly TaskCompletionSource MapEntered=new(TaskCreationOptions.RunContinuationsAsynchronously),MapReturned=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> MapResult=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<string> TranslateAsync(string source,CancellationToken token=default){Sources.Enqueue(source);if(HoldMap&&(source.Contains("Venture")||source.Contains("residential"))){MapEntered.TrySetResult();var value=await MapResult.Task;MapReturned.TrySetResult();return value;}return "ترجمة عربية واضحة.";}
    }
}
