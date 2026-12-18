// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>A fading multi-speaker block can lose its first turn, or gain a new reply.
/// Replace that block instead of stacking the shared turn twice. Distinct speakers/wording remain distinct.</summary>
internal static class DialogueTurnOverlap
{
    internal static List<(string Name,string Body,bool Question)> Turns(string text)
    {
        var result=new List<(string,string,bool)>();string name="";var body=new List<string>();
        void Flush(){if(body.Count>0){var value=string.Join(' ',body);result.Add((name,DialogueIdentity.Body(value),value.Contains('?')||value.Contains('؟')));}body.Clear();}
        foreach(var row in text.Replace("\r\n","\n").Split('\n')){
            var(label,value)=CaptionAppearance.SplitSpeaker(row);
            if(label.Length>0){Flush();name=DialogueIdentity.Name(label.TrimEnd(':','：'));}
            if(!string.IsNullOrWhiteSpace(value))body.Add(value);
        }
        Flush();return result;
    }
    // Reuse only exact source turns with unambiguous one-row Arabic labels.
    // Provider paraphrases should not repaint a turn merely because another
    // speaker's reply entered or left the captured multi-turn block.
    internal static string PreserveVisibleArabic(string source,string output,string oldSource,string oldOutput)
    {
        var next=Turns(source);var old=Turns(oldSource);
        if((next.Count<=1&&old.Count<=1)||next.Count==0||old.Count==0)return output;
        var nextRows=output.Replace("\r\n","\n").Split('\n');var oldRows=oldOutput.Replace("\r\n","\n").Split('\n');
        if(next.Count!=nextRows.Length||old.Count!=oldRows.Length)return output;
        bool LabelFits(string name,string row)
        {
            var speaker=ArabicGameNames.Speaker(name);var (label,body)=CaptionAppearance.SplitSpeaker(row);
            return speaker is not null&&DialogueIdentity.Body(label)==DialogueIdentity.Body(speaker)
                &&body.Any(c=>c is >= '\u0600' and <= '\u06ff');
        }
        bool kept=false;
        for(int i=0;i<next.Count;i++){
            var turn=next[i];
            if(turn.Body.Length<8||!LabelFits(turn.Name,nextRows[i]))continue;
            var j=old.FindIndex(t=>t==turn);
            if(j<0||old.FindLastIndex(t=>t==turn)!=j||next.Count(t=>t==turn)!=1||!LabelFits(turn.Name,oldRows[j]))continue;
            nextRows[i]=oldRows[j];kept=true;
        }
        return kept?string.Join('\n',nextRows):output;
    }

    public static bool SharesTurn(string newer,string previous)
    {
        var next=Turns(newer);var old=Turns(previous);
        return (next.Count>1||old.Count>1)&&next.Any(n=>n.Name.Length>0&&n.Body.Length>0&&old.Any(p=>n.Name==p.Name&&n.Body==p.Body&&n.Question==p.Question));
    }
}
