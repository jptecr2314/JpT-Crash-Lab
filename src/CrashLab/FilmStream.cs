using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NuclearCrashLab {
 internal sealed class FilmCut {
  public int Frame,View,Stretch=1;
 }
 // One FFmpeg process interleaves all angles into a single preview sheet.
 // A slow decoder stalls preview instead of letting individual angles drift.
 internal sealed class FilmStream : IDisposable {
  readonly ConcurrentQueue<byte[]> free=new ConcurrentQueue<byte[]>(),ready=new ConcurrentQueue<byte[]>();
  readonly Thread reader;
  readonly Process decoder;
  volatile bool cancelled;
  public volatile string Error;
  public readonly int Width,Height,Columns;
  public int Frame;
  static string Seconds(int frame,int fps)=>((double)frame/fps).ToString("0.000000",CultureInfo.InvariantCulture);
  static string Input(string file,int frame,int fps)=>" -threads 2 -ss "+Seconds(frame,fps)+" -i \""+file+"\"";
  static Process Start(string exe,string args,bool pipe){
   var info=new ProcessStartInfo(exe,"-nostdin -hide_banner -loglevel error -filter_complex_threads 2 "+args){
    CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,UseShellExecute=false,RedirectStandardOutput=pipe,RedirectStandardError=true};
   return Process.Start(info);
  }
  public FilmStream(string exe,string[] files,int frame,int fps,int[] starts=null){
   if(files.Length<1)throw new ArgumentException("No video sources");
   Frame=frame-1;
   Columns=files.Length<=1?1:files.Length<=4?2:3;
   Width=Columns*640;Height=(files.Length+Columns-1)/Columns*360;
   string inputs="",graph="",layout="",pads="";
   for(int i=0;i<files.Length;i++){
    inputs+=Input(files[i],starts==null?frame:starts[i],fps);
    graph+=$"[{i}:v]scale=640:360:force_original_aspect_ratio=decrease,pad=640:360:(ow-iw)/2:(oh-ih)/2,setsar=1[v{i}];";
    layout+=(i==0?"":"|")+(i%Columns*640)+"_"+(i/Columns*360);pads+=$"[v{i}]";
   }
   graph+=pads+(files.Length==1?"null":$"xstack=inputs={files.Length}:layout={layout}:fill=black:shortest=1")+"[out]";
   for(int i=0;i<3;i++)free.Enqueue(new byte[Width*Height*3]);
   decoder=Start(exe,inputs+" -filter_complex \""+graph+"\" -map \"[out]\" -an -pix_fmt rgb24 -f rawvideo pipe:1",true);
   decoder.ErrorDataReceived+=(s,e)=>{if(!string.IsNullOrWhiteSpace(e.Data))Error=e.Data;};decoder.BeginErrorReadLine();
   reader=new Thread(Read){IsBackground=true,Name="Crash Lab synchronized preview"};reader.Start();
  }
  void Read(){
   try{
    var stream=decoder.StandardOutput.BaseStream;
    while(!cancelled){
     if(!free.TryDequeue(out var buffer)){Thread.Sleep(12);continue;}
     int n=0;
     while(n<buffer.Length){
      int amount=stream.Read(buffer,n,buffer.Length-n);
      if(amount==0){if(n>0)Error="Incomplete video frame";return;}
      n+=amount;
     }
     ready.Enqueue(buffer);
    }
   }catch(Exception e){if(!cancelled)Error=e.Message;}
   finally{try{decoder.WaitForExit();if(!cancelled&&decoder.ExitCode!=0&&Error==null)Error="Preview failed";}finally{decoder.Dispose();}}
  }
  public bool Next(out byte[] buffer){
   if(!ready.TryDequeue(out buffer))return false;
   Frame++;return true;
  }
  public void Release(byte[] buffer)=>free.Enqueue(buffer);
  public void Dispose(){
   cancelled=true;
   try{if(!decoder.HasExited)decoder.Kill();}catch(InvalidOperationException){}
  }
  public static Task<string> Export(string exe,string[] files,int fps,int frames,FilmCut[] cuts,string output,bool audio,string chart=""){
   string inputs="",graph="",pads="",sound="",audioPads="";
   int total=0;
   for(int i=0;i<cuts.Length;i++){
    var c=cuts[i];int count=(i+1<cuts.Length?cuts[i+1].Frame:frames)-c.Frame;
    int length=count*c.Stretch;total+=length;
    inputs+=Input(files[c.View],c.Frame,fps);
    // Clone the final frame as well, including for a one-frame cut.
    graph+=$"[{i}:v]trim=end_frame={count},setpts={c.Stretch}*(PTS-STARTPTS),tpad=stop_mode=clone:stop={c.Stretch},fps={fps}:round=up,trim=end_frame={length},setpts=N/({fps}*TB)[s{i}];";
    pads+=$"[s{i}]";
    if(audio){
     var tempo=c.Stretch==4?"atempo=0.5,atempo=0.5,":c.Stretch==2?"atempo=0.5,":"";
     sound+=$";[{cuts.Length}:a]atrim=start={Seconds(c.Frame,fps)}:end={Seconds(c.Frame+count,fps)},asetpts=PTS-STARTPTS,{tempo}apad,atrim=duration={Seconds(length,fps)}[a{i}]";
     audioPads+=$"[a{i}]";
    }
   }
   graph+=pads+$"concat=n={cuts.Length}:v=1:a=0"+(chart.Length>0?","+chart:"")+"[out]";
   if(audio){
    inputs+=" -i \""+files[0]+".fx.wav\"";
    graph+=sound+";"+audioPads+$"concat=n={cuts.Length}:v=0:a=1[mix]";
   }
   var mapping=audio?" -map \"[mix]\" -c:a aac -b:a 192k":" -an";
   string args=inputs+" -filter_complex \""+graph+"\" -map \"[out]\""+mapping+" -t "+Seconds(total,fps)+" -c:v libx264 -threads 4 -preset veryfast -crf 18 -pix_fmt yuv420p -movflags +faststart -n \""+output+"\"";
   if(args.Length>31000)throw new IOException("Use a shorter output path or fewer edits.");
   return Task.Run(()=>{
    using(var p=Start(exe,args,false)){
     string error=p.StandardError.ReadToEnd();p.WaitForExit();
     if(p.ExitCode!=0||!File.Exists(output)||new FileInfo(output).Length==0)throw new IOException("Export failed. "+error);
     return output;
    }
   });
  }
 }
}
