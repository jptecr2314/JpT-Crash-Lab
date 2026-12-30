using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Newtonsoft.Json.Linq;
using Proc=System.Diagnostics.Process;
namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  float recordStart;bool stamp;
  Task<string> mediaJob;
  string mediaStatus="",lastMedia="";
  VideoEncoder render3D;
  RenderTexture work3D;
  string renderPath;int rendered,renderFps;
  float restoreAt,renderAt;Vector3 restorePosition;Quaternion restoreRotation;
  readonly List<float> renderTimes=new List<float>();
  static string NewMovie(string folder,string kind)=>Path.Combine(folder,kind+"-"+DateTime.Now.ToString("HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".mp4");
  void DrawMediaOptions(){
   stamp=ToggleRow(stamp,"Include flight telemetry");
   if(SceneButton("Export telemetry MP4"))UIAction(()=>{stamp=true;ExportGrid(true);});
   if(angles.Length>=2&&SceneButton("Split screen  /  "+Math.Min(4,angles.Length)+" views"))UIAction(()=>ExportGrid());
   if(mediaStatus!="")Hint(mediaStatus);
  }
  void CheckMedia(){
   if(mediaJob!=null||render3D!=null||exporting!=null||state.Phase=="Running")throw new InvalidOperationException("Wait for the current export or trial.");
  }
  void BeginRender(){
   CheckMedia();if(!worldActive)throw new InvalidOperationException("Open 3D replay first.");
   var config=JObject.Parse(File.ReadAllText(Path.Combine(run.Folder,"scenario.json")));
   int width=Mathf.Clamp((int?)config["RecordWidth"]??1280,640,3840)&~1;
   int height=Mathf.Clamp((int?)config["RecordHeight"]??720,360,2160)&~1;
   renderFps=Mathf.Clamp((int?)config["RecordFps"]??30,10,60);
   string exe=FfmpegPath();
   restoreAt=worldTime;restorePosition=camera.transform.position;restoreRotation=camera.transform.rotation;
   renderAt=backwards?timestamps.Last():timestamps.First();worldPlaying=false;
   renderPath=NewMovie(run.Folder,"director");rendered=0;renderTimes.Clear();lastMedia="";
   work3D=captureSession.CreateTarget(width,height);
   try{render3D=new VideoEncoder(exe,renderPath,width,height,renderFps);mediaStatus="Rendering…";}
   catch{work3D.Release();UnityEngine.Object.Destroy(work3D);work3D=null;throw;}
  }
  void RenderStatus(){
   float x=(UiW-400)/2;Floating(new Rect(x,UiH-99,400,80));
   Caption(new Rect(x+12,UiH-89,260,35),$"3D EXPORT   /   {rendered} frames",Mint,14,true);
   if(KeyButton(new Rect(x+285,UiH-88,100,34),"Stop"))StopRender();
  }
  void RenderNext(){
   try{
    if(!render3D.HasBuffer)return;
    WorldSeek(renderAt);AnimateDirector();UpdateOptics();LateEffects();
    var buffer=render3D.Rent();captureSession.Readback(work3D).GetRawTextureData<byte>().CopyTo(buffer);
    render3D.Enqueue(buffer);renderTimes.Add(worldTime);rendered++;
    float step=DirectorRate()/renderFps;
    if((backwards?worldTime<=timestamps.First():worldTime>=timestamps.Last())||rendered>=renderFps*600){
     StopRender(true);return;
    }
    renderAt+=step;
   }catch(Exception e){StopRender();mediaStatus=e.Message;}
  }
  void StopRender(bool success=false){
   if(render3D==null)return;
   try{
    render3D.Complete();
    if(render3D.Error!=null)throw new IOException(render3D.Error);
    if(!success){mediaStatus="Stopped. Partial clip kept.";return;}
    if(render3D.WrittenFrames!=rendered)throw new IOException("Incomplete render");
    Atomic(renderPath+".json",new{rendered,renderFps,seconds=renderTimes,capture=captureSession.Metadata(work3D),rail,largest,followPiece,adaptive,backwards,visualFX,stamp,defocus,filmLens});
    if(stamp)QueueMovie(new[]{renderPath},renderFps,renderTimes.ToArray(),true);
    else{lastMedia=renderPath;mediaStatus="Saved "+Path.GetFileName(lastMedia);}
   }catch(Exception e){mediaStatus=e.Message;}
   finally{
    render3D.Dispose();render3D=null;work3D.Release();UnityEngine.Object.Destroy(work3D);work3D=null;
    WorldSeek(restoreAt);camera.transform.SetPositionAndRotation(restorePosition,restoreRotation);SeedFreeCamera();
   }
  }
  static string AssTime(double seconds){
   int t=(int)Math.Round(seconds*100);return $"{t/360000}:{t/6000%60:00}:{t/100%60:00}.{t%100:00}";
  }
  static void TelemetryTrack(string dest,string csv,int fps,float[] seconds){
   var lines=File.ReadLines(csv).Skip(1).Select(x=>x.Split(',')).Where(x=>x.Length>=10)
    .Select(x=>new[]{0,1,2,9}.Select(i=>float.Parse(x[i],CultureInfo.InvariantCulture)).ToArray()).ToArray();
   if(lines.Length==0)throw new IOException("No telemetry for these frames.");
   using(var w=new StreamWriter(dest,false,new UTF8Encoding(false))){
    w.WriteLine("[Script Info]\nScriptType: v4.00+\nPlayResX: 1280\nPlayResY: 720\n[V4+ Styles]");
    w.WriteLine("Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding");
    w.WriteLine("Style: Data,Consolas,24,&H00FFFFFF,&H00FFFFFF,&H33100C08,&H33100C08,0,0,0,0,100,100,0,0,3,6,0,1,35,35,30,1");
    w.WriteLine("[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text");
    int j=0;
    for(int i=0;i<seconds.Length;i++){
     float t=seconds[i];while(j>0&&lines[j][0]>t)j--;while(j+1<lines.Length&&lines[j+1][0]<=t)j++;
     var a=lines[j];var b=lines[Math.Min(j+1,lines.Length-1)];float u=Math.Max(0,Math.Min(1,(t-a[0])/Math.Max(.00001f,b[0]-a[0])));
     float V(int k)=>a[k]+(b[k]-a[k])*u;
     w.WriteLine(FormattableString.Invariant($"Dialogue: 0,{AssTime((double)i/fps)},{AssTime((double)(i+1)/fps)},Data,,0,0,0,,T+{t:0.00} s    {V(1):0.0} m/s    H {V(2):0.0} m    {V(3):0.00} G"));
    }
   }
  }
  static string MediaExec(string exe,string folder,string args,string output){
   var start=new System.Diagnostics.ProcessStartInfo(exe,"-hide_banner -nostdin -loglevel error -n "+args+" \""+output+"\""){
    WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
   using(var proc=Proc.Start(start)){
    string err=proc.StandardError.ReadToEnd();proc.WaitForExit();
    if(proc.ExitCode!=0||!File.Exists(output)||new FileInfo(output).Length<512)throw new IOException("FFmpeg: "+err.Substring(0,Math.Min(err.Length,260)));
   }
   return output;
  }
  void QueueMovie(string[] paths,int fps,float[] times,bool data){
   string dir=run.Folder,exe=FfmpegPath(),output=NewMovie(dir,paths.Length>1?"split":"telemetry");
   mediaStatus="Exporting…";lastMedia="";
   mediaJob=Task.Run(()=>{
    string inputs=string.Join(" ",paths.Select(x=>"-i \""+x+"\""));
    string filter="";
    if(paths.Length>1){
     for(int i=0;i<paths.Length;i++)filter+=$"[{i}:v]scale=640:360:force_original_aspect_ratio=decrease,pad=640:360:(ow-iw)/2:(oh-ih)/2,setsar=1,setpts=PTS-STARTPTS[v{i}];";
     string positions=string.Join("|",new[]{"0_0","640_0","0_360","640_360"}.Take(paths.Length));
     filter+=string.Concat(Enumerable.Range(0,paths.Length).Select(i=>$"[v{i}]"))+$"xstack=inputs={paths.Length}:layout={positions}:fill=black:shortest=1";
    }else filter="[0:v]setpts=PTS-STARTPTS";
    if(data){
     string ass=Path.ChangeExtension(output,"ass");
     TelemetryTrack(ass,Path.Combine(dir,"telemetry.csv"),fps,times);
     filter+=",ass="+Path.GetFileName(ass);
    }
    return MediaExec(exe,dir,inputs+" -filter_complex \""+filter+"[out]\" -map \"[out]\" -an -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p",output);
   });
  }
  void ExportGrid()=>ExportGrid(false);
  void ExportGrid(bool one){
   CheckMedia();if(angles.Length<(one?1:2))throw new InvalidOperationException("Record more camera views first.");
   float start=(float?)JObject.Parse(File.ReadAllText(angles[0]+".capture.json"))["recordStart"]??0;
   QueueMovie(angles.Take(one?1:4).ToArray(),filmFps,Enumerable.Range(0,frameCount).Select(i=>start+(float)i/filmFps).ToArray(),stamp);
  }
  void PollMedia(){
   if(mediaJob==null||!mediaJob.IsCompleted)return;
   try{lastMedia=mediaJob.GetAwaiter().GetResult();mediaStatus="Saved "+Path.GetFileName(lastMedia);}
   catch(Exception e){mediaStatus=e.Message;}
   mediaJob=null;
  }
  void Recover(string source){
   CheckMedia();
   var dir=Path.GetDirectoryName(source);var output=NewMovie(dir,"recovered");var exe=FfmpegPath();
   mediaStatus="Recovering complete fragments…";
   mediaJob=Task.Run(()=>MediaExec(exe,dir,"-fflags +discardcorrupt -err_detect ignore_err -i \""+source+"\" -map 0:v:0 -an -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p -movflags +faststart",output));
  }
 }
}
