// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class DialoguePresentationRegressionTests
{
    [Fact]
    public async Task PalePlateIsFilteredBeforeDialogueSelectionAndNeverReachesTranslator()
    {
        var frame=Frame.Blank(1280,720);
        var plate=new TextBox(.48,.80,.54,.82);
        SpatialText.Fill(frame,plate,[220,228,232]);
        SpatialText.Fill(frame,new(.495,.804,.505,.817),[20,20,20]);
        SpatialText.Fill(frame,new(.515,.803,.519,.816),[20,20,20]);
        var input=new MutableReader(new Reading([new("A8X 824",plate)]));
        var engine=new Engine();
        var pipe=new SubtitlePipeline(input,engine,new FakeSender());
        for(int i=0;i<4;i++)await pipe.ProcessAsync(frame,new(0,1,0,1));
        await pipe.WaitForTranslationsAsync();
        Assert.Empty(engine.Requests);

        input.Value=new Reading([new("Jason: Open the garage.",new(.35,.77,.65,.79)),new("A8X 824",plate)]);
        await pipe.ProcessAsync(frame,new(0,1,0,1));
        await pipe.WaitForTranslationsAsync();
        Assert.Equal("Jason: Open the garage.",Assert.Single(engine.Requests));
    }

    [Fact]
    public void OrdinarySubtitlesAndUnsupportedPlateEvidenceSurvive()
    {
        var frame=Frame.Blank(1280,720);
        var box=new TextBox(.48,.80,.54,.82);
        Assert.Equal("A8X 824",DialoguePlateEvidence.WithoutPlates(new Reading([new("A8X 824",box)]),frame,new(0,0,1,1)).Text);
        SpatialText.Fill(frame,box,[220,228,232]);
        Assert.Equal("Wait!",DialoguePlateEvidence.WithoutPlates(new Reading([new("Wait!",box)]),frame,new(0,0,1,1)).Text);
        Assert.Equal("Meet at 8.",DialoguePlateEvidence.WithoutPlates(new Reading([new("Meet at 8.",box)]),frame,new(0,0,1,1)).Text);
    }

    [Fact]
    public async Task PhoneOwnershipAppliesToRawRowsBeforeProfileSelectsDialogue()
    {
        var chat=new TextLine("Lucia: Come home now.",new(.68,.82,.83,.84));
        var talk=new TextLine("Jason: Get into the car.",new(.3,.73,.68,.77));
        var input=new MutableReader(new Reading([chat,talk]));
        var engine=new Engine();
        var pipe=new SubtitlePipeline(input,engine,new FakeSender())
        {
            // Simulates a profile that would otherwise pick the phone row first.
            ReadingFilter=(reading,_)=>new(reading.Lines.Take(1)),
            OwnedTextFilter=(reading,_)=>new(reading.Lines.Where(row=>row!=chat)),
        };
        await pipe.ProcessAsync(Frame.Blank(1280,720),new());
        await pipe.WaitForTranslationsAsync();
        Assert.Equal(talk.Text,Assert.Single(engine.Requests));
    }

    [Fact]
    public async Task VerifiedPhoneRowCancelsAnInFlightMultiRowCopy()
    {
        var first=new TextLine("Lucia: Come home now.");
        var second=new TextLine("I need to talk to you.");
        var input=new MutableReader(new Reading([first,second]));
        var engine=new SlowEngine();
        var sender=new FakeSender();
        var pipe=new SubtitlePipeline(input,engine,sender);
        await pipe.ProcessAsync(Frame.Blank(1280,720),new());
        await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        pipe.OwnedTextFilter=(reading,_)=>new(reading.Lines.Where(row=>row!=first));
        input.Value=new Reading([first]);
        await pipe.ProcessAsync(Frame.Blank(1280,720),new());
        engine.Result.SetResult("لوسيا: عد إلى المنزل الآن. أحتاج إلى التحدث إليك.");
        await pipe.WaitForTranslationsAsync();
        Assert.Single(engine.Requests);
        Assert.Empty(sender.Sent);
        Assert.Equal("",pipe.DisplayText);
    }

    [Fact]
    public async Task SameDisplayedTurnKeepsItsWordsWhenAnActualReplyJoinsTheBlock()
    {
        const string first="Jason: Get into the car right now.";
        const string second=first+"\nLucia: I will follow you.";
        var input=new MutableReader(Reading.FromText(first));
        var engine=new Engine();
        var sender=new FakeSender();
        long now=0;
        var pipe=new SubtitlePipeline(input,engine,sender,clock:()=>now){GuardDamagedRereads=true};
        await pipe.ProcessAsync(Frame.Blank(1280,720),new());
        await pipe.WaitForTranslationsAsync();
        now=500;
        input.Value=Reading.FromText(second);
        await pipe.ProcessAsync(Frame.Blank(1280,720),new());
        await pipe.WaitForTranslationsAsync();
        Assert.Equal(2,engine.Requests.Count);
        Assert.Equal("جيسون: اركب السيارة حالًا.\nلوسيا: سألحق بك.",pipe.DisplayText);
    }

    [Fact]
    public void SameSpeakerWithDifferentMeaningKeepsTheNewTranslation()
    {
        const string source="Jason: Do not get into the car.\nLucia: I will follow you.";
        const string next="جيسون: لا تركب السيارة.\nلوسيا: سألحق بك.";
        const string oldSource="Jason: Get into the car right now.";
        const string old="جيسون: اركب السيارة حالًا.";
        Assert.Equal(next,DialogueTurnOverlap.PreserveVisibleArabic(source,next,oldSource,old));
    }

    private sealed class MutableReader(Reading value):ITextReader
    {
        public Reading Value=value;
        public string Read(Frame frame)=>Value.Text;
        public Reading ReadLines(Frame frame,bool deep)=>Value;
    }
    private sealed class Engine:ITextTranslator
    {
        public readonly List<string> Requests=[];
        public Task<string> TranslateAsync(string source,CancellationToken token=default)
        {
            Requests.Add(source);
            return Task.FromResult(source.Contains('\n')?"جيسون: اصعد إلى المركبة فورًا.\nلوسيا: سألحق بك.":"جيسون: اركب السيارة حالًا.");
        }
    }
    private sealed class SlowEngine:ITextTranslator
    {
        public readonly List<string> Requests=[];
        public readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> Result=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<string> TranslateAsync(string source,CancellationToken token=default)
        {
            Requests.Add(source);Started.TrySetResult();return Result.Task;
        }
    }
}
