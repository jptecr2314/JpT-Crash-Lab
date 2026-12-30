using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  string ShareDir=>Path.Combine(IsPrivateProfile?root:outputRoot,"Exchange");
  string TakesDir=>(IsPrivateProfile?Environment.GetEnvironmentVariable("NO_CRASH_TAKES"):null)??Path.Combine(outputRoot,"Takes");
  string exchangeNote="",capacityNote="",comparisonNote="";
  bool sharingOpen,capacityOpen;
  double capacityRatio;
  string[] incoming=Array.Empty<string>(),unfinished=Array.Empty<string>();int selection,clipPick;
  static string[] Assets(Scenario s)=>s.Sandbox!=null?s.Sandbox.Objects.Where(o=>o.Kind!="Block").Select(o=>o.Key).Distinct().ToArray():s.Scene==null?new[]{s.VehicleKey}:s.Scene.Planes.Select(x=>x.Key).Distinct().ToArray();
  static string[] Plugins()=>BepInEx.Bootstrap.Chainloader.PluginInfos.Select(x=>x.Key+" "+x.Value.Metadata.Version).OrderBy(x=>x).ToArray();
  static string[] Requirements(Scenario s){
   var ids=new List<string>();
   if(!string.IsNullOrWhiteSpace(s.ContentModId))ids.Add(s.ContentModId);
   if(s.Scene?.Kelly==true)ids.Add("com.chiester3105.replayMod");
   foreach(var k in Assets(s)){
    var u=LookupUnit(k);if(!u||!u.unitPrefab)continue;
    var assemblies=u.unitPrefab.GetComponentsInChildren<MonoBehaviour>(true).Where(b=>b).Select(b=>b.GetType().Assembly).Distinct().ToArray();
    foreach(var pair in BepInEx.Bootstrap.Chainloader.PluginInfos)
     if(pair.Value.Instance&&assemblies.Contains(pair.Value.Instance.GetType().Assembly)&&pair.Value.Instance.GetType()!=typeof(NativeLab))ids.Add(pair.Key);
   }
   return ids.Distinct().ToArray();
  }
  static string Compatibility(Scenario s){
   var issues=new List<string>();
   foreach(var k in Assets(s)){
    var u=LookupUnit(k);
    if(!u||!u.unitPrefab){issues.Add("Missing vehicle "+k);continue;}
    var a=u.unitPrefab.GetComponent<Aircraft>();if(!a){if(s.Scene!=null)issues.Add(k+" is not an aircraft");continue;}
    if(!u.unitPrefab.GetComponentInChildren<Rigidbody>(true))issues.Add(k+" no body on prefab");
    if(!u.unitPrefab.GetComponentInChildren<Collider>(true))issues.Add(k+" no collider on prefab");
    if(!u.unitPrefab.GetComponentInChildren<UnitPart>(true))issues.Add(k+" no parts on prefab");
    if(!a.weaponManager)issues.Add(k+" missing loadout manager");
    else try{if(s.Scene!=null){foreach(var p in s.Scene.Planes.Where(v=>v.Key==k))MakeLoadout(a,p.Loadout,false);}else MakeLoadout(a,s.Weapons,s.Equip);}
    catch(Exception e){issues.Add(k+" "+e.Message);}
   }
   if(s.Scene?.Kelly==true&&KellyType()==null)issues.Add("Kelly replay unavailable");
   foreach(var id in OptionalPlugins())issues.Add("Check overlap: "+id);
   return issues.Count==0?"No known conflicts detected. Check spawned systems separately.":string.Join(" / ",issues);
  }
  static double EstimateMiB(Scenario s){
   double seconds=s.ManualFinish?60:s.Duration;
   return seconds*s.RecordWidth*s.RecordHeight*s.RecordFps*.24*(1+(s.Scene?.Cameras.Count??0))/(8*1048576)+seconds*.19;
  }
  long availableMiB=-1;float diskNext;
  void DrawCapacity(){
   capacityOpen=FoldRow("Calibration & compatibility",capacityOpen);
   if(!capacityOpen)return;
   if(Time.realtimeSinceStartup>=diskNext){
    diskNext=Time.realtimeSinceStartup+4;
    try{availableMiB=new DriveInfo(Path.GetPathRoot(TakesDir)).AvailableFreeSpace/1048576;}catch{availableMiB=-1;}
   }
   double size=EstimateMiB(draft);
   Hint($"MP4 estimate   ~{size:0} MiB"+(draft.ManualFinish?" per minute":" per run")+(availableMiB>=0?$"   /   {availableMiB} MiB free":""));
   if(availableMiB>=0&&size>availableMiB)Hint("Estimated size exceeds free space.",true);
   if(SceneButton("Check aircraft & plugins"))UIAction(()=>capacityNote=Compatibility(draft));
   if(SceneButton("Calibrate this profile"))UIAction(()=>StartCalibration(draft));
   if(calibrating)Hint("Measuring render time and encoder capacity…");
   if(capacityNote!="")Hint(capacityNote);
  }
  bool calibrating;int probeFrames;double probeStart,probeLast;
  readonly List<double> probeCosts=new List<double>();
  Scenario calibrationTarget;
  void StartCalibration(Scenario s){
   if(calibrating||render3D!=null||state.Recording)throw new InvalidOperationException("Finish recording first.");
   capacityRatio=0;BeginBenchmark(s);calibrating=true;calibrationTarget=s;
   probeFrames=0;probeCosts.Clear();probeStart=probeLast=WallNow();capacityNote="";
  }
  void CalibrationStep(){
   if(!calibrating)return;
   double now=WallNow();
   if(busy||state.Phase=="Running"||benchKey!=BenchLabel(calibrationTarget)||!Application.isFocused&&!IsPrivateProfile){
    calibrating=false;capacityNote="Cancelled. Keep focus and settings unchanged.";return;
   }
   if(probeFrames++>1)probeCosts.Add(now-probeLast);probeLast=now;
   if(!benchmark.IsCompleted||probeFrames<30&&now-probeStart<8)return;
   calibrating=false;
   if(capacityRatio<=0||probeCosts.Count<2){capacityNote="Insufficient samples. Profile unchanged.";return;}
   var costs=probeCosts.OrderBy(v=>v).ToArray();double fps=1/Math.Max(.001,PerformanceStats.Percentile(costs,.9));
   var s=calibrationTarget;double speed=capacityRatio*s.RecordWidth*s.RecordHeight*s.RecordFps/(1920d*1080*30);
   string profile=speed>=2.8&&fps>=55?"Cinematic":speed>=1.35&&fps>=35?"Balanced":"Lightweight";
   SetProfile(s,profile);numberText.Clear();invalidNumbers.Clear();
   capacityNote=$"{profile}   /   {fps:0} FPS at p90 frame time   /   encoder {capacityRatio:0.00}×. Preview only, recheck in flight.";
   if(IsPrivateProfile)Atomic(Path.Combine(root,"calibration.json"),new{fps,capacityRatio,profile,probeFrames});
  }
  void SaveComparison(string folder,List<SeriesPoint> series){
   if(series.Count!=2||state.BatchCount!=2||!scenario.Record)return;
   var rows=series.Select(x=>{var dir=Path.Combine(Path.GetDirectoryName(takeDir),x.Take);
    var study=JObject.Parse(File.ReadAllText(Path.Combine(dir,"study.json")));
    return new{x.Take,video=(bool)JObject.Parse(File.ReadAllText(Path.Combine(dir,"scenario.json")))["Record"],median=(double?)study["medianMs"],peak=(double?)study["peakMs"]};}).ToArray();
   if(rows[0].video)return;
   comparisonNote=$"Off / on    median {rows[0].median:0.0} / {rows[1].median:0.0} ms    •    peak {rows[0].peak:0.0} / {rows[1].peak:0.0} ms";
   Atomic(Path.Combine(folder,"recording-comparison.json"),new{rows,comparisonNote,note="Video uses fixed simulation cadence. Compare wall cost, not game FPS."});
  }
  static string Esc(string t)=>System.Net.WebUtility.HtmlEncode(t??"");
  void WriteLocalReport(object observation){
   var sb=new StringBuilder("<!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>Jp.T Crash Lab</title><style>body{background:#0c131e;color:#f3f6fa;font:16px system-ui;max-width:1040px;margin:4% auto;padding:16px}h2,b{color:#ffb43e}small{color:#acc5df}table{border-collapse:collapse;width:100%}td,th{padding:9px;text-align:left;border-bottom:1px solid #273548}meter{width:110px}details{margin:24px 0}pre{overflow:auto}th{background:#192639;position:sticky;top:0}</style><b>Jp.T   /   CRASH LAB   0.7.5</b><h1>");
   sb.Append(Esc(scenario.VehicleKey)+" · "+Esc(scenario.Study)+"</h1><small>BASE GAME   /   "+Esc(scenario.Profile)+"   /   "+Esc(scenario.BuildLabel)+"</small>");
   sb.Append($"<h2>{state.PeakG:0.0} G peak · {state.Contacts} contacts · {hitches.Count} long frames logged</h2>");
   foreach(var p in audit.Planes){
    sb.Append($"<h2>P{p.Plane+1} &nbsp; {Esc(p.Key)}</h2><p>{p.Separated} loose · {p.Inherited} with parent · {p.StartMass:0} kg tracked</p>");
    sb.Append("<table><tr><th>Part<th>Parent<th>HP lost<th>Detached<th>Group</tr>");
    foreach(var n in audit.Nodes.Where(x=>x.Plane==p.Plane).OrderBy(x=>x.Detach<0?float.MaxValue:x.Detach)){
     string meter=n.InitialHp>0?$"<meter min=0 max=100 value={(int)Mathf.Clamp(100-100*n.FinalHp/n.InitialHp,0,100)}></meter> ":"";
     sb.Append($"<tr><td>{Esc(n.Name)}<td>{Esc(NameOf(audit,n.Parent))}<td>{meter}{Esc(LossText(n))}<td>{(n.Detach<0?"—":n.Detach.ToString("0.000")+" s")}<td>{Esc(NameOf(audit,n.Group))}</tr>");
    }
    sb.Append("</table>");
   }
   sb.Append("<details><summary>Measurements and slow frames</summary><pre>"+Esc(JsonConvert.SerializeObject(observation,Formatting.Indented))+"</pre></details><p>Event order is observational. A gap or a contact is not proof of a fault.</p></html>");
   File.WriteAllText(Path.Combine(takeDir,"report.html"),sb.ToString());
  }
  sealed class Manifest {
   public string Format="jpt.crashlab/1",Game,Build;
   public string[] Vehicles,Required,Loaded;
   public Scenario Plan;
  }
  static Manifest Describe(Scenario s)=>new Manifest{Plan=s.Copy(),Vehicles=Assets(s),Required=Requirements(s),Loaded=Plugins(),Game=Application.version,Build=LabIdentity.Version};
  static readonly string[] transferable={"scenario.json","investigation.json","study.json","events.json","timeline.json","body-map.json","animation.json","motion.bin","frequency.json","camera-path.json","frame-times.csv","performance-summary.json","telemetry.csv","scene-load.csv","black-box.json","diagnosis.txt"};
  static bool Allowed(string name)=>transferable.Contains(name)||System.Text.RegularExpressions.Regex.IsMatch(name,@"^take-[0-9]{9}(-cam[2-5]-P[1-6]-[A-Za-z0-9]+)?\.mp4(\.capture\.json)?$");
  string Share(Scenario s,string take=null){
   Validate(s);Directory.CreateDirectory(ShareDir);
   bool scene=take==null;
   string dest=Path.Combine(ShareDir,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+(scene?".jptscene":".jpttake"));
   var desc=Describe(s);
   if(scene)Atomic(dest,desc);
   else{
    string orig=Path.Combine(take,"manifest.json");
    if(File.Exists(orig))desc=JsonConvert.DeserializeObject<Manifest>(File.ReadAllText(orig));
    var r=JsonConvert.DeserializeObject<State>(File.ReadAllText(Path.Combine(take,"result.json")));
    r.Take=r.BatchFolder="";r.RecordingFile=Path.GetFileName(r.RecordingFile??"");r.Message=r.LastError="";
    using(var fs=File.Open(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
    using(var zip=new ZipArchive(fs,ZipArchiveMode.Create)){
     void Put(string name,object value){using(var w=new StreamWriter(zip.CreateEntry(name).Open()))w.Write(JsonConvert.SerializeObject(value));}
     Put("manifest.json",desc);Put("result.json",r);
     foreach(string src in Directory.GetFiles(take)){
      string n=Path.GetFileName(src);if(!Allowed(n))continue;
      using(var input=File.OpenRead(src))using(var output=zip.CreateEntry(n,System.IO.Compression.CompressionLevel.Fastest).Open())input.CopyTo(output);
     }
    }
   }
   exchangeNote="Saved "+Path.GetFileName(dest);RefreshExchange();return dest;
  }
  static T ReadLimited<T>(Stream input){
   using(var reader=new JsonTextReader(new StreamReader(input)){MaxDepth=48})
    return JsonSerializer.Create(new JsonSerializerSettings{TypeNameHandling=TypeNameHandling.None,MaxDepth=48}).Deserialize<T>(reader);
  }
  string CheckManifest(Manifest m,bool scene){
   if(m?.Plan==null||m.Format!="jpt.crashlab/1")throw new IOException("Unknown package.");
   Validate(m.Plan);
   var missing=Assets(m.Plan).Where(k=>!LookupUnit(k)).ToArray();
   var mods=(m.Required??Array.Empty<string>()).Where(k=>!HasPlugin(k)).ToArray();
   if(scene&&missing.Length>0)throw new IOException("Missing aircraft: "+string.Join(", ",missing)+"   "+string.Join(", ",mods));
   if(scene&&m.Plan.Scene!=null)CheckScene(m.Plan.Scene);
   return (missing.Length==0?"":" Missing models: "+string.Join(", ",missing))+(mods.Length==0?"":" Check plugins: "+string.Join(", ",mods))+
    (m.Game==Application.version?"":" Game version differs.")+(scene?" "+Compatibility(m.Plan):"");
  }
  string ImportShare(string file){
   if(busy||batchActive||state.Phase=="Running")throw new IOException("Finish the current run first.");
   if(!File.Exists(file)||new FileInfo(file).Length>2147483648L)throw new IOException("Missing package or over 2 GiB.");
   if(file.EndsWith(".jptscene",StringComparison.OrdinalIgnoreCase)){
    if(new FileInfo(file).Length>1048576)throw new IOException("Scene is too large.");
    var m=ReadLimited<Manifest>(File.OpenRead(file));var check=CheckManifest(m,true);
    draft=m.Plan;if(draft.Scene==null&&panelTab==6){panelTab=4;mapOpen=false;}selectedPlane=selectedPoint=0;undo=null;numberText.Clear();invalidNumbers.Clear();InvalidatePlan();
    return exchangeNote="Draft loaded."+check;
   }
   using(var fs=File.OpenRead(file))using(var zip=new ZipArchive(fs,ZipArchiveMode.Read)){
    var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    if(zip.Entries.Count>64||zip.Entries.Sum(e=>e.Length)>2147483648L)throw new IOException("Recording too large.");
    foreach(var e in zip.Entries){
     if(!names.Add(e.FullName)||(!Allowed(e.FullName)&&e.FullName!="manifest.json"&&e.FullName!="result.json")||
       e.FullName.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
       (e.FullName.EndsWith(".json")&&e.Length>33554432)||
       ((e.FullName=="manifest.json"||e.FullName=="result.json")&&e.Length>1048576))
      throw new IOException("Unexpected or oversized recording entry.");
    }
    if(!names.Contains("manifest.json")||!names.Contains("result.json"))throw new IOException("Incomplete recording");
    var info=ReadLimited<Manifest>(zip.GetEntry("manifest.json").Open());
    var note=CheckManifest(info,false);
    var r=ReadLimited<State>(zip.GetEntry("result.json").Open());
    if(r==null||r.Phase!="Complete"||r.RecordingFile!=Path.GetFileName(r.RecordingFile??""))throw new IOException("Invalid result.");
    string dir=Path.Combine(TakesDir,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-shared-"+Guid.NewGuid().ToString("N").Substring(0,8));
    if(Directory.Exists(dir))throw new IOException("Recording folder already in use.");
    Directory.CreateDirectory(dir);
    foreach(var e in zip.Entries){
     if(e.FullName=="result.json")continue;
     using(var stream=e.Open())using(var outFile=File.Open(Path.Combine(dir,e.FullName),FileMode.CreateNew,FileAccess.Write)){
      var buffer=new byte[65536];long total=0;int n;
      while((n=stream.Read(buffer,0,buffer.Length))>0){total+=n;if(total>e.Length)throw new IOException("Length mismatch");outFile.Write(buffer,0,n);}
      if(total!=e.Length)throw new IOException("Truncated package.");
     }
    }
    r.Take=dir;r.BatchFolder="";r.RecordingFile=string.IsNullOrEmpty(r.RecordingFile)?"":Path.Combine(dir,r.RecordingFile);
    if(File.Exists(Path.Combine(dir,"diagnosis.txt")))File.WriteAllText(Path.Combine(dir,"report.html"),"<!doctype html><meta charset=utf-8><title>Jp.T Crash Lab</title><pre>"+Esc(File.ReadAllText(Path.Combine(dir,"diagnosis.txt")))+"</pre>");
    Atomic(Path.Combine(dir,"result.json"),r);exchangeNote="Imported into Replay."+note;return dir;
   }
  }
  static bool DamagedRecording(string p){
   try{
    if(!File.Exists(p+".capture.json"))return true;
    var receipt=JObject.Parse(File.ReadAllText(p+".capture.json"));
    return !string.IsNullOrEmpty((string)(receipt["error"]??receipt["Error"]))||
     (int?)(receipt["writtenFrames"]??receipt["WrittenFrames"])==0;
   }catch{return true;}
  }
  void RefreshExchange(){
   Directory.CreateDirectory(ShareDir);selection=clipPick=0;
   incoming=Directory.GetFiles(ShareDir,"*.jpt*").Where(f=>f.EndsWith(".jptscene")||f.EndsWith(".jpttake")).OrderByDescending(f=>f).ToArray();
   unfinished=Directory.Exists(TakesDir)?Directory.GetDirectories(TakesDir).OrderByDescending(f=>f).Take(120).SelectMany(f=>Directory.GetFiles(f,"take-*.mp4"))
    .Where(DamagedRecording).ToArray():Array.Empty<string>();
  }
  void DrawExchange(){
   sharingOpen=FoldRow("Exchange & recovery",sharingOpen);if(!sharingOpen)return;
   Hint("Local files only. Packages list loaded plugin IDs. Import trusted recordings only.");
   GUILayout.BeginHorizontal();
   if(SceneButton("Open folder"))UIAction(()=>{RefreshExchange();System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ShareDir){UseShellExecute=true});});
   if(SceneButton("Refresh list"))UIAction(RefreshExchange);GUILayout.EndHorizontal();
   if(SceneButton("Export current preset / scene"))UIAction(()=>{if(invalidNumbers.Count>0)throw new IOException("Check the highlighted fields.");Share(draft);});
   if(incoming.Length>0){
    selection=CycleItem("Package",selection,incoming.Select(Path.GetFileName).ToArray());
    if(SceneButton("Import selected"))UIAction(()=>ImportShare(incoming[selection]));
   }
   if(unfinished.Length>0){
    clipPick=CycleItem("Partial",clipPick,unfinished.Select(Path.GetFileName).ToArray());
    if(SceneButton("Recover video fragments"))UIAction(()=>Recover(unfinished[clipPick]));
   }
   Hint(exchangeNote+" "+mediaStatus);
  }
 }
}
