using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // Only mesh references and poses go to disk. Playback uses the local catalog
  // and never instantiates a pilot, damage handler or controlled rigidbody.
  sealed class SurfaceRef {
   public int Track; public string Mesh,Name;
   public string[] Materials;
   public float[] Local;
  }
  sealed class BodyRef {
   public int Flight,PartId;
   public bool Seat;
   public string Key,Name;
   public SurfaceRef[] Surfaces;
  }
  static SurfaceRef DescribeSurface(MeshRenderer r,Transform origin){
   var v=r.transform;
   var local=Quaternion.Inverse(origin.rotation)*(v.position-origin.position);
   var q=Quaternion.Inverse(origin.rotation)*v.rotation;
   var s=v.lossyScale;
   return new SurfaceRef{Mesh=r.GetComponent<MeshFilter>().sharedMesh.name,Name=r.name,
    Materials=r.sharedMaterials.Select(m=>m?m.name.Replace(" (Instance)",""):"").ToArray(),
    Local=new[]{local.x,local.y,local.z,q.x,q.y,q.z,q.w,s.x,s.y,s.z}};
  }
  BinaryWriter bodyTrack;
  struct TrackedPart {
   public Transform Node;
   public UnitPart Part;
   public bool IsSeat;
   public bool Loose=>IsSeat?Node.GetComponentInParent<UnitPart>()!=Part:Part&&Part.IsDetached();
  }
  TrackedPart[] recordedParts;
  int bodySamples;
  float nextBodyTime;
  void StartWorldTrack(){
   EndWorldTrack();watchMotion.Clear();animationCount=0;animDue=0;
   if(scenario.Scene!=null&&!scenario.Scene.SpatialReplay)return;
   try{
    var refs=new List<BodyRef>();
    var parts=new List<TrackedPart>();
    var recordingFlights=flights.Count>0?flights:new List<Flight>{new Flight{Jet=target as Aircraft,Parts=owned.ToArray(),Plan=new ScenePlane{Key=scenario.VehicleKey}}};
    if(flights.Count==0)foreach(var b in sandboxBodies)recordingFlights.Add(new Flight{Jet=b.Unit as Aircraft,Index=recordingFlights.Count,Parts=b.Parts,Plan=new ScenePlane{Key=scenario.Sandbox.Objects[b.Slot].Key}});
    foreach(var f in recordingFlights){
     var interior=new HashSet<Renderer>((f.Jet?Get(f.Jet,"cockpitRenderers")as Renderer[]:null)??Array.Empty<Renderer>());
     // Complex physics unparents each rigidbody from the jet.
     foreach(var part in f.Parts){
      var surfaces=part.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&!r.forceRenderingOff&&
       !interior.Contains(r)&&r.GetComponentInParent<UnitPart>()==part&&r.GetComponent<MeshFilter>()?.sharedMesh&&
       r.GetComponent<MeshFilter>().sharedMesh.name.IndexOf("_colmesh",StringComparison.OrdinalIgnoreCase)<0)
       .ToArray();
      bool Seat(MeshRenderer r)=>r.name=="EjectionSeat";
      refs.Add(new BodyRef{Flight=f.Index,PartId=part.GetInstanceID(),Key=f.Plan.Key,Name=part.name,Surfaces=surfaces.Where(r=>!Seat(r)).Select(r=>CaptureSurface(r,part.transform)).ToArray()});
      parts.Add(new TrackedPart{Part=part,Node=part.transform});
      foreach(var seat in surfaces.Where(Seat)){
       refs.Add(new BodyRef{Flight=f.Index,PartId=part.GetInstanceID(),Key=f.Plan.Key,Name=seat.name,Seat=true,Surfaces=new[]{DescribeSurface(seat,seat.transform)}});
       parts.Add(new TrackedPart{Part=part,Node=seat.transform,IsSeat=true});
      }
     }
    }
    if(parts.Count==0||parts.Count>4096)throw new IOException("Unsupported part count");
    Atomic(Path.Combine(takeDir,"body-map.json"),refs);
    recordedParts=parts.ToArray();bodySamples=0;nextBodyTime=0;
    bodyTrack=new BinaryWriter(new FileStream(Path.Combine(takeDir,"motion.bin"),FileMode.Create,FileAccess.Write,FileShare.Read,65536));
   }catch(Exception e){EndWorldTrack();Logger.LogWarning("3D capture: "+e.Message);}
  }
  void WriteWorldFrame(){
   float now=Time.time-began;
   if(bodyTrack==null||now+.0001f<nextBodyTime)return;
   try{
    bodyTrack.Write(now);
    foreach(var part in recordedParts){
     bool visible=part.Node&&part.Node.gameObject.activeInHierarchy;
     bodyTrack.Write((byte)(!visible?0:part.Loose?2:1));
     var v=visible?part.Node.GlobalPosition().AsVector3():Vector3.zero;
     var q=visible?part.Node.rotation:Quaternion.identity;
     bodyTrack.Write(v.x);bodyTrack.Write(v.y);bodyTrack.Write(v.z);
     bodyTrack.Write(q.x);bodyTrack.Write(q.y);bodyTrack.Write(q.z);bodyTrack.Write(q.w);
    }
    SampleAnimations(now);nextBodyTime+=1f/(scenario.Profile=="Lightweight"?10:scenario.Profile=="Cinematic"?60:30);if(nextBodyTime<now)nextBodyTime=now;bodySamples++;
    if(bodyTrack.BaseStream.Position>=128L*1024*1024){
     EndWorldTrack();uiMessage="3D track reached 128 MiB. Earlier movement is saved.";
    }
   }catch(Exception e){EndWorldTrack();Logger.LogWarning("3D sample: "+e.Message);}
  }
  void EndWorldTrack(){
   if(bodyTrack==null)return;
   bodyTrack.Dispose();bodyTrack=null;recordedParts=null;
   if(animationCount>0)Observe(()=>Atomic(Path.Combine(takeDir,"animation.json"),watchMotion.Where(v=>v.Keys.Count>1).ToArray()));
   watchMotion.Clear();
  }

  sealed class Ghost {
   public Transform Root;
   public int Plane,PartId; public bool Seat;
   public bool Detached;public Vector3 Initial,Actual; public Quaternion StartQ; public MeshRenderer[] Meshes;
  }
  readonly List<Ghost> ghosts=new List<Ghost>();
  readonly List<Renderer> hiddenInReplay=new List<Renderer>();
  BinaryReader motion;
  GameObject ghostRoot;
  bool worldActive,worldPlaying;
  readonly List<string> extraSurfaces=new List<string>();
  readonly List<string> unmatched=new List<string>();
  int worldIndex,worldPlane,worldMeshes,worldPlanes,worldExpected;
  float[] timestamps;
  float worldTime,worldRate=1,worldScale;
  Vector3 localOrigin;
  GlobalPosition oldCameraPosition;
  Quaternion oldCameraRotation;
  long Stride=>4+29L*ghosts.Count;
  bool HasMotion=>run!=null&&File.Exists(Path.Combine(run.Folder,"body-map.json"))&&File.Exists(Path.Combine(run.Folder,"motion.bin"));
  void EnterWorld(){
   if(!HasMotion||worldActive)return;
   oldCameraPosition=camera.transform.GlobalPosition();oldCameraRotation=camera.transform.rotation;
   worldScale=Time.timeScale;Time.timeScale=0;worldActive=true;playing=false;worldPlaying=false;worldMeshes=0;worldRate=1;
   LeaveCockpit();lastCameraMode=null;
   try{
    var refs=JsonConvert.DeserializeObject<BodyRef[]>(File.ReadAllText(Path.Combine(run.Folder,"body-map.json")));
    if(refs==null||refs.Length==0||refs.Length>4096||refs.Sum(b=>b.Surfaces.Length)>50000)throw new IOException("Invalid 3D recording");
    worldExpected=refs.Sum(b=>b.Surfaces.Length);
    worldPlanes=refs.Max(b=>b.Flight)+1;
    ghostRoot=new GameObject("Crash Lab 3D review");
    // A rotor may swap meshes as RPM changes, leaving no MeshFilter using
    // the recorded mesh. Resolve that variant from the loaded asset set.
    unmatched.Clear();extraSurfaces.Clear();
    ILookup<string,Mesh> variants=null;
    ILookup<string,Material> coatings=null;
    var animFile=Path.Combine(run.Folder,"animation.json");
    var tracks=File.Exists(animFile)?JsonConvert.DeserializeObject<AnimationSample[]>(File.ReadAllText(animFile)).Where(a=>a.Keys.Count>0).ToDictionary(a=>a.Id):new Dictionary<int,AnimationSample>();
    var needed=new HashSet<string>(refs.SelectMany(b=>b.Surfaces).Select(i=>i.Mesh));
    foreach(var group in refs.GroupBy(b=>b.Flight)){
     var definition=LookupUnit(group.First().Key);
     if(!definition||!definition.unitPrefab)throw new IOException("Load "+group.First().Key+" to view this scene.");
     var meshes=definition.unitPrefab.GetComponentsInChildren<MeshRenderer>(true)
       .Where(r=>r.GetComponent<MeshFilter>()?.sharedMesh).ToLookup(r=>r.GetComponent<MeshFilter>().sharedMesh.name);
     foreach(var part in group){
      var node=new GameObject(part.Name).transform;node.SetParent(ghostRoot.transform,false);
      ghosts.Add(new Ghost{Root=node,Plane=part.Flight,PartId=part.PartId,Seat=part.Seat});
      foreach(var item in part.Surfaces){
       var matches=meshes[item.Mesh];var src=matches.FirstOrDefault(r=>r.name==item.Name)??matches.FirstOrDefault();
       Mesh mesh;
       Material[] materials;
       if(src){
        mesh=src.GetComponent<MeshFilter>().sharedMesh;
        materials=src.sharedMaterials;
       }else{
        if(variants==null)variants=Resources.FindObjectsOfTypeAll<Mesh>()
         .Where(m=>m&&needed.Contains(m.name)).ToLookup(m=>m.name);
        mesh=variants[item.Mesh].FirstOrDefault();
        var alternate=meshes.SelectMany(g=>g).FirstOrDefault(r=>r.name==item.Name);
        if(coatings==null)coatings=Resources.FindObjectsOfTypeAll<Material>()
         .Where(m=>m).ToLookup(m=>m.name.Replace(" (Instance)",""));
        materials=(item.Materials??Array.Empty<string>()).Select(n=>coatings[n].FirstOrDefault()).ToArray();
        if((materials.Length==0||materials.Any(m=>!m))&&alternate)materials=alternate.sharedMaterials;
        if(!mesh||materials.Length==0||!materials.Any(m=>m)){unmatched.Add(item.Mesh);continue;}
        extraSurfaces.Add(item.Mesh);
       }
       var v=item.Local;
       var obj=new GameObject(item.Name);obj.transform.SetParent(node,false);
       obj.transform.localPosition=new Vector3(v[0],v[1],v[2]);
       obj.transform.localRotation=new Quaternion(v[3],v[4],v[5],v[6]);
       obj.transform.localScale=new Vector3(v[7],v[8],v[9]);
       obj.AddComponent<MeshFilter>().sharedMesh=mesh;
       if(item.Materials!=null&&item.Materials.Length==materials.Length&&materials.Where((m,i)=>m&&m.name.Replace(" (Instance)","")!=item.Materials[i]).Any()){
        if(coatings==null)coatings=Resources.FindObjectsOfTypeAll<Material>().Where(m=>m).ToLookup(m=>m.name.Replace(" (Instance)",""));
        materials=item.Materials.Select((key,i)=>coatings[key].FirstOrDefault()??materials[i]).ToArray();
       }
       var ghostSurface=obj.AddComponent<MeshRenderer>();ghostSurface.sharedMaterials=materials;
       if(item.Track>0&&tracks.TryGetValue(item.Track,out var anim)){anim.Node=obj.transform;anim.Renderer=ghostSurface;animate.Add(anim);}
       worldMeshes++;
      }
     }
    }
    if(worldMeshes==0)throw new IOException("No matching meshes in this profile.");
    motion=new BinaryReader(File.OpenRead(Path.Combine(run.Folder,"motion.bin")));
    var size=motion.BaseStream.Length;
    if(size<Stride||size%Stride!=0||size>130*1024*1024)throw new IOException("Incomplete motion file");
    timestamps=new float[(int)(size/Stride)];
    for(int i=0;i<timestamps.Length;i++){
     motion.BaseStream.Position=i*Stride;timestamps[i]=motion.ReadSingle();
    }
    foreach(var flight in flights)foreach(var part in flight.Parts)if(part)
     foreach(var renderer in part.GetComponentsInChildren<Renderer>(true))if(renderer&&!renderer.forceRenderingOff){
      renderer.forceRenderingOff=true;hiddenInReplay.Add(renderer);
     }
    if(flights.Count==0)foreach(var part in owned)if(part)
     foreach(var renderer in part.GetComponentsInChildren<Renderer>(true))if(renderer&&!renderer.forceRenderingOff){
      renderer.forceRenderingOff=true;hiddenInReplay.Add(renderer);
     }
    foreach(var r in Object.FindObjectsOfType<ParticleSystemRenderer>())if(r&&!r.forceRenderingOff){
     r.forceRenderingOff=true;hiddenInReplay.Add(r);
    }
    worldIndex=-1;worldPlane=0;StartDirector();PrepareLens();
    WorldSeek(0);InitInspection();WorldSeek(Mathf.Max(0,run.Result.FirstContactTime+.2f));FocusWorld();
   }catch{ExitWorld();throw;}
  }
  void WorldSeek(float time){
   worldTime=Mathf.Clamp(time,timestamps[0],timestamps[timestamps.Length-1]);
   int i=Array.BinarySearch(timestamps,worldTime);
   i=i<0?Math.Max(0,~i-1):i;
   var origin=World(Vector3.zero);
   if(worldIndex==i&&localOrigin==origin){RefreshLens();return;}
   localOrigin=origin;
   worldIndex=i;motion.BaseStream.Position=i*Stride+4;
   foreach(var g in ghosts){
    int flag=motion.ReadByte();var v=new Vector3(motion.ReadSingle(),motion.ReadSingle(),motion.ReadSingle());
    var q=new Quaternion(motion.ReadSingle(),motion.ReadSingle(),motion.ReadSingle(),motion.ReadSingle());
    g.Root.gameObject.SetActive(flag!=0);g.Detached=flag==2;
    if(flag!=0){g.Actual=World(v);g.Root.SetPositionAndRotation(g.Actual,q);}
   }
   PlayAnimations();RefreshLens();PositionGhosts();
  }
  void FocusWorld(){
   var g=ghosts.Where(b=>b.Plane==worldPlane&&b.Root.childCount>0&&b.Root.gameObject.activeSelf)
    .OrderBy(b=>b.Detached).ThenByDescending(b=>b.Root.childCount).FirstOrDefault();
   if(g==null){uiMessage="No visible parts at this instant";return;}
   var v=g.Root.position;
   camera.transform.position=v+new Vector3(55,32,-68);
   camera.transform.LookAt(v);SeedFreeCamera();
  }
  void UpdateWorldCamera(){
   if(render3D!=null)return;
   if(!worldPlaying&&localOrigin!=World(Vector3.zero))WorldSeek(worldTime);
   if(worldPlaying){
    WorldSeek(worldTime+Time.unscaledDeltaTime*DirectorRate());
    if(backwards?worldTime<=timestamps.First():worldTime>=timestamps.Last())worldPlaying=false;
   }
   if(!AnimateDirector())MoveFreeCamera(!Application.isFocused&&testKeyboard==null);
   UpdateOptics();LateEffects();
  }
  void ExitWorld(){
   if(!worldActive)return;
   StopRender();CloseInspection();worldActive=false;worldPlaying=false;Time.timeScale=worldScale;
   animate.Clear();ghostIds.Clear();pathKeys.Clear();DisposeLens();motion?.Dispose();motion=null;timestamps=null;ghosts.Clear();
   if(ghostRoot){ghostRoot.SetActive(false);Object.Destroy(ghostRoot);}ghostRoot=null;
   foreach(var r in hiddenInReplay)if(r)r.forceRenderingOff=false;
   hiddenInReplay.Clear();
   if(camera){camera.transform.SetPositionAndRotation(oldCameraPosition.ToLocalPosition(),oldCameraRotation);SeedFreeCamera();}
   lastCameraMode=null;Cursor.lockState=CursorLockMode.None;Cursor.visible=true;cameraLooking=false;
  }
  void DrawWorld(){
   const float w=890;
   float x=(UiW-w)/2,y=UiH-117;
   panelRect=new Rect(x,y,w,101);
   Floating(new Rect(16,16,642,45));Icon("cube",42,38,Mint,20);
   Caption(new Rect(63,17,123,42),"3D REPLAY",Mint,14,true);
   Caption(new Rect(175,17,477,42),"WASD   Move       Q / E   Height       RMB   Look       Shift   Boost",Ink,13);
   if(render3D!=null){RenderStatus();return;}
   DirectorPanel();DrawLens();DrawInspection();Floating(panelRect);
   var back=new Rect(x+14,y+12,119,34);
   if(KeyButton(back,"Edit cuts","left")){ExitWorld();return;}
   if(KeyButton(new Rect(x+153,y+12,44,34),"",worldPlaying?"pause":"play",true)){
    if(!backwards&&worldTime>=timestamps.Last())WorldSeek(0);else if(backwards&&worldTime<=timestamps.First())WorldSeek(timestamps.Last());
    worldPlaying=!worldPlaying;
   }
   if(KeyButton(new Rect(x+203,y+12,67,34),worldRate.ToString("0.##")+"×"))worldRate=worldRate==1?.5f:worldRate==.5f?.25f:1;
   Caption(new Rect(x+288,y+12,200,34),TimeCode(worldTime)+"   /   "+TimeCode(timestamps.Last()),Ink,15,true);
   GUI.enabled=run.Result.FirstContactTime>=0;
   if(KeyButton(new Rect(x+537,y+12,115,34),"Impact","target"))WorldSeek(run.Result.FirstContactTime);
   GUI.enabled=true;
   if(KeyButton(new Rect(x+663,y+12,79,34),"P"+(worldPlane+1)+"   ›")){worldPlane=(worldPlane+1)%worldPlanes;lensIndex=0;followPiece=rail=largest=false;possibleGaps.Clear();inspectorNote="";PositionGhosts();RefreshLens();FocusWorld();}
   if(KeyButton(new Rect(x+751,y+12,125,34),"Center","fit")){FocusWorld();FrameStructure();}
   var bar=new Rect(x+16,y+53,w-32,16);
   float first=timestamps.First(),last=timestamps.Last();
   float t=GUI.HorizontalSlider(bar,worldTime,first,last);
   if(Math.Abs(t-worldTime)>.0001f)WorldSeek(t);
   if(run.Result.FirstContactTime>=first&&run.Result.FirstContactTime<=last){
    float hit=Mathf.InverseLerp(first,last,(float)run.Result.FirstContactTime);
    Round(new Rect(Mathf.Lerp(bar.x+6,bar.xMax-6,hit)-1,bar.y-2,2,20),Coral,1);
   }
   string skin=worldExpected==worldMeshes?"Native model":$"{worldExpected-worldMeshes} surfaces unavailable";
   Caption(new Rect(x+16,y+70,w-32,24),$"{ghosts.Count(g=>!g.Seat&&g.Detached)} loose parts     /     Recorded motion     /     {skin}     /     {(visualFX?"Replay effects":"Original view")}",Soft,12,false,Middle);
  }
 }
}
