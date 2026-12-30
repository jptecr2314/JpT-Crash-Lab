using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // Synchronized source videos share one decoder clock. Each file starts at
  // its own event index; only the overlap is available for playback.
  FilmStream pairReader;
  Texture2D pairedImage;
  bool paired,pairPlaying;
  int frameA,frameB,pairCursor,pairLow,pairHigh,pairSeek=-1;
  float nextPairFrame;
  static int SourceFrame(RunInfo info,int anchor){
   var a=info?.Audit;
   if(a==null)return -1;
   return anchor==0?0:anchor==1?a.ContactFrame:anchor==2?a.DamageFrame:a.DetachFrame;
  }
  static void ReadSource(RunInfo info){
   var name=Path.GetFileName(info.Result.RecordingFile??"");
   if(!name.StartsWith("take-")||!name.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return;
   var file=Path.Combine(info.Folder,name);if(!File.Exists(file)||!File.Exists(file+".capture.json"))return;
   var receipt=JObject.Parse(File.ReadAllText(file+".capture.json"));
   if(!string.IsNullOrEmpty((string)receipt["error"]))return;
   info.N=(int)receipt["writtenFrames"];info.Fps=(int)receipt["captureFps"];info.Video=file;
  }
  bool PairAvailable(){
   if(run?.Video==null||baseline?.Video==null||filmFps<10||filmFps!=baseline.Fps||baseline.Folder==run.Folder)return false;
   int a=SourceFrame(run,alignAt),b=SourceFrame(baseline,alignAt);
   return a>=0&&a<run.N&&b>=0&&b<baseline.N;
  }
  void EndPair(){
   pairReader?.Dispose();pairReader=null;paired=pairPlaying=false;
   if(pairedImage)UnityEngine.Object.Destroy(pairedImage);pairedImage=null;pairSeek=-1;
  }
  void StartPair(int offset){
   if(!PairAvailable()){EndPair();return;}
   frameA=SourceFrame(run,alignAt);frameB=SourceFrame(baseline,alignAt);
   pairLow=-Math.Min(frameA,frameB);pairHigh=Math.Min(run.N-frameA,baseline.N-frameB)-1;
   offset=Mathf.Clamp(offset,pairLow,pairHigh);
   EndPair();playing=false;compare=true;findings=false;nextPairFrame=0;
   pairReader=new FilmStream(FfmpegPath(),new[]{run.Video,baseline.Video},offset-pairLow,filmFps,
     new[]{frameA+offset,frameB+offset});
   pairCursor=offset;paired=true;
  }
  void PollPair(){
   if(!paired||!studioOpen||worldActive||!panelVisible||labMenuOpen)return;
   if(pairReader.Error!=null){studioMessage=pairReader.Error;EndPair();return;}
   if(pairedImage&&(!pairPlaying||Time.unscaledTime<nextPairFrame))return;
   if(!pairReader.Next(out var pixels))return;
   if(!pairedImage)pairedImage=new Texture2D(pairReader.Width,pairReader.Height,TextureFormat.RGB24,false);
   pairedImage.LoadRawTextureData(pixels);pairedImage.Apply(false);pairReader.Release(pixels);
   pairCursor=pairReader.Frame+pairLow;
   nextPairFrame=Time.unscaledTime+1f/filmFps;
   if(pairCursor>=pairHigh)pairPlaying=false;
  }
  void DrawPair(Rect area){
   Plate(area);
   string anchor=alignNames[alignAt].ToUpperInvariant();
   Caption(new Rect(area.x+18,area.y+10,area.width-36,35),"A  /  B    ·    "+anchor+"    ·    SOURCE VIDEO",Mint,14,true);
   float w=(area.width-36)/2,h=w*9/16;
   for(int k=0;k<2;k++){
    var r=new Rect(area.x+12+k*(w+12),area.center.y-h/2-25,w,h);
    if(pairedImage)GUI.DrawTextureWithTexCoords(r,pairedImage,new Rect(.5f*k,1,.5f,-1));
    else Caption(r,"Loading…",Soft,14,false,Middle);
    string label=(k==0?"A   ":"B   ")+TakeStamp(k==0?run.Folder:baseline.Folder)+"   /   Frame "+((k==0?frameA:frameB)+pairCursor);
    FitText(new Rect(r.x+3,r.yMax+4,w-6,30),label,routeColors[k],14,true,Middle);
   }
   float y=area.yMax-102;
   if(pairLow<pairHigh){
    float v=GUI.HorizontalSlider(new Rect(area.x+20,y,area.width-40,16),pairSeek<0?pairCursor:pairSeek+pairLow,pairLow,pairHigh);
    if(Mathf.Abs(v-pairCursor)>.01f||pairSeek>=0)pairSeek=Mathf.RoundToInt(v)-pairLow;
    if(pairSeek>=0&&GUIUtility.hotControl==0)UIAction(()=>StartPair(pairSeek+pairLow));
   }
   Caption(new Rect(area.x+16,y+31,176,34),$"{pairCursor/(float)filmFps:+0.000;-0.000;0.000} s   ·   {filmFps} FPS",Soft,14,true);
   float x=area.center.x;
   if(KeyButton(new Rect(x-112,y+31,48,35),"","left"))UIAction(()=>StartPair(pairCursor-1));
   if(KeyButton(new Rect(x-55,y+31,110,35),pairPlaying?"Pause":"Play",pairPlaying?"pause":"play",true))
    UIAction(()=>{if(pairCursor==pairHigh)StartPair(pairLow);pairPlaying=!pairPlaying;});
   if(KeyButton(new Rect(x+64,y+31,48,35),"","right"))UIAction(()=>StartPair(pairCursor+1));
   if(KeyButton(new Rect(area.xMax-164,y+31,146,35),"Go to "+alignNames[alignAt].ToLowerInvariant()))UIAction(()=>StartPair(0));
  }
  static readonly string[] alignNames={"Release","Contact","Damage","Separation"};
  int alignAt,reviewPlane;
  bool findings,autoEditing;
  Vector2 findingsScroll;
  string manualFile;
  static float Anchor(State result,int at){
   if(result==null)return -1;
   return at==1?result.FirstContactTime:at==2?result.FirstDamageTime:at==3?result.FirstDetachTime:0;
  }
  static string Stamp(float seconds)=>seconds<0?"—":seconds.ToString("0.000")+" s";
  static string Meters(float distance)=>distance<0?"—":distance.ToString("0.0")+" m";
  bool CanAlign(int at)=>run!=null&&Anchor(run.Result,at)>=0&&(baseline==null||Anchor(baseline.Result,at)>=0);
  void SetAlignment(int at){
   alignAt=CanAlign(at)?at:0;
   if(paired)UIAction(()=>StartPair(0));
  }
  void DrawAlignment(){
   GUILayout.BeginHorizontal();
   if(SceneButton("Charts",!paired)&&paired)EndPair();
   GUI.enabled=PairAvailable();
   if(SceneButton("A / B video",paired)&&!paired)UIAction(()=>StartPair(0));
   GUI.enabled=true;GUILayout.EndHorizontal();
   Section("SYNC TO");
   for(int i=0;i<4;i+=2){
    GUILayout.BeginHorizontal();
    for(int k=i;k<i+2;k++){
     GUI.enabled=CanAlign(k);
     if(SceneButton(alignNames[k],alignAt==k))SetAlignment(k);
    }
    GUI.enabled=true;GUILayout.EndHorizontal();
   }
   Hint(paired?"Source frames, aligned at the selected event. Playback follows recorded video time.":"Video needs two different takes at the same FPS with this event recorded.");
  }
  static List<FilmCut> SuggestCuts(string[] names,int fps,int frames,int hit){
   int Find(params string[] terms){
    for(int i=0;i<names.Length;i++)if(terms.Any(term=>names[i].IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))return i;
    return -1;
   }
   var result=new List<FilmCut>{new FilmCut()};
   int inside=Find("Pilot","Crew","Cockpit"),outside=Find("Impact","Ground","Wing","Placed"),wide=Find("Overhead","Far","Orbit","Chase");
   void Add(int frame,int view,int rate){
    if(frame<0||frame>=frames||view<0||view>=names.Length)return;
    if(result.Last().Frame==frame)result.RemoveAt(result.Count-1);
    if(result.Count==0||result.Last().View!=view||result.Last().Stretch!=rate)
     result.Add(new FilmCut{Frame=frame,View=view,Stretch=rate});
   }
   if(hit<0||hit>=frames){
    Add(frames/3,inside>=0?inside:outside,1);
    Add(2*frames/3,wide>=0?wide:0,1);
   }else{
    int lead=Math.Max(fps/3,hit-fps*2),slow=Math.Max(0,hit-fps/3);
    if(lead<slow)Add(lead,inside,1);
    Add(slow,outside<0?0:outside,4);
    Add(hit+fps/2,wide<0?0:wide,1);
   }
   return result;
  }
  void SwitchEdit(bool automatic){
   if(angles.Length==0)return;
   var file=automatic?manualFile+".auto.json":manualFile;
   List<FilmCut> plan;
   if(File.Exists(file)){
    plan=JsonConvert.DeserializeObject<List<FilmCut>>(File.ReadAllText(file));
    if(plan==null||plan.Count<1||plan.Count>32||plan[0]?.Frame!=0||
     plan.Any(c=>c==null||!ValidCut(c.Frame,c.View,c.Stretch))||
     !plan.Select(c=>c.Frame).Distinct().OrderBy(i=>i).SequenceEqual(plan.Select(c=>c.Frame)))throw new IOException("Incomplete edit list");
   }else if(automatic){
    var a=run.Audit;
    int mark=impactMarkFrame;
    if(a!=null)mark=new[]{a.ContactFrame,a.DamageFrame,a.DetachFrame}.Where(f=>f>=0&&f<frameCount).DefaultIfEmpty(-1).Min();
    plan=SuggestCuts(Enumerable.Range(0,angles.Length).Select(CameraName).ToArray(),filmFps,frameCount,mark);
    Atomic(file,plan);
   }else plan=new List<FilmCut>{new FilmCut()};
   cuts.Clear();cuts.AddRange(plan);editFile=file;autoEditing=automatic;
   studioMessage=automatic?"Editing a separate automatic cut. Your original edit is saved.":"Manual edit restored.";
   playing=false;Seek(0);
  }
  void EditChoice(){
   Section("EDIT VERSION");
   GUILayout.BeginHorizontal();
   if(SceneButton("Manual",!autoEditing)&&autoEditing)UIAction(()=>SwitchEdit(false));
   if(SceneButton("Auto cut",autoEditing)&&!autoEditing)UIAction(()=>SwitchEdit(true));
   GUILayout.EndHorizontal();
   if(autoEditing)Hint("Separate edit   /   cuts and export use this version.");
  }
  static void ReadData(RunInfo info){
   string path=Path.Combine(info.Folder,"investigation.json");
   if(!File.Exists(path))return;
   try{
    ReadSource(info);
    var a=JsonConvert.DeserializeObject<Investigation>(File.ReadAllText(path));
    if(a?.Planes?.Count>0&&a.Nodes!=null&&a.Crew!=null&&a.Effects!=null)info.Audit=a;
    path=Path.Combine(info.Folder,"black-box.json");
    if(File.Exists(path)){
     var b=JObject.Parse(File.ReadAllText(path));
     info.Trigger=(float)b["trigger"];info.BoxSamples=b["samples"].Count();
    }
    path=Path.Combine(info.Folder,"performance-summary.json");
    if(File.Exists(path)){
     ReadFrames(info);var perf=JObject.Parse(File.ReadAllText(path));
     info.P99=(double?)perf["overall"]?["p99Ms"]??0;
     info.Worst=(double?)perf["overall"]?["maxMs"]??0;
    }
   }catch(Exception){info.ReadError=true;}
  }
  void DrawReport(Rect area){
   Plate(area);
   var a=run.Audit;
   if(a==null){Caption(area,run.ReadError?"Investigation file unavailable":"This older take has no structural report.",Soft,16,true,Middle);return;}
   var top=new Rect(area.x+17,area.y+10,area.width-34,35);
   reviewPlane=Mathf.Clamp(reviewPlane,0,a.Planes.Count-1);var p=a.Planes[reviewPlane];
   if(KeyButton(new Rect(top.x,top.y,96,32),"P"+(reviewPlane+1)+"   /   "+a.Planes.Count+"   ›")){
    reviewPlane=(reviewPlane+1)%a.Planes.Count;findingsScroll=Vector2.zero;
   }
   FitText(new Rect(top.x+112,top.y,top.width-276,32),DisplayName(p.Key),Ink,17,true);
   Caption(new Rect(top.xMax-162,top.y,162,32),"BASE GAME   /   "+a.Version,Mint,12,true,Right);
   GUILayout.BeginArea(new Rect(area.x+16,area.y+52,area.width-32,area.height-66));
   findingsScroll=GUILayout.BeginScrollView(findingsScroll);
   void Line(string title,string value,string detail,Color ink){
    var row=GUILayoutUtility.GetRect(1,34,GUILayout.ExpandWidth(true));
    Fill(new Rect(row.x,row.yMax-1,row.width,1),Divider);
    FitText(new Rect(row.x+4,row.y,row.width*.29f-6,32),title,Soft,13,true);
    FitText(new Rect(row.x+row.width*.29f,row.y,row.width*.27f-6,32),value,ink,14,true);
    FitText(new Rect(row.x+row.width*.56f,row.y,row.width*.44f-6,32),detail,Ink,13);
   }
   var nodes=a.Nodes.Where(v=>v.Plane==p.Plane).ToArray();
   if(reportTab!=0){ReportPage(p,nodes,Line);GUILayout.EndScrollView();GUILayout.EndArea();return;}
   Section("EVENTS   /   PHYSICAL TIME");
   void Hit(string name,TraceHit h){
    if(h==null)Line(name,"—","No collision recorded",Soft);
    else Line(name,Stamp(h.At)+"   ·   "+h.Speed.ToString("0.00")+" m/s",(nodes.FirstOrDefault(n=>n.Id==h.Id)?.Name??"?")+" / "+h.Other,Mint);
   }
   Hit("First contact",p.First);Hit("Peak relative speed",p.Fastest);
   if(p.First!=null){
    var h=p.First;
    Line("Contact angle",h.Angle<0?"—":h.Angle.ToString("0.0")+"° to surface",$"{h.Descent:0.0} m/s down   ·   {h.Bank:0}° bank   ·   {h.Pitch:0}° pitch",Ink);
   }
   void First(string title,Func<NodeLog,float> get,Color tone){
    var matches=nodes.Where(v=>get(v)>=0).OrderBy(get).ToArray();var n=matches.FirstOrDefault();
    Line(title,n==null?"—":Stamp(get(n))+"   ·   "+matches.Length+(matches.Length==1?" part":" parts"),n?.Name??"No observation",tone);
   }
   First("Damage",v=>v.Damage,routeColors[1]);First("Joint notice",v=>v.Joint,routeColors[2]);
   First("Own mount broken",v=>v.Break,Coral);First("Separation",v=>v.Detach,Coral);First("Removed",v=>v.Removed,Muted);
   Section("WRECKAGE   /   END OF TAKE");
   Line("Connected groups",p.Groups.Count.ToString(),$"{p.Inherited} detached with parent   ·   {p.UnknownLinks} unresolved",Mint);
   Line("Tracked mass",$"{p.StartMass-p.MissingMass:0} / {p.StartMass:0} kg",$"{p.MissingMass:0} kg removed   ·   original part masses",Ink);
   Line("Spread (RMS)",Meters(p.Spread),"Contact to largest group on map   "+Meters(p.Travel),Ink);
   foreach(var g in p.Groups)Line(g.Name,g.Count+" parts   ·   "+g.Percent.ToString("0.0")+"%",$"E {g.Center[0]:0}   N {g.Center[2]:0}   ASL {g.Center[1]:0} m",Ink);
   Section("CREW   /   NATIVE STATUS");
   if(!a.Crew.Any(c=>c.Plane==p.Plane))Hint("No pilot records for this vehicle.");
   foreach(var c in a.Crew.Where(c=>c.Plane==p.Plane)){
    string status=!c.Present?"Unavailable":c.Dead>=0?"Lost "+Stamp(c.Dead):c.Removed>=0?"Untracked":c.Ejected>=0?"Ejected":"Aboard";
    Line("Seat "+(c.Seat+1),status,"Ejection "+Stamp(c.Ejected)+"   /   Removed "+Stamp(c.Removed),c.Dead>=0?Coral:Mint);
   }
   Section("RECORDER   /   PRIMARY AIRCRAFT P"+(a.Primary+1));
   Line("Contacts",a.Contacts.ToString("N0"),a.ZeroImpulse.ToString("N0")+" with zero impulse",Ink);
   Line("Black box",run.BoxSamples+" samples",a.BlackBox?(run.Trigger<0?"Last 15 seconds":"Trigger "+Stamp(run.Trigger)):"Disabled",Ink);
   Line("Frame intervals",run.P99>0?$"P99 {run.P99:0.0} ms":"—",run.Worst>0?$"Max {run.Worst:0.0} ms   ·   includes recording":"Not available",Ink);
   if(a.External?.Length>0)Hint("Other plugins detected: "+string.Join(", ",a.External));
   Hint("Groups follow recorded parent links. A joint notice alone does not prove a break. Crew and motion refer to observed game objects.");
   Section("PART INDEX   /   FINAL STATE");
   foreach(var v in nodes){
    int k=LensState(v,float.MaxValue);
    var place=v.End==null?"Position unavailable":$"E {v.End[0]:0}   N {v.End[2]:0}   ASL {v.End[1]:0} m";
    Line(v.Name,v.Removed>=0?"Removed":lensLabels[k],place,lensColors[k]);
   }
   GUILayout.EndScrollView();GUILayout.EndArea();
  }
 }
}
