using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  static readonly string[] profiles={"Lightweight","Balanced","Cinematic"};
  static readonly string[] failures={"None","Engine failure","Wheel failure","Control loss","Eject"};
  static readonly string[] templates={"Belly landing","Engine failure","Partial gear","Ditching","Obstacle strike","Control loss","Ejection","Asymmetric landing","Heavy landing","Crossing aircraft","Combined faults","Progressive pull","Survival","Rollover","Debris watch"};
  static bool IsFailure(string s)=>s=="Engine failure"||s=="Control loss"||s=="Wheel failure";
  static void CheckStudy(Scenario s){
   ValidateStudy(s);
   if(!profiles.Contains(s.Profile)||!failures.Contains(s.Failure)||!Within(s.FailureAt,0,86400)||s.FailureIndex<0||s.FailureIndex>127)
    throw new ArgumentException("Invalid capture profile or fault schedule.");
  }
  bool failureDone,templatesOpen,seriesOpen;
  string selectedTemplate=templates[0];
  // Faults are opt-in, one-shot commands to the owning game's component.
  // Never edit a part, body, joint, damage amount or control authority.
  static void NativeFailure(Aircraft a,IEnumerable<UnitPart> parts,string name,int slot){
   if(name=="Control loss"){
    var surface=Components<ControlSurface>(parts).ElementAtOrDefault(slot);
    if(!surface)throw new InvalidOperationException("Control surface unavailable");
    surface.SetLocked(true);return;
   }
   Component item;string action;
   if(name=="Engine failure"){item=Powerplants(a).ElementAtOrDefault(slot) as Component;
    if(!(item is Turbojet||item is Turbofan||item is TurbineEngine))throw new InvalidOperationException("Unsupported engine type");action="KillEngine";}
   else if(name=="Wheel failure"){item=GearUnits(a).ElementAtOrDefault(slot);action="BreakWheel";}
   else throw new InvalidOperationException("Unsupported fault");
   if(!item||item is Behaviour b&&!b.isActiveAndEnabled)throw new InvalidOperationException("Component unavailable");
   var method=item.GetType().GetMethod(action,All,null,Type.EmptyTypes,null);
   if(method==null||method.IsStatic||method.ReturnType!=typeof(void))throw new InvalidOperationException("Native command unavailable");
   if(name=="Engine failure"&&Flag(item,"operable")==false)throw new InvalidOperationException("Engine is already disabled");
   method.Invoke(item,null);
  }
  void CheckFailure(){
   if(failureDone||scenario.Scene!=null||scenario.Failure=="None"||Time.time-began<scenario.FailureAt)return;
   failureDone=true;
   try{
    if(!(target is Aircraft a)||!a)throw new InvalidOperationException("Aircraft required");
    if(scenario.Failure=="Eject"){
     if(!a.pilots.Any(p=>p&&p.HasEjectionSeat()))throw new InvalidOperationException("No ejection seat");
     a.StartEjectionSequence();
    }else NativeFailure(a,owned,scenario.Failure,scenario.FailureIndex);
    NoteFault();AddTimeline("command",scenario.Failure+" / "+(scenario.FailureIndex+1));
   }catch(Exception e){AddTimeline("command-failed",scenario.Failure,e.GetBaseException().Message);uiMessage="Skipped "+scenario.Failure+": "+e.GetBaseException().Message;}
  }
  static void ApplyTemplate(Scenario s,string choice){
   s.Sandbox=null;s.Equip=false;s.Study=choice;s.Scene=null;s.Secondary="None";s.SecondaryAt=2;s.SecondaryIndex=0;s.Failure="None";s.FailureIndex=0;s.FailureAt=.8f;s.Environment="Flat";s.X=0;s.Z=-160;s.Yaw=s.Roll=0;
   s.Altitude=18;s.Pitch=-2;s.Descent=5;s.SpeedKmh=235;s.GearDown=false;s.EngineOn=true;s.Throttle=.15f;
   s.AimAtTarget=s.WaypointEnabled=s.MissileEnabled=s.ManualFinish=s.AutoSlow=false;s.Duration=9;s.TimeScale=1;
   SetupStudy(s,choice);
   if(choice=="Partial gear"){s.GearDown=true;s.Failure="Wheel failure";}
   if(choice=="Ditching")s.Environment="NativeWater";
   if(choice=="Obstacle strike"){s.Environment="Obstacles";s.Z=-70;s.Altitude=12;s.Descent=1;s.Pitch=0;}
   if(choice=="Engine failure"||choice=="Control loss"||choice=="Ejection"){
    s.Failure=choice=="Ejection"?"Eject":choice;s.Altitude=320;s.SpeedKmh=470;s.Throttle=.8f;s.Descent=s.Pitch=0;
   }
  }
  void DrawFailures(){
   templatesOpen=FoldRow("Scenario templates   /   "+draft.Failure,templatesOpen);
   if(!templatesOpen)return;
   selectedTemplate=Cycle("Scenario",selectedTemplate,templates);
   if(SceneButton("Apply to this vehicle")){ApplyTemplate(draft,selectedTemplate);numberText.Clear();invalidNumbers.Clear();}
   DrawStudySetup();
   draft.Failure=Cycle("Timed event",draft.Failure,failures);
   if(draft.Failure!="None"){
    draft.FailureAt=Slide("Seconds",draft.FailureAt,0,draft.ManualFinish?180:draft.Duration," s");
    if(IsFailure(draft.Failure))draft.FailureIndex=Mathf.RoundToInt(Slide("Part number",draft.FailureIndex+1,1,32,""))-1;
    Hint("Gear is sorted by name and side. Partial gear breaks one wheel. Control loss locks one surface. Unavailable commands are logged.");
   }
  }
  Task<string> benchmark;
  string benchKey;
  static void SetProfile(Scenario s,string value){
   s.Profile=value;s.FullContacts=value!="Lightweight";s.BlackBox=true;
   s.RecordWidth=value=="Lightweight"?1280:value=="Balanced"?1920:2560;
   s.RecordHeight=s.RecordWidth*9/16;s.RecordFps=30;
   if(value=="Lightweight")s.Record=false;
  }
  static string BenchLabel(Scenario s)=>s.RecordWidth+"×"+s.RecordHeight+"  "+s.RecordFps+" fps  ×"+(1+(s.Scene?.Cameras.Count??0));
  void BeginBenchmark(Scenario s){
   if(benchmark!=null&&!benchmark.IsCompleted)return;
   if(state.Phase=="Running"||batchActive||busy)throw new InvalidOperationException("Finish the test before benchmarking.");
   Validate(s);string exe=FfmpegPath();int w=s.RecordWidth,h=s.RecordHeight,fps=s.RecordFps,count=(s.Scene?.Cameras.Count??0)+1;
   benchKey=BenchLabel(s);
   benchmark=Task.Run(()=>{
    var timer=System.Diagnostics.Stopwatch.StartNew();
    var jobs=new List<System.Diagnostics.Process>();
    try{
     for(int i=0;i<count;i++){
      var start=new System.Diagnostics.ProcessStartInfo(exe,$"-nostdin -hide_banner -loglevel error -f lavfi -i testsrc2=size={w}x{h}:rate={fps} -frames:v {fps*2} -vf format=rgb24,format=yuv420p -c:v libx264 -preset ultrafast -crf 20 -f null -"){CreateNoWindow=true,UseShellExecute=false};
      jobs.Add(System.Diagnostics.Process.Start(start));
     }
     foreach(var job in jobs)if(!job.WaitForExit(15000)||job.ExitCode!=0)return "Encoder test failed. Check FFmpeg.";
     double ratio=2/timer.Elapsed.TotalSeconds;capacityRatio=ratio;
     return $"Encoder only   {ratio:0.00}×   /   "+(ratio>=1.4?"Headroom":"Reduce views or resolution");
    }catch(Exception e){return "Encoder unavailable: "+e.Message;}
    finally{foreach(var job in jobs){try{if(!job.HasExited){job.Kill();job.WaitForExit();}}catch{}job.Dispose();}}
   });
  }
  void DrawProfiles(){
   Section("CAPTURE PROFILE");
   DrawCapacity();
   draft.BuildLabel=TextEntry("BuildLabel",draft.BuildLabel??"","Aircraft build / tag");
   string mode=Cycle("Detail",draft.Profile,profiles);
   if(mode!=draft.Profile){SetProfile(draft,mode);numberText.Clear();invalidNumbers.Clear();}
   Hint(mode=="Lightweight"?"10 Hz motion   /   reduced telemetry":mode=="Balanced"?"30 Hz motion   /   normal detail":"Up to 60 Hz motion   /   high detail");
   if(mode=="Cinematic"&&SceneButton("Use 4K   /   3840 × 2160")){draft.RecordWidth=3840;draft.RecordHeight=2160;numberText.Clear();}
   int count=1+(draft.Scene?.Cameras.Count??0);
   Hint(BenchLabel(draft)+$"   /   {15L*draft.RecordWidth*draft.RecordHeight*count/1048576} MiB RGB buffers");
   if(benchmark==null||benchmark.IsCompleted){
    if(SceneButton("Test encoder capacity"))UIAction(()=>BeginBenchmark(draft));
   }else Hint("Testing simultaneous encoders…");
   if(benchKey==BenchLabel(draft)&&benchmark!=null&&benchmark.IsCompleted)Hint(benchmark.Result+" • Excludes game rendering and disk.");
  }
  int runs=5;float varySpeed,varyHeight,varyAngle;
  Scenario[] Series(Scenario source){
   var list=new Scenario[runs];
   for(int i=0;i<runs;i++){
    var s=source.Copy();list[i]=s;
    float f=2f*i/(runs-1)-1;
    s.Record=false;s.AutoSlow=false;s.TimeScale=1;
    if(s.Study=="Crossing aircraft"){s.CollisionAngle=Mathf.Lerp(35,160,(f+1)/2);BuildCrossing(s);}
    else if(s.Study=="Heavy landing"){s.Fuel=(f+1)/2;s.Equip=i>=runs/2;s.Weapons=s.Equip?source.Weapons:null;}
    else if(s.Scene==null){s.SpeedKmh+=varySpeed*f*3.6f;s.Altitude+=varyHeight*f;s.Descent+=varyAngle*f;}
    else{
     var p=s.Scene.Planes[Lead(s.Scene)];p.Speed+=varySpeed*f;p.Path[0].Y+=varyHeight*f;
     if(varyAngle>0){
      var st=Pos(p.Path[0]);var v=Pos(p.Path[1])-st;
      float d=Vector3.ProjectOnPlane(v,Vector3.up).magnitude;
      var pitch=Mathf.Atan2(-v.y,d)*Mathf.Rad2Deg+f*varyAngle;
      if(d<1||Mathf.Abs(pitch)>85)throw new ArgumentException("Use a shallower first leg.");
      p.Path[1].Y=st.y-d*Mathf.Tan(pitch*Mathf.Deg2Rad);
     }
    }
    Validate(s);
   }
   return list;
  }
  sealed class SeriesPoint {
   public int Number,Detached,Contacts;public float FirstSpeed,Altitude,Speed,Angle;
   public string Take;public double? PeakMs;public bool Outlier;
  }
  string seriesStatus="";
  void SaveSeries(string folder,List<SeriesPoint> list){
   var valid=performanceFrames.Where(f=>!f.Boundary&&f.Focused&&!f.Recording&&f.CaptureFps==0&&Math.Abs(f.TimeScale-1)<.001).ToArray();
   list.Add(new SeriesPoint{Number=list.Count+1,Contacts=state.Contacts,FirstSpeed=state.FirstSpeed,Altitude=scenario.Altitude,Speed=scenario.SpeedKmh,Angle=scenario.Descent,
    Take=Path.GetFileName(takeDir),Detached=audit?.Planes[primaryFlight].Separated??0,PeakMs=valid.Select(f=>(double?)((f.WallEnd-f.WallStart)*1000)).Max()});
   AdvanceMap(folder,list);SaveComparison(folder,list);
   var sorted=list.Select(p=>(double)p.Detached).OrderBy(v=>v).ToArray();
   double median=PerformanceStats.Percentile(sorted,.5),iqr=PerformanceStats.Percentile(sorted,.75)-PerformanceStats.Percentile(sorted,.25);
   foreach(var v in list)v.Outlier=list.Count>=5&&Math.Abs(v.Detached-median)>Math.Max(.5,1.5*iqr);
   seriesStatus=$"{list.Count} runs   /   median {median:0.#} loose   /   {list.Count(p=>p.Outlier)} flagged";
   Atomic(Path.Combine(folder,"statistics.json"),new{runs=list,medianDetached=median,meanDetached=list.Average(v=>v.Detached),minDetached=sorted.First(),maxDetached=sorted.Last(),iqr,
    outlierRule="Detached count distance from median > max(0.5, 1.5 IQR), minimum five results. Peak ms excludes capture, speed changes and focus loss."});
  }
  void DrawSeries(){
   seriesOpen=FoldRow("Test series   /   "+runs+" runs",seriesOpen);
   if(!seriesOpen)return;
   runs=new[]{5,10,25}[CycleItem("Runs",runs==5?0:runs==10?1:2,new[]{"5","10","25"})];
   varySpeed=Slide("± speed",varySpeed,0,40," m/s");varyHeight=Slide("± height",varyHeight,0,100," m");varyAngle=Slide("± descent",varyAngle,0,20,"°");
   if(draft.Study=="Crossing aircraft"&&draft.Scene!=null){DrawCrossing();}
   if(draft.Study=="Crossing aircraft")Hint("Series replaces routes. 35° to 160° crossings, same aircraft.");
   else if(draft.Study=="Heavy landing")Hint("Series sweeps fuel 0–100%. Second half uses the selected load or first available option.");
   else Hint("Timed trials. All ranges sweep together on the primary plane. 1×, no MP4 or auto slow motion. Zero repeats the same setup.");
   GUI.enabled=!draft.ManualFinish&&!busy&&!batchActive&&state.Phase!="Running"&&invalidNumbers.Count==0;
   if(SceneButton("Start series"))UIAction(()=>Handle(new Command{Action="batch",Trials=Series(draft)}));
   GUI.enabled=true;
   if(SceneButton("Compare recording off / on"))UIAction(StartRecordingPair);
   if(seriesStatus!="")Hint(seriesStatus);if(comparisonNote!="")Hint(comparisonNote);
   if(Directory.Exists(state.BatchFolder)&&SceneButton("Show series files"))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(state.BatchFolder){UseShellExecute=true});
  }
 }
}
