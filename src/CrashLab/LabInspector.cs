using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Rendering.Universal;
namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  sealed class CountInfo {public string Name;public int Occurrence,Seen,Loose,WithParent;}
  sealed class FrequencyMap {public string Key,Tag; public int Runs; public Dictionary<string,CountInfo> Parts=new Dictionary<string,CountInfo>();}
  FrequencyMap currentMap;
  readonly Dictionary<int,CountInfo> rates=new Dictionary<int,CountInfo>();
  static IEnumerable<(NodeLog node,string key,int count)> PartIndex(Investigation data,int plane){
   var occurrence=new Dictionary<string,int>();
   foreach(var n in data.Nodes.Where(x=>x.Plane==plane)){
    occurrence.TryGetValue(n.Name,out int no);occurrence[n.Name]=no+1;
    yield return (n,n.Name+"#"+no,no);
   }
  }
  void AdvanceMap(string folder,List<SeriesPoint> series){
   if(series.Count==1)currentMap=new FrequencyMap{Key=scenario.VehicleKey,Tag=scenario.BuildLabel};
   if(currentMap.Key!=scenario.VehicleKey||currentMap.Tag!=scenario.BuildLabel)return;
   currentMap.Runs++;
   foreach(var x in PartIndex(audit,primaryFlight)){
    if(!currentMap.Parts.TryGetValue(x.key,out var c))
     currentMap.Parts[x.key]=c=new CountInfo{Name=x.node.Name,Occurrence=x.count};
    c.Seen++;if(x.node.Detach>=0)c.Loose++;if(x.node.Inherited)c.WithParent++;
   }
   Atomic(Path.Combine(folder,"frequency.json"),currentMap);
   if(series.Count==state.BatchCount){
    foreach(var row in series){
     string dir=Path.Combine(Path.GetDirectoryName(takeDir),row.Take);
     if(Directory.Exists(dir))Atomic(Path.Combine(dir,"frequency.json"),currentMap);
    }
   }
  }
  float spreadView,cutDistance,originalNear,originalFov,focusMetres=50,filmLens=38;
  bool overlayIntact,largest,adaptive,slice,useLens,defocus;
  int inspectTab;
  float[] eventTimes=Array.Empty<float>();
  Material shadowGhost;
  string inspectorNote="";
  void InitInspection(){
   originalNear=camera.nearClipPlane;originalFov=camera.fieldOfView;
   possibleGaps.Clear();heaviestId=0;filmLens=12/Mathf.Tan(originalFov*.5f*Mathf.Deg2Rad);inspectTab=0;inspectorNote="";
   foreach(var g in ghosts){g.Initial=g.Actual;g.StartQ=g.Root.rotation;g.Meshes=g.Root.GetComponentsInChildren<MeshRenderer>(true);}
   eventTimes=run.Audit?.Nodes.SelectMany(n=>new[]{n.Detach,n.Break,n.Damage}).Concat(new[]{run.Result.FirstContactTime}).Where(t=>t>=0).Distinct().OrderBy(t=>t).ToArray()??Array.Empty<float>();
   if(run.Audit==null)return;
   shadowGhost=colors3d[17]?new Material(colors3d[17]):null;
   if(shadowGhost)shadowGhost.SetColor(shadowGhost.HasProperty("_BaseColor")?"_BaseColor":"_Color",new Color(.18f,.94f,.8f,.22f));
   rates.Clear();var file=Path.Combine(run.Folder,"frequency.json");
   if(File.Exists(file)){
    var map=JsonConvert.DeserializeObject<FrequencyMap>(File.ReadAllText(file));
    foreach(var x in PartIndex(run.Audit,run.Audit.Primary))if(map.Parts.TryGetValue(x.key,out var c))rates[x.node.Id]=c;
   }
  }
  int RateIndex(NodeLog n)=>rates.TryGetValue(n.Id,out var c)&&c.Seen>0?6+Mathf.RoundToInt(10f*c.Loose/c.Seen):18;
  void ResetInspection(){
   spreadView=0;largest=adaptive=overlayIntact=slice=useLens=defocus=false;
   if(camera&&originalNear>0){camera.nearClipPlane=originalNear;camera.fieldOfView=originalFov;}
   captureSession?.SetOptics(false,0,0);
   if(ghostRoot)PositionGhosts();
  }
  void CloseInspection(){
   ResetInspection();if(shadowGhost)UnityEngine.Object.Destroy(shadowGhost);
   shadowGhost=null;rates.Clear();originalNear=0;
  }
  Ghost ReplayAnchor()=>ghosts.FirstOrDefault(g=>g.Plane==worldPlane&&!g.Seat&&g.Root.gameObject.activeSelf&&lensNodes.TryGetValue(g.PartId,out var n)&&n.Parent==0)
    ??ghosts.FirstOrDefault(g=>g.Plane==worldPlane&&!g.Seat&&g.Root.gameObject.activeSelf);
  void PositionGhosts(){
   var origin=ReplayAnchor();
   foreach(var g in ghosts)if(g.Root.gameObject.activeSelf){
    var offset=Vector3.zero;
    if(origin!=null&&g.Plane==worldPlane&&spreadView>0&&!g.Seat&&g!=origin){
     var initial=g.Initial-origin.Initial;
     if(initial.sqrMagnitude<.05f&&g.Meshes.Length>0)initial=g.Meshes[0].bounds.center-g.Root.position;
     offset=origin.Root.rotation*Quaternion.Inverse(origin.StartQ)*(initial+.85f*initial.normalized)*spreadView;
    }
    g.Root.position=g.Actual+offset;
   }
  }
  void UpdateOptics(){
   camera.fieldOfView=useLens?2*Mathf.Atan(12/filmLens)*Mathf.Rad2Deg:originalFov;
   camera.nearClipPlane=slice?Mathf.Clamp(cutDistance,originalNear,camera.farClipPlane-1):originalNear;
   captureSession.SetOptics(defocus,focusMetres,filmLens);
   if(!overlayIntact||!shadowGhost)return;
   var anchor=ReplayAnchor();if(anchor==null)return;
   var delta=anchor.Root.rotation*Quaternion.Inverse(anchor.StartQ);
   foreach(var g in ghosts){
    if(g.Plane!=worldPlane||g.Seat)continue;
    var pose=Matrix4x4.TRS(anchor.Actual+delta*(g.Initial-anchor.Initial),delta*g.StartQ,Vector3.one);
    foreach(var mr in g.Meshes){
     if(!mr)continue;
     var mesh=mr.GetComponent<MeshFilter>()?.sharedMesh;if(!mesh)continue;
     var tr=mr.transform;
     var matrix=pose*Matrix4x4.TRS(tr.localPosition,tr.localRotation,tr.localScale);
     for(int i=0;i<mesh.subMeshCount;i++)Graphics.DrawMesh(mesh,matrix,shadowGhost,0,camera,i,null,UnityEngine.Rendering.ShadowCastingMode.Off,false,null,UnityEngine.Rendering.LightProbeUsage.Off);
    }
   }
  }
  int heaviestId;
  bool TrackLargest(){
   var detached=ghosts.Where(g=>g.Plane==worldPlane&&g.Detached&&g.Root.gameObject.activeSelf&&lensNodes.ContainsKey(g.PartId)).ToList();
   if(detached.Count==0)return false;
   int RootOf(Ghost g){
    var n=lensNodes[g.PartId];int i=0;
    while(i++<64&&(n.Break<0||n.Break>worldTime)&&ghostIds.TryGetValue(n.Parent,out var par)&&par.Detached&&lensNodes.TryGetValue(n.Parent,out var parent))n=parent;
    return n.Id;
   }
   var group=detached.GroupBy(RootOf).OrderByDescending(h=>h.Sum(g=>lensNodes[g.PartId].Mass)).First();
   heaviestId=group.Key;float m=0;Vector3 at=Vector3.zero;
   foreach(var g in group){float weight=Mathf.Max(.01f,lensNodes[g.PartId].Mass);m+=weight;at+=g.Root.position*weight;}
   at/=m;camera.transform.position=at+followOffset;camera.transform.LookAt(at);SeedFreeCamera();return true;
  }
  static Bounds? Extent(Ghost g){
   Bounds? box=null;
   foreach(var m in g.Meshes)if(m&&m.enabled&&m.gameObject.activeInHierarchy){
    if(box==null)box=m.bounds;
    else{var b=box.Value;b.Encapsulate(m.bounds);box=b;}
   }
   return box;
  }
  static float DistanceBounds(Bounds a,Bounds b){
   var diff=a.center-b.center;var sum=a.extents+b.extents;
   return Vector3.Max(Vector3.zero,new Vector3(Mathf.Abs(diff.x),Mathf.Abs(diff.y),Mathf.Abs(diff.z))-sum).magnitude;
  }
  readonly List<(int id,float gap)> possibleGaps=new List<(int,float)>();
  int gapChoice;
  void ScanGaps(){
   spreadView=0;PositionGhosts();possibleGaps.Clear();gapChoice=0;
   foreach(var n in lensNodes.Values){
    if(n.Plane!=worldPlane||!n.Known||n.Parent==0||n.Break>=0&&n.Break<=worldTime||
      !ghostIds.TryGetValue(n.Id,out var g)||!ghostIds.TryGetValue(n.Parent,out var p))continue;
    var b=Extent(g);var a=Extent(p);
    if(a.HasValue&&b.HasValue){float gap=DistanceBounds(a.Value,b.Value);if(gap>.1f)possibleGaps.Add((n.Id,gap));}
   }
   possibleGaps.Sort((a,b)=>b.gap.CompareTo(a.gap));
   inspectorNote=$"{possibleGaps.Count} possible gaps   /   {worldTime:0.00} s";
   if(possibleGaps.Count>0)SelectPart(possibleGaps[0].id);
  }
  void FrameStructure(){
   var g=ReplayAnchor();if(g==null)return;
   var radius=ghosts.Where(x=>x.Plane==worldPlane&&!x.Seat&&!x.Detached&&x.Root.gameObject.activeSelf)
    .Select(x=>Extent(x)).Where(b=>b.HasValue).Select(b=>Vector3.Distance(b.Value.center,g.Actual)+b.Value.extents.magnitude).DefaultIfEmpty(10f).Max();
   camera.transform.position=g.Actual-camera.transform.forward*Mathf.Clamp(radius*1.38f/Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad),15,600);
   SeedFreeCamera();
  }
  void SelectPart(int id){
   int idx=run.Audit.Nodes.Where(n=>n.Plane==worldPlane).ToList().FindIndex(n=>n.Id==id);
   if(idx<0)return;lensIndex=idx;showLinks=true;RefreshLens();
  }
  void DrawInspection(){
   if(run.Audit==null)return;
   float top=showLinks&&(lensMode==1||lensMode==2)?304:261;
   const float left=16,width=302;
   float h=Mathf.Min(354,UiH-122-top);
   Floating(new Rect(left,top,width,h));
   bool B(int i,string title,bool on=false)=>KeyButton(new Rect(left+9+(i%2)*144,top+9+(i/2)*34,139,30),title,"",on);

   for(int tab=0;tab<2;tab++)if(B(tab,tab==0?"Analysis":"Camera & film",inspectTab==tab))inspectTab=tab;
   GUI.BeginGroup(new Rect(left+6,top+44,width-12,h-49));
   inspectionScroll=GUI.BeginScrollView(new Rect(0,0,width-12,h-49),inspectionScroll,new Rect(0,0,width-33,inspectTab==0?305:350));
   bool Btn(int x,int y,string name,bool active=false)=>KeyButton(new Rect(3+134*x,y,130,29),name,"",active);
   void Lbl(int y,string t)=>FitText(new Rect(5,y,258,23),t,Ink,12);
   float Meter(int y,float v,float min,float max)=>GUI.HorizontalSlider(new Rect(6,y,253,19),v,min,max);
   if(inspectTab==0){
    if(Btn(0,0,"Before / after",overlayIntact))overlayIntact=!overlayIntact;
    if(Btn(1,0,"Section cut",slice)){slice=!slice;var p=ReplayAnchor();if(p!=null)cutDistance=Mathf.Max(1,Vector3.Dot(p.Actual-camera.transform.position,camera.transform.forward));}
    if(slice){Lbl(34,$"View cut    {cutDistance:0.0} m");cutDistance=Meter(57,cutDistance,.1f,Mathf.Max(150,cutDistance+20));}
    else {Lbl(34,$"Explode    {spreadView:0.00}×");float v=Meter(57,spreadView,0,2.5f);if(v!=spreadView){spreadView=v;PositionGhosts();}}
    if(Btn(0,79,"Series map",showLinks&&lensMode==5)){lensMode=5;showLinks=true;RefreshLens();FrameStructure();}
    if(Btn(1,79,"Scan gaps"))ScanGaps();
    var pick=run.Audit.Nodes.Where(n=>n.Plane==worldPlane).ElementAtOrDefault(lensIndex);
    if(pick!=null){
     Lbl(112,rates.TryGetValue(pick.Id,out var c)?$"{pick.Name}    {c.Loose}/{c.Seen} loose · {c.WithParent} with parent":"Frequency needs a completed series");
     var trail=new List<string>();var n=pick;
     while(n!=null&&trail.Count<32){trail.Add(n.Name);lensNodes.TryGetValue(n.Parent,out n);}
     trail.Reverse();Lbl(137,string.Join("  ›  ",trail));
     if(Btn(0,165,"↑ Parent"))SelectPart(pick.Parent);
     var kids=lensNodes.Values.Where(v=>v.Parent==pick.Id).ToList();
     if(Btn(1,165,"↓ Children  "+kids.Count)&&kids.Count>0)SelectPart(kids[0].Id);
     var peers=lensNodes.Values.Where(v=>v.Plane==worldPlane&&v.Parent==pick.Parent).ToList();
     if(Btn(0,198,"Next sibling")&&peers.Count>0)SelectPart(peers[(peers.IndexOf(pick)+1)%peers.Count].Id);
     if(Btn(1,198,"Next gap")&&possibleGaps.Count>0){
      gapChoice=(gapChoice+1)%possibleGaps.Count;SelectPart(possibleGaps[gapChoice].id);
     }
    }
    Lbl(231,inspectorNote);Lbl(255,possibleGaps.Count>0?$"Bounds gap {possibleGaps[gapChoice].gap:0.00} m · verify visually":"Bounds are approximate. Check visually.");
    Lbl(279,"Series   green 0%   red 100%   grey unknown");
   }else{
    if(Btn(0,0,"Largest debris",largest)){largest=!largest;followPiece=rail=false;followOffset=-camera.transform.forward*35;}
    if(Btn(1,0,"Event slow-mo",adaptive))adaptive=!adaptive;
    if(Btn(0,33,"Lens",useLens))useLens=!useLens;
    if(Btn(1,33,"Depth of field",defocus)){defocus=!defocus;if(defocus)useLens=true;}
    Lbl(68,$"Lens   {filmLens:0} mm");filmLens=Meter(91,filmLens,14,150);
    Lbl(112,$"Focus   {focusMetres:0.0} m");focusMetres=Meter(136,focusMetres,.5f,300);
    if(Btn(0,160,"Render 3D"))UIAction(BeginRender);
    if(Btn(1,160,"Telemetry",stamp))stamp=!stamp;
    if(Btn(0,194,"Split 2–4"))UIAction(ExportGrid);
    if(Btn(1,194,"Reset optics"))ResetInspection();
    Lbl(231,"Render uses this camera or its keyframes.");
    Lbl(254,"Split uses the first four recorded views.");
    Lbl(279,mediaStatus);Lbl(304,"Exports are saved in the take folder.");
   }
   GUI.EndScrollView();GUI.EndGroup();
  }
  Vector2 inspectionScroll;
 }
}
