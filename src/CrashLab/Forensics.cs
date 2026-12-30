using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using UnityEngine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  sealed class Shape {
   public int Part; public string Kind; public float[] Center,Size,Rotation;
   [JsonIgnore] public Collider Source; [JsonIgnore] public Bounds Box;
  }
  sealed class Interference { public int A,B; public float Depth; public bool Ignored; }
  sealed class SystemRead {
   public int Plane,Controls,Unlocked,Engines,Working,Gear,Parts,Bodies,Colliders;
   public bool?[] Operable;
   public float At,Fuel,Roll,Yaw,Pitch,Throttle;public float[] Rpm;
  }
  sealed class Equipment {
   public IEngine[] Motors;public Aircraft Jet;public ControlSurface[] Surfaces;public LandingGear[] Wheels;public Collider[] Shapes;
   public Rigidbody[] Bodies;public UnitPart[] Parts;
  }
  readonly List<Equipment> monitors=new List<Equipment>();
  float sensorDue;
  static T[] Components<T>(IEnumerable<UnitPart> parts) where T:Component =>
    parts.Where(p=>p).SelectMany(p=>p.GetComponentsInChildren<T>()).Where(x=>x).Distinct().ToArray();
  static IEngine[] Powerplants(Aircraft a){
   if(!a)return Array.Empty<IEngine>();
   return a.engineStates.Concat(a.engines).Where(e=>e is Component c&&c).Distinct().ToArray();
  }
  static LandingGear[] GearUnits(Aircraft a){
   if(!a)return Array.Empty<LandingGear>();
   return UnityEngine.Object.FindObjectsByType<LandingGear>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(x=>ReferenceEquals(Get(x,"aircraft"),a))
    .OrderBy(x=>x.name,StringComparer.Ordinal).ThenBy(x=>a.transform.InverseTransformPoint(x.transform.position).x).ToArray();
  }
  void StartSensors(){
   monitors.Clear();sensorDue=0;failureDone=false;
   foreach(var p in audit.Planes){
    var parts=audit.Nodes.Where(n=>n.Plane==p.Plane&&n.Live).Select(n=>n.Live).ToArray();
    var gear=new Equipment{Jet=p.Unit as Aircraft,Parts=parts,Bodies=parts.Where(n=>n.rb).Select(n=>n.rb).Distinct().ToArray(),
     Motors=Powerplants(p.Unit as Aircraft),Wheels=GearUnits(p.Unit as Aircraft),Surfaces=Components<ControlSurface>(parts),Shapes=Components<Collider>(parts).Where(c=>!c.isTrigger&&c.enabled).ToArray()};
    monitors.Add(gear);
    audit.TotalShapes+=gear.Shapes.Length;
    var local=new List<Shape>();
    foreach(var c in gear.Shapes){
     if(audit.Shapes.Count>=4096)break;
     var body=c.GetComponentInParent<UnitPart>();
     if(!body||!nodeById.ContainsKey(body.GetInstanceID()))continue;
     var tr=body.transform;var b=c.bounds;var inv=Quaternion.Inverse(tr.rotation);
     var pos=b.center;var size=b.size;var rot=Quaternion.identity;
     if(c is BoxCollider box){pos=c.transform.TransformPoint(box.center);size=Vector3.Scale(box.size,c.transform.lossyScale);rot=c.transform.rotation;}
     var q=inv*rot;
     var sh=new Shape{Part=body.GetInstanceID(),Kind=c.GetType().Name,Source=c,Box=b,Center=XYZ(inv*(pos-tr.position)),Size=XYZ(size),Rotation=new[]{q.x,q.y,q.z,q.w}};
     local.Add(sh);audit.Shapes.Add(sh);
    }
    // Snapshot at prepare only. Never move, wake or attach colliders.
    if(scenario.Profile!="Lightweight"){
     local.Sort((a,b)=>a.Box.min.x.CompareTo(b.Box.min.x));
     for(int i=0;i<local.Count&&audit.BoundsPairs<8192;i++){
      var a=local[i];
      for(int j=i+1;j<local.Count&&audit.BoundsPairs<8192;j++){
       var b=local[j];if(b.Box.min.x>a.Box.max.x)break;
       if(a.Part==b.Part||!a.Box.Intersects(b.Box))continue;
       audit.BoundsPairs++;
       var x=a.Source;var y=b.Source;
       bool Convex(Collider c)=>c is BoxCollider||c is SphereCollider||c is CapsuleCollider||c is MeshCollider mc&&mc.convex;
       if(!Convex(x)&&!Convex(y))continue;
       if(!Convex(x)){var swap=x;x=y;y=swap;}
       audit.TestedPairs++;
       if(Physics.ComputePenetration(x,x.transform.position,x.transform.rotation,y,y.transform.position,y.transform.rotation,out var dir,out var depth)&&depth>.001f){
        bool ignored=x.attachedRigidbody&&x.attachedRigidbody==y.attachedRigidbody||Physics.GetIgnoreLayerCollision(x.gameObject.layer,y.gameObject.layer)||Physics.GetIgnoreCollision(x,y);
        audit.Overlaps.Add(new Interference{A=a.Part,B=b.Part,Depth=depth,Ignored=ignored});
       }
      }
     }
    }
    foreach(var sh in local)sh.Source=null;
   }
  }
  void PollSystems(float t){
   if(t<sensorDue||audit.Systems.Count>=12000)return;
   sensorDue=t+(scenario.Profile=="Lightweight"?.5f:scenario.Profile=="Cinematic"?.095f:.195f);
   for(int i=0;i<monitors.Count;i++){
    var h=monitors[i];var a=h.Jet;
    var row=new SystemRead{Plane=i,At=t,Fuel=-1,Bodies=h.Bodies.Count(x=>x&&x.gameObject.activeInHierarchy),Colliders=h.Shapes.Count(x=>x&&x.enabled&&x.gameObject.activeInHierarchy),
     Gear=h.Wheels.Count(x=>x&&x.isActiveAndEnabled),Controls=h.Surfaces.Length,Unlocked=h.Surfaces.Count(x=>x&&x.enabled&&Flag(x,"locked")==false),
     Parts=h.Parts.Count(x=>x&&!x.IsDetached())};
    if(a){
     row.Fuel=a.GetFuelQuantity();var input=a.GetInputs();
     row.Roll=input.roll;row.Pitch=input.pitch;row.Yaw=input.yaw;row.Throttle=input.throttle;
     row.Engines=h.Motors.Length;
     row.Operable=h.Motors.Select(e=>e is Component c&&c?Flag(c,"operable"):null).ToArray();
     row.Rpm=h.Motors.Select(e=>e is Component c&&c?e.GetRPMRatio():-1f).ToArray();
     row.Working=row.Rpm.Count(x=>x>.01f);
    }
    audit.Systems.Add(row);
   }
  }
  static string ComponentKey(NodeLog n)=>n.Name+" #"+n.Id;
  static string NameOf(Investigation data,int id)=>data.Nodes.FirstOrDefault(x=>x.Id==id)?.Name??"?";
  static IEnumerable<NodeLog> Retained(Investigation a,int plane){
   var main=a.Planes[plane].Groups.FirstOrDefault();
   return a.Nodes.Where(n=>n.Plane==plane&&n.Removed<0&&n.Parent!=0&&n.Group==main?.Root&&n.Detach<0);
  }
  static string LossText(NodeLog n)=>n.InitialHp>0?$"{Mathf.Clamp01(1-n.FinalHp/n.InitialHp):P0} HP lost":"HP unavailable";
  static float LossAt(NodeLog n,float time){
   if(n.InitialHp<=0)return -1;
   if(n.Loss!=null)for(int k=n.Loss.Count-1;k>=0;k--)if(n.Loss[k][0]<=time)return Mathf.Clamp01(1-n.Loss[k][1]/n.InitialHp);
   return 0;
  }
  static string ShortTime(float t)=>t<0?"—":t.ToString("0.000")+" s";
  static string BuildBrief(Investigation a,State r){
   var s=new StringBuilder();
   s.AppendLine($"Jp.T Crash Lab {a.Version}    /    {a.Profile}    /    Physics {a.Effective}");
   s.AppendLine($"Recorded contacts {a.TotalHits}   •   Joint notices {a.Warnings}   •   Capture frames {r.Frames}");
   s.AppendLine($"Initial colliders {a.TotalShapes}   •   Overlap tests {a.TestedPairs}   •   Intersections {a.Overlaps.Count} (including ignored pairs)");
   foreach(var p in a.Planes){
    s.AppendLine($"\nP{p.Plane+1}   {p.Key}    /    {p.Separated} separated    /    {p.Inherited} inherited    /    {p.Removed} removed");
    var h=p.First;
    if(h!=null)s.AppendLine($"First contact {h.At:F3} s   {NameOf(a,h.Id)}   {h.Speed:F2} m/s   {h.Impulse:F1} N·s   {h.Angle:F1} deg");
    foreach(var n in a.Nodes.Where(n=>n.Plane==p.Plane).OrderBy(n=>n.Detach<0?float.MaxValue:n.Detach))
     s.AppendLine($"{ComponentKey(n)}   parent {n.Parent}   {n.Mass:F1} kg   {LossText(n)}   damage {ShortTime(n.Damage)}   joint {ShortTime(n.Joint)}   separation {ShortTime(n.Detach)}   group {n.Group}");
    s.AppendLine("Attached to largest remaining group (review candidates only): "+string.Join(", ",Retained(a,p.Plane).Select(ComponentKey)));
   }
   foreach(var v in a.Overlaps)s.AppendLine($"Overlap {v.A} / {v.B}   {v.Depth:F3} m   ignored or same body {v.Ignored}");
   return s.AppendLine("Recorded order is not proof of causation. A joint notice alone is not a separation.").ToString();
  }
  void WriteBrief(){
   string path=Path.Combine(takeDir,"diagnosis.txt");
   if(!File.Exists(path))File.WriteAllText(path,BuildBrief(audit,state),Encoding.UTF8);
  }
  static JObject PerfData(string path){
   var file=Path.Combine(path,"performance-summary.json");
   return File.Exists(file)?JObject.Parse(File.ReadAllText(file)):new JObject();
  }
 }
}
