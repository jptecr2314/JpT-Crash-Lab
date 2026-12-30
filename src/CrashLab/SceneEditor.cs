using System;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  bool mapOpen,adding,marks=true,loadoutFold,cueFold,filesFold=true,choiceFold;
  int selectedPlane,selectedPoint,drag=-1,undoPlane;
  float meetSeconds=1.1f;
  float mapScale=.14f,previewTime=-1,forecastDue;
  Vector2 mapCenter,sceneScroll;
  ScenePlan undo;
  Forecast estimate;
  MapSettings settings;
  string planeSearch="";
  static readonly Color[] routeColors={new Color32(255,185,65,255),new Color32(70,212,255,255),new Color(.58f,1,.51f),new Color(1,.5f,.78f),new Color(.81f,.71f,1),Color.white};
  bool Editing=>!sandboxOpen&&labActive&&ready&&panelVisible&&panelTab==6&&draft.Scene!=null;
  ScenePlane Current=>draft.Scene.Planes[Mathf.Clamp(selectedPlane,0,draft.Scene.Planes.Count-1)];
  void InvalidatePlan(){forecastDue=0;estimate=null;}
  void Remember(){
   undo=draft.Scene.Copy();undoPlane=selectedPlane;InvalidatePlan();
  }
  void UndoScene(){
   if(undo==null)return;
   var old=draft.Scene;var index=selectedPlane;draft.Scene=undo;selectedPlane=undoPlane;undoPlane=index;undo=old;
   selectedPoint=0;drag=-1;InvalidatePlan();
  }
  void NewScene(){
   var origin=reference.transform.GlobalPosition().AsVector3();
   origin.y=GroundAt(origin)+550;
   var key=draft.VehicleKey=="FastBomber1"?"SmallFighter1":panelCatalog.FirstOrDefault(c=>c.Key==draft.VehicleKey&&c.Kind=="Aircraft")?.Key??"SmallFighter1";
   var p=new ScenePlane{Key=key};
   p.Path.Add(Point(origin));p.Path.Add(Point(origin+Vector3.forward*3000));
   draft.Sandbox=null;draft.Scene=new ScenePlan();draft.Scene.Planes.Add(p);
   draft.Record=false;draft.Duration=45;draft.ManualFinish=false;draft.AutoSlow=false;
   draft.CameraMode="Follow";draft.CameraX=35;draft.CameraY=18;draft.CameraZ=-60;
   selectedPlane=selectedPoint=deckPage=0;choiceFold=false;undo=null;mapScale=.14f;mapCenter=new Vector2(origin.x,origin.z+1200);
   numberText.Clear();invalidNumbers.Clear();InvalidatePlan();
  }
  void OpenEditor(){
   if(panelCatalog.Length==0)RefreshPanelCatalog();
   if(draft.Scene==null)NewScene();
   selectedPlane=Mathf.Clamp(selectedPlane,0,draft.Scene.Planes.Count-1);
   selectedPoint=deckPage=0;choiceFold=false;drag=-1;sceneScroll=Vector2.zero;panelTab=6;panelVisible=true;mapOpen=true;InvalidatePlan();
   if(!settings)settings=Object.FindObjectOfType<MapSettings>();
  }
  void AddPlane(bool duplicate){
   if(draft.Scene.Planes.Count>=MaxPlanes)return;
   Remember();var model=Current.Copy();
   if(!duplicate){
    model.TargetPlane=selectedPlane;model.LeadP1=false;model.Paint=-1;model.Loadout=null;model.Commands.Clear();
   }
   foreach(var p in model.Path)p.X+=160;
   selectedPlane=draft.Scene.Planes.Count;draft.Scene.Planes.Add(model);selectedPoint=0;
   if(!duplicate)Intercept();
  }
  void Intercept(){
   var b=Current;var a=draft.Scene.Planes[b.TargetPlane];
   float duration=0;
   for(int i=1;i<a.Path.Count;i++)duration+=Vector3.Distance(Pos(a.Path[i]),Pos(a.Path[i-1]))/a.Speed;
   float time=Mathf.Min(meetSeconds,duration*.98f);
   var d=(Along(a,time)-Along(a,Mathf.Max(0,time-.01f))).normalized;
   var meeting=Along(a,time)+TargetOffset(b,d,a.Bank);
   var side=Vector3.Cross(Vector3.up,d).normalized;if(side.sqrMagnitude<.1f)side=Vector3.right;
   var direction=Quaternion.AngleAxis(27*Mathf.Max(0,selectedPlane-1),Vector3.up)*(b.LeadP1&&Mathf.Abs(b.Right)>1?-d:side);
   b.Path=new List<RoutePoint>{Point(meeting-direction*b.Speed*time),Point(meeting+direction*b.Speed*6)};
   mapCenter=new Vector2(meeting.x,meeting.z);mapScale=Mathf.Clamp(220/Mathf.Max(80,time*Mathf.Max(a.Speed,b.Speed)),.04f,1.4f);
   selectedPoint=0;InvalidatePlan();
  }
  void RemovePlane(){
   Remember();var s=draft.Scene;int i=selectedPlane;
   s.Planes.RemoveAt(i);s.Cameras.RemoveAll(c=>c.Plane==i);
   foreach(var c in s.Cameras)if(c.Plane>i)c.Plane--;
   foreach(var plane in s.Planes){
    if(plane.TargetPlane==i){plane.LeadP1=false;plane.TargetPlane=0;}
    else if(plane.TargetPlane>i)plane.TargetPlane--;
   }
   if(s.Pilot==i)s.Pilot=-1;else if(s.Pilot>i)s.Pilot--;
   selectedPlane=selectedPoint=0;
  }
  void MoveView(Vector3 point,Vector3 direction){
   if(cockpitAircraft)LeaveCockpit();
   camera.transform.SetPositionAndRotation(World(point)+Vector3.up*22-direction*62,Quaternion.LookRotation(direction+Vector3.down*.24f));
   scenario.CameraMode="Free";lastCameraMode="Free";SeedFreeCamera();mapOpen=false;
  }
  void JumpView(bool hit){
   var p=Current;var d=(Pos(p.Path[1])-Pos(p.Path[0])).normalized;
   var v=!hit?Pos(p.Path[0]):estimate!=null&&estimate.A>=0?estimate.Position:Pos(p.Path.Last());
   previewTime=-1;MoveView(v,d);
  }
  bool SceneView(){
   if(studioOpen){if(worldActive)UpdateWorldCamera();return true;}
   if(state.Phase=="Running"){previewTime=-1;return false;}
   if(!Editing){previewTime=-1;return false;}
   if(choiceFold)return true;
   if(!textEntryFocused&&CameraButton(KeyCode.M)){if(mapOpen)JumpView(false);else mapOpen=true;previewTime=-1;drag=-1;}

   if(mapOpen)return true;
   if(previewTime<0)return false;
   var a=Along(Current,previewTime);var b=Along(Current,previewTime+.2f);
   if((b-a).sqrMagnitude<.01f){previewTime=-1;return false;}
   MoveView(a,(b-a).normalized);previewTime+=Time.unscaledDeltaTime;return true;
  }
  static Vector2 Horizontal(RoutePoint p)=>new Vector2(p.X,p.Z);
  Vector2 Pixel(Vector2 pos,Rect area)=>area.center+Vector2.Scale(pos-mapCenter,new Vector2(mapScale,-mapScale));
  Vector2 Metres(Vector2 pos,Rect area)=>mapCenter+Vector2.Scale(pos-area.center,new Vector2(1/mapScale,-1/mapScale));
  void DragMap(Rect area,Event e){
   var mouse=e.mousePosition;var world=Metres(mouse,area);
   if(e.type==EventType.MouseUp){drag=-1;return;}
   if(!area.Contains(mouse))return;
   if(e.type==EventType.ScrollWheel){
    mapScale=Mathf.Clamp(mapScale*Mathf.Pow(1.14f,-e.delta.y),.006f,6);
    mapCenter+=world-Metres(mouse,area);e.Use();
   }else if(e.type==EventType.MouseDown&&e.button==0){
    drag=-2;
    float best=float.PositiveInfinity;
    for(int j=0;j<draft.Scene.Planes.Count;j++){
     var path=draft.Scene.Planes[j].Path;
     for(int k=0;k<path.Count;k++){
      float d=Vector2.Distance(mouse,Pixel(Horizontal(path[k]),area));
      if(d>(k==0?22:12)||d>=best)continue;
      selectedPlane=j;selectedPoint=drag=k;best=d;
     }
    }
    if(drag>=0)Remember();
    if(drag==-2&&adding&&Current.Path.Count<MaxPoints){
     Remember();var points=Current.Path;points.Add(new RoutePoint(world.x,points.Last().Y,world.y));drag=selectedPoint=points.Count-1;
    }
    e.Use();
   }else if(e.type==EventType.MouseDrag&&drag!=-1){
    if(drag==-2)mapCenter+=new Vector2(-e.delta.x,e.delta.y)/mapScale;
    else if(drag<Current.Path.Count){
     var p=Current.Path[drag];p.X=world.x;p.Z=world.y;InvalidatePlan();
    }
    e.Use();
   }
  }
  static void Fill(Rect rect,Color color){
   if(UnityEngine.Event.current.type!=EventType.Repaint||rect.width<=0||rect.height<=0)return;
   var old=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=old;
  }
  static void DrawSegment(Vector2 a,Vector2 b,Color color,float width){
   if(UnityEngine.Event.current.type!=EventType.Repaint)return;
   var old=GUI.matrix;RotateUI(Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg,a);
   Fill(new Rect(a.x,a.y-width/2,Vector2.Distance(a,b),width),color);GUI.matrix=old;
  }
  // A single cached, north-up rendering of the mission. Rebuild only after
  // panning or zooming stops, never in a running trial or for every GUI event.
  Camera terrainCamera;
  CapturePipeline terrainSession;
  Texture2D terrainImage;
  bool aerial=true;
  Vector2 cachedCenter,lastCenter;
  float cachedScale,lastScale,refreshAfter;
  void ClearTerrain(){
   terrainSession?.Dispose();terrainSession=null;terrainImage=null;
   if(terrainCamera)Object.Destroy(terrainCamera.gameObject);terrainCamera=null;cachedScale=0;
  }
  void RefreshTerrain(){
   if(!aerial||busy||state.Phase=="Running"||drag!=-1)return;
   if(lastCenter!=mapCenter||lastScale!=mapScale){lastCenter=mapCenter;lastScale=mapScale;refreshAfter=Time.unscaledTime+.18f;return;}
   if(Time.unscaledTime<refreshAfter||(terrainImage&&cachedCenter==mapCenter&&cachedScale==mapScale))return;
   RenderTexture rt=null;
   try{
    if(!terrainCamera){
     terrainCamera=new GameObject("Crash Lab aerial survey").AddComponent<Camera>();
     terrainSession=new CapturePipeline(terrainCamera,camera);
    }
    var cam=terrainCamera;cam.orthographic=true;cam.orthographicSize=Mathf.Max(UiH*.64f,(UiW-SideWidth)*.39f)/mapScale;
    cam.farClipPlane=24000;cam.nearClipPlane=1;
    float elevation=Mathf.Clamp(cam.orthographicSize*.7f,950,4800);
    elevation+=GroundAt(new Vector3(mapCenter.x,0,mapCenter.y));
    cam.transform.SetPositionAndRotation(World(new Vector3(mapCenter.x,elevation,mapCenter.y)),Quaternion.Euler(90,0,0));
    rt=terrainSession.CreateTarget(1536,1152);
    var hidden=arena?arena.GetComponentsInChildren<Renderer>().Where(r=>r&&!r.forceRenderingOff).ToArray():Array.Empty<Renderer>();
    try{foreach(var r in hidden)r.forceRenderingOff=true;terrainImage=terrainSession.Readback(rt);}
    finally{foreach(var r in hidden)if(r)r.forceRenderingOff=false;}
    cachedCenter=mapCenter;cachedScale=mapScale;
   }catch(Exception ex){Logger.LogWarning("Aerial view failed: "+ex.Message);ClearTerrain();aerial=false;}
   finally{if(rt){rt.Release();Object.Destroy(rt);}}
  }
  void DrawSceneMap(Rect viewport){
   GUI.BeginGroup(viewport);
   var area=new Rect(0,0,viewport.width,viewport.height);
   var ev=UnityEngine.Event.current;
   bool tools=ev.mousePosition.y<66||ev.mousePosition.y>area.height-98||
    new Rect(area.width-66,area.height-222,66,174).Contains(ev.mousePosition);
   if(ev.type==EventType.MouseUp||drag!=-1||!tools)DragMap(area,ev);
   Fill(area,new Color(.055f,.101f,.14f));
   if(settings&&settings.MapImage){
    var sprite=settings.MapImage;var size=settings.MapSize;
    var top=Pixel(new Vector2(-size.x/2,size.y/2),area);
    var r=sprite.rect;var t=sprite.texture;
    GUI.DrawTextureWithTexCoords(new Rect(top,size*mapScale),t,new Rect(r.x/t.width,r.y/t.height,r.width/t.width,r.height/t.height));
   }else GUI.Label(new Rect(12,12,350,22),"Native map unavailable • coordinates only");
   if(aerial&&terrainImage){
    float h=terrainCamera.orthographicSize*2*mapScale,w=h*terrainImage.width/terrainImage.height;
    var c=Pixel(cachedCenter,area);
    GUI.DrawTexture(new Rect(c.x-w*.5f,c.y-h*.5f,w,h),terrainImage);
   }
   Fill(area,new Color(.019f,.046f,.088f,.31f));
   if(ev.type==EventType.Repaint)DrawChart(area);
   DrawMapHud(area);
   GUI.EndGroup();
  }
  void FrameRoutes(Rect area){
   var lo=Horizontal(Current.Path[0]);var hi=lo;
   foreach(var p in draft.Scene.Planes)foreach(var pt in p.Path){
    lo=Vector2.Min(lo,Horizontal(pt));hi=Vector2.Max(hi,Horizontal(pt));
   }
   var span=hi-lo;mapCenter=(hi+lo)*.5f;
   mapScale=Mathf.Clamp(Mathf.Min((area.width-246)/Mathf.Max(1,span.x),(area.height-255)/Mathf.Max(1,span.y)),.006f,6);
  }
  void FocusMeeting(){
   if(estimate==null||estimate.A<0)return;
   var target=new Vector2(estimate.Position.x,estimate.Position.z);
   float radius=60;
   foreach(var p in draft.Scene.Planes)radius=Mathf.Max(radius,Vector2.Distance(target,Horizontal(p.Path[0])));
   mapCenter=target;mapScale=Mathf.Clamp(Mathf.Min(UiH-64,UiW-SideWidth)*.292f/radius,.006f,6);
  }
  // Clip in map space. IMGUI trims a texture to the group before rotating
  // it, so use the projected size on the dominant axis and stretch locally.
  static bool VisibleLeg(Rect area,Vector2 a,Vector2 b,out float start,out float end){
   var delta=b-a;
   start=0;end=1;
   for(int axis=0;axis<2;axis++){
    float d=delta[axis],p=a[axis],lo=area.min[axis],hi=area.max[axis];
    if(Mathf.Abs(d)<.0001f){if(p<lo||p>hi)return false;continue;}
    float u=(lo-p)/d,v=(hi-p)/d;
    start=Mathf.Max(start,Mathf.Min(u,v));end=Mathf.Min(end,Mathf.Max(u,v));
    if(start>=end)return false;
   }
   return delta.sqrMagnitude>.0001f;
  }
  static void RouteStroke(Vector2 a,Vector2 b,Color c){
   var delta=b-a;var mid=(a+b)*.5f;
   float length=delta.magnitude;
   bool up=Mathf.Abs(delta.y)>Mathf.Abs(delta.x);
   float span=Mathf.Abs(up?delta.y:delta.x);
   if(span<.01f)return;
   float angle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg-(up?90:0);
   var old=GUI.matrix;
   RotateUI(angle,mid,up?new Vector3(1,length/span,1):new Vector3(length/span,1,1));
   Rect Stroke(float t)=>new Rect(mid.x-(up?t:span)/2,mid.y-(up?span:t)/2,up?t:span,up?span:t);
   Fill(Stroke(5),new Color(0,0,0,.6f));Fill(Stroke(2.5f),c);
   GUI.matrix=old;
  }
  readonly List<Rect> mapLabels=new List<Rect>(MaxPlanes);
  float NearestPlane(int plane,Vector2 at,Rect area){
   float nearest=float.PositiveInfinity;
   for(int i=0;i<draft.Scene.Planes.Count;i++){
    if(i==plane)continue;
    var p=Pixel(Horizontal(draft.Scene.Planes[i].Path[0]),area);
    nearest=Mathf.Min(nearest,(at-p).magnitude);
   }
   return nearest;
  }
  bool LabelSlot(Rect area,Vector2 point,Vector2 heading,int n,out Rect slot){
   bool left=(heading.x>0&&point.x>170)||point.x>area.width-170;
   for(int i=0;i<4;i++){
    float x=i<2?(left==(i==0)?point.x-157:point.x+30):point.x-63;
    float y=i<2?point.y-23:i==2?point.y-80:point.y+33;
    var box=new Rect(x,y,127,47);
    if(x<6||box.xMax>area.width-6||y<66||box.yMax>area.height-98)continue;
    if(box.Overlaps(new Rect(area.width-70,area.height-225,70,178)))continue;
    if(estimate!=null&&estimate.A>=0){
     var hit=Pixel(new Vector2(estimate.Position.x,estimate.Position.z),area);
     if(box.Overlaps(new Rect(hit.x-33,hit.y-51,158,86)))continue;
    }
    bool occupied=false;
    foreach(var used in mapLabels)if(used.Overlaps(new Rect(x-4,y-4,135,55))){occupied=true;break;}
    for(int k=0;k<draft.Scene.Planes.Count&&!occupied;k++){
     if(k==n)continue;
     var p=Pixel(Horizontal(draft.Scene.Planes[k].Path[0]),area);
     occupied=box.Overlaps(new Rect(p.x-25,p.y-25,50,50));
    }
    if(occupied)continue;
    slot=box;mapLabels.Add(slot);return true;
   }
   slot=default;return false;
  }
  void DrawChart(Rect area){
   float step=Mathf.Pow(10,Mathf.Floor(Mathf.Log10(170/mapScale)));
   if(step*mapScale<45)step*=5;
   else if(step*mapScale<90)step*=2;
   float size=step*mapScale;
   var zero=Pixel(Vector2.zero,area);
   float dx=Mathf.Repeat(zero.x,size),dy=Mathf.Repeat(zero.y,size);
   var rule=new Color(.81f,.9f,1,.117f);
   for(float x=dx;x<area.width;x+=size)Fill(new Rect(Mathf.Round(x),0,1,area.height),rule);
   for(float y=dy;y<area.height;y+=size)Fill(new Rect(0,Mathf.Round(y),area.width,1),rule);
   for(int n=0;n<draft.Scene.Planes.Count;n++){
    var path=draft.Scene.Planes[n].Path;var color=routeColors[n];
    for(int i=1;i<path.Count;i++){
     var a=Pixel(Horizontal(path[i-1]),area);var b=Pixel(Horizontal(path[i]),area);
     var dir=(b-a).normalized;var side=new Vector2(-dir.y,dir.x);
     if(!VisibleLeg(area,a,b,out float start,out float end))continue;
     RouteStroke(Vector2.Lerp(a,b,start),Vector2.Lerp(a,b,end),color);
     if(marks){
      float duration=Vector3.Distance(Pos(path[i]),Pos(path[i-1]))/draft.Scene.Planes[n].Speed;
      for(int sec=5;sec<duration&&sec<=300;sec+=5){
       var c=Vector2.Lerp(a,b,sec/duration);
       if(area.Contains(c))DrawSegment(c-side*5,c+side*5,Ink,2);
      }
     }
     float length=(b-a).magnitude;
     float first=64+132*Mathf.Max(0,Mathf.Ceil((start*length-64)/132));
     for(float j=first;j<Mathf.Min(end*length,length-22);j+=132){
      var c=a+dir*j;if(!area.Contains(c))continue;
      DrawSegment(c-dir*6+side*5,c+dir*2,color,3);DrawSegment(c-dir*6-side*5,c+dir*2,color,3);
     }
    }
   }
   mapLabels.Clear();
   for(int order=0;order<draft.Scene.Planes.Count;order++){
    int n=(selectedPlane+order)%draft.Scene.Planes.Count;
    var plane=draft.Scene.Planes[n];var path=plane.Path;var color=routeColors[n];
    for(int i=path.Count-1;i>=0;i--){
     var a=Pixel(Horizontal(path[i]),area);
     if(!area.Contains(a))continue;
     bool current=n==selectedPlane&&selectedPoint==i;
     if(i!=0){
      Dot(a,current?10:7,Depth);Dot(a,current?8:5,color);Dot(a,2.4f,Depth);
      if(current)Dot(a,13,Ink,1);
      continue;
     }
     Vector2 heading=Pixel(Horizontal(path[1]),area)-a;
     float near=NearestPlane(n,a,area);
     if(near<55){
      float radius=Mathf.Clamp(near*.45f,7,18);
      Dot(a,radius,Depth);Dot(a,radius-1,color);
      Caption(new Rect(a.x-radius,a.y-radius,radius*2,radius*2),(n+1).ToString(),Depth,radius<10?10:13,true,Middle);
      if(current)Dot(a,radius+1,Ink,1.5f);
      if(n!=selectedPlane)continue;
     }else{
     Dot(a,22,Glass);Dot(a,21,color,current?2.5f:1);
     if(current)Dot(a,26,new Color(1,1,1,.65f),1);
     var old=GUI.matrix;RotateUI(Mathf.Atan2(heading.x,-heading.y)*Mathf.Rad2Deg,a);
     var tone=GUI.color;GUI.color=color;
     DrawIcon(new Rect(a.x-14,a.y-14,28,28),PlaneIcon(LookupUnit(plane.Key)));
     GUI.color=tone;GUI.matrix=old;
     }
     if((near<170&&n!=selectedPlane)||!LabelSlot(area,a,heading,n,out var slot))continue;
     float tx=slot.x,ty=slot.y;
     Round(slot,Glass);
     var name=panelCatalog.FirstOrDefault(e=>e.Key==plane.Key);
     FitText(new Rect(tx+9,ty+3,111,20),"P"+(n+1)+"   "+(name?.Code=="???"?plane.Key:name?.Code??name?.Name??plane.Key),color,13,true);
     Caption(new Rect(tx+9,ty+23,115,19),$"{plane.Path[0].Y:0} m   •   {plane.Speed:0} m/s",Ink,11);
    }
   }
   if(estimate!=null&&estimate.A>=0){
    var pt=Pixel(new Vector2(estimate.Position.x,estimate.Position.z),area);
    if(area.Contains(pt)){
     Dot(pt,32,new Color(1,.18f,.1f,.17f));Dot(pt,30,Coral,1);Dot(pt,15,Depth);Dot(pt,14,Coral,2);
     Icon("x",pt.x,pt.y,Coral,19);
     var t=new Rect(pt.x+23,pt.y-46,99,27);
     if(t.xMax>area.width-12)t.x=pt.x-121;
     t.y=Mathf.Clamp(t.y,65,area.height-122);
     Round(t,Coral,5);
     Caption(t,$"T + {estimate.Time:0.00} s",Depth,13,true,Middle);
    }
   }
   var north=new Vector2(area.width-38,103);
   Dot(north,23,Glass);Dot(north,22,new Color(1,1,1,.2f),1);
   Caption(new Rect(north.x-12,north.y-20,24,19),"N",Ink,11,true,Middle);
   DrawSegment(north+new Vector2(-6,10),north-new Vector2(0,2),Mint,3);
   DrawSegment(north+new Vector2(6,10),north-new Vector2(0,2),Ink,3);
   float sy=area.height-48;
   Round(new Rect(14,sy-14,Mathf.Max(size+24,100),45),Glass);
   Caption(new Rect(26,sy-13,124,24),step>=1000?(step/1000).ToString("0.#")+" km":step.ToString("0")+" m",Ink,12,true);
   Fill(new Rect(26,sy+16,size,2),Ink);Fill(new Rect(26,sy+11,2,7),Ink);Fill(new Rect(24+size,sy+11,2,7),Ink);
  }
  void DrawMapHud(Rect area){
   var dock=new Rect(area.width-60,area.height-215,46,156);
   Floating(dock);
   if(KeyButton(new Rect(dock.x+5,dock.y+5,36,35),"","plus",false,true))mapScale=Mathf.Min(6,mapScale*1.4f);
   if(KeyButton(new Rect(dock.x+5,dock.y+42,36,35),"","minus",false,true))mapScale=Mathf.Max(.006f,mapScale/1.4f);
   Fill(new Rect(dock.x+8,dock.y+78,30,1),Divider);
   if(KeyButton(new Rect(dock.x+5,dock.y+81,36,35),"","fit",false,true))FrameRoutes(area);
   if(KeyButton(new Rect(dock.x+5,dock.y+116,36,35),"","target",false,true))mapCenter=Horizontal(Current.Path[0]);
   bool hit=estimate!=null&&estimate.A>=0;
   float w=Mathf.Min(426,area.width-335);
   var box=new Rect(area.center.x-w*.5f,area.height-89,w,71);
   Floating(box);
   Icon("target",box.x+28,box.center.y,hit?Coral:Muted,26);
   Caption(new Rect(box.x+51,box.y+9,w-135,19),"ESTIMATE   /   CONSTANT SPEED",Soft,11,true);
   string label=!hit?"No predicted contact":estimate.B<0?$"P{estimate.A+1}  ·  Surface in {estimate.Time:0.0} s":$"P{estimate.A+1} + P{estimate.B+1}    {estimate.Gap:0.0} m apart in {estimate.Time:0.0} s";
   FitText(new Rect(box.x+51,box.y+28,w-133,32),label,Ink,15,true);
   if(KeyButton(new Rect(box.xMax-82,box.y+18,69,35),hit?"Focus":"Fit all")){
    if(hit)FocusMeeting();else FrameRoutes(area);
   }
   if(adding)Caption(new Rect(box.x,box.y-36,w,30),"Click on the map to append a waypoint",Ink,14,true,Middle);
  }
  bool SceneButton(string label,bool active=false,params GUILayoutOption[] options){
   return DeckButton(label,active,options);
  }
  void SceneToolbar(Rect area){
   DrawRouteTools(area);
  }
  float Slide(string label,float value,float min,float max,string suffix="",float step=1){
   var r=GUILayoutUtility.GetRect(1,UiH<760?38:44,GUILayout.ExpandWidth(true));
   var field=new Rect(r.x+78,r.center.y-13,r.width-199,26);
   float t=Mathf.InverseLerp(min,max,value),y=r.center.y;
   Round(new Rect(field.x,y-2,field.width,4),Hover,2);
   Round(new Rect(field.x,y-2,field.width*t,4),Mint,2);
   var knob=new Vector2(field.x+field.width*t,y);
   Dot(knob,8,Depth);Dot(knob,6,Hot(field)?Ink:Mint);
   Caption(new Rect(r.x+3,r.y,75,r.height),label,Ink,13);
   float v=GUI.HorizontalSlider(field,value,min,max,GUIStyle.none,GUIStyle.none);
   if(Mathf.Abs(v-value)>.0001f)v=Mathf.Round(v/step)*step;else v=value;
   Round(new Rect(r.xMax-111,y-15,108,30),Surface,5);
   if(KeyButton(new Rect(r.xMax-111,y-15,23,30),"−",null,false,true))v-=step;
   Caption(new Rect(r.xMax-89,r.y,64,r.height),v.ToString(step<1?"0.0":"0")+suffix,Ink,12,true,Middle);
   if(KeyButton(new Rect(r.xMax-26,y-15,23,30),"+",null,false,true))v+=step;
   return Mathf.Clamp(v,min,max);
  }
  void DrawEditor(){
   if(estimate==null||Time.unscaledTime>=forecastDue&&state.Phase!="Running"){
    estimate=PredictScene(draft.Scene);forecastDue=Time.unscaledTime+.4f;
   }
   DrawDeck();
  }
  void DrawPlanes(){
   var s=draft.Scene;
   var p=Current;
   if(deckPage==0){
   Section("FLIGHT SETTINGS    /    ALTITUDE ASL");
   p.Path[0].Y=Slide("Height",p.Path[0].Y,2,15000," m");
   p.Speed=Slide("Speed",p.Speed,20,680," m/s");
   p.Bank=Slide("Bank",p.Bank,-180,180,"°");
   p.Fuel=Slide("Fuel",p.Fuel*100,0,100," %")/100;
   p.Throttle=Slide("Throttle",p.Throttle*100,0,100," %")/100;
   GUILayout.Space(4);GUILayout.BeginHorizontal();p.Gear=ToggleRow(p.Gear,"Gear down");GUILayout.Space(13);p.Engines=ToggleRow(p.Engines,"Engines on");GUILayout.EndHorizontal();
   }
   if(deckPage==1){
   Section("WAYPOINTS");
   selectedPoint=Mathf.Clamp(selectedPoint,0,p.Path.Count-1);
   var row=GUILayoutUtility.GetRect(1,38,GUILayout.ExpandWidth(true));
   if(KeyButton(new Rect(row.x,row.y,32,32),"","left"))selectedPoint=(selectedPoint+p.Path.Count-1)%p.Path.Count;
   if(KeyButton(new Rect(row.xMax-32,row.y,32,32),"","right"))selectedPoint=(selectedPoint+1)%p.Path.Count;
   var q=p.Path[selectedPoint];
   FitText(new Rect(row.x+35,row.y,row.width-70,32),$"{(selectedPoint==0?"Start":"Point "+selectedPoint)}    {q.X:0} E   {q.Z:0} N",Ink,13,false,Middle);
   if(selectedPoint>0){q=p.Path[selectedPoint];q.Y=Slide("Point ASL",q.Y,0,15000," m");}
   GUILayout.BeginHorizontal();
   if(SceneButton("End at surface")){Remember();p.LeadP1=false;var end=p.Path.Last();end.Y=Mathf.Max(0,GroundAt(Pos(end))-.25f);selectedPoint=p.Path.Count-1;}

   if(SceneButton("Clear turns")){Remember();p.Path.RemoveRange(1,p.Path.Count-2);selectedPoint=0;}
   GUILayout.EndHorizontal();
   if(s.Planes.Count>1){Section("INTERCEPTION");DrawLead(p);}
   }
   if(deckPage==0){
   GUILayout.BeginHorizontal();
   if(SceneButton(s.Pilot==selectedPlane?"Manual flight  /  On":"Fly this plane",s.Pilot==selectedPlane))s.Pilot=s.Pilot==selectedPlane?-1:selectedPlane;
   if(s.Planes.Count>1&&SceneButton("Remove plane"))RemovePlane();
   GUILayout.EndHorizontal();
   if(s.Pilot>=0)GUILayout.Label("P"+(s.Pilot+1)+" uses game controls. Hide the panel to fly.");
   GUILayout.Space(4);loadoutFold=FoldRow("Loadout and paint",loadoutFold);
   if(loadoutFold){
    var eq=panelEquipment.FirstOrDefault(e=>e.Key==p.Key);
    if(eq!=null){
     var paint=CycleItem("Paint",Array.FindIndex(eq.Liveries,l=>l.Key==p.Paint.ToString()),eq.Liveries.Select(l=>l.Name).ToArray());
     p.Paint=int.Parse(eq.Liveries[paint].Key);
     if(p.Loadout==null||p.Loadout.Length!=eq.Stations.Length)p.Loadout=eq.Stations.Select(x=>"").ToArray();
     for(int i=0;i<eq.Stations.Length;i++){
      var station=eq.Stations[i];var list=station.Options;
      int n=CycleItem(station.Name,Array.FindIndex(list,l=>l.Key==p.Loadout[i]),list.Select(l=>l.Name).ToArray());p.Loadout[i]=list[n].Key;
     }
    }
   }
   }
   if(deckPage==1){
   cueFold=FoldRow("Timed commands    /    "+p.Commands.Count,cueFold);
   if(cueFold){
    GUILayout.Label("Seconds from release. Route preview excludes these commands.");
    for(int i=0;i<p.Commands.Count;i++){
     var c=p.Commands[i];c.Action=Cycle("Command "+(i+1),c.Action,CueNames);
     c.At=Slide("Time",c.At,0,Mathf.Max(c.At,draft.ManualFinish?600:draft.Duration)," s",.1f);
     if(IsFailure(c.Action))c.Component=Mathf.RoundToInt(Slide("Part number",c.Component+1,1,32,""))-1;
     if(c.Action=="Throttle")c.Value=Slide("Power",c.Value*100,0,100," %")/100;
     if(SceneButton("Remove command")){p.Commands.RemoveAt(i);break;}
    }
    if(p.Commands.Count<32&&SceneButton("+ Timed command"))p.Commands.Add(new FlightCue());
   }
  }
  }
  void DrawSceneOptions(){
   var s=draft.Scene;
   if(deckPage==2){
    Section("CAPTURE   /   "+(s.Cameras.Count+1)+" OF 5 VIEWS");
    draft.CameraMode=Cycle("Main camera",draft.CameraMode,cameraOptions);
    s.SpatialReplay=ToggleRow(s.SpatialReplay,"3D replay   /   Record motion");
    draft.Record=ToggleRow(draft.Record,"Record MP4 on release  /  FFmpeg");
    if(draft.Record){
     s.EffectsAudio=ToggleRow(s.EffectsAudio,"Effects audio for film export");
     IntInput("RecordWidth","Width");IntInput("RecordHeight","Height");IntInput("RecordFps","FPS");
    }
    for(int i=0;i<s.Cameras.Count;i++){
     var c=s.Cameras[i];c.Plane=CycleItem("Camera "+(i+2),c.Plane,s.Planes.Select((p,k)=>PlaneName(k,p.Key)).ToArray());
     c.View=Cycle("View",c.View,ShotNames);
     if(c.View=="Interior"){
      c.OffsetX=Slide("Right",c.OffsetX,-30,30," m");c.OffsetY=Slide("Up",c.OffsetY,-30,30," m");c.OffsetZ=Slide("Forward",c.OffsetZ,-65,65," m");
      c.Pitch=Slide("Pitch",c.Pitch,-90,90,"°");c.Yaw=Slide("Yaw",c.Yaw,-180,180,"°");
      Hint("Offsets from pilot eye. Falls back to chase if unavailable.");
     }
     if(c.View=="Placed"||c.View=="Security"){
      c.Track=ToggleRow(c.Track,"Track aircraft from this position");
      GUILayout.Label($"{c.East:0} E   {c.North:0} N   {c.ASL:0} m ASL");
      GUILayout.BeginHorizontal();
      if(SceneButton("Preview camera"))RecallPlaced(c);
      if(SceneButton("Use current view")){string view=c.View;PinCamera(c);c.View=view;}
      GUILayout.EndHorizontal();
     }
     if(c.View=="Crew"){
      int count=Seats(s.Planes[c.Plane].Key);
      if(count<1)GUILayout.Label("No crew positions available");
      else c.Seat=CycleItem("Crew position",c.Seat,Enumerable.Range(1,count).Select(x=>"Seat "+x).ToArray());
     }
     if(SceneButton("Remove camera")){s.Cameras.RemoveAt(i);break;}
    }
    if(s.Cameras.Count<MaxShots){
     if(SceneButton("+ Add preset camera"))s.Cameras.Add(new SceneShot{Plane=selectedPlane});
     if(SceneButton("+ Place camera in 3D",true))BeginPlacement();
    }
    bool available=KellyType()!=null;
    GUI.enabled=available||s.Kelly;s.Kelly=ToggleRow(s.Kelly,available?"Kelly’s Replay Mod  /  Record scene":"Kelly’s Replay Mod  /  unavailable");GUI.enabled=true;
   }
   if(deckPage!=3)return;
   DrawPhysicsSettings();
   DrawExchange();DrawSeries();
   Section("SESSION");
   draft.ManualFinish=ToggleRow(draft.ManualFinish,"Free run   /   finish manually");
   if(!draft.ManualFinish)draft.Duration=Slide("Duration",draft.Duration,1,180," s");
   draft.AutoSlow=ToggleRow(draft.AutoSlow,"Slow motion at first contact");
   filesFold=FoldRow("Results and saved scenes",filesFold);
   if(filesFold){
    presetName=TextEntry("sceneName",presetName,"Preset name");
    GUILayout.BeginHorizontal();
    if(SceneButton("Save scene"))UIAction(()=>{if(invalidNumbers.Count>0)throw new ArgumentException("Check the numeric fields.");SavePreset(presetName,draft);});
    if(SceneButton("Load scene"))UIAction(()=>{LoadPreset(presetName);if(draft.Scene==null){panelTab=0;mapOpen=false;}else{selectedPlane=selectedPoint=0;undo=null;mapCenter=Horizontal(Current.Path[0]);InvalidatePlan();}});
    if(SceneButton("Timeline")){panelTab=5;mapOpen=false;}
    GUILayout.EndHorizontal();if(!string.IsNullOrEmpty(presetMessage))Hint(presetMessage);if(!string.IsNullOrEmpty(state.Take))Hint(state.Take);
   }
   GUILayout.Space(8);
   var reset=GUILayoutUtility.GetRect(1,37,GUILayout.ExpandWidth(true));
   if(KeyButton(new Rect(reset.x,reset.y,reset.width*.46f,34),"Start over","undo"))NewScene();
   if(KeyButton(new Rect(reset.x+reset.width*.46f+6,reset.y,reset.width*.54f-6,34),"Exit laboratory","left",false,true))UIAction(CloseIntegratedLab);
  }
  bool ReviewScenes(Command cmd){
   if(cmd.Action!="scene-review"||!ready)return false;
   if(cmd.Scenario!=null){Validate(cmd.Scenario);draft=cmd.Scenario.Copy();numberText.Clear();invalidNumbers.Clear();selectedPlane=selectedPoint=0;InvalidatePlan();}
   if(cmd.Index<20)OpenEditor();
   if(cmd.Index==1)AddPlane(false);
   if(cmd.Index==2)JumpView(false);
   if(cmd.Index==3){deckPage=2;cueFold=true;}
   if(cmd.Index==4){
    var r=new Rect(0,0,800,600);mapCenter=Horizontal(Current.Path[0]);
    Vector2 origin=mapCenter;
    void Pointer(EventType type,Vector2 at,float wheel=0){
     DragMap(r,new UnityEngine.Event{type=type,mousePosition=at,button=0,delta=new Vector2(0,wheel)});
    }
    Pointer(EventType.MouseDown,r.center);Pointer(EventType.MouseDrag,r.center+new Vector2(45,20));Pointer(EventType.MouseUp,r.center);
    if(Vector2.Distance(Pixel(Horizontal(Current.Path[0]),r),r.center+new Vector2(45,20))>.1f)throw new Exception("Map drag failed");
    UndoScene();if(Vector2.Distance(origin,Horizontal(Current.Path[0]))>.1f)throw new Exception("Map undo failed");
    var place=new Vector2(510,115);var expected=Metres(place,r);Pointer(EventType.ScrollWheel,place,-2);
    if(Vector2.Distance(expected,Metres(place,r))>.1f)throw new Exception("Cursor zoom failed");
    int count=Current.Path.Count;adding=true;Pointer(EventType.MouseDown,place);Pointer(EventType.MouseUp,place);adding=false;
    if(Current.Path.Count!=count+1||Vector2.Distance(expected,Horizontal(Current.Path.Last()))>.1f)throw new Exception("Add point failed");
    UndoScene();FrameRoutes(r);
    foreach(var p in draft.Scene.Planes)foreach(var pt in p.Path)
     if(!r.Contains(Pixel(Horizontal(pt),r)))throw new Exception("Route fit left a waypoint outside the viewport");
    if(!VisibleLeg(r,new Vector2(390,800),new Vector2(390,-200),out float lo,out float hi)||
       Mathf.Abs(lo-.2f)>.0001f||Mathf.Abs(hi-.8f)>.0001f||
       VisibleLeg(r,new Vector2(-10,200),new Vector2(-10,500),out lo,out hi)||
       !VisibleLeg(r,new Vector2(-400,-300),new Vector2(1200,900),out lo,out hi)||
       Mathf.Abs(lo-.25f)>.0001f||Mathf.Abs(hi-.75f)>.0001f)
     throw new Exception("Map edge clipping failed");
    Atomic(Path.Combine(root,"map-actions.json"),new{dragged=true,undone=true,zoomed=true,added=true,fitted=true,clipped=true});
   }
   ReviewStudio(cmd);if(cmd.Index>=20)return true;
   if(cmd.X>0)mapScale=cmd.X;
   estimate=PredictScene(draft.Scene);mapCenter=estimate.A>=0?new Vector2(estimate.Position.x,estimate.Position.z):Horizontal(Current.Path[0]);
   if(cmd.Index==4&&cmd.X<=0)FocusMeeting();
   Atomic(Path.Combine(root,"scene-review.json"),new{draft.Scene,estimate.Label,map=settings?settings.name:"",sprite=settings&&settings.MapImage?settings.MapImage.name:"",camera=mapOpen?"map":"3d"});
   return true;
  }
 }
}
