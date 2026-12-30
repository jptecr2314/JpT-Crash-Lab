using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json.Linq;
using System.Globalization;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  static readonly string[] tabsAudit={"Overview","Propagation","Impacts","Systems","Wreckage","Geometry","Performance","Versions","Trial notes"};
  int reportTab,hitNumber,monitorFrame,mapPick;
  sealed class SampleMs {public float At,Ms;public int Mode;}
  static void ReadFrames(RunInfo info){
   var file=Path.Combine(info.Folder,"frame-times.csv");
   if(!File.Exists(file))return;
   foreach(var line in File.ReadLines(file).Skip(1)){
    var c=line.Split(',');
    if(c.Length<15||c[13]=="True")continue;
    float Read(int j)=>float.Parse(c[j],CultureInfo.InvariantCulture);
    info.Timing.Add(new SampleMs{At=Read(4),Ms=Read(5),Mode=c[9]=="False"?2:c[7]=="True"||c[8]!="0"?1:Math.Abs(Read(10)-1)>.001?3:0});
   }
  }
  void DrawTiming(RunInfo take){
   Section("FRAME TIME   /   "+take.Label);
   var data=take.Timing;if(data.Count==0){Hint("No frame intervals saved.");return;}
   var r=GUILayoutUtility.GetRect(1,130,GUILayout.ExpandWidth(true));Fill(r,Depth);
   float max=Mathf.Max(33,data.Max(d=>d.Ms)),end=Mathf.Max(.01f,data.Last().At);
   if(UnityEngine.Event.current.type==EventType.Repaint){
    for(int i=0;i<data.Count;i++){
     var d=data[i];float x=r.x+Mathf.Clamp01(d.At/end)*(r.width-1);
     DrawSegment(new Vector2(x,r.yMax),new Vector2(x,r.yMax-125*d.Ms/max),routeColors[d.Mode],1.5f);
    }
    float hit=take.Result.FirstContactTime;
    if(hit>=0&&hit<=end){float x=r.x+hit/end*r.width;DrawSegment(new Vector2(x,r.y),new Vector2(x,r.yMax),Coral,2);}
    Caption(new Rect(r.x+6,r.y+3,220,22),$"{max:0.0} ms   /   {end:0.00} s",Ink,12,true);
   }
   var names=new[]{"Real time","Capture","Out of focus","Time scaled"};
   for(int k=0;k<4;k++){
    var v=data.Where(d=>d.Mode==k).Select(d=>(double)d.Ms).OrderBy(ms=>ms).ToArray();if(v.Length==0)continue;
    var row=GUILayoutUtility.GetRect(1,25,GUILayout.ExpandWidth(true));
    FitText(row,$"{names[k]}    {v.Length} frames    P95 {PerformanceStats.Percentile(v,.95):0.0} ms    Max {v.Last():0.0} ms",routeColors[k],13,true);
   }
   Hint("Red marks contact. Other colours identify sampling conditions. Focus loss takes precedence over capture.");
  }
  void DrawWreckMap(NodeLog[] nodes){
   var parts=nodes.Where(n=>n.End!=null&&n.Removed<0).ToArray();if(parts.Length==0){Hint("No positions available.");return;}
   mapPick=Mathf.Clamp(mapPick,0,parts.Length-1);
   var r=GUILayoutUtility.GetRect(1,272,GUILayout.ExpandWidth(true));Fill(r,Depth);
   float minX=parts.Min(n=>n.End[0]),maxX=parts.Max(n=>n.End[0]),minZ=parts.Min(n=>n.End[2]),maxZ=parts.Max(n=>n.End[2]);
   float scale=Math.Min((r.width-42)/Math.Max(1,maxX-minX),230/Math.Max(1,maxZ-minZ));
   Vector2 At(NodeLog n)=>r.center+scale*new Vector2(n.End[0]-(minX+maxX)/2,(minZ+maxZ)/2-n.End[2]);
   var e=UnityEngine.Event.current;
   if(e.type==EventType.MouseDown&&r.Contains(e.mousePosition)){mapPick=Array.IndexOf(parts,parts.OrderBy(n=>(At(n)-e.mousePosition).sqrMagnitude).First());e.Use();}
   if(e.type==EventType.Repaint){
    for(int i=1;i<8;i++){float x=r.x+i*r.width/8;DrawSegment(new Vector2(x,r.y),new Vector2(x,r.yMax),Divider,1);}
    foreach(var n in parts)Dot(At(n),4,lensColors[LensState(n,float.MaxValue)]);
    Dot(At(parts[mapPick]),9,Color.white,2);
    Caption(new Rect(r.x+10,r.y+2,202,22),$"N ↑     {r.width/scale:0.0} m across",Ink,13,true);
   }
   mapPick=CycleItem("Final position",mapPick,parts.Select(ComponentKey).ToArray());
   var v=parts[mapPick];Hint($"E {v.End[0]:0.0}   N {v.End[2]:0.0}   ASL {v.End[1]:0.0} m    /    {v.Mass:0.0} kg    /    {LossText(v)}");
   if(HasMotion&&SceneButton("Locate in 3D"))InspectAt(v,takeEnd:true);
  }
  void InspectAt(NodeLog n,float at=0,bool takeEnd=false){
   EnterWorld();worldPlane=n.Plane;showLinks=true;
   lensIndex=Math.Max(0,run.Audit.Nodes.Where(x=>x.Plane==n.Plane).ToList().IndexOf(n));
   WorldSeek(takeEnd?timestamps.Last():at);
   var g=ghosts.Find(x=>!x.Seat&&x.PartId==n.Id);
   if(g!=null&&g.Root.gameObject.activeSelf){camera.transform.position=g.Root.position-camera.transform.forward*19;SeedFreeCamera();}
  }
  void ReportPage(PlaneLog p,NodeLog[] nodes,Action<string,string,string,Color> line){
   var a=run.Audit;var ids=new HashSet<int>(nodes.Select(n=>n.Id));
   if(reportTab==8){DrawStudyNotes(line);return;}
   if(reportTab==1){
    Section("OBSERVED ORDER   /   SELECT AN EVENT TO INSPECT");
    Hint("Same-time events may be simultaneous. A notice is not proof of a broken connection.");
    var events=nodes.SelectMany(n=>new[]{n.Damage,n.Joint,n.Break,n.Detach,n.Removed}.Select((t,i)=>new{n,t,i})).Where(x=>x.t>=0).OrderBy(x=>x.t);
    foreach(var e in events){
     string kind=new[]{"HP loss","Joint notice","Own mount",e.n.Inherited?"With parent":"Separation","Removed"}[e.i];
     var r=GUILayoutUtility.GetRect(1,30,GUILayout.ExpandWidth(true));
     if(Hot(r))Fill(r,Hover);
     FitText(r,$"{e.t:0.000} s     {kind}     {NameOf(a,e.n.Parent)}   ›   {e.n.Name}",lensColors[Math.Min(5,e.i+1)],13);
     if(HasMotion&&GUI.Button(r,GUIContent.none,GUIStyle.none)){InspectAt(e.n,e.t);break;}
    }
    if(!events.Any())Hint("No recorded failures.");
   }else if(reportTab==2){
    var hits=a.Hits.Where(h=>h.Plane==p.Plane).ToArray();
    if(hits.Length==0&&p.First!=null)hits=new[]{p.First};
    if(hits.Length==0){Hint("No collision callbacks.");return;}
    hitNumber=Mathf.RoundToInt(Slide("Contact",Mathf.Clamp(hitNumber+1,1,hits.Length),1,Math.Max(2,hits.Length),""))-1;hitNumber=Math.Min(hitNumber,hits.Length-1);
    var h=hits[hitNumber];var v=h.Point;
    line(NameOf(a,h.Id),ShortTime(h.At),h.Other,Mint);
    line("Relative speed",$"{h.Speed:0.0} m/s",$"{h.Impulse:0.0} N·s   /   "+(h.Angle<0?"Unknown angle":$"{h.Angle:0.0}°"),Ink);
    line("Contact (m)",$"E {v[0]:0.0}",$"N {v[2]:0.0}    ASL {v[1]:0.0}",Ink);
    Hint($"{hits.Length} saved for this plane. One collision may appear on several parts. Point is the first contact, impulse is for the callback.");
    if(HasMotion&&SceneButton("Show contact in 3D")){InspectAt(nodes.First(n=>n.Id==h.Id),h.At);pinHit=h;}
   }else if(reportTab==3){
    var samples=a.Systems.Where(s=>s.Plane==p.Plane).ToArray();if(samples.Length==0){Hint("No system samples.");return;}
    var i=Mathf.Clamp(monitorFrame,0,samples.Length-1);if(samples.Length>1)i=Mathf.RoundToInt(Slide("Sample",i+1,1,samples.Length,""))-1;
    monitorFrame=i;var v=samples[i];
    line("Flight systems",ShortTime(v.At),$"Fuel {v.Fuel:0.0} kg   /   Power {v.Throttle:P0}",Mint);
    line("Controls",$"{v.Unlocked} / {v.Controls} free",$"Roll {v.Roll:0.00}   Pitch {v.Pitch:0.00}   Yaw {v.Yaw:0.00}",Ink);
    line("Live physics",$"{v.Bodies} bodies",$"{v.Colliders} colliders   /   {v.Gear} deployed gear",Ink);
    line("Connected",$"{v.Parts} parts",$"{v.Working} / {v.Engines} spinning",Ink);
    for(int k=0;k<(v.Rpm?.Length??0);k++)line("Engine "+(k+1),v.Rpm[k]<0?"—":v.Rpm[k].ToString("P1"),v.Operable?[k]==false?"RPM ratio   /   offline":"RPM ratio",v.Operable?[k]==false?Coral:Ink);
    Hint("Counts cover original objects. Rotation alone does not establish engine health.");
   }else if(reportTab==4)DrawWreckMap(nodes);
   else if(reportTab==5){
    Section("COLLIDERS AT PREPARATION   /   ALL AIRCRAFT");
    line("Stored bounds",$"{a.Shapes.Count} / {a.TotalShapes}",$"{a.TestedPairs} shape tests",Ink);
    Hint("Initial intersections can be intentional. Same body, ignored layers and ignored pairs are labelled. Lightweight skips penetration tests.");
    foreach(var v in a.Overlaps.Where(v=>ids.Contains(v.A)).OrderByDescending(v=>v.Depth).Take(120))
     line(NameOf(a,v.A),NameOf(a,v.B),$"{v.Depth:0.000} m   /   "+(v.Ignored?"ignored":"review"),v.Ignored?Soft:Mint);
    Section("ATTACHED TO LARGEST GROUP");
    foreach(var n in Retained(a,p.Plane))line(n.Name,$"{n.Mass:0.0} kg","via "+NameOf(a,n.Parent)+"   /   "+LossText(n),Ink);
   }else if(reportTab==6){DrawTiming(run);if(baseline!=null)DrawTiming(baseline);}
   else if(reportTab==7){
    if(baseline?.Audit==null){Hint("Select another recorded trial in Compare.");return;}
    var b=baseline.Audit;var other=b.Planes.FirstOrDefault(x=>x.Key==p.Key&&x.Plane==p.Plane)??b.Planes.FirstOrDefault(x=>x.Key==p.Key);
    if(other==null){Hint("Choose a baseline with the same aircraft key.");return;}
    line("Aircraft",p.Key,"A   /   B by name and occurrence",Mint);
    line("Version A",a.Version,a.Package??run.Label,Ink);line("Version B",b.Version,b.Package??baseline.Label,Ink);
    line("Separated",p.Separated+" / "+other.Separated,"Check speed and setup before comparing",Mint);
    var peer=b.Nodes.Where(n=>n.Plane==other.Plane).GroupBy(n=>n.Name).ToDictionary(g=>g.Key,g=>new Queue<NodeLog>(g));
    foreach(var n in nodes){
     var z=peer.TryGetValue(n.Name,out var q)&&q.Count>0?q.Dequeue():null;
     line(n.Name,z==null?"Only A":$"{n.Mass:0.0} / {z.Mass:0.0} kg",z==null?"":ShortTime(n.Detach)+"   /   "+ShortTime(z.Detach),Ink);
    }
    foreach(var n in peer.Values.SelectMany(q=>q))line(n.Name,"Only B","",Soft);
   }
  }
 }
}
