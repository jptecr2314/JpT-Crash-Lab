using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // Public transport is deliberately separate from private regression commands.
  // The player grants access only to the active offline lab, never to the menu.
  string agentDir,agentSession,agentHome;
  float agentDue,agentBeat;
  sealed class Job {
   public string Id,Action,Path;
   public Task<string> Movie;
   public bool Batch;
   public readonly List<string> Takes=new List<string>();
  }
  Job agentRun,agentPhoto,agentMovie;
  readonly Dictionary<string,string> agentTakes=new Dictionary<string,string>();
  readonly Dictionary<string,Scenario> agentPlans=new Dictionary<string,Scenario>();
  void AgentToggle(Rect r){
   bool on=agentDir!=null;
   if(KeyButton(r,on?"Agents   /   ON":"Agents   /   Off",null,on,false,Good))
    UIAction(()=>SetAgentAccess(!on));
   if(Hot(r))hoverText=on?"Disable local requests. Current physics will continue.":"Allow local programs to run tests and read results until you switch off or leave this lab.";
  }
  void SetAgentAccess(bool on){
   if(on==(agentDir!=null))return;
   if(on){
    RequireActiveLab();
    if(!ready||labMenuOpen)throw new InvalidOperationException("Open the offline lab first");
    agentHome=IsPrivateProfile?Path.Combine(root,"Agent"):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"JpT-Crash-Lab");
    agentSession=Guid.NewGuid().ToString("N");
    string dir=Path.Combine(agentHome,agentSession);
    Directory.CreateDirectory(Path.Combine(dir,"in"));Directory.CreateDirectory(Path.Combine(dir,"out"));
    agentDir=dir;agentDue=agentBeat=0;
    try{PublishAgent(true);}catch{agentDir=null;throw;}
   }else{
    foreach(var j in new[]{agentRun,agentPhoto,agentMovie})if(j!=null)
     try{Reply(j.Id,"disconnected",null,"Access ended. Check the lab before retrying.");}catch(IOException){}
    try{PublishAgent(false);}catch(Exception ex){Logger.LogWarning(ex.Message);}
    agentRun=agentMovie=agentPhoto=null;agentPlans.Clear();agentTakes.Clear();agentDir=null;
   }
  }
  static long Epoch()=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
  void PublishAgent(bool enabled){
   var info=new{version=LabIdentity.Version,protocol=1,session=agentSession,enabled,pid=state.Pid,heartbeat=Epoch()};
   Atomic(Path.Combine(agentDir,"session.json"),info);
   var active=Path.Combine(agentHome,"active.json");
   if(enabled||File.Exists(active)&&(string)JObject.Parse(File.ReadAllText(active))["session"]==agentSession)Atomic(active,info);
  }
  void Reply(string id,string status,object result=null,string error=null){
   Atomic(Path.Combine(agentDir,"out",id+".json"),new{id,session=agentSession,status,result,error});
  }
  void PollAgents(){
   if(agentDir==null)return;
   if(!labActive||!ready||closing||GameManager.gameState!=GameState.SinglePlayer){SetAgentAccess(false);return;}
   float now=Time.realtimeSinceStartup;
   if(now<agentDue)return;
   agentDue=now+.10f;
   try{
    if(now>=agentBeat){PublishAgent(true);agentBeat=now+3;}
    CompleteJobs();
    foreach(var file in Directory.EnumerateFiles(Path.Combine(agentDir,"in"),"*.json").Take(6)){
     string id=Path.GetFileNameWithoutExtension(file);
     if(!Guid.TryParseExact(id,"N",out var guid)||guid.ToString("N")!=id)continue;
     string receipt=Path.Combine(agentDir,"out",id+".json");
     if(File.Exists(receipt)){File.Delete(file);continue;}
     try{
      // Claim the id durably before starting any side effects.
      Reply(id,"accepted");
      var fi=new FileInfo(file);
      if((fi.Attributes&FileAttributes.ReparsePoint)!=0||fi.Length>262144)throw new ArgumentException("Invalid request file");
      JObject request;
      using(var sr=new StreamReader(file))
      using(var jr=new JsonTextReader(sr){MaxDepth=22,DateParseHandling=DateParseHandling.None}){
       request=JObject.Load(jr);if(jr.Read())throw new ArgumentException("Only one JSON object per request");
      }
      if((string)request["session"]!=agentSession||(string)request["id"]!=id||(long?)request["expires"] is not long expiry||expiry<Epoch()||expiry>Epoch()+120)
       throw new ArgumentException("Expired or mismatched request");
      if(!(request["arguments"] is JObject args))throw new ArgumentException("Supply arguments as an object");
      var data=AgentCommand(id,(string)request["name"],args);
      if(data!=null)Reply(id,"completed",data);
      else Reply(id,"running",new{phase=state.Phase});
     }catch(Exception e){Reply(id,"failed",null,e.GetBaseException().Message);}
     File.Delete(file);
    }
   }catch(IOException){/* A reader may briefly hold an atomic receipt open. */}
   catch(Exception e){Logger.LogWarning("Agent access closed: "+e.Message);SetAgentAccess(false);}
  }
  void RegisterAgentTake(){
   if(agentDir==null||state.Phase!="Complete")return;
   string name=Path.GetFileName(takeDir);
   agentTakes[name]=takeDir;
   if(agentRun!=null&&!agentRun.Takes.Contains(name))agentRun.Takes.Add(name);
  }
  void CompleteJobs(){
   if(agentRun!=null&&!busy&&!batchActive){
    var job=agentRun;
    string failure=null;
    if(state.Phase=="Error"||state.Phase=="Complete"&&!string.IsNullOrEmpty(state.LastError))failure=state.LastError;
    bool cancelled=state.Phase=="Cancelled"||job.Batch&&batchCancel;
    bool armed=job.Action=="prepare";
    if(cancelled||failure!=null||armed&&state.Phase=="Armed"||!armed&&state.Phase=="Complete"){
     if(!cancelled&&failure==null&&!armed&&job.Takes.Count!=(job.Batch?state.BatchCount:1))failure="Incomplete result files";
     if(job.Batch&&failure==null&&!cancelled){
      var batch=JObject.Parse(File.ReadAllText(Path.Combine(state.BatchFolder,"batch.json")));
      if((string)batch["status"]!="Complete"||(int)batch["completed"]!=job.Takes.Count)failure="Incomplete batch";
     }
     Reply(job.Id,cancelled?"cancelled":failure!=null?"failed":"completed",new{phase=state.Phase,takes=job.Takes,
      take=armed?Path.GetFileName(takeDir):job.Takes.LastOrDefault(),batch=job.Batch?state.BatchFolder:null,physics="Base",
      parts=state.Parts,damaged=state.DamagedParts,detached=state.DetachedParts,contacts=state.Contacts},failure);
     agentRun=null;
    }
   }
   if(agentPhoto!=null&&pendingCapture==null){
    var path=agentPhoto.Path;
    if(File.Exists(path)&&File.Exists(path+".capture.json"))Reply(agentPhoto.Id,"completed",new{file=path});
    else Reply(agentPhoto.Id,"failed",null,"Capture failed");
    agentPhoto=null;
   }
   if(agentMovie!=null&&agentMovie.Movie.IsCompleted){
    var task=agentMovie.Movie;
    if(task.IsFaulted||task.IsCanceled)Reply(agentMovie.Id,"failed",null,task.Exception?.GetBaseException().Message??"Cancelled");
    else Reply(agentMovie.Id,"completed",new{file=task.Result});
    agentMovie=null;
   }
  }
  static readonly JsonSerializerSettings AgentSettings=new JsonSerializerSettings{
   MissingMemberHandling=MissingMemberHandling.Error,TypeNameHandling=TypeNameHandling.None,MaxDepth=22,MetadataPropertyHandling=MetadataPropertyHandling.Ignore};
  static T AgentRead<T>(JToken token){
   if(!(token is JObject))throw new ArgumentException("Expected an object");
   return JsonConvert.DeserializeObject<T>(token.ToString(Formatting.None),AgentSettings);
  }
  Scenario AgentScenario(JObject args){
   var s=new Scenario{VehicleKey="SmallFighter1",AutoSlow=false,Duration=5,RecordWidth=1280,RecordHeight=720};
   if(args["scenario_id"]!=null){
    if(!agentPlans.TryGetValue((string)args["scenario_id"],out var saved))throw new ArgumentException("Unknown scenario id");
    s=saved.Copy();
   }
   if(args["aircraft"]!=null){
    s.VehicleKey=(string)args["aircraft"];
    if(s.Study=="Crossing aircraft")BuildCrossing(s);
   }
   if(args["template"]!=null){
    string template=(string)args["template"];
    if(!templates.Contains(template))throw new ArgumentException("Unknown template. See capabilities.");
    ApplyTemplate(s,template);
   }
   if(args["settings"]!=null){
    if(!(args["settings"] is JObject values))throw new ArgumentException("Use a settings object");
    string[] supported={"Altitude","SpeedKmh","Pitch","Yaw","Descent","Roll","X","Z","Fuel","Throttle","EngineOn","GearDown","TimeScale","Duration",
     "CameraMode","CameraX","CameraY","CameraZ","Record","RecordWidth","RecordHeight","RecordFps","BuildLabel","Environment","Failure","FailureAt","FailureIndex",
     "AutoSlow","PhysicsPreference","Equip","Weapons","LiveryIndex","CollisionAngle","Scene","Profile","MissileKey","MissileEnabled","MissileDistance","MissileDelay","MissileBearing","MissileFromGround"};
    foreach(var prop in values.Properties())if(!supported.Contains(prop.Name)||prop.Value.Type==JTokenType.Null)throw new ArgumentException("Unsupported or null setting: "+prop.Name);
    if(values["Profile"]!=null)SetProfile(s,(string)values["Profile"]);
    JsonConvert.PopulateObject(values.ToString(Formatting.None),s,new JsonSerializerSettings{ObjectCreationHandling=ObjectCreationHandling.Replace,MissingMemberHandling=MissingMemberHandling.Error,TypeNameHandling=TypeNameHandling.None});
    if(s.Study=="Crossing aircraft"&&values["Scene"]==null)BuildCrossing(s);
   }
   if(s.Scene!=null){
    ValidateScene(s.Scene);
    if(s.Scene.Kelly||s.Scene.Pilot!=-1)throw new ArgumentException("Use automated offline scenes without external recorders");
    s.VehicleKey=s.Scene.Planes[0].Key;
   }
   if(s.PhysicsPreference!="Base"&&s.PhysicsPreference!="New")throw new ArgumentException("Unknown physics preference");
   if(!Within(s.X,-10000,10000)||!Within(s.Z,-10000,10000)||!Within(s.Pitch,-90,90)||!Within(s.Roll,-180,180)||!Within(s.Descent,-90,90)||
      !Within(s.Yaw,-360,360)||s.BuildLabel==null||s.BuildLabel.Length>96||s.Weapons?.Length>64)throw new ArgumentException("Check scenario bounds");
   if(!panelCatalog.Any(a=>a.Key==s.VehicleKey))throw new ArgumentException("Vehicle not loaded: "+s.VehicleKey);
   Validate(s);CheckScene(s.Scene);
   var def=LookupUnit(s.VehicleKey);
   if(s.Scene==null&&def.unitPrefab.GetComponent<Aircraft>() is Aircraft jet){
    MakeLoadout(jet,s.Weapons,s.Equip);
    if(s.LiveryIndex>=0&&s.LiveryIndex>=((AircraftDefinition)def).aircraftParameters.liveries.Count)throw new ArgumentException("Invalid livery");
   }
   if(s.Record)FfmpegPath();
   if(s.MissileEnabled)MissileDefinitionFor(s);
   return s;
  }
  void AgentIdle(){
   if(agentRun!=null||agentPhoto!=null||busy||batchActive||state.Phase=="Running"||studioOpen)throw new InvalidOperationException("Finish active trial, close replay or wait for current request.");
  }
  object RunAgentJob(string id,string op,Action start){
   if(agentRun!=null)throw new InvalidOperationException("A trial already owns the lab.");
   var job=new Job{Id=id,Action=op,Batch=op=="batch"};
   agentRun=job;
   try{start();}catch{agentRun=null;throw;}
   return null;
  }
  object AgentCommand(string id,string name,JObject args){
   RequireActiveLab();
   if(panelCatalog.Length==0)RefreshPanelCatalog();
   if(name=="sandbox_edit"&&args["action"]==null)throw new ArgumentException("Choose a sandbox action");
   string text(string key)=>(string)args[key]??"";
   int num(string key,int fallback=0)=>(int?)args[key]??fallback;
   int offset=name=="capture_view"?0:Math.Max(0,num("offset")),limit=Mathf.Clamp(num("limit",24),1,100);
   object Page<T>(IEnumerable<T> items){
    var a=items.ToArray();return new{total=a.Length,offset,items=a.Skip(offset).Take(limit)};
   }
   bool match(string s)=>(s??"").IndexOf(text("search"),StringComparison.OrdinalIgnoreCase)>=0;
   if(name=="capabilities")return new{version=LabIdentity.Version,protocol=1,physics="Base",templates,profiles,
    environments=surfaceOptions,cameras=cameraOptions,faults=boxFaults,offline=true,batchLimit=25,video=AgentVideoAvailable(),sandbox=new{aircraft=6,vehicles=6,total=20}};
   if(name=="get_status")return new{phase=state.Phase,paused=state.Paused,elapsed=state.Elapsed,rate=Time.timeScale,recording=state.Recording,
    current=agentRun?.Id,batchIndex=state.BatchIndex,batchCount=state.BatchCount,lastError=state.LastError,contacts=state.Contacts,
    activeTake=takeDir==null?null:Path.GetFileName(takeDir),sandboxOpen,labMenuOpen};
   if(name=="list_aircraft")return Page(panelCatalog.Where(a=>(text("kind")==""?a.Kind=="Aircraft":text("kind")=="All"||a.Kind==text("kind"))&&match(a.Key+" "+a.Name+" "+a.Code)));
   if(name=="list_mods")return Page(BepInEx.Bootstrap.Chainloader.PluginInfos.Values.Select(m=>new{id=m.Metadata.GUID,name=m.Metadata.Name,version=m.Metadata.Version.ToString(),
    dependencies=m.Dependencies.Select(d=>d.DependencyGUID).ToArray()}).Where(m=>match(m.name+" "+m.id)));
   if(name=="list_tests")return Page(agentTakes.Keys.Reverse());
   if(name=="get_sandbox")return new{open=sandboxOpen,plan=sandboxDraft};
   if(name=="get_damage_report"||name=="get_performance"||name=="inspect_structure"||name=="detect_anomalies"||name=="compare_tests")
    return AgentReport(name,text("take"),text("other"),offset,limit,text("search"));
   if(labMenuOpen)throw new InvalidOperationException("Close the game pause menu first.");
   if(name=="create_scenario"){
    if(agentPlans.Count>=128)throw new InvalidOperationException("Session plan limit reached");
    var next=AgentScenario(args);
    agentPlans.Add(id,next);
    return new{scenario_id=id,aircraft=next.VehicleKey,template=next.Study,seconds=next.Duration,physics=next.EffectivePhysics,requested=next.PhysicsPreference,
     video=next.Record,planes=next.Scene?.Planes.Count??1,environment=next.Environment};
   }
   if(name=="run_test"||name=="run_batch"){
    AgentIdle();
    bool batch=name=="run_batch",arm=name=="run_test"&&(bool?)args["prepare"]==true;
    var op=batch?"batch":arm?"prepare":"run";var cmd=new Command{Action=op};
    if(batch){
     if(!(args["trials"] is JArray trials)||trials.Count<1||trials.Count>25)throw new ArgumentException("Provide 1–25 trials");
     cmd.Trials=trials.Select(x=>AgentScenario((JObject)x)).ToArray();ValidateBatch(cmd.Trials);
    }else cmd.Scenario=AgentScenario(args);
    sandboxOpen=false;mapOpen=false;panelTab=0;
    return RunAgentJob(id,op,()=>Handle(cmd));
   }
   if(name=="sandbox_edit"){
    AgentIdle();
    string op=text("action");
    if(op=="close"){sandboxOpen=false;return new{open=false};}
    var next=op=="set"?AgentRead<SandboxPlan>(args["plan"]):op=="new"?DefaultBox(text("aircraft")==""?"SmallFighter1":text("aircraft")):sandboxDraft?.Copy();
    if(next==null)throw new InvalidOperationException("Start a new sandbox first");
    if(op!="set"&&op!="new")ChangeBox(next,op,num("index",-1),args["item"]==null?null:AgentRead<SandboxItem>(args["item"]));
    CheckBox(next,true);sandboxDraft=next;EnterSandbox();panelVisible=true;
    return new{open=true,plan=sandboxDraft};
   }
   if(name=="sandbox_run"){
    if(!sandboxOpen||sandboxDraft==null)throw new InvalidOperationException("Open a sandbox first");
    bool prep=(bool?)args["prepare"]==true,restart=(bool?)args["restart"]==true;
    if(restart&&state.Phase=="Running"&&scenario.Sandbox!=null&&agentRun!=null){
     if(busy||agentPhoto!=null)throw new InvalidOperationException("Wait for the current operation.");
     FinishTrial("restarted","Agent restarted sandbox");CompleteJobs();
    }
    AgentIdle();
    return RunAgentJob(id,prep?"prepare":"sandbox",()=>SandboxRun(prep,false));
   }
   if(name=="trigger_fault"){
    SandboxFault(num("index"),text("fault"),num("component"));
    return new{triggered=text("fault"),at=state.Elapsed};
   }
   if(name=="control"){
    var op=text("action");
    if(op=="release"){
     if(state.Phase!="Armed")throw new InvalidOperationException("Prepare the trial first");
     return RunAgentJob(id,"release",()=>Handle(new Command{Action="release"}));
    }
    if(op=="rate"){
     float rate=(float?)args["rate"]??0;
     if(state.Phase!="Running"||batchActive||!Within(rate,.05f,2))throw new ArgumentException("Use 0.05–2 during a single live test");
     LiveRate(rate);if(scenario.Sandbox!=null&&sandboxDraft!=null){scenario.Sandbox.Rate=rate;sandboxDraft.Rate=rate;}
    }else if(op=="camera"){
     if(!new[]{"Free","Auto","Follow","Orbit","Fixed","Cockpit"}.Contains(text("mode"))||!target||studioOpen)throw new InvalidOperationException("Choose a valid live camera");
     SetLabCameraMode(text("mode"));
    }else if(op=="layout"||op=="view"){
     if(!sandboxOpen||op=="view"&&(scenario.Sandbox==null||!target))throw new InvalidOperationException("Prepare sandbox for 3D view");
     sandboxMap=op=="layout";
    }else{
     if(!new[]{"pause","resume","finish","cancel-batch"}.Contains(op))throw new ArgumentException("Invalid control");
     Handle(new Command{Action=op});
    }
    return new{phase=state.Phase,paused=state.Paused,rate=Time.timeScale,camera=scenario.CameraMode};
   }
   if(name=="capture_view"){
    if(takeDir==null||!target||busy||batchActive||studioOpen||agentPhoto!=null||pendingCapture!=null)throw new InvalidOperationException("Prepare a single vehicle or wait for capture.");
    if(args["offset"] is JArray v){
     if(v.Count!=3||v.Any(k=>!Within((float)k,-2000,2000))||v.Sum(k=>Math.Abs((float)k))<1)throw new ArgumentException("Use a nonzero XYZ offset within 2 km");
     scenario.CameraX=(float)v[0];scenario.CameraY=(float)v[1];scenario.CameraZ=(float)v[2];SetLabCameraMode("Follow");
    }
    pendingCapture=Path.Combine(takeDir,"view-"+id+".png");agentPhoto=new Job{Id=id,Path=pendingCapture};
    return null;
   }
   if(name=="export_video"){
    if(agentMovie!=null)throw new InvalidOperationException("An export is active");
    var dir=AgentPath(text("take"));var r=ReadAgentFile(dir,"result.json");
    string main=Path.Combine(dir,Path.GetFileName((string)r["RecordingFile"]??""));
    if(!Path.GetFileName(main).StartsWith("take-")||!main.EndsWith(".mp4")||!File.Exists(main))throw new InvalidOperationException("Record a video first.");
    var meta=JObject.Parse(File.ReadAllText(main+".capture.json"));
    int count=(int)meta["writtenFrames"],fps=(int)meta["captureFps"];
    if(count<1||fps<10||fps>60||!string.IsNullOrEmpty((string)meta["error"]))throw new InvalidOperationException("Incomplete recording");
    string dest=Path.Combine(dir,"export-"+id+".mp4");
    agentMovie=new Job{Id=id,Movie=FilmStream.Export(FfmpegPath(),new[]{main},fps,count,new[]{new FilmCut()},dest,false)};
    return null;
   }
   throw new ArgumentException("Unsupported lab tool");
  }
  bool AgentVideoAvailable(){try{return File.Exists(FfmpegPath());}catch(IOException){return false;}}
  string AgentPath(string take){
   if(!agentTakes.TryGetValue(take,out var dir))throw new ArgumentException("Use the ID of a completed test in this access session");
   return dir;
  }
  static JObject ReadAgentFile(string dir,string file)=>JObject.Parse(File.ReadAllText(Path.Combine(dir,file)));
  static object Summary(string dir){
   var r=ReadAgentFile(dir,"result.json");var perf=ReadAgentFile(dir,"performance-summary.json");
   return new{take=Path.GetFileName(dir),aircraft=r["Vehicle"],parts=r["Parts"],damaged=r["DamagedParts"],detached=r["DetachedParts"],contacts=r["Contacts"],
    first_contact_s=r["FirstContactTime"],first_detach_s=r["FirstDetachTime"],first_detach=r["FirstDetach"],joint_notices=r["JointNotices"],
    peak_ms=perf["overall"]?["maxMs"],video=r["RecordingFile"],physics="Base",error=r["LastError"],folder=dir};
  }
  object AgentReport(string op,string take,string other,int offset,int limit,string search){
   var dir=AgentPath(take);
   if(op=="get_performance"){
    var perf=ReadAgentFile(dir,"performance-summary.json");
    return new{take,overall=perf["overall"],impact_s=perf["impactTime"],windows=perf["windows"],dropped=perf["droppedPerformanceFrames"],source=Path.Combine(dir,"frame-times.csv")};
   }
   if(op=="compare_tests"){
    var a=JObject.FromObject(Summary(dir));var b=JObject.FromObject(Summary(AgentPath(other)));
    double? Delta(string field)=>(double?)b[field]-(double?)a[field];
    return new{first=a,second=b,secondMinusFirst=new{damaged=Delta("damaged"),detached=Delta("detached"),contacts=Delta("contacts"),peak_ms=Delta("peak_ms")}};
   }
   var log=ReadAgentFile(dir,"investigation.json");
   if(op=="get_damage_report"){
    var planes=log["Planes"].Select(p=>new{key=p["Key"],removed=p["Removed"],separated=p["Separated"],unknown=p["UnknownLinks"],inherited=p["Inherited"]}).ToArray();
    return new{summary=Summary(dir),planes,report=Path.Combine(dir,"report.html"),evidence=Directory.GetFiles(dir,"view-*.png").Take(8),
      sandbox=File.Exists(Path.Combine(dir,"sandbox.json"))?ReadAgentFile(dir,"sandbox.json")["units"]:null};
   }
   var nodes=log["Nodes"].OfType<JObject>().ToArray();
   if(op=="inspect_structure"){
    var matches=nodes.Where(n=>((string)n["Name"]??"").IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
    return new{take,total=matches.Length,offset,items=matches.Skip(offset).Take(limit).Select(n=>new{id=n["Id"],name=n["Name"],plane=n["Plane"],parent=n["Parent"],body=n["Body"],
     group=n["Group"],known=n["Known"],inherited=n["Inherited"],hp=n["FinalHp"],detach_s=n["Detach"],break_s=n["Break"],removed_s=n["Removed"]})};
   }
   var flags=new List<object>();var ids=new HashSet<int>(nodes.Select(n=>(int)n["Id"]));
   foreach(var n in nodes){
    var p=(int)n["Parent"];
    if((bool)n["Known"]&&p!=0&&!ids.Contains(p))flags.Add(new{type="parent_not_recorded",part=n["Name"],id=n["Id"]});
    if((float)n["FinalHp"]<=0&&(float)n["Detach"]<0&&(float)n["Removed"]<0)flags.Add(new{type="zero_hp_still_attached",part=n["Name"],id=n["Id"]});
   }
   var timing=ReadAgentFile(dir,"performance-summary.json");
   if((double?)timing["overall"]?["maxMs"]>33.33)flags.Add(new{type="slow_frame",ms=timing["overall"]["maxMs"]});
   if((int?)timing["droppedPerformanceFrames"]>0)flags.Add(new{type="incomplete_timing"});
   var gaps=Path.Combine(dir,"agent-gaps.json");
   if(File.Exists(gaps))flags.AddRange(JArray.Parse(File.ReadAllText(gaps)).Cast<object>());
   return new{take,total=flags.Count,offset,items=flags.Skip(offset).Take(limit),note="Review cues only. Bounds gaps and contact order cannot establish cause."};
  }
  void AgentGaps(){
   if(agentDir==null||!auditFinished||audit==null)return;
   var extents=new Dictionary<int,Bounds>();
   foreach(var w in watches){
    bool found=false;Bounds b=default;
    foreach(var r in w.Visuals)if(r&&r.enabled&&r.gameObject.activeInHierarchy){
     if(found)b.Encapsulate(r.bounds);else{found=true;b=r.bounds;}
    }
    if(found)extents[w.Id]=b;
   }
   var gaps=new List<object>();
   foreach(var n in audit.Nodes)if(n.Known&&n.Parent!=0&&n.Break<0&&n.Removed<0&&extents.TryGetValue(n.Id,out var a)&&extents.TryGetValue(n.Parent,out var b)){
    var gap=DistanceBounds(a,b);
    if(gap>.1f)gaps.Add(new{type="bounds_gap",part=n.Name,id=n.Id,parent=n.Parent,metres=gap});
   }
   Atomic(Path.Combine(takeDir,"agent-gaps.json"),gaps);
  }
 }
}
