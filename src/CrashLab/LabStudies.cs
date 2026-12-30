using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  static void ValidateStudy(Scenario s){
   if((s.Study!="Standard"&&!templates.Contains(s.Study))||!Within(s.CollisionAngle,25,180)||
      !failures.Contains(s.Secondary)||s.Secondary=="Eject"||!Within(s.SecondaryAt,0,86400)||s.SecondaryIndex<0||s.SecondaryIndex>127)
    throw new ArgumentException("Invalid study settings");
  }
  static void BuildCrossing(Scenario s){
   var center=new Vector3(-13217,850,-4069);
   s.Scene=new ScenePlan();s.Environment="NativeTerrain";s.Altitude=center.y;
   for(int i=0;i<2;i++){
    var axis=Quaternion.Euler(0,i*s.CollisionAngle,0)*Vector3.forward;
    var p=new ScenePlane{Key=s.VehicleKey,Speed=150,Fuel=s.Fuel,Loadout=s.Weapons,Paint=s.LiveryIndex};
    p.Path.Add(Point(center-210*axis));p.Path.Add(Point(center+1200*axis));s.Scene.Planes.Add(p);
   }
  }
  static void SetupStudy(Scenario s,string choice){
   switch(choice){
    case "Asymmetric landing": s.Roll=12;s.GearDown=true;break;
    case "Heavy landing":s.GearDown=true;s.Fuel=1;s.Equip=true;s.Descent=9;break;
    case "Crossing aircraft":s.SpeedKmh=540;BuildCrossing(s);s.CameraMode="Follow";break;
    case "Combined faults":s.Altitude=650;s.Pitch=s.Descent=0;s.SpeedKmh=530;s.Throttle=.85f;s.Failure="Engine failure";s.Secondary="Control loss";break;
    case "Progressive pull":case "Survival":
     s.Altitude=1100;s.Pitch=s.Descent=0;s.SpeedKmh=620;s.Throttle=.9f;s.Duration=20;
     if(choice=="Survival"){s.Failure="Control loss";s.WaypointEnabled=true;s.WaypointX=1900;s.WaypointZ=4000;s.WaypointAltitude=1100;}
     break;
    case "Rollover":s.Roll=124;s.Altitude=32;s.Descent=21;s.GearDown=true;break;
    case "Debris watch":s.Altitude=32;s.Pitch=s.Descent=28;s.SpeedKmh=375;s.Duration=25;break;
   }
  }
  void DrawStudySetup(){
   Hint("Preset in use   /   "+draft.Study);
   if(draft.Study=="Progressive pull")Hint("Increases pilot pitch over 8 s. Native flight controls and limits apply.");
   if(draft.Study=="Survival")Hint("Observe cockpit, controls and motion after a fault. The test ends at the selected duration.");
   if(draft.Study=="Heavy landing")Hint("Use Loadout to choose stores. Series varies fuel and stores, within native limits.");
   if(draft.Study=="Asymmetric landing")draft.Roll=Slide("Initial bank",draft.Roll,-35,35,"°");
   if(draft.Study=="Crossing aircraft")DrawCrossing();
   if(draft.Scene!=null)return;
   draft.Secondary=Cycle("Additional fault",draft.Secondary,new[]{"None","Engine failure","Wheel failure","Control loss"});
   if(draft.Secondary!="None"){
    draft.SecondaryAt=Slide("Second time",draft.SecondaryAt,0,draft.ManualFinish?180:draft.Duration," s");
    draft.SecondaryIndex=Mathf.RoundToInt(Slide("Second part",draft.SecondaryIndex+1,1,32,""))-1;
   }
  }
  void DrawCrossing(){
   draft.CollisionAngle=Slide("Crossing",draft.CollisionAngle,25,180,"°");
   if(SceneButton("Rebuild both routes at this angle")){BuildCrossing(draft);selectedPlane=selectedPoint=0;InvalidatePlan();}
  }
  bool extraDone;
  float firstLoss,firstTestFault,pullMaximum,lastStudySample,firstDisruption,maxResponse;
  float externalContact;
  readonly Dictionary<string,float> touchdown=new Dictionary<string,float>();
  int looseContacts,afterContact,studySamples;
  void ResetStudy(){
   touchdown.Clear();externalContact=-1;extraDone=false;firstLoss=firstTestFault=firstDisruption=-1;lastStudySample=pullMaximum=maxResponse=0;
   looseContacts=afterContact=studySamples=0;hitches.Clear();captureWallMs=0;gc0=GC.CollectionCount(0);gc1=GC.CollectionCount(1);gc2=GC.CollectionCount(2);
  }
  void StudyControls(ControlInputs input){
   if(scenario.Study!="Progressive pull"||state.Phase!="Running"||scenario.Scene!=null)return;
   input.pitch=-Mathf.Clamp01((Time.time-began-.25f)/8f);
   pullMaximum=Mathf.Max(pullMaximum,-input.pitch);
  }
  void TickStudy(){
   var t=Time.time-began;
   if(scenario.Scene==null&&scenario.Secondary!="None"&&!extraDone&&t>=scenario.SecondaryAt){
    extraDone=true;
    try{
     if(!(target is Aircraft a)||!a)throw new InvalidOperationException("Aircraft unavailable");
     NativeFailure(a,owned,scenario.Secondary,scenario.SecondaryIndex);NoteFault();
     AddTimeline("command",scenario.Secondary+" / "+(scenario.SecondaryIndex+1));
    }catch(Exception ex){AddTimeline("command-failed",scenario.Secondary,ex.GetBaseException().Message);}
   }
   if((scenario.Study=="Asymmetric landing"||scenario.Study=="Heavy landing")&&monitors.Count>0){
    var units=monitors[0].Wheels;
    for(int j=0;j<units.Length;j++){
     var wheel=units[j];
     if(wheel&&wheel.isActiveAndEnabled&&wheel.WeightOnWheel(.01f)){
      string id=wheel.name+" #"+j;if(!touchdown.ContainsKey(id))touchdown[id]=t;
     }
    }
   }
   if(firstDisruption<0&&(state.FirstDamageTime>=0||firstTestFault>=0))firstDisruption=t;
   if(scenario.Study!="Survival"&&scenario.Study!="Progressive pull"&&scenario.Study!="Combined faults")return;
   if(t<lastStudySample+.095f)return;
   lastStudySample=t;studySamples++;
   if(target is Aircraft jet&&jet&&jet.cockpit&&jet.rb){
    maxResponse=Mathf.Max(maxResponse,jet.rb.angularVelocity.magnitude);
    if(!jet.cockpit.IsDetached()&&jet.rb.velocity.magnitude>=20&&externalContact<0&&
      (monitors.Count==0||monitors[0].Surfaces.Length==0||monitors[0].Surfaces.Any(c=>c&&c.enabled&&Flag(c,"locked")!=true)))return;
   }
   if(firstLoss<0)firstLoss=t;
  }
  void NoteFault(){if(firstTestFault<0)firstTestFault=Time.time-began;}
  internal void CountStudyContact(UnitPart part,Collision collision){
   if(state.Phase!="Running")return;
   if(externalContact<0&&part&&!part.IsDetached()&&!collision.rigidbody&&collision.impulse.sqrMagnitude>0)externalContact=Time.time-began;
   if(part&&part.IsDetached())looseContacts++;
   if(state.FirstContactTime>=0&&Time.time-began>state.FirstContactTime+.05f)afterContact++;
  }
  int gc0,gc1,gc2; double captureWallMs;
  readonly List<object> hitches=new List<object>();
  void MeasureHitch(double ms,double sim,bool boundary){
   int a=GC.CollectionCount(0),b=GC.CollectionCount(1),c=GC.CollectionCount(2);
   if(!boundary&&ms>=33.33&&hitches.Count<512)
    hitches.Add(new{sim,ms,steps=performanceSteps,captureMs=captureWallMs,recording=previousRecording,focused=previousFocus,
     collections=new[]{a-gc0,b-gc1,c-gc2},state.Contacts,impact=state.FirstContactTime});
   gc0=a;gc1=b;gc2=c;captureWallMs=0;
  }
  void WriteStudy(){
   var f=performanceFrames.Where(x=>!x.Boundary&&x.Focused).Select(x=>1000*(x.WallEnd-x.WallStart)).OrderBy(x=>x).ToArray();
   var end=firstLoss<0?state.Elapsed:firstLoss;
   var observation=new{scenario.Study,scenario.CollisionAngle,scenario.Fuel,scenario.Equip,scenario.Weapons,scenario.Failure,scenario.Secondary,
    pullMaximum,studySamples,firstDisruption,firstTestFault,firstLoss,maxResponse,state.PeakG,state.FirstDamageTime,state.FirstDetachTime,
    flightWindow=firstDisruption<0?(float?)null:Mathf.Max(0,end-firstDisruption),observationEnded=firstLoss<0,
    criterion="Static surface contact of attached part with impulse, loss of cockpit, speed below 20 m/s or no unlocked monitored surface. Proxy, not proof of controllability.",
    externalContact,touchdown,afterContact,looseContacts,state.SceneContacts,markedFrames=hitches,frames=f.Length,
    medianMs=f.Length>0?(double?)PerformanceStats.Percentile(f,.5):null,peakMs=f.Length>0?(double?)f.Last():null,
    note="Frame coincidences, not causation. Recording uses a fixed simulation cadence. Counts are callbacks."};
   Atomic(Path.Combine(takeDir,"study.json"),observation);
   WriteLocalReport(observation);
  }
  void DrawStudyNotes(Action<string,string,string,Color> line){
   var s=run.Study;
   if(s==null){Hint("No study data in this take.");return;}
   line("Template",(string)s["Study"],"Primary vehicle · native controls",Mint);
   line("Peak load",$"{(float)s["PeakG"]:0.00} G","Absolute cockpit acceleration",Ink);
   line("Fuel request",((float)s["Fuel"]).ToString("P0"),"See Systems for measured fuel",Ink);
   foreach(var h in s["touchdown"]??new Newtonsoft.Json.Linq.JObject())
    if(h is Newtonsoft.Json.Linq.JProperty j)line("Gear compression",j.Name,$"{(float)j.Value:0.000} s   /   over 1% travel",Ink);
   if((float)s["pullMaximum"]>0)line("Max pitch input",((float)s["pullMaximum"]).ToString("P0"),"Progressive pull",Ink);
   if((float?)s["flightWindow"] is float window&&(int?)s["studySamples"]>0){
    line("Observed after event",$"{window:0.00} s",(bool)s["observationEnded"]?"Still observed at trial end":"First loss indicator",Mint);
    Hint((string)s["criterion"]);
   }
   line("Loose part contacts",s["looseContacts"].ToString(),"Individual callbacks",Ink);
   line("Later contacts",s["afterContact"].ToString(),"Over 50 ms after first contact",Ink);
   Section("SLOW FRAMES   /   33.33 MS AND ABOVE");
   Hint("Coincident work only. Steps count physics ticks, not time in the solver. GC counts can overlap.");
   foreach(var h in s["markedFrames"].Take(100)){
    var counts=h["collections"].Select(x=>(int)x).ToArray();
    line($"{(double)h["sim"]:0.00} s",$"{(double)h["ms"]:0.0} ms",$"{h["steps"]} steps · GC {string.Join("/",counts)} · camera {(double)h["captureMs"]:0.0} ms",Mint);
   }
  }
  void StartRecordingPair(){
   if(draft.ManualFinish||invalidNumbers.Count!=0)throw new Exception("Check duration and values first.");
   FfmpegPath();var a=draft.Copy();a.Record=false;a.TimeScale=1;a.AutoSlow=false;
   var b=a.Copy();b.Record=true;
   Handle(new Command{Action="batch",Trials=new[]{a,b}});
  }
 }
}
