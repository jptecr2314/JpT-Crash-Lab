using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  sealed class RunInfo {
   public string Folder;
   public State Result;
   public Investigation Audit;
   public string Video;public int N,Fps;
   public bool ReadError;public JObject Study;
   public int BoxSamples;
   public List<SampleMs> Timing=new List<SampleMs>();
   public double P99,Worst;
   public float Trigger=-1;
   public List<Vector3> Samples=new List<Vector3>();
   public string Label=>Path.GetFileName(Folder).Substring(0,Math.Min(19,Path.GetFileName(Folder).Length));
   public RunInfo(string dir){
    Folder=dir;Result=JsonConvert.DeserializeObject<State>(File.ReadAllText(Path.Combine(dir,"result.json")));
    ReadData(this);
    string study=Path.Combine(dir,"study.json");if(File.Exists(study))Study=JObject.Parse(File.ReadAllText(study));
    var file=Path.Combine(dir,"scene-load.csv");
    bool physics=File.Exists(file);
    if(!physics)file=Path.Combine(dir,"telemetry.csv");
    if(!File.Exists(file))return;
    foreach(var line in File.ReadLines(file).Skip(1)){
     var fields=line.Split(',');
     float Read(int index)=>float.Parse(fields[index],CultureInfo.InvariantCulture);
     if(fields.Length>=(physics?3:10)){
      var sample=new Vector3(Read(0),Read(1),Read(physics?2:9));
      if(!float.IsNaN(sample.sqrMagnitude)&&!float.IsInfinity(sample.sqrMagnitude))Samples.Add(sample);
     }
    }
   }
  }
  bool studioOpen,playing,grid,compare,haveSound,exportSound;
  int playhead,frameCount,filmFps,impactMarkFrame,runIndex,compareIndex;
  string[] angles=Array.Empty<string>(),folders=Array.Empty<string>();
  RunInfo run,baseline;
  float displayAt;
  string studioMessage="",editFile,lastExport;
  readonly List<FilmCut> cuts=new List<FilmCut>();
  Vector2 replayScroll;
  FilmStream film;
  Texture2D sheet;
  Task<string> exporting;
  FilmCut ActiveCut=>cuts.Last(c=>c.Frame<=playhead);
  string FfmpegPath(){
   var exe=IsPrivateProfile?Environment.GetEnvironmentVariable("NO_CRASH_FFMPEG"):null;
   if(string.IsNullOrWhiteSpace(exe))exe=encoderSetting.Value;
   if(!File.Exists(exe))throw new IOException("Set FFmpeg under Lab tools / Files.");
   return exe;
  }
  void OpenStudio(){
   if(busy||state.Phase=="Running"||batchActive)throw new InvalidOperationException("Finish this run first.");
   var path=(IsPrivateProfile?Environment.GetEnvironmentVariable("NO_CRASH_TAKES"):null)??Path.Combine(outputRoot,"Takes");
   folders=Directory.Exists(path)?Directory.GetDirectories(path).Where(f=>File.Exists(Path.Combine(f,"result.json"))).OrderByDescending(f=>f).ToArray():Array.Empty<string>();
   if(folders.Length==0)throw new IOException("Complete a trial first. Record MP4 to enable video replay.");
   studioOpen=true;compare=false;grid=false;choiceFold=false;replayScroll=Vector2.zero;studioMessage="";
   LoadRun(0);
  }
  void StopPreview(){
   film?.Dispose();film=null;playing=false;if(sheet)Object.Destroy(sheet);sheet=null;
  }
  void CloseStudio(){
   StopMonitor();ExitWorld();EndPair();StopPreview();studioOpen=false;run=baseline=null;angles=folders=Array.Empty<string>();cuts.Clear();
  }
  void LoadRun(int index){
   StopMonitor();reportTab=hitNumber=monitorFrame=mapPick=0;EndPair();findings=false;autoEditing=false;alignAt=reviewPlane=0;findingsScroll=Vector2.zero;
   scrubFrame=-1;ExitWorld();haveSound=exportSound=false;StopPreview();angles=Array.Empty<string>();cuts.Clear();frameCount=playhead=filmFps=0;impactMarkFrame=-1;run=baseline=null;runIndex=index;studioMessage="";
   try{
    run=new RunInfo(folders[index]);compareIndex=(index+1)%folders.Length;
    if(folders.Length>1)baseline=new RunInfo(folders[compareIndex]);
    var folder=run.Folder;
    var name=Path.GetFileName(run.Result.RecordingFile??"");
    var main=Path.Combine(folder,name);
    if(!name.StartsWith("take-")||!File.Exists(main)||!File.Exists(main+".capture.json")){studioMessage="No MP4 in this take. Enable recording for video replay.";compare=true;return;}
    var meta=JObject.Parse(File.ReadAllText(main+".capture.json"));
    filmFps=(int)meta["captureFps"];frameCount=(int)meta["writtenFrames"];
    if(filmFps<10||filmFps>60||frameCount<1||!string.IsNullOrEmpty((string)meta["error"]))throw new IOException("Incomplete recording");
    impactMarkFrame=(int?)meta["impactFrame"]??Mathf.RoundToInt(run.Result.FirstContactTime*filmFps);
    angles=new[]{main}.Concat(Directory.GetFiles(folder,Path.GetFileNameWithoutExtension(name)+"-cam*.mp4").OrderBy(f=>f).Where(f=>{
     var receipt=JObject.Parse(File.ReadAllText(f+".capture.json"));
     return (int)receipt["WrittenFrames"]==frameCount&&(int)receipt["RecordFps"]==filmFps&&string.IsNullOrEmpty((string)receipt["Error"]);
    }).Take(MaxShots)).ToArray();
    string audio=main+".fx.wav";
    if(File.Exists(audio)&&File.Exists(audio+".json")){
     var fx=JObject.Parse(File.ReadAllText(audio+".json"));
     haveSound=exportSound=string.IsNullOrEmpty((string)fx["fxIssue"])&&(float?)fx["fxPeak"]>0;
    }
    manualFile=editFile=main+".cuts.json";cuts.Add(new FilmCut());
    if(File.Exists(editFile)){
     var saved=JsonConvert.DeserializeObject<FilmCut[]>(File.ReadAllText(editFile));
     if(saved!=null&&saved.Length>0&&saved.Length<=32&&saved[0]?.Frame==0&&saved.All(c=>c!=null&&ValidCut(c.Frame,c.View,c.Stretch))&&
        saved.Select(c=>c.Frame).Distinct().OrderBy(x=>x).SequenceEqual(saved.Select(c=>c.Frame))){cuts.Clear();cuts.AddRange(saved);}
    }
    compare=false;Seek(0);
   }catch(Exception e){Logger.LogWarning(e);angles=Array.Empty<string>();studioMessage=e.Message;compare=true;}
  }
  bool ValidCut(int at,int view,int stretch)=>at>=0&&at<frameCount&&view>=0&&view<angles.Length&&(stretch==1||stretch==2||stretch==4);
  void SetCut(int at,int view,int stretch){
   if(!ValidCut(at,view,stretch))throw new ArgumentException("Invalid cut");
   if(cuts.Count>=32&&!cuts.Any(c=>c.Frame==at))throw new ArgumentException("32 cuts per film. Remove a cut to continue.");
   cuts.RemoveAll(c=>c.Frame==at);cuts.Add(new FilmCut{Frame=at,View=view,Stretch=stretch});cuts.Sort((a,b)=>a.Frame.CompareTo(b.Frame));
   Atomic(editFile,cuts);
  }
  void Seek(int at){
   if(angles.Length==0||frameCount<=0)throw new InvalidOperationException("No valid video loaded");
   StopPreview();playhead=Mathf.Clamp(at,0,frameCount-1);displayAt=0;
   film=new FilmStream(FfmpegPath(),angles,playhead,filmFps);
  }
  void UpdateStudio(){
   SyncMonitor();
   PollMedia();
   if(exporting!=null&&exporting.IsCompleted){
    try{lastExport=exporting.GetAwaiter().GetResult();studioMessage="Saved "+Path.GetFileName(lastExport);}
    catch(Exception e){studioMessage=e.Message;}
    exporting=null;
   }
   if(paired){PollPair();return;}
   if(worldActive||!studioOpen||film==null||!panelVisible||labMenuOpen)return;
   if(film.Error!=null){studioMessage=film.Error;StopPreview();return;}
   if(sheet&&(!playing||Time.unscaledTime<displayAt))return;
   if(!film.Next(out var frame))return;
   if(!sheet)sheet=new Texture2D(film.Width,film.Height,TextureFormat.RGB24,false);
   sheet.LoadRawTextureData(frame);sheet.Apply(false);film.Release(frame);
   playhead=film.Frame;displayAt=Mathf.Max(displayAt,Time.unscaledTime-.04f)+(float)ActiveCut.Stretch/filmFps;
   if(playhead>=frameCount-1)playing=false;
  }
  void ExportFilm(){
   if(exporting!=null||angles.Length==0)throw new InvalidOperationException("Export unavailable");
   string output=Path.Combine(run.Folder,"film-"+DateTime.Now.ToString("HHmmssfff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".mp4");
   Atomic(output+".cuts.json",new{source=Path.GetFileName(angles[0]),filmFps,frameCount,cuts});
   exporting=FilmStream.Export(FfmpegPath(),angles,filmFps,frameCount,cuts.ToArray(),output,exportSound&&haveSound,ChartFilter());
   studioMessage="Exporting full resolution…";
  }
  void ReportStudio(){
   Atomic(Path.Combine(root,"studio.json"),new{studioOpen,paired,pairPlaying,pairCursor,frameA,frameB,pairWidth=pairedImage?pairedImage.width:0,autoEditing,findings,alignAt,aligned=CanAlign(alignAt),firstA=Anchor(run?.Result,alignAt),firstB=Anchor(baseline?.Result,alignAt),haveSound,exportSound,playing,grid,compare,playhead,frameCount,filmFps,impactMarkFrame,angles,cuts,
    preview=sheet?sheet.width:0,studioMessage,lastExport,exporting=exporting!=null,samples=run?.Samples.Count,referenceSamples=baseline?.Samples.Count});
  }
  string CameraName(int n){
   if(n==0)return "Main";
   var name=Path.GetFileNameWithoutExtension(angles[n]);
   int i=name.LastIndexOf("-cam",StringComparison.Ordinal);
   int slash=i<0?-1:name.IndexOf('-',i+4);
   return slash<0?"Angle "+(n+1):name.Substring(slash+1).Replace("-","  ·  ").Replace("Crew","Crew ");
  }
  Rect DrawAngle(Rect box,int n,bool small=false){
   float w=Mathf.Min(box.width,box.height*16/9),h=w*9/16;
   var rect=new Rect(box.center.x-w/2,box.center.y-h/2,w,h);
   GUI.DrawTextureWithTexCoords(rect,sheet,new Rect((n%film.Columns)*640f/sheet.width,(n/film.Columns+1)*360f/sheet.height,640f/sheet.width,-360f/sheet.height));
   bool current=ActiveCut.View==n;var color=routeColors[n];
   if(small){
    if(!current&&!Hot(rect))Fill(rect,new Color(0,0,0,.23f));
    Round(rect,current?color:Hot(rect)?Ink:Divider,0,current?3:1);
    Round(new Rect(rect.x+6,rect.y+6,24,21),color,4);
    Caption(new Rect(rect.x+6,rect.y+6,24,21),(n+1).ToString("00"),Depth,11,true,Middle);
    FitText(new Rect(rect.x,rect.yMax+3,rect.width,23),CameraName(n),current?color:Muted,12,current,Middle);
    if(GUI.Button(rect,GUIContent.none,GUIStyle.none))UIAction(()=>SetCut(playhead,n,ActiveCut.Stretch));
   }else{
    var badge=new Rect(rect.x+13,rect.y+13,Mathf.Clamp(72+CameraName(n).Length*7,125,205),31);
    Round(badge,Glass);
    Caption(new Rect(badge.x+10,badge.y,26,31),(n+1).ToString("00"),color,13,true);
    Fill(new Rect(badge.x+35,badge.y+8,1,15),Hover);
    Caption(new Rect(badge.x+46,badge.y,badge.width-50,31),CameraName(n),Ink,13,true);
   }
   return rect;
  }
  void Plot(Rect area,bool speed){
   if(UnityEngine.Event.current.type!=EventType.Repaint)return;
   Plate(area);
   var series=new[]{run,baseline}.Where(r=>r!=null&&r.Samples.Count>0).ToArray();
   if(series.Length==0){Caption(area,"No telemetry for this recording",Soft,15,true,Middle);return;}
   float Value(Vector3 v)=>speed?v.y:v.z;
   float origin=series.Min(r=>-Anchor(r.Result,alignAt));
   float span=Mathf.Max(.1f,series.Max(r=>r.Samples.Last().x-Anchor(r.Result,alignAt))-origin),top=Mathf.Max(1,series.Max(r=>r.Samples.Max(Value)));
   float bottom=series.Min(r=>r.Samples.Min(Value));
   if(speed){bottom=Mathf.Max(0,bottom-.5f);top+=.5f;}
   else bottom=Mathf.Min(0,bottom);
   top=Mathf.Max(bottom+.1f,top);
   var graph=new Rect(area.x+65,area.y+51,area.width-98,area.height-86);
   Caption(new Rect(area.x+17,area.y+5,140,32),speed?"Speed  /  m/s":"Load  /  G",Ink,15,true);
   for(int k=0;k<series.Length;k++){
    var info=series[k];var c=routeColors[info==run?0:1];
    float left=area.xMax-((series.Length-k)*205);
    Dot(new Vector2(left,area.y+22),4,c);
    FitText(new Rect(left+12,area.y+6,179,32),(info==run?"A":"B")+"    "+TakeStamp(info.Folder),Soft,12,true);
   }
   for(int i=0;i<=4;i++){
    float y=graph.y+graph.height*i/4;
    Fill(new Rect(graph.x,y,graph.width,1),new Color(.23f,.28f,.32f));
    Caption(new Rect(area.x+4,y-10,52,20),Mathf.Lerp(top,bottom,i/4f).ToString("0.0"),Soft,12,false,Right);
    float tick=graph.x+graph.width*i/4;Fill(new Rect(tick,graph.y,1,graph.height),Divider);
    Caption(new Rect(tick-32,graph.yMax+5,64,22),(origin+span*i/4).ToString("0.##")+" s",Soft,12,false,Middle);
   }
   for(int k=0;k<series.Length;k++){
    float offset=Anchor(series[k].Result,alignAt)+origin;
    Vector2 At(Vector3 p)=>new Vector2(graph.x+graph.width*(p.x-offset)/span,graph.yMax-graph.height*(Value(p)-bottom)/(top-bottom));
    var samples=series[k].Samples;int step=Mathf.Max(1,samples.Count/1500);
    var color=series[k]==run?routeColors[0]:routeColors[1];
    float hit=Anchor(series[k].Result,alignAt==0?1:alignAt);
    if(hit>=0&&hit-offset<=span){
     float pos=graph.x+graph.width*(hit-offset)/span;
     Fill(new Rect(pos,graph.y,1,graph.height),new Color(color.r,color.g,color.b,.55f));
     Dot(new Vector2(pos,graph.y+(k==0?0:graph.height)),4,color);
    }
    for(int n=0;n<samples.Count-1;n+=step){
     int end=Math.Min(samples.Count-1,n+step);
     int low=n,high=n;
     for(int j=n+1;j<=end;j++){if(Value(samples[j])<Value(samples[low]))low=j;if(Value(samples[j])>Value(samples[high]))high=j;}
     DrawSegment(At(samples[n]),At(samples[end]),color,2);
     if(step>1)DrawSegment(At(samples[low]),At(samples[high]),color,1);
    }
   }
  }
  static string TakeStamp(string folder){
   var name=Path.GetFileName(folder);
   return name.Length>=15&&DateTime.TryParseExact(name.Substring(0,15),"yyyyMMdd-HHmmss",CultureInfo.InvariantCulture,DateTimeStyles.None,out var when)
    ?when.ToString("dd MMM  ·  HH:mm:ss",CultureInfo.InvariantCulture):name;
  }
  void RunDetails(RunInfo info,int color){
   var t=info.Result;
   var r=GUILayoutUtility.GetRect(1,114,GUILayout.ExpandWidth(true));
   Round(r,Surface,8);var c=routeColors[color];
   FitText(new Rect(r.x+12,r.y+6,r.width-20,24),(compare?(color==0?"A    ":"B    "):"")+DisplayName(t.Vehicle),c,16,true);
   float half=r.width*.5f;
   void Stat(float x,string title,string value){
    Caption(new Rect(x,r.y+34,half-10,17),title,Soft,10,true);
    Caption(new Rect(x,r.y+51,half-10,26),value,Ink,17,true);
   }
   Stat(r.x+12,t.FirstSpeed>=0?"FIRST CONTACT":"PEAK RELATIVE",t.Contacts>0?(t.FirstSpeed>=0?t.FirstSpeed:t.ImpactSpeed).ToString("0.0")+" m/s":"—");
   Stat(r.x+half+7,"PEAK LOAD",t.PeakG.ToString("0.0")+" G");
   Fill(new Rect(r.x+12,r.y+81,r.width-24,1),Divider);
   FitText(new Rect(r.x+12,r.y+83,r.width-23,27),$"{t.DetachedParts} detached  ·  {t.RemovedParts} removed  ·  {t.Contacts} contacts",Muted,12,false);
   if(!string.IsNullOrWhiteSpace(t.FirstFailure)){
    var row=GUILayoutUtility.GetRect(1,28,GUILayout.ExpandWidth(true));
    FitText(row,(info.Audit==null?"Legacy signal    ":"First separation    ")+t.FirstFailure,Ink,13);
   }
  }
  void DrawStudio(){
   if(worldActive){DrawWorld();return;}
   panelRect=new Rect(0,0,UiW,UiH);Fill(panelRect,Depth);
   float width=Mathf.Clamp(UiW*.205f,274,325);
   HeaderBase();
   if(Underline(new Rect(250,0,104,63),"Scene",false,"left")){CloseStudio();return;}
   GUI.enabled=angles.Length>0;
   if(Underline(new Rect(366,0,101,63),"Replay",!findings&&!compare&&!grid,"replay")){EndPair();findings=compare=grid=false;}
   if(Underline(new Rect(473,0,120,63),"All views",!findings&&!compare&&grid,"camera")){EndPair();findings=compare=false;grid=true;}
   GUI.enabled=true;
   if(Underline(new Rect(599,0,102,63),"Compare",!findings&&compare)){findings=false;compare=true;playing=false;}
   GUI.enabled=HasMotion;
   if(KeyButton(new Rect(UiW-332,14,145,36),"Explore in 3D","cube"))UIAction(EnterWorld);
   GUI.enabled=!paired&&angles.Length>0&&exporting==null;
   if(KeyButton(new Rect(UiW-178,14,160,36),exporting==null?"Export MP4":"Exporting…","out",true))UIAction(ExportFilm);
   GUI.enabled=true;
   Fill(new Rect(0,64,width,UiH-64),Paper);Fill(new Rect(width,64,1,UiH-64),Divider);
   GUILayout.BeginArea(new Rect(14,73,width-28,UiH-86));
   replayScroll=GUILayout.BeginScrollView(replayScroll);
   Section("RECORDING    /    "+(runIndex+1)+" OF "+folders.Length);
   var selector=GUILayoutUtility.GetRect(1,32,GUILayout.ExpandWidth(true));
   if(KeyButton(new Rect(selector.x,selector.y,32,32),"","left"))LoadRun((runIndex+folders.Length-1)%folders.Length);
   string stamp=TakeStamp(folders[runIndex]);
   FitText(new Rect(selector.x+34,selector.y,selector.width-68,32),stamp,Ink,13,true,Middle);
   if(KeyButton(new Rect(selector.xMax-32,selector.y,32,32),"","right"))LoadRun((runIndex+1)%folders.Length);
   GUILayout.Space(9);
   if(run!=null){
    RunDetails(run,0);
    if(SceneButton(findings?"Back to studio":"Investigation report",findings)){EndPair();findings=!findings;playing=false;}
    if(findings){
     foreach(var name in tabsAudit)if(SceneButton(name,reportTab==Array.IndexOf(tabsAudit,name))){reportTab=Array.IndexOf(tabsAudit,name);findingsScroll=Vector2.zero;}
     if(SceneButton("Export recording"))UIAction(()=>{Share(JsonConvert.DeserializeObject<Scenario>(File.ReadAllText(Path.Combine(run.Folder,"scenario.json"))),run.Folder);studioMessage=exchangeNote;});
     if(File.Exists(Path.Combine(run.Folder,"report.html"))&&SceneButton("Open HTML report"))UIAction(()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(run.Folder,"report.html")){UseShellExecute=true}));
     Hint("Packages include plugin IDs. Open Files / Exchange to import.");
    }else if(compare){
     if(folders.Length>1){
      int other=CycleItem("Compare against",compareIndex,folders.Select(TakeStamp).ToArray());
      if(other!=compareIndex)UIAction(()=>{baseline=new RunInfo(folders[other]);compareIndex=other;SetAlignment(alignAt);});
      if(baseline!=null)RunDetails(baseline,1);
     }else GUILayout.Label("Complete another trial to compare.");
     DrawAlignment();
    }else if(angles.Length>0){
     EditChoice();
     DrawMediaOptions();
     Section("CUT TO CAMERA");
     var cut=ActiveCut;
     for(int n=0;n<angles.Length;n++){
      bool active=cut.View==n;
      var b=GUILayoutUtility.GetRect(1,UiH<755?32:37,GUILayout.ExpandWidth(true));b.height-=3;
      var c=routeColors[n];
      Round(b,active?Color.Lerp(Paper,c,.14f):Hot(b)?Hover:Surface,5);
      Caption(new Rect(b.x+10,b.y,29,b.height),(n+1).ToString("00"),c,12,true);
      FitText(new Rect(b.x+43,b.y,b.width-72,b.height),CameraName(n),active?c:Ink,13,active);
      if(active)Icon("check",b.xMax-17,b.center.y,c);
      if(GUI.Button(b,GUIContent.none,GUIStyle.none)){int view=n;UIAction(()=>SetCut(playhead,view,cut.Stretch));}
     }
     Section("SEGMENT SPEED");
     GUILayout.BeginHorizontal();
     foreach(int scale in new[]{1,2,4})if(SceneButton(scale==1?"1×":scale==2?"0.5×":"0.25×",cut.Stretch==scale))UIAction(()=>SetCut(playhead,cut.View,scale));
     GUILayout.EndHorizontal();
     GUILayout.BeginHorizontal();
     GUI.enabled=cut.Frame>0;if(SceneButton("Remove cut"))UIAction(()=>{cuts.Remove(cut);Atomic(editFile,cuts);});
     GUI.enabled=true;if(SceneButton("Clear edits"))UIAction(()=>{cuts.Clear();SetCut(0,0,1);});
     GUILayout.EndHorizontal();
     if(haveSound){listen=ToggleRow(listen,"Monitor effects audio");exportSound=ToggleRow(exportSound,"Export effects audio");}
     else GUILayout.Label("Video only   /   No effects track");
     if(run.Samples.Count>0)exportChart=ToggleRow(exportChart,"Burn in speed graph and peak G");
    }
    GUILayout.Space(7);
    if(KeyButton(GUILayoutUtility.GetRect(1,34,GUILayout.ExpandWidth(true)),"Open take folder","folder"))UIAction(()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(run.Folder){UseShellExecute=true}));
   }
   if(!string.IsNullOrEmpty(studioMessage))Hint(studioMessage);
   if(!string.IsNullOrEmpty(uiMessage))Hint(uiMessage,true);
   GUILayout.EndScrollView();GUILayout.EndArea();
   if(run==null){
    Caption(new Rect(width+20,UiH*.5f-20,UiW-width-40,40),"Recording unavailable",Soft,18,true,Middle);
    return;
   }
   var stage=new Rect(width+19,76,UiW-width-38,UiH-91);
   if(findings){DrawReport(stage);return;}
   if(compare&&paired){DrawPair(stage);return;}
   if(compare){
    float half=stage.height*.5f;
    Plot(new Rect(stage.x,stage.y,stage.width,half-5),true);Plot(new Rect(stage.x,stage.y+half+5,stage.width,half-5),false);
   }else if(angles.Length>0){
    float transport=UiH-139;
    stage.yMax=transport-12;
    if(sheet){
     float gap=8;
     float thumb=grid?Mathf.Min((stage.width-(angles.Length-1)*gap)/angles.Length,(stage.height*.228f)*16/9):0;
     float h=thumb*9/16;
     if(grid){
      float left=stage.center.x-(angles.Length*thumb+(angles.Length-1)*gap)/2;
      for(int n=0;n<angles.Length;n++)DrawAngle(new Rect(left+n*(thumb+gap),stage.yMax-h-23,thumb,h),n,true);
      stage.yMax-=h+34;
     }
     DrawAngle(stage,ActiveCut.View);
    }else Caption(stage,"Loading synchronized frames…",Muted,14,false,Middle);
    DrawTransport(new Rect(stage.x,transport,stage.width,139));
   }
  }
  int scrubFrame=-1;
  static string TimeCode(float t)=>$"{(int)(t/60):00}:{t%60:00.00}";
  void DrawTransport(Rect r){
   Fill(new Rect(r.x-18,r.y,r.width+37,r.height),Paper);
   Fill(new Rect(r.x-18,r.y,r.width+37,1),Divider);
   var lane=new Rect(r.x,r.y+37,r.width,34);
   int show=scrubFrame<0?playhead:scrubFrame;
   float duration=(float)frameCount/filmFps;
   int intervals=Mathf.Max(4,(int)(lane.width/110));
   for(int i=0;i<=intervals;i++){
    float tx=lane.x+lane.width*i/intervals;
    Caption(new Rect(Mathf.Clamp(tx-32,lane.x,lane.xMax-64),r.y+5,64,19),
      TimeCode(duration*i/intervals),Muted,11,false,i==0?TextAnchor.MiddleLeft:i==intervals?Right:Middle);
    Fill(new Rect(tx,r.y+25,1,10),Soft);
    if(i<intervals)for(int j=1;j<5;j++)Fill(new Rect(tx+lane.width/intervals*j/5,r.y+30,1,5),Hover);
   }
   for(int i=0;i<cuts.Count;i++){
    var cut=cuts[i];var c=routeColors[cut.View];
    int end=i+1<cuts.Count?cuts[i+1].Frame:frameCount;
    float x=lane.x+cut.Frame*lane.width/frameCount;
    var block=new Rect(x,lane.y,Mathf.Max(1,(end-cut.Frame)*lane.width/frameCount-2),lane.height);
    Round(block,Color.Lerp(Depth,c,cut==ActiveCut?.36f:.19f),4);
    Fill(new Rect(x,lane.y,block.width,3),c);
    string name=block.width>150?CameraName(cut.View):"Cam "+(cut.View+1);
    if(block.width>57)FitText(new Rect(x+8,lane.y+2,block.width-12,32),name+(block.width>104&&cut.Stretch>1?"   /   "+(1f/cut.Stretch)+"×":""),Ink,12,true);
   }
   if(impactMarkFrame>=0&&impactMarkFrame<frameCount){
    float hit=lane.x+impactMarkFrame*lane.width/frameCount;
    Fill(new Rect(hit-1,lane.y-10,2,15),Coral);Fill(new Rect(hit-1,lane.yMax-3,2,8),Coral);
    Dot(new Vector2(hit,lane.y-8),4,Coral);
   }
   float head=lane.x+show*lane.width/frameCount;
   Fill(new Rect(head-1,lane.y-8,2,14),Ink);Fill(new Rect(head-1,lane.yMax-4,2,10),Ink);
   Fill(new Rect(head-1,lane.y+6,2,lane.height-10),new Color(1,1,1,.25f));
   Round(new Rect(head-5,lane.y-9,10,8),Ink,2);
   var ev=UnityEngine.Event.current;var seek=new Rect(r.x,r.y+1,r.width,78);
   int id=GUIUtility.GetControlID(94651,FocusType.Passive,seek);
   if(ev.type==EventType.MouseDown&&seek.Contains(ev.mousePosition)&&ev.button==0){
    GUIUtility.hotControl=id;playing=false;
   }
   if(GUIUtility.hotControl==id&&(ev.type==EventType.MouseDown||ev.type==EventType.MouseDrag||ev.type==EventType.MouseUp)){
    scrubFrame=Mathf.Clamp((int)((ev.mousePosition.x-lane.x)/lane.width*frameCount),0,frameCount-1);
    if(ev.type==EventType.MouseUp){
     GUIUtility.hotControl=0;
     int dst=scrubFrame;scrubFrame=-1;
     if(dst!=playhead)UIAction(()=>Seek(dst));
    }
    ev.Use();
   }
   float y=r.y+87,mid=r.center.x;
   Caption(new Rect(r.x,y-3,196,25),TimeCode((float)show/filmFps)+"   /   "+TimeCode(duration),Ink,15,true);
   Caption(new Rect(r.x,y+20,210,19),filmFps+" FPS    ·    "+cuts.Count+" SEGMENTS",Muted,11,true);
   if(KeyButton(new Rect(mid-147,y,60,35),"−2 s"))UIAction(()=>Seek(playhead-2*filmFps));
   if(KeyButton(new Rect(mid-82,y,44,35),"","left"))UIAction(()=>Seek(playhead-1));
   if(KeyButton(new Rect(mid-33,y,66,35),"",playing?"pause":"play",true))UIAction(()=>{if(playhead==frameCount-1)Seek(0);playing=!playing;displayAt=Time.unscaledTime;});
   if(KeyButton(new Rect(mid+38,y,44,35),"","right"))UIAction(()=>Seek(playhead+1));
   if(KeyButton(new Rect(mid+87,y,60,35),"+2 s"))UIAction(()=>Seek(playhead+2*filmFps));
   GUI.enabled=impactMarkFrame>=0;
   if(KeyButton(new Rect(r.xMax-151,y,151,35),"Go to impact","target"))UIAction(()=>Seek(impactMarkFrame));
   GUI.enabled=true;
  }
 }
}
