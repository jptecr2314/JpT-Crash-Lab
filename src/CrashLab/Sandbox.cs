using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // Arena-local metres, positive pitch down, launch velocity in m/s.
  SandboxPlan sandboxDraft;
  bool sandboxOpen,sandboxMap=true;
  int sandboxSelection;
  sealed class SandboxBody {
   public int Slot;
   public Unit Unit;
   public UnitPart[] Parts=Array.Empty<UnitPart>();
   public int Contacts;
   public string FirstHit;
  }
  readonly List<SandboxBody> sandboxBodies=new List<SandboxBody>();
  static Vector3 BoxPosition(SandboxItem o)=>new Vector3(o.X,o.Y,o.Z);
  static Quaternion BoxRotation(SandboxItem o)=>Quaternion.Euler(o.Pitch,o.Yaw,o.Roll);
  static SandboxItem BlockItem()=>new SandboxItem{Kind="Block",Key="",Speed=0,Pitch=0,Y=10,Z=0};
  static SandboxPlan DefaultBox(string aircraft)=>new SandboxPlan{Objects={new SandboxItem{Key=aircraft},BlockItem()}};
  static void CheckBox(SandboxPlan plan,bool catalog){
   var items=plan?.Objects;
   if(items==null||items.Count<1||items.Count>20||items.Any(o=>o==null)||items[0].Kind!="Aircraft")
    throw new ArgumentException("Use 1–20 objects with an aircraft first.");
   if(!Within(plan.Rate,.05f,2)||!(plan.Seconds==0||Within(plan.Seconds,1,180)))
    throw new ArgumentException("Use 0 seconds for free play or 1–180 seconds. Rate 0.05–2.");
   if(items.Count(i=>i.Kind=="Aircraft")>6||items.Count(i=>i.Kind=="Vehicle")>6)
    throw new ArgumentException("Up to six aircraft and six ground vehicles.");
   for(int i=0;i<items.Count;i++){
    var o=items[i];
    if(!Within(o.X,-550,550)||!Within(o.Z,-550,550)||!Within(o.Y,0,1500)||!Within(o.Yaw,-360,360)||
       !Within(o.Pitch,-90,90)||!Within(o.Roll,-180,180)||!Within(o.Speed,0,600))
      throw new ArgumentException("Check position, speed and angles of object "+(i+1));
    if(o.Kind=="Block"){
     o.Key="";o.Speed=0;
     if(!Within(o.Width,.5f,200)||!Within(o.Depth,.5f,200)||!Within(o.Height,.5f,150))
      throw new ArgumentException("Block width/depth 0.5–200 m and height 0.5–150 m.");
    }else{
     if(o.Kind!="Aircraft"&&o.Kind!="Vehicle"||string.IsNullOrWhiteSpace(o.Key)||o.Key.Length>200||o.Y<(o.Kind=="Aircraft"?2:.2f))
      throw new ArgumentException("Check object type and height for "+(i+1));
     if(catalog){
      var def=LookupUnit(o.Key);
      if(!def||!def.unitPrefab||!(o.Kind=="Aircraft"?(bool)def.unitPrefab.GetComponent<Aircraft>():(bool)def.unitPrefab.GetComponent<GroundVehicle>()))
       throw new ArgumentException("Unavailable "+o.Kind+" key: "+o.Key);
     }
    }
    for(int j=0;j<i;j++)if(o.Kind!="Block"&&items[j].Kind!="Block"&&Vector3.Distance(BoxPosition(o),BoxPosition(items[j]))<5)
     throw new ArgumentException("Separate the unit origins by at least 5 m.");
   }
  }
  static void ValidateSandbox(Scenario s){
   if(s.Sandbox==null)return;
   CheckBox(s.Sandbox,true);
   if(s.Scene!=null||s.Environment!="Flat"||s.VehicleKey!=s.Sandbox.Objects[0].Key)
    throw new ArgumentException("Sandbox needs a flat arena and a matching lead aircraft.");
  }
  static Scenario SandboxScenario(SandboxPlan plan){
   CheckBox(plan,true);
   var o=plan.Objects[0];
   return new Scenario{Sandbox=plan.Copy(),VehicleKey=o.Key,X=o.X,Altitude=o.Y,Z=o.Z,Pitch=o.Pitch,Descent=o.Pitch,
    Roll=o.Roll,Yaw=o.Yaw,SpeedKmh=o.Speed*3.6f,GearDown=o.Gear,EngineOn=true,Throttle=.25f,
    CameraMode="Follow",CameraX=42,CameraY=18,CameraZ=-58,AutoSlow=false,Record=plan.Video,
    RecordWidth=1280,RecordHeight=720,RecordFps=30,ManualFinish=plan.Seconds==0,
    Duration=plan.Seconds==0?12:plan.Seconds,TimeScale=plan.Rate,ShowPrediction=false};
  }
  void EnterSandbox(){
   RequireActiveLab();
   if(busy||batchActive||state.Phase=="Running")throw new InvalidOperationException("Finish the current trial first.");
   if(panelCatalog.Length==0)RefreshPanelCatalog();
   if(sandboxDraft==null)sandboxDraft=DefaultBox(panelCatalog.FirstOrDefault(k=>k.Key==draft.VehicleKey&&k.Kind=="Aircraft")?.Key??"SmallFighter1");
   sandboxSelection=0;sandboxOpen=true;sandboxMap=true;mapOpen=false;previewTime=-1;drag=-1;
  }
  static void ChangeBox(SandboxPlan plan,string action,int slot,SandboxItem item){
   var list=plan.Objects;
   if(action!="add"&&(slot<0||slot>=list.Count))throw new ArgumentException("Object index out of range");
   if(action=="remove"){
    if(slot==0)throw new ArgumentException("Replace the lead instead of deleting it");
    list.RemoveAt(slot);
   }else if(action=="duplicate"){
    var copy=list[slot].Copy();copy.X+=copy.X>450?-70:70;list.Add(copy);
   }else if(action=="add"||action=="move"){
    if(item==null)throw new ArgumentException("Supply an object");
    if(action=="add")list.Add(item.Copy());else list[slot]=item.Copy();
   }else throw new ArgumentException("Unknown sandbox edit");
   CheckBox(plan,true);
  }
  void SandboxRun(bool prepare,bool retry){
   RequireActiveLab();
   if(busy||batchActive)throw new InvalidOperationException("Wait for preparation to finish");
   var next=SandboxScenario(sandboxDraft);
   if(retry&&state.Phase=="Running"&&scenario.Sandbox!=null&&agentRun!=null){
    FinishTrial("restarted","Sandbox restarted");CompleteJobs();
   }
   if(next.Record)FfmpegPath();
   if(state.Phase=="Running"&&(!retry||scenario.Sandbox==null))throw new InvalidOperationException("Finish the current test first");
   Handle(new Command{Action=prepare?"prepare":"run",Scenario=next});
   sandboxMap=false;
  }
  void AddSandboxBlocks(int layer){
   var items=scenario.Sandbox?.Objects;if(items==null)return;
   for(int i=1;i<items.Count;i++){
    var o=items[i];if(o.Kind!="Block")continue;
    var block=AddBlock("Sandbox block "+(i+1),BoxPosition(o),new Vector3(o.Width,o.Height,o.Depth),new Color(.62f,.325f,.095f),layer);
    block.transform.localRotation=BoxRotation(o);
   }
  }
  bool IsSandboxPeer(Aircraft a){
   foreach(var b in sandboxBodies)if(b.Unit==a)return true;
   return false;
  }
  void ClearSandboxBodies(){
   foreach(var b in sandboxBodies){
    foreach(var part in b.Parts)if(part)Object.Destroy(part.gameObject);
    if(b.Unit)Object.Destroy(b.Unit.gameObject);
   }
   sandboxBodies.Clear();
  }
  void SpawnSandbox(Spawner spawner){
   var items=scenario.Sandbox?.Objects;if(items==null)return;
   for(int i=1;i<items.Count;i++){
    var o=items[i];if(o.Kind=="Block")continue;
    var def=LookupUnit(o.Key);
    var rot=BoxRotation(o);
    var staging=arena.transform.GlobalPosition()+new Vector3(o.X,2200+180*i,o.Z);
    var b=new SandboxBody{Slot=i};sandboxBodies.Add(b);
    if(o.Kind=="Vehicle")b.Unit=spawner.SpawnVehicle(def.unitPrefab,staging,rot,Vector3.zero,reference.CurrentHQ,"Sandbox "+(i+1),1,true,null);
    else{
     var load=MakeLoadout(def.unitPrefab.GetComponent<Aircraft>(),null,false);
     spawningScenePeer=true;
     try{b.Unit=spawner.SpawnAircraft(null,def.unitPrefab,load,.3f,default(LiveryKey),staging,rot,Vector3.zero,null,reference.CurrentHQ,"Sandbox "+(i+1),1,1);}
     finally{spawningScenePeer=false;}
     if(b.Unit is Aircraft a){
      a.SetGear(o.Gear?LandingGear.GearState.LockedExtended:LandingGear.GearState.LockedRetracted);
      if(!a.Ignition)a.CmdToggleIgnition();
     }
    }
    if(!b.Unit)throw new InvalidOperationException("Could not spawn "+o.Key);
   }
  }
  void PlaceSandbox(){
   if(scenario.Sandbox==null)return;
   foreach(var b in sandboxBodies){
    var o=scenario.Sandbox.Objects[b.Slot];
    if(b.Unit is Aircraft a&&a.simplePhysics)a.SetComplexPhysics();
    b.Parts=b.Unit.partLookup.Where(p=>p).Distinct().ToArray();
    if(!b.Parts.Any(p=>p.rb))throw new InvalidOperationException("No active native body for "+o.Key);
    var rot=BoxRotation(o);
    PlaceUnit(b.Unit,b.Parts,rot,arena.transform.position+BoxPosition(o),rot*Vector3.forward*o.Speed);
    foreach(var part in b.Parts){
     var witness=part.gameObject.AddComponent<ContactWitness>();witness.Part=part;witness.Lab=this;witness.Secondary=true;
    }
   }
  }
  internal void SandboxContact(UnitPart part,Collision c){
   if(state.Phase!="Running")return;
   foreach(var b in sandboxBodies)if(Array.IndexOf(b.Parts,part)>=0){
    if(b.Contacts++==0)b.FirstHit=c.collider.name;
    state.SceneContacts++;break;
   }
  }
  void SandboxFault(int slot,string mode,int component){
   RequireActiveLab();
   if(scenario.Sandbox==null||state.Phase!="Running"||busy||batchActive||component<0||component>127||!IsFailure(mode))
    throw new InvalidOperationException("Select a running sandbox aircraft and a valid fault.");
   var b=sandboxBodies.FirstOrDefault(v=>v.Slot==slot);
   var a=(slot==0?target:b?.Unit) as Aircraft;
   if(!a)throw new InvalidOperationException("No active aircraft at that slot");
   NativeFailure(a,slot==0?(IEnumerable<UnitPart>)owned:b.Parts,mode,component);
   if(slot==0)NoteFault();
   state.CommandsExecuted++;AddTimeline("command","Sandbox "+(slot+1)+" / "+mode+" #"+(component+1));SaveState();
  }
  void WriteSandboxReport(){
   if(scenario.Sandbox==null)return;
   Atomic(Path.Combine(takeDir,"sandbox.json"),new{plan=scenario.Sandbox,state.Contacts,state.SceneContacts,
    units=sandboxBodies.Select(b=>new{index=b.Slot,simplified=b.Unit is Aircraft a&&a.simplePhysics,b.Contacts,b.FirstHit,parts=b.Parts.Length,
      damaged=b.Parts.Count(p=>p&&p.hitPoints<99.9f),detached=b.Parts.Count(p=>p&&p.IsDetached()),removed=b.Parts.Count(p=>!p)})});
  }
 }
}
