// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

public enum DialoguePresentationPreset { Personal, CoverOriginal, OutlineAbove, RoundedAbove }

public enum ReadingAreaKind { Dialogue, Phone, Menu, Instructions, Notification, MapCard, Text, Controls, Tip }

/// <summary>Source coordinates and output placement are independent; all coordinates are normalized.</summary>
public sealed record ReadingArea(string Id, string Name, ReadingAreaKind Kind, CropRegion Source,
    CropRegion Output, bool Enabled = true, int FontSize = 24, int Background = 0,
    int DurationMs = 3500, int IntervalMs = 450, CaptionAppearance? Appearance=null, bool Structured=true, bool AutoDetect=true, string Variant="",bool Independent=false,string MapStyle="formatted",string SpatialStyle="adjacent",string OcrReader="windows",
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool ManualOutput=false)
{
    public static IReadOnlyList<ReadingArea> Unique(IEnumerable<ReadingArea> source) => source.Select(a=>a.Validate()).DistinctBy(a=>(a.Kind,a.Source,a.Output)).ToArray();
    public ReadingArea Validate() => this with {
        Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id,
        Name = string.IsNullOrWhiteSpace(Name) ? "منطقة قراءة" : Name[..Math.Min(60,Name.Length)],
        Source = Bound(Source??new()), Output = Bound(Output??new()), FontSize = Math.Clamp(FontSize,14,48),
        OcrReader=OcrReader=="paddle"?"paddle":"windows",
        SpatialStyle=SpatialStyle is "cover" or "legacy"?SpatialStyle:"adjacent",
        MapStyle=MapStyle is "classic" or "overlay"?MapStyle:"formatted",
        Variant=Kind==ReadingAreaKind.Phone&&Variant is "car" or "bike"?Variant:"",
        Background = Math.Clamp(Background,0,100), DurationMs = Math.Clamp(DurationMs,1200,30000),
        IntervalMs = Math.Clamp(IntervalMs,16,2000), Appearance=(Appearance??DefaultAppearance(Kind)).Validate()
    };
    public static CaptionAppearance DefaultAppearance(ReadingAreaKind kind)=>new(Align:kind==ReadingAreaKind.Dialogue?"center":"right",Vertical:kind==ReadingAreaKind.Dialogue?"bottom":"top");
    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesMapOverlay => !ManualOutput&&Kind==ReadingAreaKind.MapCard&&MapStyle=="overlay";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesSpatialLabels => !ManualOutput&&(Kind is ReadingAreaKind.Menu or ReadingAreaKind.Controls)&&SpatialStyle!="legacy";

    public CropRegion PresentationOutput()
    {
        if(ManualOutput)return Output;
        if(UsesMapOverlay)return Source;
        var position=Appearance?.Position??"custom";if(position=="custom")return Output;if(position=="cover")return Source;
        var width=Output.Right-Output.Left;var height=Output.Bottom-Output.Top;
        var left=Math.Clamp((Source.Left+Source.Right-width)/2,0,1-width);
        var top=position=="above"?Source.Top-height-.006:Source.Bottom+.006;top=Math.Clamp(top,0,1-height);
        return Bound(new(top,top+height,left,left+width));
    }
    public ReadingArea WithDialoguePresentation(ReadingArea basis, DialoguePresentationPreset preset)
    {
        if(Kind!=ReadingAreaKind.Dialogue||basis.Kind!=ReadingAreaKind.Dialogue)return this;
        var style=basis.Appearance??DefaultAppearance(Kind);
        var result=this with { Appearance=style, FontSize=basis.FontSize, Background=basis.Background };
        return preset switch
        {
            DialoguePresentationPreset.CoverOriginal => result with
            {
                Background=100, Appearance=style with
                {
                    Backdrop=style.Backdrop is "rectangle" or "game"?style.Backdrop:"game",
                    Position="cover", Align="center", Vertical="center", Outline=true, CoverMinimum=true
                }
            },
            DialoguePresentationPreset.OutlineAbove => result with
            {
                Background=0, FontSize=Math.Clamp(basis.FontSize+4,14,48),
                Appearance=style with { Backdrop="none", Position="above", Outline=true, Accent=false, MatchSize=false }
            },
            DialoguePresentationPreset.RoundedAbove => result with
            {
                Appearance=style with { Backdrop="rounded", Position="above", Outline=true, Accent=false }
            },
            _ => result
        };
    }
    public ReadingArea WithSimpleDialogueStyle() => Kind!=ReadingAreaKind.Dialogue ? this : this with
    {
        FontSize=28, Background=0,
        Appearance=(Appearance??DefaultAppearance(Kind)) with
        {
            Font="tajawal", Backdrop="none", Align="center", Vertical="bottom", Position="above",
            MatchSize=false, Outline=true, Accent=false, SpeakerColors=false, FadeMs=0,
            CoverEarly=false, Ride=true
        }
    };
    public ReadingArea WithManualOutput(CropRegion output)=>Kind==ReadingAreaKind.Dialogue
        ?this with{Output=Bound(output),Appearance=(Appearance??DefaultAppearance(Kind)) with{Position="custom"}}
        :this with{Output=Bound(output),ManualOutput=true};

    public ReadingArea ResizeOutput(double factor)
    {
        if(!double.IsFinite(factor)||factor<=0)return this;
        var current=Output;var width=Math.Clamp((current.Right-current.Left)*factor,.03,1);var height=Math.Clamp((current.Bottom-current.Top)*factor,.03,1);
        var left=Math.Clamp((current.Left+current.Right-width)/2,0,1-width);var top=Math.Clamp((current.Top+current.Bottom-height)/2,0,1-height);
        return WithManualOutput(new(top,top+height,left,left+width));
    }
    public ReadingArea WithFontSize(int size)=>this with{FontSize=Math.Clamp(size,14,48),Appearance=(Appearance??DefaultAppearance(Kind)) with{MatchSize=false}};
    public static CropRegion Bound(CropRegion r)
    {
        double N(double n,double fallback) => double.IsFinite(n)?Math.Clamp(n,0,1):fallback;
        var left=N(r.Left,.1);var top=N(r.Top,.7);
        left=Math.Min(left,.97);top=Math.Min(top,.97);
        return new(top,Math.Clamp(N(r.Bottom,.97),top+.03,1),left,Math.Clamp(N(r.Right,.9),left+.03,1));
    }
    public static ReadingArea Phone() => new(Guid.NewGuid().ToString("N"),"رسائل الجوال",ReadingAreaKind.Phone,
        new(.08,.98,.03,.97),new(.12,.95,.08,.39),FontSize:28,DurationMs:8000,Appearance:new(Font:"tajawal",Align:"right",Vertical:"top",MatchSize:false));
    public static ReadingArea CarPhone()=>Phone() with{Name="جوال السيارة",Variant="car",Source=new(.10,.98,.03,.60),Output=new(.12,.95,.62,.94)};
    public static ReadingArea BikePhone()=>Phone() with{Name="جوال الدباب",Variant="bike",Enabled=false,Source=new(.08,.98,.015,.49),Output=new(.12,.95,.62,.94)};
    public bool SamePreset(ReadingArea other)=>!Independent&&!other.Independent&&Kind==other.Kind&&(Kind!=ReadingAreaKind.Phone||Variant==other.Variant);
    public ReadingArea Additional()
    {
        static CropRegion Shift(CropRegion b){double w=b.Right-b.Left,h=b.Bottom-b.Top;double l=b.Left+.04+w<=1?b.Left+.04:Math.Max(0,b.Left-.04),t=b.Top+.04+h<=1?b.Top+.04:Math.Max(0,b.Top-.04);return new(t,t+h,l,l+w);}
        return this with{Id=Guid.NewGuid().ToString("N"),Name=Name+" · منطقة إضافية",Kind=Kind==ReadingAreaKind.Dialogue?ReadingAreaKind.Text:Kind,Independent=true,Enabled=false,AutoDetect=false,Source=Shift(Source),Output=Shift(PresentationOutput()),Appearance=(Appearance??DefaultAppearance(Kind)) with{Position="custom"}};
    }
    public static ReadingArea Instructions() => new(Guid.NewGuid().ToString("N"),"هدف المهمة",ReadingAreaKind.Instructions,
        new(.935,.995,.20,.80),new(.765,.815,.10,.90),DurationMs:5000,Appearance:new(Font:"tajawal",Backdrop:"none",Align:"center",Accent:true));
    public static ReadingArea Tip()=>new(Guid.NewGuid().ToString("N"),"تلميحات اللعبة",ReadingAreaKind.Tip,
        new(.085,.51,.02,.46),new(.14,.46,.02,.46),Background:78,DurationMs:2800,IntervalMs:350,
        Appearance:new(Font:"noto",Backdrop:"rectangle",Align:"right",Vertical:"top",Outline:false,FadeMs:0));
    public static ReadingArea Notification()=>new(Guid.NewGuid().ToString("N"),"تنبيه / رسالة واردة",ReadingAreaKind.Notification,new(.65,.99,.68,.99),new(.40,.73,.68,.99),FontSize:28,DurationMs:6500,Appearance:new(Font:"tajawal",Align:"right",Vertical:"top"));
    public static ReadingArea MapCard()=>new(Guid.NewGuid().ToString("N"),"وصف المهمة بالخريطة",ReadingAreaKind.MapCard,new(.12,.36,.10,.49),new(.37,.64,.10,.49),Background:85,DurationMs:8000,AutoDetect:false,Appearance:new(Backdrop:"game",Align:"right",Vertical:"top"));
    public static ReadingArea Restore(ReadingArea current){var preset=current.Kind switch{ReadingAreaKind.Phone=>current.Variant switch{"car"=>CarPhone(),"bike"=>BikePhone(),_=>Phone()},ReadingAreaKind.Notification=>Notification(),ReadingAreaKind.Tip=>Tip(),ReadingAreaKind.Instructions=>Instructions(),ReadingAreaKind.MapCard=>MapCard(),ReadingAreaKind.Menu=>Menu(),ReadingAreaKind.Controls=>Controls(),_=>new ReadingArea("dialogue","الحوار",ReadingAreaKind.Dialogue,new(.80,.918,.10,.90),new(.585,.785,.10,.90),FontSize:32,Background:72,Appearance:new(Position:"custom"))};return current with{Source=preset.Source,Output=preset.Output,ManualOutput=preset.ManualOutput,Appearance=(current.Appearance??preset.Appearance??new()) with{Position=preset.Appearance?.Position??"custom"}};}
    public static ReadingArea Controls()=>new(Guid.NewGuid().ToString("N"),"تعليمات الأزرار يمين الشاشة",ReadingAreaKind.Controls,new(.40,.98,.70,.99),new(.40,.98,.44,.69),Enabled:false,FontSize:28,DurationMs:2000,Appearance:new(Font:"tajawal",Backdrop:"none",Align:"right",Vertical:"top",MatchSize:true),AutoDetect:false);
    public static ReadingArea Menu() => new(Guid.NewGuid().ToString("N"),"القائمة",ReadingAreaKind.Menu,
        new(.01,.99,.01,.99),new(.01,.99,.01,.99),Background:100,DurationMs:6000,Appearance:new(Backdrop:"source",Align:"right",Vertical:"top",Position:"cover"));
}

public sealed record AreaCaption(string Id, long Revision, string Text, CropRegion Output,
    int FontSize, int Background, int DurationMs, bool Clear = false, CaptionAppearance? Appearance=null,
    PanelLayout? Panel=null,bool MapMask=false);
