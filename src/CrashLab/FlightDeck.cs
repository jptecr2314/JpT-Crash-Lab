using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  static readonly Color Mint=new Color32(255,184,72,255),Ink=new Color32(242,246,252,255),
   Paper=new Color32(17,23,32,255),Muted=new Color32(194,206,221,255),Slate=new Color32(34,44,59,255),
   Coral=new Color32(255,102,88,255),Depth=new Color32(10,15,22,255),Hover=new Color32(55,70,90,255);
  GUISkin deckSkin;
  GUIStyle deckButtonStyle,searchField,numericField,hintStyle;
  readonly Dictionary<int,GUIStyle> captionCache=new Dictionary<int,GUIStyle>();
  readonly List<Texture2D> skinTiles=new List<Texture2D>();
  int deckPage,livePlane=-1,liveSeat;
  bool liveExpanded;
  static readonly string[] Pages={"Aircraft","Route","Cameras","Session"};
  Aircraft LiveJet=>livePlane>=0&&livePlane<flights.Count?flights[livePlane].Jet:target as Aircraft;
  string DisplayName(string key){
   var name=panelCatalog.FirstOrDefault(p=>p.Key==key)?.Name;
   return string.IsNullOrWhiteSpace(name)||name.Trim()=="???"?key:name;
  }
  string PlaneName(int i,string key)=>"P"+(i+1)+"    "+DisplayName(key);
  Texture2D Tile(Color c){
   var t=new Texture2D(1,1,TextureFormat.RGBA32,false);
   t.SetPixel(0,0,c);t.Apply();skinTiles.Add(t);return t;
  }
  void ReleaseDeckSkin(){
   foreach(var tile in skinTiles)if(tile)Object.Destroy(tile);
   skinTiles.Clear();icons.Clear();planesArt.Clear();captionCache.Clear();deckButtonStyle=measureStyle=searchField=numericField=hintStyle=null;if(deckSkin)Object.Destroy(deckSkin);deckSkin=null;
  }
  void ApplyDeckSkin(){
   if(!deckSkin){
    deckSkin=Object.Instantiate(GUI.skin);
    var bg=Tile(Slate);var over=Tile(Hover);var on=Tile(Mint);var line=Tile(new Color32(67,90,110,255));
    var blank=Tile(Depth);
    void Style(GUIStyle s,Texture2D tile){
     s.border=new RectOffset();s.normal.background=tile;s.active.background=over;s.hover.background=over;
     s.focused.background=over;s.normal.textColor=Ink;s.hover.textColor=Ink;s.active.textColor=Ink;s.focused.textColor=Ink;
     s.onNormal.background=s.onHover.background=s.onActive.background=s.onFocused.background=on;
     s.onNormal.textColor=s.onHover.textColor=s.onActive.textColor=s.onFocused.textColor=Depth;
     s.fontSize=13;
    }
    var label=deckSkin.label;label.fontSize=14;label.normal.textColor=Ink;label.wordWrap=true;label.alignment=TextAnchor.MiddleLeft;
    Style(deckSkin.button,bg);deckSkin.button.padding=new RectOffset(6,6,6,6);
    deckButtonStyle=new GUIStyle(deckSkin.button){fixedHeight=32,margin=new RectOffset(2,2,3,3),fontSize=12};
    Style(deckSkin.box,bg);deckSkin.box.alignment=TextAnchor.MiddleCenter;
    Style(deckSkin.textField,blank);deckSkin.textField.padding=new RectOffset(7,7,5,5);
    searchField=new GUIStyle(deckSkin.textField){alignment=TextAnchor.MiddleLeft,wordWrap=false};
    searchField.normal.background=searchField.hover.background=searchField.focused.background=searchField.active.background=null;
    numericField=new GUIStyle(searchField){alignment=Right};
    hintStyle=new GUIStyle(label){fontSize=12,padding=new RectOffset(11,10,8,8),margin=new RectOffset(1,1,5,6),wordWrap=true};
    hintStyle.normal.textColor=Soft;
    deckSkin.settings.selectionColor=Hover;deckSkin.settings.cursorColor=Mint;
    var toggle=deckSkin.toggle;toggle.normal.textColor=Muted;toggle.onNormal.textColor=Mint;
    toggle.fontSize=13;toggle.margin=new RectOffset(5,5,6,6);
    Style(deckSkin.horizontalSlider,line);Style(deckSkin.horizontalSliderThumb,on);
    deckSkin.horizontalSlider.fixedHeight=18;deckSkin.horizontalSlider.padding=new RectOffset(0,0,0,0);
    deckSkin.horizontalSliderThumb.fixedWidth=7;deckSkin.horizontalSliderThumb.fixedHeight=18;
    Style(deckSkin.verticalScrollbar,blank);Style(deckSkin.verticalScrollbarThumb,line);
    deckSkin.verticalScrollbar.fixedWidth=7;deckSkin.verticalScrollbarThumb.fixedWidth=7;
    deckSkin.verticalScrollbarUpButton.fixedHeight=deckSkin.verticalScrollbarDownButton.fixedHeight=0;
    var win=deckSkin.window;win.normal.background=win.onNormal.background=win.focused.background=Tile(Paper);
    win.padding=new RectOffset(13,13,49,11);win.border=new RectOffset();win.normal.textColor=win.onNormal.textColor=Mint;win.fontStyle=FontStyle.Bold;
   }
   GUI.skin=deckSkin;
  }
  void Caption(Rect r,string label,Color color,int size=13,bool bold=false,TextAnchor align=TextAnchor.MiddleLeft){
   if(UnityEngine.Event.current.type!=EventType.Repaint)return;
   int key=size*32+(int)align+(bold?16:0);
   if(!captionCache.TryGetValue(key,out var style)){
    style=new GUIStyle(GUI.skin.label){fontSize=size,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,alignment=align,
     wordWrap=false,clipping=TextClipping.Clip,padding=new RectOffset(0,0,0,0)};
    captionCache.Add(key,style);
   }
   style.normal.textColor=color;GUI.Label(r,label,style);
  }
  static void Plate(Rect r){
   Round(r,Paper,8);Round(r,Divider,8,1);
  }
  void Section(string text){
   var r=GUILayoutUtility.GetRect(1,31,GUILayout.ExpandWidth(true));
   FitText(new Rect(r.x+3,r.y,r.width-6,r.height),text,Soft,11,true);
  }
  bool DeckButton(string label,bool active,params GUILayoutOption[] options){
   Rect r=GUILayoutUtility.GetRect(new GUIContent(label),deckButtonStyle,options);
   return KeyButton(r,label,null,active,false,label=="Finish"||label.StartsWith("Remove")&&active?Coral:Mint);
  }
  static bool SeatPose(Aircraft jet,int seat,out Vector3 point,out Quaternion facing){
   point=Vector3.zero;facing=Quaternion.identity;
   if(!jet||!jet.cockpit||jet.cockpit.IsDetached()||!jet.cockpitViewPoint||seat<0)return false;
   if(jet.pilots!=null&&seat<jet.pilots.Length&&jet.pilots[seat]&&jet.pilots[seat].ejected)return false;
   if(seat>0&&(jet.pilots==null||seat>=jet.pilots.Length||!jet.pilots[0]||!jet.pilots[seat]))return false;
   point=jet.cockpitViewPoint.position;facing=jet.cockpitViewPoint.rotation;
   if(seat>0)point+=jet.pilots[seat].transform.position-jet.pilots[0].transform.position;
   return true;
  }
  void SelectLive(int plane,int seat,string mode){
   if(plane<0||plane>=flights.Count)return;
   if(mode=="Cockpit"&&!SeatPose(flights[plane].Jet,seat,out _,out _)){uiMessage="Seat unavailable";return;}
   livePlane=plane;liveSeat=seat;lastCameraMode=null;scenario.CameraMode=mode;uiMessage="";
  }
  void LiveRate(float rate){
   scenario.TimeScale=rate;
   if(!state.Paused)Time.timeScale=state.SlowMotion?Mathf.Min(rate,scenario.SlowScale):rate;
  }
  void DrawLive(){
   int i=livePlane<0?Lead(scenario.Scene):livePlane;
   int count=LiveJet&&LiveJet.pilots!=null?LiveJet.pilots.Length:0;
   const float w=890;
   panelRect=new Rect((UiW-w)/2,12,w,98);Floating(panelRect);
   float x=panelRect.x+12;
   var indicator=state.Paused?Mint:state.Recording?Coral:Good;
   Dot(new Vector2(x+8,39),5,indicator);
   Caption(new Rect(x+24,22,156,33),(state.Paused?"HOLD":state.Recording?"REC":"LIVE")+"    "+TimeCode((float)state.Elapsed),indicator,14,true);
   if(KeyButton(new Rect(x+183,21,222,33),PlaneName(i,flights[i].Plan.Key)+"   ›"))
    SelectLive((i+1)%flights.Count,0,"Follow");
   float cx=x+418;
   foreach(var view in new[]{"Follow","Orbit","Free"}){
    if(Underline(new Rect(cx,18,74,40),view,scenario.CameraMode==view))SelectLive(i,0,view);
    cx+=74;
   }
   GUI.enabled=count>0;
   if(Underline(new Rect(cx,18,115,40),scenario.CameraMode=="Cockpit"?"Seat "+(liveSeat+1)+" / "+count+"   ›":"Seats    "+count,scenario.CameraMode=="Cockpit"))
    SelectLive(i,scenario.CameraMode=="Cockpit"?(liveSeat+1)%count:0,"Cockpit");
   GUI.enabled=true;
   if(KeyButton(new Rect(x+765,21,101,33),"Editor","tools"))liveExpanded=true;
   Fill(new Rect(x,58,866,1),Divider);
   Caption(new Rect(x+3,65,176,34),state.SceneContacts+" contacts     /     "+state.CurrentG.ToString("0.0")+" G",Soft,13);
   cx=x+183;
   foreach(var v in new[]{.1f,.25f,.5f,1f,2f}){
    if(KeyButton(new Rect(cx,66,62,33),v.ToString("0.##")+"×",null,scenario.TimeScale==v,true))LiveRate(v);
    cx+=67;
   }
   if(KeyButton(new Rect(x+628,66,126,33),state.Paused?"Resume":"Pause",state.Paused?"play":"pause"))SubmitUI(state.Paused?"resume":"pause");
   GUI.enabled=!batchActive;
   if(KeyButton(new Rect(x+765,66,101,33),"Finish",null,true,false,Coral))SubmitUI("finish");
   GUI.enabled=true;
   if(!string.IsNullOrEmpty(uiMessage))GUI.Box(new Rect(x,116,w-24,27),uiMessage);
  }
  void BeginPlacement(){
   if(mapOpen||scenario.CameraMode!="Free")JumpView(false);
   choiceFold=mapOpen=false;previewTime=-1;deckPage=2;
  }
  void PinCamera(SceneShot shot){
   var eye=camera.transform.GlobalPosition().AsVector3();var ang=camera.transform.eulerAngles;
   shot.View="Placed";shot.East=eye.x;shot.North=eye.z;shot.ASL=eye.y;shot.Pitch=ang.x;shot.Yaw=ang.y;
  }
  void RecallPlaced(SceneShot shot){
   LeaveCockpit();mapOpen=choiceFold=false;previewTime=-1;scenario.CameraMode=lastCameraMode="Free";
   camera.transform.SetPositionAndRotation(World(new Vector3(shot.East,shot.ASL,shot.North)),Quaternion.Euler(shot.Pitch,shot.Yaw,0));SeedFreeCamera();
  }
  SceneShot pinnedShot;
  float pinnedUntil;
  void AddPlaced(){
   if(draft.Scene.Cameras.Count>=MaxShots)return;
   Remember();var c=new SceneShot{Plane=selectedPlane};PinCamera(c);draft.Scene.Cameras.Add(c);
   deckPage=2;draft.Record=true;uiMessage="";
   pinnedShot=c;pinnedUntil=Time.realtimeSinceStartup+3f;
  }
  Vector3 SightPoint(){
   var from=camera.transform.GlobalPosition().AsVector3();
   var dir=camera.transform.forward;float distance=StaticDistance(from,dir*10000);
   return from+dir*(float.IsInfinity(distance)?2000:Mathf.Max(50,distance));
  }
  void AimPlane(int how){
   var from=camera.transform.GlobalPosition().AsVector3();var to=SightPoint();
   if(how==2){Remember();Current.LeadP1=false;Current.Path[Current.Path.Count-1]=Point(to);selectedPoint=Current.Path.Count-1;}
   else{
    if(how==1&&draft.Scene.Planes.Count>=MaxPlanes)return;
    Remember();
    if(how==1){
     var plane=Current.Copy();plane.TargetPlane=selectedPlane;plane.Commands.Clear();
     selectedPlane=draft.Scene.Planes.Count;draft.Scene.Planes.Add(plane);
    }
    Current.LeadP1=false;Current.Path=new List<RoutePoint>{Point(from),Point(to)};selectedPoint=0;
   }
   previewTime=-1;InvalidatePlan();
  }
  void DrawRouteTools(Rect r){
   float x=r.x+14,y=r.y+14;
   Floating(new Rect(x,y,181,44));
   if(KeyButton(new Rect(x+5,y+5,81,34),"Map","map",mapOpen,true)&&!mapOpen){mapOpen=true;drag=-1;previewTime=-1;}
   bool map=mapOpen;
   if(KeyButton(new Rect(x+89,y+5,87,34),"3D view","cube",!map,true)&&map){JumpView(false);drag=-1;}
   x+=191;
   if(map){
    Floating(new Rect(x,y,350,44));
    if(KeyButton(new Rect(x+5,y+5,108,34),"Add point","plus",adding,true))adding=!adding;
    GUI.enabled=selectedPoint>0&&Current.Path.Count>2;
    if(KeyButton(new Rect(x+117,y+5,68,34),"Delete",null,false,true)){Remember();Current.Path.RemoveAt(selectedPoint);selectedPoint=0;}
    GUI.enabled=undo!=null;
    if(KeyButton(new Rect(x+188,y+5,77,34),"Undo","undo",false,true))UndoScene();
    GUI.enabled=true;
    if(KeyButton(new Rect(x+270,y+5,74,34),"5 s ticks",null,marks,false,Muted))marks=!marks;
    Floating(new Rect(r.xMax-119,y,105,44));
    if(KeyButton(new Rect(r.xMax-114,y+5,95,34),aerial?"Aerial":"Roads","layers",false,true))aerial=!aerial;
   }else{
    Floating(new Rect(x,y,428,44));
    if(KeyButton(new Rect(x+5,y+5,55,34),"Start",null,false,true))JumpView(false);
    if(KeyButton(new Rect(x+63,y+5,67,34),"Impact",null,false,true))JumpView(true);
    if(KeyButton(new Rect(x+133,y+5,96,34),previewTime>=0?"Stop":"Preview","play",previewTime>=0,true))previewTime=previewTime>=0?-1:0;
    GUI.enabled=draft.Scene.Cameras.Count<MaxShots;
    if(KeyButton(new Rect(x+232,y+5,114,34),"Pin camera","camera"))AddPlaced();
    GUI.enabled=undo!=null;
    if(KeyButton(new Rect(x+349,y+5,74,34),"Undo","undo",false,true))UndoScene();
    GUI.enabled=true;
    var sight=new Vector2(UiW*.5f,UiH*.5f);
    Dot(sight,18,new Color(0,0,0,.38f));Icon("target",sight.x,sight.y,Ink,29);
    float cx=r.center.x-259;
    var bottom=new Rect(cx,UiH-94,518,79);Floating(bottom);
    Caption(new Rect(cx,UiH-91,518,30),"RMB   Look      WASD   Move      Q / E   Height      Shift   Boost",Muted,12,false,Middle);
    GUI.enabled=draft.Scene.Planes.Count<MaxPlanes;
    if(KeyButton(new Rect(cx+9,UiH-58,166,34),"Plane from here","plus",true))AimPlane(1);
    GUI.enabled=true;
    if(KeyButton(new Rect(cx+181,UiH-58,150,34),"Move P"+(selectedPlane+1)+" here"))AimPlane(0);
    if(KeyButton(new Rect(cx+337,UiH-58,172,34),"Aim at crosshair","target"))AimPlane(2);
   }
  }
  void DrawWelcome(){
   float w=536,h=Mathf.Min(UiH-36,choosingMods?(availableMods.Length==0?316:592):contentSession!=null?320:447);
   panelRect=new Rect((UiW-w)*.5f,(UiH-h)*.5f,w,h);
   Fill(new Rect(0,0,UiW,UiH),new Color(.014f,.025f,.052f,.63f));
   float x=panelRect.x,y=panelRect.y;
   Floating(panelRect);Wordmark(x+22,y+32,true);
   Caption(new Rect(x+240,y+14,180,36),LabIdentity.Version+"    /    OFFLINE",Soft,12,true);
   if(KeyButton(new Rect(x+w-56,y+14,36,36),"","x",false,true)){panelVisible=false;choosingMods=false;}
   Fill(new Rect(x+1,y+63,w-2,1),Divider);
   Caption(new Rect(x+24,y+72,w-48,46),choosingMods?"Choose mods":"Start a test session",Ink,23,true);
   GUILayout.BeginArea(new Rect(x+21,y+121,w-42,h-132));
   welcomeScroll=GUILayout.BeginScrollView(welcomeScroll);
   DrawContentModes();
   if(!string.IsNullOrEmpty(uiMessage))Hint(uiMessage,true);
   GUILayout.EndScrollView();GUILayout.EndArea();
  }
  Vector2 welcomeScroll;
  bool ProfileButton(string title,string subtitle,bool active=false){
   var r=GUILayoutUtility.GetRect(1,82,GUILayout.ExpandWidth(true));r.height=74;
   bool hot=Hot(r);
   Round(r,hot?Hover:active?new Color32(54,44,30,255):Surface,8);
   Round(r,active?Mint:Divider,8,1);
   Round(new Rect(r.x+14,r.y+16,42,42),Depth,8);
   Icon(title.StartsWith("Without")?"cube":title.StartsWith("Choose")?"tools":"layers",r.x+35,r.center.y,active?Mint:Muted,23);
   Caption(new Rect(r.x+70,r.y+10,r.width-103,28),title,active?Mint:Ink,16,true);
   FitText(new Rect(r.x+70,r.y+37,r.width-103,25),subtitle,Soft,13);
   Icon("right",r.xMax-20,r.center.y,active?Mint:Soft);
   return GUI.Button(r,GUIContent.none,GUIStyle.none);
  }
  void HeaderBase(){
   Fill(new Rect(0,0,UiW,64),Paper);Fill(new Rect(0,63,UiW,1),Divider);
   Wordmark(19,31);
   Round(new Rect(190,21,44,21),Slate,4);
   Caption(new Rect(190,21,44,21),LabIdentity.Version,Muted,11,true,Middle);
   Fill(new Rect(243,17,1,30),Divider);
  }
  void SceneHeader(){
   HeaderBase();
   Underline(new Rect(251,0,101,63),"Scene",true,"map");
   GUI.enabled=!busy&&state.Phase!="Running"&&!batchActive;
   if(Underline(new Rect(360,0,112,63),"Replay",false,"replay"))UIAction(OpenStudio);
   GUI.enabled=true;
   if(Underline(new Rect(480,0,114,63),"Lab tools",false,"tools")){panelTab=0;mapOpen=false;panelScroll=Vector2.zero;}
   if(UiW>=1110&&state.Phase!="Armed"&&!busy&&state.Phase!="Running"&&!batchActive&&KeyButton(new Rect(604,14,110,35),"Sandbox","cube"))UIAction(EnterSandbox);
   if(KeyButton(new Rect(UiW-47,14,35,35),"","minus",false,true))panelVisible=false;
   float right=UiW-59;
   bool live=state.Phase=="Running",armed=state.Phase=="Armed";
   GUI.enabled=!busy&&!batchActive;
   if(live){
    if(KeyButton(new Rect(right-301,14,90,35),"Live bar"))liveExpanded=false;
    if(KeyButton(new Rect(right-205,14,96,35),state.Paused?"Resume":"Pause"))SubmitUI(state.Paused?"resume":"pause");
    if(KeyButton(new Rect(right-103,14,103,35),"Finish",null,true,false,Coral))SubmitUI("finish");
   }else{
    if(KeyButton(new Rect(right-233,13,96,37),"Prepare"))SubmitUI("prepare");
    if(armed&&KeyButton(new Rect(right-331,13,92,37),"Release","play",true))SubmitUI("release");
    if(KeyButton(new Rect(right-129,13,129,37),"Run scene","play",true))SubmitUI("run");
   }
   GUI.enabled=true;
   float edge=right-(live?301:armed?331:233);
   if(edge>719){
    Dot(new Vector2(edge-105,32),4,busy?Mint:Good);
    Caption(new Rect(edge-93,14,89,36),state.Phase,Muted,13);
   }
  }
  void DrawDeck(){
   float w=SideWidth;
   bool shortScreen=UiH<760;
   panelRect=new Rect(0,64,w,UiH-64);
   var stage=new Rect(w,64,UiW-w,UiH-64);
   if(mapOpen&&!choiceFold)DrawSceneMap(stage);
   if(choiceFold)DrawGallery(stage);
   else if(state.Phase!="Running")DrawRouteTools(stage);
   Fill(panelRect,Paper);Fill(new Rect(w-1,64,1,UiH-64),Divider);
   SceneHeader();
   var scene=draft.Scene;
   float y=77;
   Caption(new Rect(18,y,w-150,31),"Aircraft",Ink,19,true);
   Caption(new Rect(101,y+2,60,30),scene.Planes.Count+" / 6",Soft,13);
   GUI.enabled=scene.Planes.Count<MaxPlanes;
   if(KeyButton(new Rect(w-162,y,67,31),"Add","plus")){choiceFold=false;AddPlane(false);}
   if(KeyButton(new Rect(w-89,y,72,31),"Copy","copy"))AddPlane(true);
   GUI.enabled=true;
   y+=42;
   float cw=Mathf.Min(74,(w-34+5)/scene.Planes.Count-5);
   for(int j=0;j<scene.Planes.Count;j++){
    var r=new Rect(17+j*(cw+5),y,cw,31);
    var c=routeColors[j];
    Round(r,j==selectedPlane?Color.Lerp(Paper,c,.13f):Hot(r)?Hover:Surface);
    if(j==selectedPlane)Round(r,c,6,1);
    Dot(new Vector2(r.x+11,r.center.y),3.5f,c);
    Caption(new Rect(r.x+13,y,cw-13,31),"P"+(j+1)+(scene.Pilot==j?"*":""),j==selectedPlane?c:Ink,13,true,Middle);
    if(GUI.Button(r,GUIContent.none,GUIStyle.none)){selectedPlane=j;selectedPoint=0;planeSearch="";sceneScroll=Vector2.zero;InvalidatePlan();}
   }
   y+=41;
   float hh=shortScreen?83:105;
   var hero=new Rect(17,y,w-34,hh);
   Round(hero,Hot(hero)?Slate:Surface,9);Round(hero,Divider,9,1);
   float size=hh-12;
   Blueprint(new Rect(hero.xMax-size-9,y+6,size,size),PlaneIcon(LookupUnit(Current.Key)),Ink);
   string name=DisplayName(Current.Key);
   FitText(new Rect(31,y+7,w-size-55,31),name,Ink,name.Length>18?15:19,true);
   Caption(new Rect(31,y+33,w-size-50,21),Seats(Current.Key)+(Seats(Current.Key)==1?" seat    /    ":" seats    /    ")+(scene.Pilot==selectedPlane?"Manual":"Autopilot"),Muted,12);
   Caption(new Rect(31,hero.yMax-32,100,28),choiceFold?"Close list":"Change",Mint,13,true);
   Icon("right",choiceFold?106:97,hero.yMax-17,Mint,13);
   if(GUI.Button(hero,GUIContent.none,GUIStyle.none)){choiceFold=!choiceFold;GUI.FocusControl(null);}
   y=hero.yMax+5;
   Fill(new Rect(0,y+40,w,1),Divider);
   for(int j=0;j<Pages.Length;j++){
    float step=(w-22)/4;
    if(Underline(new Rect(11+j*step,y,step,41),Pages[j],j==deckPage)){
     deckPage=j;sceneScroll=Vector2.zero;choiceFold=false;GUI.FocusControl(null);
    }
   }
   y+=49;
   string notice=!string.IsNullOrEmpty(uiMessage)?uiMessage:!string.IsNullOrEmpty(state.LastError)?state.LastError:state.ReplayStatus;
   float footer=UiH-53;
   GUILayout.BeginArea(new Rect(14,y,w-28,footer-y-5));
   sceneScroll=GUILayout.BeginScrollView(sceneScroll,false,false);
   DrawPlanes();DrawSceneOptions();
   GUILayout.Space(8);GUILayout.EndScrollView();GUILayout.EndArea();
   Fill(new Rect(0,footer,w-1,53),Depth);
   Fill(new Rect(0,footer,w,1),Divider);
   int pinnedIndex=pinnedShot!=null&&Time.realtimeSinceStartup<pinnedUntil
    ?scene.Cameras.IndexOf(pinnedShot):-1;
   if(pinnedIndex>=0&&string.IsNullOrEmpty(uiMessage)&&string.IsNullOrEmpty(state.LastError)){
    Icon("check",29,footer+26,Good,20);
    Caption(new Rect(49,footer,w-145,53),"Camera "+(pinnedIndex+2)+" placed",Good,14,true);
    Caption(new Rect(w-102,footer,65,53),(scene.Cameras.Count+1)+" / "+(MaxShots+1),Soft,13,true,Right);
   }else if(!string.IsNullOrEmpty(notice)){
    var msg=new Rect(12,footer+5,w-24,43);
    bool alert=!string.IsNullOrEmpty(uiMessage)||!string.IsNullOrEmpty(state.LastError);
    Round(msg,alert?new Color32(55,35,34,255):Surface,6);
    Round(new Rect(msg.x,msg.y+5,3,msg.height-10),alert?Coral:Mint,1);
    FitText(new Rect(msg.x+11,msg.y,msg.width-40,msg.height),notice,Ink,12);
    Icon(!string.IsNullOrEmpty(uiMessage)?"x":"right",msg.xMax-16,msg.center.y,Soft,14);
    if(GUI.Button(msg,GUIContent.none,GUIStyle.none)){
     if(!string.IsNullOrEmpty(uiMessage))uiMessage="";
     else{deckPage=3;sceneScroll=Vector2.zero;filesFold=true;}
    }
   }else{
    Icon("camera",29,footer+26,draft.Record?Mint:Soft,20);
    int views=scene.Cameras.Count+1;
    Caption(new Rect(49,footer,w-145,53),draft.Record?views+(views==1?" camera":" cameras")+"   /   "+draft.RecordFps+" fps":"Recording off",Ink,13,true);
    Caption(new Rect(w-102,footer,65,53),draft.ManualFinish?"Manual":draft.Duration.ToString("0.#")+" s",Muted,13,true,Right);
    Icon("right",w-21,footer+26,Soft,15);
    if(GUI.Button(new Rect(0,footer,w-1,53),GUIContent.none,GUIStyle.none)){deckPage=2;choiceFold=false;sceneScroll=Vector2.zero;}
   }
   textEntryFocused=GUI.GetNameOfFocusedControl().StartsWith("CrashLabText:",StringComparison.Ordinal);
  }
  // Private visual regression probes only. No profile switches, simulated
  // inputs in the normal game, or persistent changes to user preferences.
  void ReviewPanel(Command cmd){
   if(!labActive){
    if(cmd.Index==1)RefreshModChoices();
    choosingMods=cmd.Index==1;welcomeScroll=modScroll=Vector2.zero;
    return;
   }
   if(!ready)throw new InvalidOperationException("The panel is not ready");
   if(cmd.Index<6){
    panelTab=cmd.Index;panelScroll=new Vector2(0,cmd.Y);
    if(cmd.Index==0){draft.WaypointEnabled=cmd.X==1;vehicleFilter=cmd.X==2?"_empty_":"";}
    return;
   }
   if(cmd.Index==7){
    FrameRoutes(new Rect(0,0,UiW-SideWidth,UiH-64));return;
   }
   if(cmd.Index==10){UIAction(OpenStudio);return;}
   if(cmd.Index==11){uiMessage="";return;}
   if(cmd.Index==12){planeSearch="no-match-123";choiceFold=true;return;}
   if(cmd.Index==13){planeSearch="";choiceFold=false;return;}
   panelTab=6;deckPage=(int)cmd.X;sceneScroll=new Vector2(0,cmd.Y);
   choiceFold=false;loadoutFold=cueFold=filesFold=cmd.Z==1;
  }
  void ReviewDeck(Command cmd){
   if(cmd.Index>=60){ExtendedReview(cmd);return;}
   if(cmd.Index==50){reportTab=(int)cmd.X;findings=true;findingsScroll=Vector2.zero;}
   if(cmd.Index==51){lensMode=(int)cmd.X;showLinks=true;RefreshLens();}
   if(cmd.Index==52){
    WorldSeek(.1f);EditPath(false);WorldSeek(timestamps.Last());camera.transform.position+=Vector3.right*20;EditPath(false);
    rail=true;WorldSeek(timestamps.Last()/2);AnimateDirector();
    var eye=camera.transform.position;
    var n=run.Audit.Nodes.FirstOrDefault(x=>x.Detach>=0&&x.Plane==0&&ghostIds.ContainsKey(x.Id));
    if(n!=null){InspectAt(n,n.Detach+.05f);LockPiece();WorldSeek(n.Detach+.1f);AnimateDirector();}
    ramp=backwards=true;
    Atomic(Path.Combine(root,"director-test.json"),new{followPiece,keys=pathKeys.Count,animated=animate.Count,rate=DirectorRate(),eye=XYZ(eye),track=CurrentGhost()?.PartId,colors=tints.Select(t=>t.Last).Distinct().ToArray()});
    followPiece=rail=ramp=backwards=false;
   }
   if(cmd.Index==53){exportChart=true;ExportFilm();exportChart=false;}
   if(cmd.Index==54){
    var a=new Scenario{VehicleKey="SmallFighter1",PhysicsPreference=cmd.Y>0?"New":"Base"};
    ApplyTemplate(a,templates[(int)cmd.X]);SetProfile(a,profiles[(int)cmd.Y]);a.Duration=cmd.Z;
    Atomic(Path.Combine(root,"template.json"),a);
   }
   if(cmd.Index==55){
    runs=cmd.X==25?25:cmd.X==10?10:5;varySpeed=2;varyHeight=1;varyAngle=1;
    var trials=Series(draft.Copy());Handle(new Command{Action="batch",Trials=trials});
   }
   if(cmd.Index==56)BeginBenchmark(draft);
   if(cmd.Index==57)Atomic(Path.Combine(root,"bench.json"),new{benchKey,status=benchmark?.IsCompleted==true?benchmark.Result:"testing"});
   if(cmd.Index==58)Atomic(Path.Combine(root,"listening.json"),new{listen,reading=monitorSource&&monitorSource.isPlaying,offset=monitorSource?monitorSource.time:0,seconds=monitorClip?monitorClip.length:0});
   if(cmd.Index==59){
    runs=(int)cmd.X;var plans=Series(draft);Atomic(Path.Combine(root,"plan-"+runs+".json"),plans);
   }
   if(cmd.Index==46)StartPair((int)cmd.X);
   if(cmd.Index==47)pairPlaying=true;
   if(cmd.Index==48)EndPair();
   if(cmd.Index==42){SwitchEdit(cmd.X>0);ReportStudio();}
   if(cmd.Index==43){findings=cmd.X>0;playing=false;ReportStudio();}
   if(cmd.Index==44){
    showLinks=visualFX=cmd.X>0;
    if(cmd.Y>0)WorldSeek(cmd.Y);RefreshLens();
    Atomic(Path.Combine(root,"lens.json"),new{worldTime,showLinks,visualFX,renderedFx,vertices=fxMesh?fxMesh.vertexCount:0,colors=lensCounts,
      meshes=tints.Count,tinted=tints.Count(t=>t.Last>=0),bodies=ghostRoot.GetComponentsInChildren<Rigidbody>(true).Length,
      colliders=ghostRoot.GetComponentsInChildren<Collider>(true).Length,shader=colors3d[0]?colors3d[0].shader.name:""});
   }
   if(cmd.Index==45){compare=true;findings=false;SetAlignment((int)cmd.X);ReportStudio();}
   if(cmd.Index==31){JumpView(false);AimPlane(1);AddPlaced();}
   if(cmd.Index==32){SelectLive((int)cmd.X,(int)cmd.Y,"Cockpit");LiveRate(cmd.Z);}
   if(cmd.Index==33)EnterWorld();
   if(cmd.Index==34){WorldSeek(cmd.X);FocusWorld();freeGlobal+=new Vector3(cmd.Y,0,cmd.Z);}
   if(cmd.Index==35)ExitWorld();
   if(cmd.Index==36)Atomic(Path.Combine(root,"director.json"),new{worldActive,worldTime,worldIndex,worldMeshes,extraSurfaces,unmatched,
    ghosts=ghosts.Count,loose=ghosts.Count(g=>g.Detached),hidden=hiddenInReplay.Count,playing=worldPlaying,
    first=ghosts.FirstOrDefault()?.Root.position.ToString(),eye=camera.transform.GlobalPosition().AsVector3().ToString(),
    livePlane,liveSeat,mode=scenario.CameraMode,rate=scenario.TimeScale,seat=cockpitAircraft?cockpitAircraft.name:""});
   if(cmd.Index==37){selectedPlane=(int)cmd.X;Current.TargetPlane=(int)cmd.Y;meetSeconds=cmd.Z;Current.LeadP1=true;Intercept();deckPage=1;
    Atomic(Path.Combine(root,"intercept.json"),draft);}
   if(cmd.Index==38){worldPlaying=!worldPlaying;}
   if(cmd.Index==39){deckPage=(int)cmd.X;mapOpen=cmd.Y==0;choiceFold=false;}
   if(cmd.Index==40){JumpView(false);AddPlaced();Atomic(Path.Combine(root,"placed.json"),draft);}
   if(cmd.Index==41){JumpView(false);AimPlane(1);Atomic(Path.Combine(root,"from-view.json"),draft);}
  }
 }
}
