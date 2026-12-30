using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // The recorder observes UnitPart. No custom joints, damage, forces or terrain edits.
  sealed class NodeLog {
   public string Name;
   public int Id,Body,Parent,Group,Plane;
   public float Mass,Damage=-1,Joint=-1,Detach=-1,Break=-1,Removed=-1;
   public bool Known,Inherited;
   public int Warnings;
   public float[] End;
   public float InitialHp,FinalHp;
   public List<float[]> Loss;
   [JsonIgnore] public UnitPart Live;
   [JsonIgnore] public float Hp;
   [JsonIgnore] public bool Dirty;
   [JsonIgnore] public Action<UnitPart> Warned,Separated;
  }
  sealed class SeatLog {
   public int Plane,Seat;
   public float Ejected=-1,Dead=-1,Removed=-1;
   public bool Present;
   public float[] End;
   [JsonIgnore] public Pilot Live;
  }
  sealed class TraceHit {
   public float At,Speed,Angle,Descent,Bank,Pitch,Impulse;
   public int Id,Plane;
   public string Surface,Other;
   public float[] Point,Normal,Slide;
  }
  sealed class Cluster {
   public int Root,Count;
   public float Mass,Percent;
   public string Name;
   public float[] Center;
  }
  sealed class PlaneLog {
   public int Plane,Removed,Separated,Inherited,UnknownLinks;
   public string Key;
   public float StartMass,MissingMass,Spread,Travel=-1;
   public TraceHit First,Fastest;
   public List<Cluster> Groups=new List<Cluster>();
   [JsonIgnore] public Unit Unit;
   [JsonIgnore] public float LastFx=-1;
   [JsonIgnore] public bool Water;
  }
  sealed class Investigation {
   public string Profile,Package;
   public List<Shape> Shapes=new List<Shape>();
   public List<Interference> Overlaps=new List<Interference>();
   public List<TraceHit> Hits=new List<TraceHit>();
   public List<SystemRead> Systems=new List<SystemRead>();
   public int MissileCameraFrames;
   public string View;
   public int TestedPairs,BoundsPairs,TotalShapes,TotalHits;
   public string Version=LabIdentity.Version,Requested,Effective;
   public int Primary,Contacts,ZeroImpulse,Warnings;
   public int DamageFrame=-1,ContactFrame=-1,DetachFrame=-1;
   public bool FullContacts,BlackBox;
   public List<NodeLog> Nodes=new List<NodeLog>();
   public List<SeatLog> Crew=new List<SeatLog>();
   public List<PlaneLog> Planes=new List<PlaneLog>();
   public List<TraceHit> Effects=new List<TraceHit>();
   public string[] External;
  }
  static readonly FieldInfo mountInfo=typeof(UnitPart).GetField("attachInfo",BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Public);
  static readonly FieldInfo mountParent=mountInfo?.FieldType.GetField("ParentPart"),mountBroken=mountInfo?.FieldType.GetField("Broken");
  Investigation audit;
  readonly Dictionary<int,NodeLog> nodeById=new Dictionary<int,NodeLog>();
  readonly Queue<float[]> leadIn=new Queue<float[]>(152);
  readonly List<float[]> window=new List<float[]>(220);
  float nextBlackSample,trigger;
  bool auditFinished;
  int primaryFlight;
  static float[] XYZ(Vector3 v)=>new[]{v.x,v.y,v.z};
  static Vector3 Vec(float[] p)=>new Vector3(p[0],p[1],p[2]);
  static bool HasPlugin(string id)=>BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(id);
  static string[] OptionalPlugins()=>new[]{"com.local.rangelab","private.seatcam","private.crasheffects"}.Where(HasPlugin).ToArray();
  void DrawPhysicsSettings(){
   DrawProfiles();
   Section("PHYSICS   /   ACTIVE: BASE GAME");
   GUILayout.BeginHorizontal();
   if(SceneButton("Base game",draft.PhysicsPreference!="New"))draft.PhysicsPreference="Base";
   if(SceneButton("New  /  preview",draft.PhysicsPreference=="New"))draft.PhysicsPreference="New";
   GUILayout.EndHorizontal();
   Hint(draft.PhysicsPreference=="New"?"Preference saved with the preset. New physics is unavailable in 0.7.5. This run uses the base game.":"Native damage, joints and deformation. Replay effects are visual only.");
   if(HasPlugin("private.crasheffects"))Hint("External CrashEffects is loaded. Launch without it for a stock comparison.",true);
   draft.BlackBox=ToggleRow(draft.BlackBox,"Black box   /   15 s before, 5 s after");
   draft.FullContacts=ToggleRow(draft.FullContacts,"Detailed contacts CSV");
   if(HasPlugin("com.local.rangelab")||HasPlugin("private.seatcam"))Hint("Detected: "+string.Join(" / ",OptionalPlugins())+". External settings unchanged.");
  }
  void StopInvestigation(){
   if(audit!=null)foreach(var n in audit.Nodes)if(n.Live){
    n.Live.onJointBroken-=n.Warned;n.Live.OnDetach-=n.Separated;
   }
   nodeById.Clear();leadIn.Clear();window.Clear();audit=null;
  }
  void BeginInvestigation(){
   StopInvestigation();auditFinished=false;trigger=-1;nextBlackSample=0;
   state.FirstDamageTime=state.FirstDetachTime=state.FirstJointTime=state.FirstRemovalTime=state.FirstSpeed=-1;
   state.FirstDetach=state.FirstJoint=state.FirstRemoval="";state.RemovedParts=state.JointNotices=0;
   primaryFlight=flights.Count>0?Lead(scenario.Scene):0;
   audit=new Investigation{Profile=scenario.Profile,Package=Application.version+" / "+(string.IsNullOrWhiteSpace(scenario.BuildLabel)?(string.IsNullOrEmpty(scenario.ContentModId)?"unlabelled":scenario.ContentModId):scenario.BuildLabel),Primary=primaryFlight,Requested=scenario.PhysicsPreference,Effective=scenario.EffectivePhysics,
    BlackBox=scenario.BlackBox,FullContacts=scenario.FullContacts,External=OptionalPlugins()};
   void Track(Unit unit,int idx,string key,IEnumerable<UnitPart> parts){
    var plane=new PlaneLog{Plane=idx,Key=key,Unit=unit};audit.Planes.Add(plane);
    foreach(var p in parts){
     if(!p)continue;
     var n=new NodeLog{Live=p,Plane=idx,Id=p.GetInstanceID(),Name=p.name,Hp=p.hitPoints,InitialHp=p.hitPoints,FinalHp=p.hitPoints,Body=p.rb?p.rb.GetInstanceID():0,Mass=Mathf.Max(0,p.mass)};
     if(nodeById.ContainsKey(n.Id))continue;
     audit.Nodes.Add(n);nodeById.Add(n.Id,n);
     if(mountParent!=null&&mountBroken!=null){
      var parent=mountParent.GetValue(mountInfo.GetValue(p)) as UnitPart;
      n.Parent=parent?parent.GetInstanceID():0;n.Known=true;
     }
     n.Warned=part=>{
      if(auditFinished||state.Phase!="Running")return;
      n.Warnings++;n.Dirty=true;audit.Warnings++;
      if(n.Joint<0)n.Joint=Time.time-began;
      if(n.Plane==primaryFlight){
       state.JointNotices++;
       if(state.FirstJointTime<0){state.FirstJointTime=n.Joint;state.FirstJoint=n.Name;}
      }
     };
     n.Separated=part=>{if(!auditFinished&&state.Phase=="Running"){n.Dirty=true;ReadSeparation(n,Time.time-began);}};
     p.onJointBroken+=n.Warned;p.OnDetach+=n.Separated;
    }
    var jet=unit as Aircraft;
    if(jet&&jet.pilots!=null)for(int j=0;j<jet.pilots.Length;j++){
     var pilot=jet.pilots[j];audit.Crew.Add(new SeatLog{Plane=idx,Seat=j,Live=pilot,Present=pilot!=null});
    }
   }
   if(flights.Count==0){Track(target,0,scenario.VehicleKey,owned);foreach(var b in sandboxBodies)Track(b.Unit,audit.Planes.Count,scenario.Sandbox.Objects[b.Slot].Key,b.Parts);if(target is Aircraft)StartWorldTrack();}
   else foreach(var f in flights)Track(f.Jet,f.Index,f.Plan.Key,f.Parts);
   StartSensors();
  }
  void ReadSeparation(NodeLog n,float t){
   if(n.Detach<0){
    n.Detach=t;
    if(n.Plane==primaryFlight&&state.FirstDetachTime<0){
     state.FirstDetachTime=t;state.FirstDetach=n.Name;audit.DetachFrame=state.Recording?state.Frames:-1;
     if(state.FirstFailure==""){state.FirstFailure=n.Name;state.FirstFailureTime=t;}
    }
   }
   if(n.Known&&n.Live&&n.Break<0&&(bool)mountBroken.GetValue(mountInfo.GetValue(n.Live)))n.Break=t;
   n.Inherited=n.Known&&n.Break<0&&n.Parent!=0;
  }
  internal void ObserveContact(UnitPart part,Collision c){
   if(audit==null||auditFinished||!part||!nodeById.TryGetValue(part.GetInstanceID(),out var n))return;
   var plane=audit.Planes[n.Plane];
   float t=Time.time-began,speed=c.relativeVelocity.magnitude;
   if(n.Plane==primaryFlight){
    audit.Contacts++;if(c.impulse.sqrMagnitude==0)audit.ZeroImpulse++;
    if(plane.First==null&&state.Recording)audit.ContactFrame=state.Frames;
   }
   bool fx=speed>=3&&t-plane.LastFx>=.085f&&audit.Effects.Count<512;
   audit.TotalHits++;bool logHit=audit.Hits.Count<(scenario.Profile=="Lightweight"?128:2048);
   if(!logHit&&!fx&&plane.Fastest!=null&&speed<=plane.Fastest.Speed)return;
   var touch=c.contactCount>0?c.GetContact(0):default(ContactPoint);
   var normal=c.contactCount>0?touch.normal:Vector3.up;
   var point=c.contactCount>0?touch.point:part.transform.position;
   var v=part.rb?part.rb.velocity:Vector3.zero;
   var angles=plane.Unit?plane.Unit.transform.eulerAngles:part.transform.eulerAngles;
   var other=c.collider;
   string surface=c.rigidbody?"Object":(other is TerrainCollider||scenario.Environment=="NativeTerrain"&&other&&other.name.IndexOf("terrain",StringComparison.OrdinalIgnoreCase)>=0)?"Soil":"Hard";
   var h=new TraceHit{Id=n.Id,Plane=n.Plane,At=t,Speed=speed,Impulse=c.impulse.magnitude,Other=other?other.name:"?",Surface=surface,
    Angle=c.contactCount==0||speed<.001f?-1:Mathf.Asin(Mathf.Clamp01(Mathf.Abs(Vector3.Dot(c.relativeVelocity.normalized,normal))))*Mathf.Rad2Deg,
    Pitch=-Mathf.DeltaAngle(0,angles.x),Bank=Mathf.DeltaAngle(0,angles.z),Descent=-v.y,
    Point=XYZ(point-Datum.originPosition),Normal=XYZ(normal),Slide=XYZ(Vector3.ProjectOnPlane(v,normal))};
   if(logHit)audit.Hits.Add(h);
   if(plane.First==null)plane.First=h;
   if(plane.Fastest==null||speed>plane.Fastest.Speed)plane.Fastest=h;
   if(fx){plane.LastFx=t;audit.Effects.Add(h);}
  }
  void PollInvestigation(){
   if(audit==null||auditFinished)return;
   float t=Time.time-began;
   foreach(var n in audit.Nodes){
    var part=n.Live;
    if(!part){
     if(n.Removed<0){
      n.Removed=t;
      if(n.Plane==primaryFlight){
       state.RemovedParts++;
       if(state.FirstRemovalTime<0){state.FirstRemovalTime=t;state.FirstRemoval=n.Name;}
      }
     }
     continue;
    }
    if(Mathf.Abs(part.hitPoints-n.FinalHp)>.001f){n.FinalHp=part.hitPoints;
     if(n.Loss==null)n.Loss=new List<float[]>();if(n.Loss.Count<256)n.Loss.Add(new[]{t,n.FinalHp});else n.Loss[255]=new[]{t,n.FinalHp};}
    if(n.Damage<0&&part.hitPoints<n.Hp-.001f){
     n.Damage=t;
     if(n.Plane==primaryFlight&&state.FirstDamageTime<0){
      state.FirstDamageTime=t;state.FirstDamage=n.Name;audit.DamageFrame=state.Recording?state.Frames:-1;
      AddTimelineOnce("first-damage",n.Name,"Observed hit point reduction");
     }
    }
    if(part.IsDetached()&&(n.Detach<0||n.Dirty))ReadSeparation(n,t);
    n.Dirty=false;
   }
   foreach(var seat in audit.Crew){
    if(!seat.Present)continue;
    if(!seat.Live){if(seat.Removed<0)seat.Removed=t;continue;}
    if(seat.Live.ejected&&seat.Ejected<0){seat.Ejected=t;AddTimeline("crew-ejected",$"P{seat.Plane+1} / seat {seat.Seat+1}");}
    if(seat.Live.dead&&seat.Dead<0){seat.Dead=t;AddTimeline("crew-lost",$"P{seat.Plane+1} / seat {seat.Seat+1}");}
   }
   if(scenario.Environment=="NativeWater"||flights.Count>0)foreach(var p in audit.Planes){
    if(p.Water||!p.Unit||p.Unit.transform.position.y>Datum.LocalSeaY)continue;
    var point=p.Unit.transform.GlobalPosition().AsVector3();
    if(flights.Count>0&&GroundAt(point)>.2f)continue;
    point.y=0;p.Water=true;
    if(p.Plane==primaryFlight&&state.FirstContactTime<0){
     state.FirstContactTime=t;state.WaterEntry=true;audit.ContactFrame=state.Recording?state.Frames:-1;
    }
    var vel=p.Unit.rb?p.Unit.rb.velocity:Vector3.zero;
    if(audit.Effects.Count<512)audit.Effects.Add(new TraceHit{At=t,Plane=p.Plane,Speed=vel.magnitude,Surface="Water",Point=XYZ(point),Slide=XYZ(vel),Normal=XYZ(Vector3.up)});
    AddTimeline("sea-crossing","P"+(p.Plane+1),"Observed sea level crossing");
   }
   PollSystems(t);
   if(!scenario.BlackBox)return;
   bool mark=trigger<0&&(state.FirstDamageTime>=0||state.FirstDetachTime>=0||state.FirstSpeed>=0||state.WaterEntry||audit.Planes[primaryFlight].Water);
   if(mark){
    trigger=t;
    while(leadIn.Count>0&&leadIn.Peek()[0]<t-15)leadIn.Dequeue();
    window.AddRange(leadIn);leadIn.Clear();
   }
   if(!mark&&(t<nextBlackSample||trigger>=0&&t>trigger+5))return;
   nextBlackSample=t+.099f;
   if(!target||!target.rb)return;
   var pos=target.transform.GlobalPosition().AsVector3();var v=target.rb.velocity;
   var line=new[]{t,pos.x,pos.y,pos.z,v.x,v.y,v.z,state.CurrentG,(float)audit.Contacts,(float)state.JointNotices,(float)state.Frames};
   if(trigger>=0)window.Add(line);
   else {leadIn.Enqueue(line);while(leadIn.Count>150||leadIn.Peek()[0]<t-15)leadIn.Dequeue();}
  }

  static void Summarize(PlaneLog p,List<NodeLog> list,Dictionary<int,NodeLog> all){
   var nodes=list.Where(n=>n.Plane==p.Plane).ToArray();
   p.StartMass=nodes.Sum(n=>n.Mass);p.MissingMass=nodes.Where(n=>n.Removed>=0).Sum(n=>n.Mass);
   p.Removed=nodes.Count(n=>n.Removed>=0);p.Separated=nodes.Count(n=>n.Detach>=0);p.Inherited=nodes.Count(n=>n.Inherited);
   // A detached child stays in its parent's group until its own mount breaks.
   var active=nodes.Where(n=>n.Removed<0&&n.End!=null).ToArray();
   foreach(var n in active){
    var parent=n;int steps=nodes.Length;
    while(parent.Break<0&&parent.Parent!=0&&steps-->0&&all.TryGetValue(parent.Parent,out var next)
      &&next.Plane==p.Plane&&next.Removed<0)parent=next;
    if(!parent.Known||steps<0||(parent.Parent!=0&&parent.Break<0)){p.UnknownLinks++;continue;}
    n.Group=parent.Id;
   }
   Vector3 Center(NodeLog[] a){
    float sum=a.Sum(q=>q.Mass);Vector3 v=Vector3.zero;
    foreach(var q in a)v+=Vec(q.End)*(sum>0?q.Mass/sum:1f/a.Length);
    return v;
   }
   var center=Center(active);
   foreach(var g in active.Where(n=>n.Group!=0).GroupBy(n=>n.Group)){
    var items=g.ToArray();float mass=items.Sum(n=>n.Mass);
    p.Groups.Add(new Cluster{Root=g.Key,Name=all[g.Key].Name,Count=items.Length,Mass=mass,Center=XYZ(Center(items)),
     Percent=p.StartMass>0?100*mass/p.StartMass:0});
   }
   p.Groups=p.Groups.OrderByDescending(g=>g.Mass).ThenByDescending(g=>g.Count).ToList();
   if(p.Groups.Count>0&&p.First!=null)p.Travel=Vector3.ProjectOnPlane(Vec(p.Groups[0].Center)-Vec(p.First.Point),Vector3.up).magnitude;
   float massLeft=active.Sum(a=>a.Mass);
   if(massLeft>0)p.Spread=Mathf.Sqrt(active.Sum(a=>(Vec(a.End)-center).sqrMagnitude*(a.Mass/massLeft)));
  }
  void FinishInvestigation(){
   if(audit==null||auditFinished)return;
   PollInvestigation();audit.MissileCameraFrames=missileCameraFrames;audit.View=scenario.CameraMode;auditFinished=true;
   foreach(var n in audit.Nodes)if(n.Live){
    if(n.Live.IsDetached())ReadSeparation(n,Time.time-began);
    n.End=XYZ(n.Live.transform.GlobalPosition().AsVector3());
   }
   foreach(var c in audit.Crew)if(c.Live)c.End=XYZ(c.Live.transform.GlobalPosition().AsVector3());
   foreach(var p in audit.Planes)Summarize(p,audit.Nodes,nodeById);
   var separated=damageEvents.FirstOrDefault(e=>e.Type=="detached");
   if(separated!=null)Atomic(Path.Combine(takeDir,"first-failure.json"),separated);
   Atomic(Path.Combine(takeDir,"investigation.json"),audit);
   if(audit.BlackBox){
    if(trigger<0)window.AddRange(leadIn);
    Atomic(Path.Combine(takeDir,"black-box.json"),new{trigger,columns=new[]{"time_s","east_m","asl_m","north_m","vx","vy","vz","g","contacts","joint_notices","video_frame"},samples=window});
   }
  }
 }
}
