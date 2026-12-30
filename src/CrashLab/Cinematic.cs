using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using Newtonsoft.Json;
using System.Globalization;
using System.Text;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  int lensMode;
  TraceHit pinHit;
  bool backwards,ramp,followPiece,rail,exportChart,listen=true;
  Vector3 followOffset;
  readonly Dictionary<int,Ghost> ghostIds=new Dictionary<int,Ghost>();
  static readonly string[] tools3d={"Integrity","HP heat","X-ray","Colliders","Links","Series"};
  sealed class Way {
   public float Time;public Vector3 Position;public Quaternion Rotation;
  }
  readonly List<Way> pathKeys=new List<Way>();
  string KeyFile=>Path.Combine(run.Folder,"camera-path.json");
  void StartDirector(){
   lensMode=0;backwards=ramp=followPiece=rail=false;pinHit=null;ghostIds.Clear();pathKeys.Clear();
   foreach(var g in ghosts)if(!g.Seat)ghostIds[g.PartId]=g;
   if(File.Exists(KeyFile)){
    try{
     foreach(var v in JsonConvert.DeserializeObject<float[][]>(File.ReadAllText(KeyFile)).Take(64))
      if(v?.Length==8&&v.All(x=>!float.IsNaN(x)&&!float.IsInfinity(x)))pathKeys.Add(new Way{Time=v[0],Position=new Vector3(v[1],v[2],v[3]),Rotation=new Quaternion(v[4],v[5],v[6],v[7])});
     pathKeys.Sort((a,b)=>a.Time.CompareTo(b.Time));
    }catch{pathKeys.Clear();uiMessage="Could not read the camera path.";}
   }
  }
  void EditPath(bool remove){
   var pos=camera.transform.GlobalPosition().AsVector3();var q=camera.transform.rotation;
   if(!remove&&pathKeys.Count>=64)throw new InvalidOperationException("64 keys per take");
   if(remove&&pathKeys.Count>0)pathKeys.Remove(pathKeys.OrderBy(w=>Mathf.Abs(w.Time-worldTime)).First());
   if(!remove){
    pathKeys.RemoveAll(w=>Mathf.Abs(w.Time-worldTime)<.005f);
    pathKeys.Add(new Way{Time=worldTime,Position=pos,Rotation=q});
   }
   pathKeys.Sort((a,b)=>a.Time.CompareTo(b.Time));rail=false;
   Atomic(KeyFile,pathKeys.Select(w=>new[]{w.Time,w.Position.x,w.Position.y,w.Position.z,w.Rotation.x,w.Rotation.y,w.Rotation.z,w.Rotation.w}).ToArray());
  }
  Ghost CurrentGhost(){
   if(run?.Audit==null)return null;
   var n=run.Audit.Nodes.Where(x=>x.Plane==worldPlane).ElementAtOrDefault(lensIndex);
   return n!=null&&ghostIds.TryGetValue(n.Id,out var g)&&g.Root.gameObject.activeSelf?g:null;
  }
  void LockPiece(){
   var g=CurrentGhost();followPiece=g!=null;
   if(!followPiece)return;
   rail=false;followOffset=camera.transform.position-g.Root.position;
   if(followOffset.magnitude>90||followOffset.magnitude<2)followOffset=-camera.transform.forward*20;
  }
  bool AnimateDirector(){
   if(largest&&TrackLargest())return true;
   if(rail&&pathKeys.Count>=2){
    int i=pathKeys.FindIndex(k=>k.Time>=worldTime);if(i<0)i=pathKeys.Count-1;
    var a=pathKeys[Math.Max(i-1,0)];var b=pathKeys[i];float t=Mathf.SmoothStep(0,1,Mathf.InverseLerp(a.Time,b.Time,worldTime));
    camera.transform.SetPositionAndRotation(World(Vector3.Lerp(a.Position,b.Position,t)),Quaternion.Slerp(a.Rotation,b.Rotation,t));
    SeedFreeCamera();return true;
   }
   if(followPiece){
    var g=CurrentGhost();if(g==null){followPiece=false;return false;}
    camera.transform.position=g.Root.position+followOffset;camera.transform.LookAt(g.Root);SeedFreeCamera();return true;
   }
   return false;
  }
  float DirectorRate(){
   float hit=run.Result.FirstContactTime;
   if(adaptive&&eventTimes.Length>0){float d=eventTimes.Min(v=>Mathf.Abs(worldTime-v));return worldRate*(backwards?-1:1)*Mathf.SmoothStep(.12f,1,d/.65f);}
   return worldRate*(backwards?-1:1)*(ramp&&hit>=0?Mathf.SmoothStep(.12f,1,Mathf.Abs(worldTime-hit)/1.3f):1);
  }
  void DirectorPanel(){
   float y=69;
   Floating(new Rect(16,y,245,185));
   Caption(new Rect(29,y+7,209,23),"DIRECTOR    /    "+pathKeys.Count+" KEYS",Mint,12,true);
   bool Btn(int idx,string s,bool on=false)=>KeyButton(new Rect(26+113*(idx%2),y+33+36*(idx/2),109,31),s,"",on);
   if(Btn(0,"Reverse",backwards))backwards=!backwards;
   if(Btn(1,"Impact ramp",ramp))ramp=!ramp;
   GUI.enabled=!rail;
   if(Btn(2,"+ Key"))UIAction(()=>EditPath(false));
   GUI.enabled=pathKeys.Count>0;
   if(Btn(3,"Remove key"))UIAction(()=>EditPath(true));
   GUI.enabled=pathKeys.Count>=2;if(Btn(4,"Follow path",rail)){rail=!rail;followPiece=largest=false;}
   GUI.enabled=CurrentGhost()!=null;if(Btn(5,"Follow part",followPiece)){largest=false;if(followPiece)followPiece=false;else LockPiece();}
   GUI.enabled=run.Audit!=null;
   if(Btn(6,tools3d[lensMode]+"  ›",showLinks)){showLinks=true;lensMode=(lensMode+1)%tools3d.Length;RefreshLens();}
   if(Btn(7,"Clear view")){ResetInspection();pinHit=null;showLinks=followPiece=rail=visualFX=false;lensMode=0;RefreshLens();}
   GUI.enabled=true;
   if(UnityEngine.Event.current.type!=EventType.Repaint)return;
   Vector2 Point2(Vector3 v){var u=camera.WorldToViewportPoint(v);return new Vector2(u.x*UiW,(1-u.y)*UiH);}
   bool InFront(Vector3 v)=>Vector3.Dot(v-camera.transform.position,camera.transform.forward)>camera.nearClipPlane;
   if(pinHit!=null){
    var pos=World(Vec(pinHit.Point));if(InFront(pos)){
     var v=Point2(pos);Dot(v,9,Coral,2);DrawSegment(v,Point2(pos+Vec(pinHit.Normal)*2),Coral,2);
     Caption(new Rect(v.x+10,v.y-20,240,40),$"{pinHit.Speed:0.0} m/s   {pinHit.Impulse:0.0} N·s",Ink,13,true);
    }
   }
   if(!showLinks)return;
   if(lensMode==1||lensMode==2){
    var g=CurrentGhost();string title=lensMode==1?"HP loss   /   green 0%   ·   red 100%   ·   grey unknown":"X-ray   /   Selected part in gold";
    if(lensMode==1&&g!=null&&lensNodes.TryGetValue(g.PartId,out var selected)&&LossAt(selected,worldTime)>=0)title+="    "+LossAt(selected,worldTime).ToString("P0");
    Floating(new Rect(16,261,396,33));Caption(new Rect(26,263,385,27),title,Ink,12,true);
   }
   if(lensMode==4)foreach(var n in lensNodes.Values){
    if(n.Plane!=worldPlane||!ghostIds.TryGetValue(n.Id,out var g)||!ghostIds.TryGetValue(n.Parent,out var u)||!g.Root.gameObject.activeSelf||!u.Root.gameObject.activeSelf)continue;
    if(n.Break>=0&&worldTime>=n.Break||!InFront(g.Root.position)||!InFront(u.Root.position))continue;
    DrawSegment(Point2(g.Root.position),Point2(u.Root.position),lensColors[LensState(n,worldTime)],2);
   }
   if(lensMode==3){
    var suspects=new HashSet<int>(run.Audit.Overlaps.Where(z=>!z.Ignored).SelectMany(z=>new[]{z.A,z.B}));
    foreach(var sh in run.Audit.Shapes){
     if(!ghostIds.TryGetValue(sh.Part,out var g)||g.Plane!=worldPlane||!g.Root.gameObject.activeSelf)continue;
     var pos=g.Root.TransformPoint(Vec(sh.Center));var v=sh.Rotation;
     var q=g.Root.rotation*new Quaternion(v[0],v[1],v[2],v[3]);var size=Vec(sh.Size)/2;
     if(!InFront(pos))continue;
     Vector3 Corner(int i)=>pos+q*new Vector3((i&1)==0?-size.x:size.x,(i&2)==0?-size.y:size.y,(i&4)==0?-size.z:size.z);
     for(int i=0;i<8;i++)for(int bit=1;bit<=4;bit*=2)if((i&bit)==0){
      var u=Corner(i);var w=Corner(i|bit);if(InFront(u)&&InFront(w))DrawSegment(Point2(u),Point2(w),suspects.Contains(sh.Part)?Coral:routeColors[1],1);
     }
    }
    Floating(new Rect(16,261,388,33));Caption(new Rect(26,263,373,27),"Initial bounds   /   coral marks possible overlaps",Ink,12,true);
   }
  }
  // Sample renderer poses relative to each rigid part. Delta tracks are bounded.
  sealed class AnimationSample {
   public int Id;public List<float[]> Keys=new List<float[]>();
   [JsonIgnore] public Transform Node,Base;
   [JsonIgnore] public MeshRenderer Renderer;
   [JsonIgnore] public Vector3 V;[JsonIgnore] public Quaternion Q;
   [JsonIgnore] public bool Enabled;
  }
  readonly List<AnimationSample> animate=new List<AnimationSample>(),watchMotion=new List<AnimationSample>();
  int animationCount;
  float animDue;
  SurfaceRef CaptureSurface(MeshRenderer r,Transform origin){
   var item=DescribeSurface(r,origin);
   if(scenario.Profile!="Lightweight"&&r.transform!=origin&&watchMotion.Count<2400){
    item.Track=watchMotion.Count+1;var a=item.Local;
    watchMotion.Add(new AnimationSample{Id=item.Track,Node=r.transform,Base=origin,Renderer=r,
     V=Vec(a),Q=new Quaternion(a[3],a[4],a[5],a[6]),Enabled=true,Keys=new List<float[]>{new[]{0f,a[0],a[1],a[2],a[3],a[4],a[5],a[6],1f}}});
   }
   return item;
  }
  void SampleAnimations(float t){
   if(t<animDue||animationCount>=60000)return;animDue=t+(scenario.Profile=="Cinematic"?.049f:.099f);
   foreach(var a in watchMotion){
    if(!a.Node||!a.Base||!a.Renderer||!a.Base.gameObject.activeInHierarchy)continue;
    var inv=Quaternion.Inverse(a.Base.rotation);var v=inv*(a.Node.position-a.Base.position);var q=inv*a.Node.rotation;bool visible=a.Renderer.enabled&&a.Node.gameObject.activeInHierarchy;
    if((v-a.V).sqrMagnitude<.000025f&&Math.Abs(Quaternion.Dot(a.Q,q))>.99998f&&visible==a.Enabled)continue;
    a.Keys.Add(new[]{t,v.x,v.y,v.z,q.x,q.y,q.z,q.w,visible?1f:0f});a.Q=q;a.V=v;a.Enabled=visible;
    if(++animationCount>=60000)break;
   }
  }
  void PlayAnimations(){
   foreach(var a in animate){
    int lo=0,hi=a.Keys.Count;while(lo+1<hi){int j=(lo+hi)/2;if(a.Keys[j][0]<=worldTime)lo=j;else hi=j;}
    var v=a.Keys[lo];a.Node.localPosition=new Vector3(v[1],v[2],v[3]);a.Node.localRotation=new Quaternion(v[4],v[5],v[6],v[7]);a.Renderer.enabled=v[8]>0;
   }
  }
  AudioSource monitorSource;AudioClip monitorClip;
  void StopMonitor(){
   if(monitorSource){monitorSource.Stop();Object.Destroy(monitorSource.gameObject);}
   if(monitorClip)Object.Destroy(monitorClip);monitorSource=null;monitorClip=null;
  }
  void SyncMonitor(){
   if(!studioOpen||!haveSound||!listen||!playing||!panelVisible||worldActive||paired||compare||findings||angles.Length==0||labMenuOpen||film==null){
    if(monitorSource&&monitorSource.isPlaying)monitorSource.Pause();return;
   }
   try{
    if(!monitorClip){
     using(var br=new BinaryReader(File.OpenRead(angles[0]+".fx.wav"))){
      var f=br.BaseStream;f.Position=22;
      int channels=br.ReadInt16(),hz=br.ReadInt32();
      if(channels!=2||hz<8000||hz>192000||f.Length<48||f.Length>160L*1024*1024)throw new IOException("Unsupported effects track.");
      f.Position=44;
      monitorClip=AudioClip.Create("Lab effects",(int)((f.Length-44)/4),2,hz,false);
      while(f.Position<f.Length){
       int at=(int)((f.Position-44)/4);var bytes=br.ReadBytes((int)Math.Min(65536,f.Length-f.Position));
       var buf=new float[bytes.Length/2];for(int i=0;i<buf.Length;i++)buf[i]=(short)(bytes[2*i]|bytes[2*i+1]<<8)/32768f;
       if(!monitorClip.SetData(buf,at))throw new IOException("Cannot load FX samples.");
      }
     }
     monitorSource=new GameObject("Lab monitor").AddComponent<AudioSource>();monitorSource.playOnAwake=false;monitorSource.spatialBlend=0;monitorSource.ignoreListenerPause=true;monitorSource.clip=monitorClip;
    }
    float t=(float)playhead/filmFps;
    if(t>=monitorClip.length){monitorSource.Stop();return;}
    monitorSource.pitch=1f/ActiveCut.Stretch;
    if(!monitorSource.isPlaying||Math.Abs(monitorSource.time-t)>.11f)monitorSource.time=t;
    if(!monitorSource.isPlaying)monitorSource.Play();
   }catch(Exception e){StopMonitor();listen=false;studioMessage=e.Message;}
  }
  string ChartFilter(){
   if(!exportChart||run.Samples.Count==0)return "";
   var data=run.Samples;var sb=new StringBuilder("drawbox=x=18:y=18:w=375:h=100:color=black@0.68:t=fill");
   string F(float f)=>f.ToString("0.0",CultureInfo.InvariantCulture);
   string text="SPEED  /  "+F(data.Max(v=>v.y))+" m/s peak    "+F(data.Max(v=>Mathf.Abs(v.z)))+" G peak";
   sb.Append(",drawtext=text='"+text+"':fontsize=15:fontcolor=white:x=30:y=27");
   float peak=Mathf.Max(1,data.Max(v=>v.y));
   for(int i=0;i<60;i++){
    int h=Mathf.Clamp((int)(53*data[i*(data.Count-1)/59].y/peak),1,53);
    sb.Append($",drawbox=x={30+6*i}:y={107-h}:w=4:h={h}:color=0xffbc40:t=fill");
   }
   if(run.Result.FirstContactTime>=0)sb.Append($",drawbox=x={30+(int)(354*Mathf.Clamp01(run.Result.FirstContactTime/Math.Max(.01f,data.Last().x)))}:y=49:w=3:h=60:color=red:t=fill");
   return sb.ToString();
  }
 }
}
