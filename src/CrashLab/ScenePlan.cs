using System;
using System.Collections.Generic;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  const int MaxPlanes=6, MaxPoints=32, MaxShots=4;
  static readonly string[] CueNames={"Gear down","Gear up","Throttle","Engines off","Engines on","Eject","Coast","Resume route","Engine failure","Wheel failure","Control loss"};
  static readonly string[] ShotNames={"Chase","Orbit","Wing","Pilot","Impact","Crew","Overhead","Ground","Far","Placed","Interior","Security"};
  static bool Within(float n,float lo,float hi)=>n>=lo&&n<=hi;
  static Vector3 Pos(RoutePoint p)=>new Vector3(p.X,p.Y,p.Z);
  static RoutePoint Point(Vector3 v)=>new RoutePoint(v.x,v.y,v.z);
  static Vector3 World(Vector3 v)=>new GlobalPosition(v.x,v.y,v.z).ToLocalPosition();
  static int Lead(ScenePlan s)=>Math.Max(0,s.Pilot);
  static void ValidateScene(ScenePlan s){
   if(s==null)return;
   if(s.Planes==null||s.Planes.Count<1||s.Planes.Count>MaxPlanes||s.Pilot< -1||s.Pilot>=s.Planes.Count)
    throw new ArgumentException("Select 1–6 aircraft and at most one pilot.");
   foreach(var p in s.Planes){
    if(p==null||string.IsNullOrWhiteSpace(p.Key)||p.Paint< -1||!Within(p.Speed,20,680)||!Within(p.Fuel,0,1)||!Within(p.Throttle,0,1)||!Within(p.Bank,-180,180))
     throw new ArgumentException("Check aircraft, speed, fuel and attitude.");
    if(p.LeadP1&&(p.TargetPlane<0||p.TargetPlane>=s.Planes.Count||s.Planes[p.TargetPlane]==p||!Within(p.Right,-150,150)||!Within(p.Up,-100,100)||!Within(p.Ahead,-150,150)))
     throw new ArgumentException("Invalid moving target or offset.");
    if(p.Path==null||p.Path.Count<2||p.Path.Count>MaxPoints)throw new ArgumentException("Each plane needs a start and 1–31 destinations.");
    for(int i=0;i<p.Path.Count;i++){
     var q=p.Path[i];
     if(q==null||!Within(q.X,-120000,120000)||!Within(q.Z,-120000,120000)||!Within(q.Y,i==0?2:0,15000)||
        (i>0&&Vector3.Distance(Pos(q),Pos(p.Path[i-1]))<5))throw new ArgumentException("Check route bounds and keep points at least 5 m apart.");
    }
    if(p.Commands==null||p.Commands.Count>32)throw new ArgumentException("Limit of 32 commands per aircraft.");
    foreach(var c in p.Commands)if(c==null||c.Component<0||c.Component>127||!Within(c.At,0,86400)||!Within(c.Value,0,1)||Array.IndexOf(CueNames,c.Action)<0)
     throw new ArgumentException("Invalid timed command.");
   }
   if(s.Cameras==null||s.Cameras.Count>MaxShots)throw new ArgumentException("Up to four additional cameras.");
   foreach(var c in s.Cameras)if(c==null||c.Seat<0||c.Seat>63||c.Plane<0||c.Plane>=s.Planes.Count||Array.IndexOf(ShotNames,c.View)<0||
      !Within(c.OffsetX,-100,100)||!Within(c.OffsetY,-100,100)||!Within(c.OffsetZ,-100,100)||!Within(c.Pitch,-360,360)||!Within(c.Yaw,-360,360)||
      (c.View=="Placed"||c.View=="Security")&&(!Within(c.East,-120000,120000)||!Within(c.North,-120000,120000)||!Within(c.ASL,0,20000)||!Within(c.Pitch,-360,360)||!Within(c.Yaw,-360,360)))
    throw new ArgumentException("Choose a plane and view for each camera.");
  }

  struct Leg {
   public Vector3 Start,Velocity;
   public float From,To;
   public Vector3 At(float time)=>Start+Velocity*(time-From);
  }
  sealed class Forecast {
   public float Time=float.PositiveInfinity,Gap=float.PositiveInfinity;
   public Vector3 Position;
   public int A=-1,B=-1;
   public string Label=>A<0?"No predicted contact on the drawn routes":B<0?
    $"P{A+1}  /  surface in {Time:0.0} s":$"P{A+1} + P{B+1}  /  {Gap:0.0} m apart in {Time:0.0} s";
  }
  // Exact closest approach on each overlapping interval. Positions are global metres
  // and speeds are m/s. The native flight model takes over once the clock starts.
  static void CompareRoutes(List<Leg> first,List<Leg> second,int a,int b,Forecast best){
   int i=0,j=0;
   while(i<first.Count&&j<second.Count){
    Leg u=first[i],v=second[j];
    float begin=Mathf.Max(u.From,v.From),end=Mathf.Min(u.To,v.To);
    if(begin<=end){
     var relative=u.At(begin)-v.At(begin);var speed=u.Velocity-v.Velocity;
     float t=begin+Mathf.Clamp(-Vector3.Dot(relative,speed)/Mathf.Max(.00001f,speed.sqrMagnitude),0,end-begin);
     float gap=Vector3.Distance(u.At(t),v.At(t));
     if(gap<=15&&t<best.Time){best.A=a;best.B=b;best.Time=t;best.Gap=gap;best.Position=(u.At(t)+v.At(t))*.5f;}
    }
    if(u.To<=v.To)i++;if(v.To<=u.To)j++;
   }
  }
  readonly RaycastHit[] surfaceHits=new RaycastHit[128];
  float StaticDistance(Vector3 from,Vector3 delta){
   float distance=delta.magnitude,best=float.PositiveInfinity;
   if(distance<.001f)return best;
   int n=Physics.RaycastNonAlloc(World(from),delta/distance,surfaceHits,distance,~0,QueryTriggerInteraction.Ignore);
   for(int i=0;i<n;i++){
    var h=surfaceHits[i];
    if(!h.collider||h.rigidbody||h.distance>=best||h.collider.GetComponentInParent<UnitPart>()||
       (arena&&h.collider.transform.IsChildOf(arena.transform)))continue;
    best=h.distance;
   }
   if(from.y>=0&&delta.y<0&&from.y+delta.y<=0)best=Mathf.Min(best,distance*from.y/-delta.y);
   return best;
  }
  float GroundAt(Vector3 p){
   p.y=16000;var hit=StaticDistance(p,Vector3.down*16001);return Mathf.Max(0,16000-hit);
  }
  Forecast PredictScene(ScenePlan plan,bool terrain=true){
   var result=new Forecast();var paths=new List<List<Leg>>();
   for(int n=0;n<plan.Planes.Count;n++){
    var p=plan.Planes[n];var legs=new List<Leg>();float t=0;
    for(int i=1;i<p.Path.Count;i++){
     var a=Pos(p.Path[i-1]);var d=Pos(p.Path[i])-a;
     float length=d.magnitude,hit=terrain?StaticDistance(a,d):float.PositiveInfinity;
     var leg=new Leg{Start=a,Velocity=d.normalized*p.Speed,From=t,To=t+Mathf.Min(length,hit)/p.Speed};
     legs.Add(leg);t=leg.To;
     if(hit<=length){
      if(t<result.Time){result.Time=t;result.A=n;result.B=-1;result.Position=leg.At(t);}
      break;
     }
    }
    paths.Add(legs);
   }
   for(int n=0;n<paths.Count;n++){
    var p=plan.Planes[n];
    for(int k=0;k<n;k++){
     var other=plan.Planes[k];
     if(p.LeadP1&&p.TargetPlane==k)CompareRoutes(ShiftPath(paths[k],p,other.Bank),paths[n],k,n,result);
     else if(other.LeadP1&&other.TargetPlane==n)CompareRoutes(paths[k],ShiftPath(paths[n],other,p.Bank),k,n,result);
     else CompareRoutes(paths[k],paths[n],k,n,result);
    }
   }
   return result;
  }
  static List<Leg> ShiftPath(List<Leg> path,ScenePlane p,float bank){
   var shifted=new List<Leg>();
   foreach(var segment in path){
    var leg=segment;leg.Start+=TargetOffset(p,leg.Velocity,bank);shifted.Add(leg);
   }
   return shifted;
  }
  static Vector3 Along(ScenePlane plane,float seconds){
   var position=Pos(plane.Path[0]);float remaining=seconds*plane.Speed;
   for(int i=1;i<plane.Path.Count;i++){
    var next=Pos(plane.Path[i]);float distance=Vector3.Distance(position,next);
    if(remaining<=distance)return Vector3.MoveTowards(position,next,remaining);
    position=next;remaining-=distance;
   }
   return position;
  }
 }
}
