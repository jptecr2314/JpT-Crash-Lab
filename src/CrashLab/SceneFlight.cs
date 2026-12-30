using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  internal sealed class Flight {
   public Aircraft Jet;
   public ScenePlane Plan;
   public int Index,Next=1,Cue,Contacts,ControlSteps,DetachedAtStart;
   public float Throttle;
   public string FirstPart; public float? FirstRight;public int LeadSteps;
   public bool Coast,Failed;
   public FlightCue[] Schedule;
   public UnitPart[] Parts=Array.Empty<UnitPart>();
   public Vector3 Start,Velocity;
   public Quaternion Rotation;
  }
  internal readonly List<Flight> flights=new List<Flight>();
  Forecast prediction;
  StreamWriter sceneTrack,loadTrack;
  float nextTrack;
  bool PlayerFlying=>scenario.Scene!=null&&scenario.Scene.Pilot>=0;
  void ResetFlights(){
   StopInvestigation();ClearSandboxBodies();
   StopKelly();CloseTrack();livePlane=-1;liveSeat=0;
   foreach(var f in flights){
    if(ReferenceEquals(f.Jet,target))continue;
    foreach(var part in f.Parts)if(part)Object.Destroy(part.gameObject);
    if(f.Jet)Object.Destroy(f.Jet.gameObject);
   }
   flights.Clear();prediction=null;
   state.CommandsExecuted=state.ScenePlanes=state.SceneContacts=0;state.ReplayStatus="";
  }
  void CloseTrack(){EndWorldTrack();sceneTrack?.Dispose();sceneTrack=null;loadTrack?.Dispose();loadTrack=null;}
  static UnitDefinition LookupUnit(string key)=>Encyclopedia.Lookup.Values.OfType<UnitDefinition>().FirstOrDefault(d=>d&&d.jsonKey==key);
  static NuclearOption.SavedMission.Loadout MakeLoadout(Aircraft prototype,string[] weapons,bool equip){
   var load=new NuclearOption.SavedMission.Loadout();
   int station=0;
   foreach(var set in prototype.weaponManager.hardpointSets){
    var key=weapons!=null&&station<weapons.Length?weapons[station]:null;
    var item=key==null?(equip?set.weaponOptions.FirstOrDefault(w=>w):null):set.weaponOptions.FirstOrDefault(w=>w&&w.jsonKey==key);
    if(!string.IsNullOrEmpty(key)&&!item)throw new ArgumentException("Unavailable weapon at station "+(station+1));
    load.mounts.Add(NuclearOption.SavedMission.Loadout.Mount.FromWeaponMountSafe(item));station++;
   }
   return load;
  }
  void CheckScene(ScenePlan plan){
   if(plan==null)return;
   ValidateScene(plan);
   foreach(var p in plan.Planes){
    var def=LookupUnit(p.Key) as AircraftDefinition;
    var aircraft=def&&def.unitPrefab?def.unitPrefab.GetComponent<Aircraft>():null;
    if(!aircraft)throw new InvalidOperationException("Missing aircraft "+p.Key+". Check the loaded mods.");
    if(p.Paint>=0&&p.Paint>=def.aircraftParameters.liveries.Count)throw new ArgumentException("Invalid aircraft paint");
    MakeLoadout(aircraft,p.Loadout,false);
    if(p.Path[0].Y<=GroundAt(Pos(p.Path[0]))+1)throw new ArgumentException("Plane "+(plan.Planes.IndexOf(p)+1)+" starts below the surface. Raise its height.");
   }
   foreach(var c in plan.Cameras)if(c.View=="Crew"&&c.Seat>=Seats(plan.Planes[c.Plane].Key))
    throw new ArgumentException("Choose a valid crew seat on P"+(c.Plane+1));
   for(int i=0;i<plan.Planes.Count;i++)for(int j=0;j<i;j++)
    if(Vector3.Distance(Pos(plan.Planes[i].Path[0]),Pos(plan.Planes[j].Path[0]))<35)throw new ArgumentException("Separate aircraft starts by at least 35 m.");
  }
  void ConfigureScene(){
   var s=scenario.Scene;
   if(s==null)return;
   CheckScene(s);
   prediction=PredictScene(s);
   var p=s.Planes[Lead(s)];var start=Pos(p.Path[0]);var dir=(Pos(p.Path[1])-start).normalized;
   var angles=Quaternion.LookRotation(dir).eulerAngles;
   scenario.VehicleKey=p.Key;scenario.Weapons=p.Loadout;scenario.LiveryIndex=p.Paint;scenario.Equip=false;
   scenario.EngineOn=p.Engines;scenario.GearDown=p.Gear;scenario.Fuel=p.Fuel;scenario.Throttle=p.Throttle;
   scenario.SpeedKmh=p.Speed*3.6f;scenario.Yaw=angles.y;scenario.Descent=scenario.Pitch=Mathf.DeltaAngle(0,angles.x);scenario.Roll=p.Bank;
   scenario.X=scenario.Z=0;scenario.Altitude=start.y;scenario.WaypointEnabled=scenario.AimAtTarget=false;
   scenario.Environment="NativeTerrain";scenario.ShowPrediction=false;
  }
  void SpawnFlights(Spawner spawner){
   var s=scenario.Scene;if(s==null)return;
   for(int i=0;i<s.Planes.Count;i++){
    var p=s.Planes[i];var start=Pos(p.Path[0]);var direction=(Pos(p.Path[1])-start).normalized;
    var f=new Flight{Index=i,Plan=p,Start=start,Velocity=direction*p.Speed,Throttle=p.Throttle,
      Schedule=p.Commands.OrderBy(c=>c.At).ToArray(),Rotation=Quaternion.LookRotation(direction)*Quaternion.Euler(0,0,p.Bank)};
    if(i==Lead(s))f.Jet=(Aircraft)target;
    else{
     var def=LookupUnit(p.Key);
     var load=MakeLoadout(def.unitPrefab.GetComponent<Aircraft>(),p.Loadout,false);
     var paint=p.Paint<0?default(LiveryKey):new LiveryKey(p.Paint);
     var staging=new GlobalPosition(start.x,start.y+800+150*i+p.Speed,start.z);
     spawningScenePeer=true;
     try{f.Jet=spawner.SpawnAircraft(null,def.unitPrefab,load,p.Fuel,paint,staging,f.Rotation,f.Velocity,null,reference.CurrentHQ,"Lab P"+(i+1),1,1);}finally{spawningScenePeer=false;}
    }
    if(!f.Jet)throw new InvalidOperationException("Failed to spawn P"+(i+1));
    flights.Add(f);
    if(i!=Lead(s)){
     f.Jet.SetGear(p.Gear?LandingGear.GearState.LockedExtended:LandingGear.GearState.LockedRetracted);
     if(f.Jet.Ignition!=p.Engines)f.Jet.CmdToggleIgnition();
    }
   }
  }
  void PlaceFlights(){
   foreach(var f in flights){
    if(f.Jet.simplePhysics)f.Jet.SetComplexPhysics();
    f.Parts=f.Jet.partLookup.Where(p=>p).Distinct().ToArray();
    if(f.Parts.Length==0||!f.Parts.Any(p=>p.rb))throw new InvalidOperationException("No native parts for P"+(f.Index+1));
    if(!(f.Jet.autopilot is AutopilotPlane)&&scenario.Scene.Pilot!=f.Index)
     throw new InvalidOperationException("P"+(f.Index+1)+" needs a fixed-wing autopilot. Select manual flight for this plane.");
    f.DetachedAtStart=f.Parts.Count(part=>part.IsDetached());
    PlaceUnit(f.Jet,f.Parts,f.Rotation,World(f.Start),f.Velocity);
    if(f.Jet!=target)foreach(var part in f.Parts){
     var witness=part.gameObject.AddComponent<ContactWitness>();witness.Part=part;witness.Lab=this;witness.Secondary=true;
    }
   }
   if(flights.Count==0)return;
   StartWorldTrack();
   state.ScenePlanes=flights.Count;nextTrack=0;
   loadTrack=new StreamWriter(Path.Combine(takeDir,"scene-load.csv"));
   loadTrack.WriteLine("time_s,cockpit_speed_mps,aircraft_g");
   sceneTrack=new StreamWriter(Path.Combine(takeDir,"scene-track.csv"));
   sceneTrack.WriteLine("time_s,plane,east_m,asl_m,north_m,speed_mps,next_point,contacts");
  }
  internal bool SceneContact(UnitPart part,Collision collision){
   if(state.Phase!="Running")return false;
   foreach(var f in flights)if(Array.IndexOf(f.Parts,part)>=0){
    var other=collision.collider.GetComponentInParent<UnitPart>();
    if(other&&Array.IndexOf(f.Parts,other)>=0)return false;
    if(f.Contacts==0){
     f.FirstPart=part.name;
     if(f.Jet&&collision.contactCount>0)f.FirstRight=f.Jet.transform.InverseTransformPoint(collision.GetContact(0).point).x;
    }
    if(f.Contacts++==0)AddTimeline("scene-contact","P"+(f.Index+1),collision.collider.name);
    state.SceneContacts++;return true;
   }
   return false;
  }
  void WriteFlightResults(){
   if(flights.Count==0||prediction==null)return;
   sceneTrack?.Flush();
   Atomic(Path.Combine(takeDir,"scene-result.json"),new{
    estimate=prediction.Label,estimateModel="Straight segments at constant speed, 15 m proximity to centre or selected offset, excluding pilot input, commands and dynamics",
    primaryPlane=Lead(scenario.Scene)+1,planes=flights.Select(f=>new{number=f.Index+1,f.Plan.Key,targetPlane=f.Plan.LeadP1?f.Plan.TargetPlane+1:0,f.FirstPart,f.FirstRight,f.LeadSteps,f.ControlSteps,f.DetachedAtStart,simplified=f.Jet&&f.Jet.simplePhysics,f.Contacts,f.Next,f.Coast,f.Failed,
    removed=f.Parts.Count(p=>!p),damaged=f.Parts.Count(p=>p&&p.hitPoints<99.9f),detached=f.Parts.Count(p=>p&&p.IsDetached()),parts=f.Parts.Length})});
  }
  void FlightStep(){
   if(flights.Count==0)return;
   float time=Time.time-began;
   foreach(var f in flights){
    if(!f.Jet)continue;
    while(f.Cue<f.Schedule.Length&&f.Schedule[f.Cue].At<=time){
     var command=f.Schedule[f.Cue++];
     try{
      switch(command.Action){
       case "Gear down":case "Gear up":f.Jet.SetGear(command.Action=="Gear down");break;
       case "Throttle":f.Throttle=command.Value;f.Jet.GetInputs().throttle=f.Throttle;break;
       case "Engines off":case "Engines on":if(f.Jet.Ignition!=(command.Action=="Engines on"))f.Jet.CmdToggleIgnition();break;
       case "Engine failure":case "Wheel failure":case "Control loss":NativeFailure(f.Jet,f.Parts,command.Action,command.Component);break;
       case "Eject":if(!f.Jet.pilots.Any(p=>p&&p.HasEjectionSeat()))throw new InvalidOperationException("No ejection seat");f.Jet.StartEjectionSequence();break;
       case "Coast":case "Resume route":if(f.Index==scenario.Scene.Pilot)throw new InvalidOperationException("Manual flight");f.Coast=command.Action=="Coast";break;
      }
      state.CommandsExecuted++;AddTimeline("command","P"+(f.Index+1)+" / "+command.Action);
     }catch(Exception ex){AddTimeline("command-failed","P"+(f.Index+1)+" / "+command.Action,ex.Message);}
    }
    // Drive every route once per physics step, even when a freshly spawned
    // aircraft has no active combat AI state. AutoAim already filters inputs.
    if(f.Index!=scenario.Scene.Pilot)Guide(f);
    if(time>=nextTrack&&f.Jet.rb){
     var v=f.Jet.transform.GlobalPosition();
     sceneTrack?.WriteLine(FormattableString.Invariant($"{time:F3},{f.Index+1},{v.x:F2},{v.y:F2},{v.z:F2},{f.Jet.rb.velocity.magnitude:F2},{f.Next},{f.Contacts}"));
    }
   }
   if(time>=nextTrack)nextTrack=time+.1f;
  }
  [HarmonyPatch(typeof(Pilot),"Update")]
  class ScenePilot {
   static bool Prefix(Pilot __instance){
    var lab=Instance;
    if(lab&&lab.labActive&&__instance&&__instance.aircraft&&lab.IsSandboxPeer(__instance.aircraft))return false;
    if(!lab||!lab.labActive||lab.flights.Count==0||!__instance.aircraft||(__instance.aircraft==lab.target&&lab.PlayerFlying))return true;
    foreach(var f in lab.flights)if(f.Jet==__instance.aircraft){

     return false;
    }
    return true;
   }
  }
  bool spawningScenePeer;
  [HarmonyPatch(typeof(Aircraft),"SetSimplePhysics")]
  class SceneSpawnPhysics {
   static bool Prefix(Aircraft __instance){
    var lab=Instance;
    if(!lab||!lab.labActive||!lab.spawningScenePeer)return true;
    __instance.SetComplexPhysics();
    return false;
   }
  }
  [HarmonyPatch(typeof(Aircraft),"CheckPhysicsLod")]
  class ScenePhysics {
   static bool Prefix(Aircraft __instance){
    var lab=Instance;if(!lab||!lab.labActive)return true;
    foreach(var f in lab.flights)if(f.Jet==__instance)return false;
    foreach(var b in lab.sandboxBodies)if(b.Unit==__instance)return false;
    return true;
   }
  }
  [HarmonyPatch]
  class SceneAI {
   static IEnumerable<System.Reflection.MethodBase> TargetMethods(){
    return typeof(Pilot).Assembly.GetTypes().Where(t=>t.Name.StartsWith("AIPilot")||t.Name=="PilotParkedState"||t.Name=="PilotPlayerState")
     .Select(t=>AccessTools.DeclaredMethod(t,"FixedUpdateState",new[]{typeof(Pilot)})).Where(m=>m!=null&&!m.IsAbstract);
   }
   static bool Prefix(Pilot __0){
    var lab=Instance;
    if(lab&&lab.labActive&&__0&&__0.aircraft&&lab.IsSandboxPeer(__0.aircraft))return false;
    if(!lab||!lab.labActive||lab.flights.Count==0||!__0||!__0.aircraft||(__0.aircraft==lab.target&&lab.PlayerFlying))return true;
    foreach(var f in lab.flights)if(f.Jet==__0.aircraft){
     return false;
    }
    return true;
   }
  }
  void Guide(Flight f){
   if(state.Phase!="Running"||Time.timeScale<=0||f.Failed||!f.Jet||!f.Jet.rb||!f.Jet.cockpit||f.Jet.cockpit.IsDetached())return;
   try{
    f.ControlSteps++;var a=f.Jet;var inputs=a.GetInputs();inputs.pitch=inputs.roll=inputs.yaw=inputs.brake=0;inputs.throttle=f.Throttle;
    if(f.Coast||f.Next>=f.Plan.Path.Count||!a.pilots[0]||a.pilots[0].ejected||a.pilots[0].dead)return;
    var pos=a.transform.GlobalPosition().AsVector3();var end=Pos(f.Plan.Path[f.Next]);var dir=(end-Pos(f.Plan.Path[f.Next-1])).normalized;
    if((end-pos).magnitude<Mathf.Min(45,f.Plan.Speed*.22f)||Vector3.Dot(end-pos,dir)<=0){
     AddTimeline("route","P"+(f.Index+1)+" passed point "+f.Next);
     if(++f.Next>=f.Plan.Path.Count)return;
     end=Pos(f.Plan.Path[f.Next]);
    }
    if(f.Plan.LeadP1&&f.Contacts==0&&flights[f.Plan.TargetPlane].Contacts==0){
     var other=flights[f.Plan.TargetPlane].Jet;
     if(other&&other.rb){
      var point=other.transform.GlobalPosition().AsVector3()+other.transform.rotation*Offset(f.Plan);
      if(TryLead(point-pos,other.rb.velocity,a.rb.velocity.magnitude,out float eta)){
       end=point+other.rb.velocity*eta;f.LeadSteps++;
      }
     }
    }
    var aim=pos+(end-pos).normalized*Mathf.Max(500,(end-pos).magnitude);
    ((AutopilotPlane)a.autopilot).AutoAim(new GlobalPosition(aim.x,aim.y,aim.z),true,true,false,1.05f,80,false,0,Vector3.zero);
    inputs.throttle=f.Throttle;
   }catch(Exception e){f.Failed=true;AddTimeline("guidance-error","P"+(f.Index+1),e.Message);Logger.LogWarning(e);}
  }
 }
}
