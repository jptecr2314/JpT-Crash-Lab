using System;
using System.Collections.Generic;
namespace NuclearCrashLab
{
 internal static class LabIdentity {
  public const string Name="Jp.T Crash Lab";
  public const string Version="0.7.5";
  public const string MenuTitle="CRASH LAB";
  public const string CatalogId="jpt.crashlab";
 }
 [Serializable] public class RoutePoint {
  public float X,Y,Z;
  public RoutePoint(){}
  public RoutePoint(float x,float y,float z){X=x;Y=y;Z=z;}
  public RoutePoint Copy()=>new RoutePoint(X,Y,Z);
 }
 [Serializable] public class FlightCue {
  public float At=2,Value=.5f;
  public string Action="Gear down";public int Component;
  public FlightCue Copy()=>(FlightCue)MemberwiseClone();
 }
 [Serializable] public class ScenePlane {
  public string Key="SmallFighter1";
  public float Speed=150,Bank,Fuel=.6f,Throttle=.7f;
  public bool Gear,Engines=true;
  public int Paint=-1;
  public bool LeadP1; // Legacy name for moving intercept, TargetPlane defaults to P1.
  public int TargetPlane;
  public float Right,Up,Ahead;
  public string[] Loadout;
  public List<RoutePoint> Path=new List<RoutePoint>();
  public List<FlightCue> Commands=new List<FlightCue>();
  public ScenePlane Copy(){
   var p=(ScenePlane)MemberwiseClone();p.Path=Path.ConvertAll(v=>v.Copy());p.Commands=Commands.ConvertAll(v=>v.Copy());
   if(Loadout!=null)p.Loadout=(string[])Loadout.Clone();return p;
  }
 }
 [Serializable] public class SceneShot {
  public int Plane,Seat;
  public float East,North,ASL,Yaw,Pitch;
  public bool Track;
  public float OffsetX,OffsetY,OffsetZ;
  public string View="Chase";
  public SceneShot Copy()=>(SceneShot)MemberwiseClone();
 }
 [Serializable] public class ScenePlan {
  public List<ScenePlane> Planes=new List<ScenePlane>();
  public List<SceneShot> Cameras=new List<SceneShot>();
  public int Pilot=-1;
  public bool Kelly;
  public bool SpatialReplay=true,EffectsAudio=true;
  public ScenePlan Copy(){var p=(ScenePlan)MemberwiseClone();p.Planes=Planes.ConvertAll(v=>v.Copy());p.Cameras=Cameras.ConvertAll(v=>v.Copy());return p;}
 }
 [Serializable] public class SandboxItem {
  public string Kind="Aircraft",Key="SmallFighter1";
  public float X,Y=65,Z=-160,Yaw,Pitch=20,Roll,Speed=85,Width=45,Height=20,Depth=6;
  public bool Gear;
  public SandboxItem Copy()=>(SandboxItem)MemberwiseClone();
 }
 [Serializable] public class SandboxPlan {
  public List<SandboxItem> Objects=new List<SandboxItem>();
  public bool Video;
  public float Seconds,Rate=1;
  public SandboxPlan Copy(){var c=(SandboxPlan)MemberwiseClone();c.Objects=Objects.ConvertAll(o=>o.Copy());return c;}
 }
 [Serializable] public class Scenario
 {
  // The preference travels with a preset. No alternate solver in 0.7.5.
  public string Study="Standard",Secondary="None";
  public float SecondaryAt=2,CollisionAngle=90;
  public int SecondaryIndex;
  public string BuildLabel="";
  public string Profile="Balanced",Failure="None";
  public float FailureAt=2;
  public int FailureIndex;
  public string PhysicsPreference="Base";
  public string EffectivePhysics=>"Base";
  public bool BlackBox=true,FullContacts=true;
  public string VehicleKey="FastBomber1", Environment="Flat", CameraMode="Auto",DiagnosticMode="None";
  public float X=0,Z=-180,Altitude=100,Pitch=30,Yaw=0,Roll=0,SpeedKmh=220,Descent=35,Fuel=.3f,Throttle=0,TimeScale=1,ArenaSize=1200;
  public bool GearDown=false,EngineOn=false,Equip=false,Record=false;
  public float CameraX=125,CameraY=65,CameraZ=140;
  public float CameraSpeed=35,CameraSensitivity=.12f;
  public string ShellKey="";
  public bool ShowPrediction=true,AimAtTarget=false,AutoSlow=true;
  public float TargetX=0,TargetZ=0,SlowLead=.7f,SlowScale=.2f,SlowHold=.5f;
  public int LiveryIndex=-1;
  public string[] Weapons=null;
  public string MissileKey="";
  public string ContentModId="";
  public bool MissileEnabled=false,MissileAutomatic=true;
  public bool MissileFromGround,WaypointEnabled;
  public float WaypointX,WaypointZ=-3000,WaypointAltitude=1000;
  public bool MissilePrelaunchCue=true;
  public float MissileDelay=1,MissileDistance=800,MissileBearing=180,MissileElevation=0,MissileSpeedKmh=600;
  public int RecordWidth=1920,RecordHeight=1080,RecordFps=30;public float Duration=12;
  public bool ManualFinish;
  public SandboxPlan Sandbox;
  public ScenePlan Scene;
  public Scenario Copy(){var copy=(Scenario)MemberwiseClone();if(Scene!=null)copy.Scene=Scene.Copy();if(Sandbox!=null)copy.Sandbox=Sandbox.Copy();if(Weapons!=null)copy.Weapons=(string[])Weapons.Clone();return copy;}
 }
 public class Command {public string Id,Action;public int Index;public Scenario Scenario;public Scenario[] Trials;public string ContentMode;public string[] ModIds;public float X,Y,Z;}
 public class EquipmentOption {public string Key,Name;public override string ToString()=>Name;}
 public class StationOptions {public string Name;public EquipmentOption[] Options;}
 public class VehicleOptions {public string Key;public EquipmentOption[] Liveries;public StationOptions[] Stations;}
 public class DamageEvent {public int Sequence,PartId,VideoFrame;public float Time,Hp,Pierce,Blast,Fire,Impact,Force;public string Type,Part,Source;}
 public class CatalogEntry {public string Key,Name,Kind,Code;public override string ToString(){return Name+"  ["+Key+"]";}}
 public class State
 {
  public string Phase="Starting",Message="",Vehicle="",Take="",RecordingFile="",LastError="";
  public bool NativePhysics=true,Recording,Paused;
  public float Elapsed,Speed,Altitude,MinHp=100,ImpactSpeed,MaxImpulse;
  public int Parts,DamagedParts,DetachedParts,Contacts,Frames,Pid;
  public double RealFps,FrameTimeMs,FrameP95Ms,SimulationToWallRatio;
  public int ActiveTrackedBodies,ActiveTrackedColliders;
  public int MissilesLaunched,MissileDetonations;public float MissileLaunchTime=-1,MissileClosestDistance=-1;
  public string MissileStatus="Disabled";
  public float FirstDamageTime=-1,FirstDetachTime=-1,FirstJointTime=-1,FirstRemovalTime=-1,FirstSpeed=-1;
  public int RemovedParts,JointNotices;
  public string FirstDetach="",FirstJoint="",FirstRemoval="";
  public string FirstFailure="",FirstDamage="",BatchFolder="",Surface="",DiagnosticMode="None";
  public float FirstFailureTime=-1,FirstContactTime=-1,ImpactEta=-1,PredictedX,PredictedY,PredictedZ,CameraDistance;
  public bool SlowMotion,WaterEntry,PredictionAvailable;
  public int BatchIndex,BatchCount,DamageEvents,DiagnosticPrimitives;
  public int CameraShells,ScenePlanes,CommandsExecuted,SceneContacts;public string ReplayStatus="";
  public float WaypointDistance=-1,CurrentG,PeakG;
  public bool WaypointReached;
  public string FinishReason="";
 }
}
