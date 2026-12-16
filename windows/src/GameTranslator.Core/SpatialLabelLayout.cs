// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Places translated labels against the measured game text on the original screen.</summary>
internal static class SpatialLabelLayout
{
    internal static PanelLayout Build(Frame crop, Reading labels, Reading allText, TextBox source,
        int width, int height, bool cover, double? fontPixels=null, ReadingAreaKind kind=ReadingAreaKind.Menu)
    {
        var occupied = allText.Lines.SelectMany(line => line.Words is { Count: > 0 } words
            ? words.Select(word => word.Box) : line.Box is { } box ? [box] : Array.Empty<TextBox>())
            .Select(box => box.PlacedIn(source)).ToList();
        var cells = new List<PanelCell>();
        var rows=labels.Lines.Where(line=>line.Box is not null).Select(line=>line.Box!.Value.PlacedIn(source)).ToArray();
        var rowSizes=rows.Select(box=>(box.Bottom-box.Top)*height).Order().ToArray();
        double font=fontPixels??Math.Max(height*.019,rowSizes.Length==0?0:rowSizes[rowSizes.Length/2]*1.13);
        static double Middle(TextBox box)=>(box.Top+box.Bottom)/2;
        bool horizontal=kind==ReadingAreaKind.Controls&&rows.Any(box=>Middle(box)>.78&&
            rows.Count(peer=>Math.Abs(Middle(peer)-Middle(box))<=Math.Max(peer.Bottom-peer.Top,box.Bottom-box.Top)*.7)>=2);
        bool cheats=kind==ReadingAreaKind.Menu&&MenuReading.IsCheats(labels);
        bool upperTabs=kind==ReadingAreaKind.Menu&&(cheats||labels.Lines.Any(line=>line.Box is {} box&&Middle(box.PlacedIn(source))<.145&&
            TextMatch.Normalize(line.Text) is "brief" or "progress"));
        bool CheatDescription(TextLine line)=>cheats&&line.Box is {} box&&box.PlacedIn(source) is {Left:>.57} full&&Middle(full) is >=.25 and <.56;
        var descriptions=labels.Lines.Where(CheatDescription).OrderBy(line=>line.Box!.Value.Top).ToArray();
        foreach (var line in labels.Lines.Take(48))
        {
            if(CheatDescription(line))continue;
            if (line.Box is not { } local || local.Right <= local.Left || local.Bottom <= local.Top) continue;
            var text = local.PlacedIn(source);
            var lineHeight = (line.LineHeight ?? local.Bottom - local.Top) * (source.Bottom - source.Top);
            var ready=kind==ReadingAreaKind.Controls?ControlPrompts.Ready(line.Text):MenuReading.Ready(line.Text);
            var labelPixels=font*Math.Max(4,((ready?.Length??line.Text.Length)*.54+.9));
            var padding = Math.Max(2d / width, lineHeight * height / width * .20);
            var top = Math.Max(0, text.Top - lineHeight * .24);
            var bottom = Math.Min(1, text.Bottom + lineHeight * .34);
            var box = new TextBox(Math.Max(0, text.Left - padding), top, Math.Min(1, text.Right + padding), bottom);
            var background = "#161C28";
            var foreground = "#FFFFFF";
            bool below=upperTabs&&Middle(text)<.145;
            bool stacked=horizontal&&Middle(text)>.78;
            if(stacked||below){
                double center=(text.Left+text.Right)/2;
                double slot=rows.Where(peer=>peer!=text&&Math.Abs(Middle(peer)-Middle(text))<lineHeight)
                    .Select(peer=>Math.Abs((peer.Left+peer.Right)/2-center)-4d/width).DefaultIfEmpty(1).Min();
                double labelWidth=Math.Min(slot,Math.Max((text.Right-text.Left)*1.48,labelPixels/width));
                double labelHeight=font*1.65/height;
                double y=below?text.Bottom+padding:text.Top-padding-labelHeight;
                if(labelWidth<=0||y<0||y+labelHeight>1)continue;
                double x=Math.Clamp(center-labelWidth/2,0,1-labelWidth);
                box=new(x,y,x+labelWidth,y+labelHeight);
                if(occupied.Any(peer=>peer.Left<box.Right&&peer.Right>box.Left&&peer.Top<box.Bottom&&peer.Bottom>box.Top))continue;
                occupied.Add(box);
            }
            else if (cover&&!cheats)
            {
                var color = SpatialText.Sample(crop, local);
                background = $"#{color[0]:X2}{color[1]:X2}{color[2]:X2}";
                foreground = (color[0] * 299 + color[1] * 587 + color[2] * 114) >= 145000 ? "#141820" : "#FFFFFF";
                foreach (var peer in occupied.Where(p => p.Top < text.Bottom && p.Bottom > text.Top))
                {
                    if (peer.Right <= text.Left) box = box with { Left = Math.Max(box.Left, (text.Left + peer.Right) / 2) };
                    if (peer.Left >= text.Right) box = box with { Right = Math.Min(box.Right, (text.Right + peer.Left) / 2) };
                }
                foreach (var peer in occupied.Where(p => p.Left < text.Right && p.Right > text.Left))
                {
                    if (peer.Bottom <= text.Top) box = box with { Top = Math.Max(box.Top, (text.Top + peer.Bottom) / 2) };
                    if (peer.Top >= text.Bottom) box = box with { Bottom = Math.Min(box.Bottom, (text.Bottom + peer.Top) / 2) };
                }
            }
            else
            {
                var leftEdge = text.Left - padding * 2;
                var rightEdge = text.Right + padding * 2;
                double leftLimit = 0, rightLimit = 1;
                foreach (var peer in occupied.Where(p => p.Top < text.Bottom && p.Bottom > text.Top))
                {
                    if (peer.Right <= text.Left + 1d / width) leftLimit = Math.Max(leftLimit, peer.Right + padding);
                    if (peer.Left >= text.Right - 1d / width) rightLimit = Math.Min(rightLimit, peer.Left - padding);
                }
                double labelHeight=font*1.65/height;
                top=Math.Max(0,Middle(text)-labelHeight/2);
                bottom=Math.Min(1,top+labelHeight);
                var desired = Math.Max((text.Right - text.Left) * 1.65, labelPixels/width);
                var minimum = Math.Min(desired, Math.Max((text.Right - text.Left) * .78, lineHeight * height / width * 2.5));
                var rightGap = rightLimit - rightEdge;
                var leftGap = leftEdge - leftLimit;
                if (rightGap >= desired || rightGap >= minimum && (cheats||rightGap >= leftGap))
                    box = new(rightEdge, top, Math.Min(rightLimit, rightEdge + desired), bottom);
                else if (leftGap >= minimum)
                    box = new(Math.Max(leftLimit, leftEdge - desired), top, leftEdge, bottom);
                else
                    continue;
                occupied.Add(box);
            }
            var letters = line.Text.Where(char.IsLetter).ToArray();
            cells.Add(new(line.Text, "", box, background, foreground, font/height,
                Heading: letters.Length > 0 && letters.All(char.IsUpper)));
        }
        if(descriptions.Length>0){
            var description=string.Join(' ',descriptions.Select(line=>line.Text.Trim()));
            double top=Math.Max(.52,descriptions.Max(line=>line.Box!.Value.PlacedIn(source).Bottom)+.075);
            if(top<.79&&description.Count(char.IsLetter)>=10)
                cells.Add(new(description,"",new(.61,top,.977,.82),"#161C28","#FFFFFF",.022,Role:"menu-description"));
        }
        // The paired TV already supports fixed geometry and per-cell backgrounds on map panels.
        return new(width, height, "map", null, cells);
    }
}
