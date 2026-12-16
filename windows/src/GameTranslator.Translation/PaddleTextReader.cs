// SPDX-License-Identifier: AGPL-3.0-only
using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using GameTranslator.Core;

namespace GameTranslator.Translation;

/// <summary>Uses the same PP-OCRv4 English models and BGR normalization as Dex for Android.</summary>
public sealed class PaddleTextReader : ITextReader
{
    private static readonly Lazy<PaddleTextReader> Shared=new(()=>new());
    private static readonly string ModelDirectory=Path.Combine(AppContext.BaseDirectory,"paddle-ocr");
    public static bool IsAvailable=>File.Exists(Path.Combine(ModelDirectory,"detection.onnx"))&&
        File.Exists(Path.Combine(ModelDirectory,"english.onnx"))&&File.Exists(Path.Combine(ModelDirectory,"english.txt"));
    public static PaddleTextReader Instance=>Shared.Value;
    private readonly InferenceSession detector,recognizer;
    private readonly string[] alphabet;
    private readonly object gate=new();
    private static readonly float[] Mean=[.485f,.456f,.406f], Std=[.229f,.224f,.225f];
    private readonly record struct Box(int Left,int Top,int Right,int Bottom,float Score=0);

    private PaddleTextReader()
    {
        alphabet=[..File.ReadAllLines(Path.Combine(ModelDirectory,"english.txt"))," "];
        using var options=new SessionOptions{IntraOpNumThreads=1,InterOpNumThreads=1};
        options.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
        detector=new(Path.Combine(ModelDirectory,"detection.onnx"),options);
        try{recognizer=new(Path.Combine(ModelDirectory,"english.onnx"),options);}
        catch{detector.Dispose();throw;}
    }

    public string Read(Frame image)=>ReadSpatial(image).Text;
    public string Read(Frame image,bool deep)=>Read(image);
    public Reading ReadLines(Frame image,bool deep)=>ReadSpatial(image);

    public Reading ReadSpatial(Frame frame)
    {
        if(frame.Width<2||frame.Height<2)return Reading.Empty;
        if(!Monitor.TryEnter(gate))throw new TimeoutException("PaddleOCR is busy.");
        try{
            var elapsed=Stopwatch.StartNew();
            double scale=Math.Min(640d/Math.Max(frame.Width,frame.Height),Math.Max(1,64d/Math.Min(frame.Width,frame.Height)));
            int width=Round32(frame.Width*scale),height=Round32(frame.Height*scale);
            using var options=new RunOptions();
            using var input=Tensor(frame,new(0,0,frame.Width,frame.Height),width,height,width,detect:true);
            using var output=detector.Run(options,detector.InputNames,[input],detector.OutputNames);
            var map=output[0];var shape=map.GetTensorTypeAndShape().Shape;
            var w=(int)shape[3];var h=(int)shape[2];
            var lines=new List<TextLine>();
            foreach(var found in Detect(map.GetTensorDataAsSpan<float>(),w,h)){
                if(elapsed.ElapsedMilliseconds>700)break;
                var box=new Box(found.Left*frame.Width/w,found.Top*frame.Height/h,
                    (int)Math.Ceiling(found.Right*frame.Width/(double)w),(int)Math.Ceiling(found.Bottom*frame.Height/(double)h));
                if(box.Right-box.Left<3||box.Bottom-box.Top<2)continue;
                var line=Recognize(frame,box,options);
                if(line is not null)lines.Add(line);
            }
            return new Reading(lines);
        }
        finally{Monitor.Exit(gate);}
    }

    private TextLine? Recognize(Frame frame,Box box,RunOptions options)
    {
        int width=Math.Clamp((int)Math.Round(48d*(box.Right-box.Left)/(box.Bottom-box.Top)),10,512);
        int padded=Math.Max(96,((width+31)/32)*32);
        using var input=Tensor(frame,box,width,48,padded,detect:false);
        using var output=recognizer.Run(options,recognizer.InputNames,[input],recognizer.OutputNames);
        var tensor=output[0];var shape=tensor.GetTensorTypeAndShape().Shape;var scores=tensor.GetTensorDataAsSpan<float>();
        int steps=(int)shape[1],classes=(int)shape[2],previous=-1,start=0,end=0,count=0;
        if(classes!=alphabet.Length+1)return null;
        float sum=0;
        var word=new System.Text.StringBuilder();
        var words=new List<TextWord>();
        var pixelsPerStep=(box.Right-box.Left)*padded/(double)(steps*width);
        TextBox Bounds(double left,double right)=>new(left/frame.Width,box.Top/(double)frame.Height,right/frame.Width,box.Bottom/(double)frame.Height);
        void Flush()
        {
            if(word.Length==0)return;
            double left=Math.Min(box.Right-1,box.Left+start*pixelsPerStep);
            double right=Math.Clamp(box.Left+end*pixelsPerStep,left+1,box.Right);
            words.Add(new(word.ToString(),Bounds(left,right)));word.Clear();
        }
        for(int t=0;t<steps;t++)
        {
            int offset=t*classes,best=0;
            for(int k=1;k<classes;k++)if(scores[offset+k]>scores[offset+best])best=k;
            if(best!=0){
                if(best==previous){if(word.Length>0)end=t+1;}
                else if(alphabet[best-1]==" ")Flush();
                else{if(word.Length==0)start=t;word.Append(alphabet[best-1]);end=t+1;sum+=scores[offset+best];count++;}
            }
            previous=best;
        }
        Flush();
        if(count==0||sum/count<.52)return null;
        var bounds=Bounds(box.Left,box.Right);
        return new(string.Join(' ',words.Select(w=>w.Text)),bounds,sum/count,bounds.Bottom-bounds.Top,words);
    }

    private static int Round32(double length)=>Math.Max(32,(int)Math.Round(length/32)*32);

    private static OrtValue Tensor(Frame frame,Box box,int width,int height,int canvasWidth,bool detect)
    {
        int plane=canvasWidth*height;
        var values=new float[3*plane];
        double scaleX=(box.Right-box.Left)/(double)width,scaleY=(box.Bottom-box.Top)/(double)height;
        for(int y=0;y<height;y++){
            double sy=Math.Clamp(box.Top+(y+.5)*scaleY-.5,box.Top,box.Bottom-1);
            int y0=(int)sy,y1=Math.Min(y0+1,box.Bottom-1);
            float mixY=(float)(sy-y0);
            for(int x=0;x<width;x++){
                double sx=Math.Clamp(box.Left+(x+.5)*scaleX-.5,box.Left,box.Right-1);
                int x0=(int)sx,x1=Math.Min(x0+1,box.Right-1);
                float mixX=(float)(sx-x0);
                int a=y0*frame.Stride+x0*4,b=y0*frame.Stride+x1*4;
                int c=y1*frame.Stride+x0*4,d=y1*frame.Stride+x1*4;
                for(int channel=0;channel<3;channel++){
                    float top=frame.Pixels[a+channel]+(frame.Pixels[b+channel]-frame.Pixels[a+channel])*mixX;
                    float bottom=frame.Pixels[c+channel]+(frame.Pixels[d+channel]-frame.Pixels[c+channel])*mixX;
                    float value=(top+(bottom-top)*mixY)/255f;
                    values[y*canvasWidth+x+plane*channel]=detect?(value-Mean[channel])/Std[channel]:value*2-1;
                }
            }
        }
        return OrtValue.CreateTensorValueFromMemory(values,[1,3,height,canvasWidth]);
    }

    private static Box[] Detect(ReadOnlySpan<float> scores,int width,int height)
    {
        var found=new List<Box>();
        var visited=new bool[width*height];
        var queue=new int[visited.Length];
        for(int seed=0;seed<visited.Length;seed++)
        {
            if(visited[seed]||scores[seed]<.30f)continue;
            visited[seed]=true;queue[0]=seed;
            int count=1,left=width,right=0,top=height,bottom=0;
            float sum=0;
            for(int i=0;i<count;i++)
            {
                int n=queue[i],x=n%width,y=n/width;
                left=Math.Min(left,x);right=Math.Max(right,x+1);top=Math.Min(top,y);bottom=Math.Max(bottom,y+1);
                sum+=scores[n];
                if(x>0)Visit(n-1,scores,visited,queue,ref count);
                if(x+1<width)Visit(n+1,scores,visited,queue,ref count);
                if(y>0)Visit(n-width,scores,visited,queue,ref count);
                if(y+1<height)Visit(n+width,scores,visited,queue,ref count);
            }
            int w=right-left,h=bottom-top;
            if(w<4||h<3||count<12||sum/count<.48f||w>width*.98&&h>height*.8)continue;
            int pad=Math.Max(2,(int)(Math.Min(w,h)*.38));
            found.Add(new(Math.Max(0,left-pad),Math.Max(0,top-pad),Math.Min(width,right+pad),Math.Min(height,bottom+pad),sum/count));
        }
        return found.OrderByDescending(box=>box.Score).Take(48).OrderBy(box=>box.Top).ThenBy(box=>box.Left).ToArray();
    }

    private static void Visit(int index,ReadOnlySpan<float> scores,bool[] visited,int[] queue,ref int count)
    {
        if(!visited[index]&&scores[index]>=.30f){visited[index]=true;queue[count++]=index;}
    }
}
