using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  Scenario draft;Rect panelRect=new Rect(16,56,438,650);Vector2 panelScroll;int panelTab;
  CatalogEntry[] panelCatalog=new CatalogEntry[0];EquipmentOption[] panelMissiles=new EquipmentOption[0];VehicleOptions[] panelEquipment=new VehicleOptions[0];
  readonly Dictionary<string,string> numberText=new Dictionary<string,string>();readonly HashSet<string> invalidNumbers=new HashSet<string>();
  string vehicleFilter="",uiMessage="";
  static readonly string[] surfaceOptions={"Flat","Wall","Ramp","Obstacles","NativeRunway","NativeTerrain","NativeWater"};
  static readonly string[] cameraOptions={"Auto","Follow","Fixed","Orbit","Free","Cockpit","Missile"};
  static readonly string[] diagnosticsOptions={"None","Health","Colliders","Joints","Systems"};
  bool textEntryFocused,clearTextFocusRequested;
  bool PointerOverPanel(){var p=LabMouse!=null?LabMouse.position.ReadValue():new Vector2(Input.mousePosition.x,Input.mousePosition.y);return panelVisible&&OverDeck(new Vector2(p.x,Screen.height-p.y)/UiScale);}
  string TextEntry(string name,string value,string hint=""){
   var r=GUILayoutUtility.GetRect(1,39,GUILayout.ExpandWidth(true));
   return EditField(new Rect(r.x,r.y+2,r.width,34),name,value,hint);
  }
  void RefreshPanelCatalog(){
   panelCatalog=JsonConvert.DeserializeObject<CatalogEntry[]>(File.ReadAllText(Path.Combine(root,"catalog.json")));
   panelMissiles=JsonConvert.DeserializeObject<EquipmentOption[]>(File.ReadAllText(Path.Combine(root,"missiles.json")));
   panelEquipment=JsonConvert.DeserializeObject<VehicleOptions[]>(File.ReadAllText(Path.Combine(root,"equipment.json")));
   if(!panelCatalog.Any(e=>e.Key==draft.VehicleKey))draft.VehicleKey=panelCatalog.First().Key;
   if(!panelMissiles.Any(e=>e.Key==draft.MissileKey))draft.MissileKey=panelMissiles.FirstOrDefault(e=>e.Key=="AAM2")?.Key??panelMissiles.FirstOrDefault()?.Key??"";
  }
  void UIAction(Action action){try{action();uiMessage="";}catch(Exception e){uiMessage=e.Message;}}
  void SubmitUI(string action){UIAction(()=>{bool usesDraft=action=="prepare"||action=="run"||action=="camera";if(usesDraft&&invalidNumbers.Count>0)throw new Exception("Check the highlighted numbers and try again");Handle(new Command{Id=Guid.NewGuid().ToString(),Action=action,Scenario=usesDraft?draft.Copy():null});});}
  void FloatInput(string field,string label){
   var info=typeof(Scenario).GetField(field);if(!numberText.TryGetValue(field,out var text))numberText[field]=text=((float)info.GetValue(draft)).ToString("G6",CultureInfo.InvariantCulture);
   string edited=NumberRow(field,label,text);
   if(edited!=text){numberText[field]=edited;if(float.TryParse(edited,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)&&!float.IsNaN(value)&&!float.IsInfinity(value)){info.SetValue(draft,value);invalidNumbers.Remove(field);}else invalidNumbers.Add(field);}
  }
  void IntInput(string field,string label){var info=typeof(Scenario).GetField(field);if(!numberText.TryGetValue(field,out var text))numberText[field]=text=((int)info.GetValue(draft)).ToString();string edited=NumberRow(field,label,text);if(edited!=text){numberText[field]=edited;if(int.TryParse(edited,out var value)){info.SetValue(draft,value);invalidNumbers.Remove(field);}else invalidNumbers.Add(field);}}
  string Cycle(string caption,string current,string[] options){
   if(options.Length==0)return current;
   return options[CycleItem(caption,Array.IndexOf(options,current),options)];
  }
  int CycleItem(string caption,int current,string[] names){
   var r=GUILayoutUtility.GetRect(1,58,GUILayout.ExpandWidth(true));
   var top=new Rect(r.x+3,r.y,r.width-60,23);
   FitText(top,caption,Soft,12);
   if(names.Length==0){Caption(new Rect(r.x+4,r.y+24,r.width-8,27),"No options",Muted);return 0;}
   current=Mathf.Clamp(current,0,names.Length-1);
   bool enabled=GUI.enabled;
   GUI.enabled=enabled&&names.Length>1;
   if(names.Length>1){
    Caption(new Rect(r.xMax-62,r.y,59,23),(current+1)+" / "+names.Length,Muted,11,false,Right);
    if(KeyButton(new Rect(r.x,r.y+23,32,30),"","left"))current=(current+names.Length-1)%names.Length;
    if(KeyButton(new Rect(r.xMax-32,r.y+23,32,30),"","right"))current=(current+1)%names.Length;
   }
   GUI.enabled=enabled;
   float inset=names.Length>1?36:0;
   var cell=new Rect(r.x+inset,r.y+23,r.width-inset*2,30);
   Round(cell,Surface,5);
   FitText(new Rect(cell.x+5,cell.y,cell.width-10,cell.height),names[current],Ink,13,false,Middle);
   return current;
  }
  void DrawInGamePanel(){
   if(GameManager.gameState==GameState.Multiplayer||labMenuOpen)return;
   if(labActive&&ready&&!studioOpen&&!Editing&&scenario.CameraMode=="Free")GUI.Label(new Rect((panelVisible?UiW:Screen.width)*.5f-5,(panelVisible?UiH:Screen.height)*.5f-10,20,20),"+");
   if(labActive&&!panelVisible&&GUI.Button(new Rect(16,18,210,32),"Show Crash Lab controls"))panelVisible=true;
   if(!panelVisible)return;
   if(!labActive){DrawWelcome();return;}
   if(studioOpen){DrawStudio();return;}
   if(sandboxOpen&&ready){DrawSandbox();return;}
   if(Editing){
    if(state.Phase=="Running"&&flights.Count>0&&!liveExpanded)DrawLive();else DrawEditor();
    return;
   }
   panelRect.width=Mathf.Min(454,UiW-32);panelRect.height=Mathf.Min(800,UiH-32);panelRect.x=Mathf.Clamp(panelRect.x,16,UiW-panelRect.width-16);panelRect.y=Mathf.Clamp(panelRect.y,16,UiH-panelRect.height-16);
   panelRect=GUI.Window(284030,panelRect,DrawPanelWindow,GUIContent.none);
  }
  void PanelError(string text){
   var r=GUILayoutUtility.GetRect(1,31,GUILayout.ExpandWidth(true));
   Round(r,new Color32(55,32,35,255));
   FitText(new Rect(r.x+8,r.y,r.width-16,r.height),text,Coral,12);
  }
  void DrawPanelWindow(int id){
   if(clearTextFocusRequested){GUI.FocusControl(null);GUIUtility.keyboardControl=0;clearTextFocusRequested=false;textEntryFocused=false;}
   Round(new Rect(0,0,panelRect.width,panelRect.height),Divider,7,1);
   Wordmark(12,25);
   var status=state.Phase.ToUpperInvariant();
   var tone=state.Paused?Mint:state.Recording?Coral:Good;
   var badge=new Rect(panelRect.width-127,11,111,27);
   Round(badge,Surface,6);Dot(new Vector2(badge.x+12,badge.center.y),3.5f,tone);
   FitText(new Rect(badge.x+15,badge.y,badge.width-19,27),status,Soft,11,true,Middle);
   Fill(new Rect(12,49,panelRect.width-24,1),Divider);
   GUILayout.Space(8);
   if(!ready){Hint(state.Message);if(SceneButton("Close laboratory"))UIAction(CloseIntegratedLab);}
   else{
    if(panelCatalog.Length==0)UIAction(RefreshPanelCatalog);
    var sceneRow=GUILayoutUtility.GetRect(1,39,GUILayout.ExpandWidth(true));
    var go=sceneRow;
    if(draft.Scene!=null)go.width-=143;
    if(KeyButton(go,draft.Scene==null?"Open scene editor":"Back to scene editor","map",true))UIAction(OpenEditor);
    if(draft.Scene!=null&&KeyButton(new Rect(sceneRow.xMax-137,sceneRow.y,137,39),"Single vehicle")){draft.Scene=null;draft.Study="Standard";panelTab=0;mapOpen=false;undo=null;}
    if(panelTab==6)return;
    var tools=GUILayoutUtility.GetRect(1,34,GUILayout.ExpandWidth(true));
    GUI.enabled=!busy&&!batchActive&&state.Phase!="Running";
    if(KeyButton(new Rect(tools.x,tools.y,tools.width*.48f,32),"Sandbox","cube"))UIAction(EnterSandbox);
    GUI.enabled=true;
    AgentToggle(new Rect(tools.x+tools.width*.48f+5,tools.y,tools.width*.52f-5,32));
    string[] tabs={"Setup","Missile","Loadout","Camera","Files","Timeline"};
    var row=GUILayoutUtility.GetRect(1,42,GUILayout.ExpandWidth(true));
    float width=row.width/tabs.Length;
    Fill(new Rect(row.x,row.yMax-1,row.width,1),Divider);
    for(int i=0;i<tabs.Length;i++)
     if(Underline(new Rect(row.x+i*width,row.y,width,42),tabs[i],panelTab==i)){panelTab=i;panelScroll=Vector2.zero;}
    GUILayout.Space(7);
    panelScroll=GUILayout.BeginScrollView(panelScroll,GUILayout.ExpandHeight(true));
    if(draft.Scene!=null&&(panelTab==0||panelTab==2)){
     GUILayout.Label("Edit planes, routes and loadouts in Scene editor. Missiles and diagnostics use the selected pilot or P1.");
    }else if(panelTab==0){
     DrawPhysicsSettings();DrawFailures();
     Section("AIRCRAFT AND VEHICLES");vehicleFilter=TextEntry("vehicleFilter",vehicleFilter,"Find by name or vehicle code");
     var visible=panelCatalog.Where(e=>string.IsNullOrWhiteSpace(vehicleFilter)||(e.Name+" "+e.Key+" "+e.Code).IndexOf(vehicleFilter,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
     if(visible.Length>0){int previous=Array.FindIndex(visible,e=>e.Key==draft.VehicleKey);int selected=CycleItem("Vehicle",previous,visible.Select(e=>DisplayName(e.Key)).ToArray());if(previous!=selected||previous<0){draft.VehicleKey=visible[selected].Key;draft.Weapons=null;draft.LiveryIndex=-1;}}
     else Hint("No matches. Clear the search to see all vehicles.",true);
     draft.Environment=Cycle("Impact surface",draft.Environment,surfaceOptions);
     Section("STARTING POSITION AND SPEED");
     FloatInput("Altitude","Height above surface (m)");FloatInput("SpeedKmh","Initial speed (km/h)");FloatInput("Pitch","Nose pitch (+ down, degrees)");FloatInput("Descent","Velocity descent angle (degrees)");FloatInput("Yaw","Heading (degrees)");FloatInput("Roll","Roll (degrees)");FloatInput("X","Lateral offset X (m)");FloatInput("Z","Forward offset Z (m)");
     Section("TRIAL SETTINGS");draft.ManualFinish=ToggleRow(draft.ManualFinish,"Free run · finish manually");
     if(draft.ManualFinish)invalidNumbers.Remove("Duration");
     else FloatInput("Duration","Trial duration (s)");
     FloatInput("Fuel","Fuel fraction (0 to 1)");FloatInput("Throttle","Throttle (0 to 1)");FloatInput("TimeScale","Simulation time scale");
     draft.GearDown=ToggleRow(draft.GearDown,"Landing gear down");draft.EngineOn=ToggleRow(draft.EngineOn,"Engines on");draft.AutoSlow=ToggleRow(draft.AutoSlow,"Automatic impact slow motion");
     DrawWaypointMap();
    }else if(panelTab==1){
     Section("LAUNCH SETTINGS");draft.MissileEnabled=ToggleRow(draft.MissileEnabled,"Enable native missile trial");draft.MissileAutomatic=ToggleRow(draft.MissileAutomatic,"Launch the first missile automatically after delay");
     draft.MissileFromGround=ToggleRow(draft.MissileFromGround,"Ground launch at set bearing and distance");
     if(panelMissiles.Length>0){int selected=CycleItem("Missile",Array.FindIndex(panelMissiles,e=>e.Key==draft.MissileKey),panelMissiles.Select(e=>e.Name).ToArray());draft.MissileKey=panelMissiles[selected].Key;}
     FloatInput("MissileDelay","Launch delay (s)");FloatInput("MissileDistance","Launch distance (m)");FloatInput("MissileBearing","Bearing from initial heading (degrees)");FloatInput("MissileElevation","Elevation (degrees)");FloatInput("MissileSpeedKmh","Initial missile speed (km/h)");draft.MissilePrelaunchCue=ToggleRow(draft.MissilePrelaunchCue,"One-time native target designation");
     Hint("Uses the native seeker, fuze and damage. Platform sensors are not simulated.");
     GUI.enabled=CanLaunchMissile&&scenario.MissileEnabled;if(SceneButton("Fire missile now"))SubmitUI("fire-missile");GUI.enabled=true;
     GUI.enabled=state.Phase=="Running"&&trialMissile;if(SceneButton("Retire active missile"))SubmitUI("retire-missile");GUI.enabled=true;
     GUILayout.Label("Launch setup applies on prepare. Fire again when the previous missile is gone, or retire it after a miss.");
    }else if(panelTab==2){
     Section("PAINT AND STATIONS");var equipment=panelEquipment.FirstOrDefault(e=>e.Key==draft.VehicleKey);
     if(equipment==null)GUILayout.Label("No aircraft loadout controls for this vehicle.");
     else{
      int paint=CycleItem("Livery",Array.FindIndex(equipment.Liveries,e=>e.Key==draft.LiveryIndex.ToString()),equipment.Liveries.Select(e=>e.Name).ToArray());draft.LiveryIndex=int.Parse(equipment.Liveries[paint].Key);
      if(draft.Weapons==null||draft.Weapons.Length!=equipment.Stations.Length)draft.Weapons=equipment.Stations.Select(s=>s.Options.First().Key).ToArray();
      for(int i=0;i<equipment.Stations.Length;i++){var station=equipment.Stations[i];int selected=CycleItem(station.Name,Array.FindIndex(station.Options,e=>e.Key==draft.Weapons[i]),station.Options.Select(e=>e.Name).ToArray());draft.Weapons[i]=station.Options[selected].Key;}
     }Hint("Loadout and paint changes apply to the next vehicle you prepare.");
    }else if(panelTab==3){
     Section("VIEW AND OVERLAYS");draft.CameraMode=Cycle("Camera",draft.CameraMode,cameraOptions);draft.DiagnosticMode=Cycle("Overlay",draft.DiagnosticMode,diagnosticsOptions);
     FloatInput("CameraX","Camera offset X (m)");FloatInput("CameraY","Camera offset Y (m)");FloatInput("CameraZ","Camera offset Z (m)");draft.ShowPrediction=ToggleRow(draft.ShowPrediction,"Show approximate ballistic prediction");
     if(SceneButton("Apply camera / overlay"))SubmitUI("camera");
     Section("CAMERA CONTROLS");FloatInput("CameraSpeed","Manual camera speed (m/s)");FloatInput("CameraSensitivity","Mouse sensitivity (degrees/pixel)");
     scenario.CameraSpeed=Mathf.Clamp(draft.CameraSpeed,1,1000);scenario.CameraSensitivity=Mathf.Clamp(draft.CameraSensitivity,.001f,2);
     GUILayout.Label("Free view: WASD / QE moves, Shift boosts, hold RMB to look. "+cockpitKey.Value+" toggles cockpit/free view.");
     GUILayout.Label(manualFollowOrbit.Value?"Follow / Orbit manual controls ON: WASD / QE, Shift, RMB orbit, wheel zoom. New trials restore the preset.":"Follow / Orbit use preset movement. Optional manual controls are available in the Camera config / Configuration Manager.");
     Section("FIRE FROM CAMERA");if(panelMissiles.Length>0){int selected=CycleItem("Camera-fired missile ("+cameraMissileKey.Value+")",Array.FindIndex(panelMissiles,e=>e.Key==draft.MissileKey),panelMissiles.Select(e=>e.Name).ToArray());draft.MissileKey=panelMissiles[selected].Key;}
     GUI.enabled=CanLaunchMissile;if(SceneButton("Launch missile from camera ("+cameraMissileKey.Value+")"))UIAction(()=>FireTrialMissile(true));GUI.enabled=true;
     if(shells.Length>0){int selected=CycleItem("Native ballistic gun / ammunition",Array.FindIndex(shells,e=>e.Key==draft.ShellKey),shells.Select(e=>e.Name).ToArray());draft.ShellKey=shells[selected].Key;}
     GUI.enabled=state.Phase=="Running"&&!state.Paused;if(SceneButton("Fire one native shell ("+cameraShellKey.Value+")"))UIAction(FireCameraShell);GUI.enabled=true;
     Section("CAPTURE");IntInput("RecordWidth","Capture width");IntInput("RecordHeight","Capture height");IntInput("RecordFps","Video frames per second");
     if(SceneButton("Save HDR-to-SDR screenshot"))SubmitUI("screenshot");
     GUI.enabled=state.Phase=="Running"&&!state.Paused&&!state.Recording;if(SceneButton("Start optional video recording"))UIAction(()=>Handle(new Command{Id=Guid.NewGuid().ToString(),Action="record",Scenario=draft.Copy()}));GUI.enabled=true;
     if(state.Recording&&SceneButton("Stop video recording"))SubmitUI("stop-record");
     GUILayout.Label("Camera firing requires a running trial and a position outside the vehicle. One active missile at a time. Cockpit is a seat view; MP4 requires FFmpeg.");
    }else if(panelTab==4){
     DrawExchange();Section("CAPTURE FOLDER");Hint(outputRoot);GUILayout.Label("FFmpeg executable");string value=TextEntry("ffmpeg",encoderSetting.Value,"Path to ffmpeg.exe");if(value!=encoderSetting.Value)encoderSetting.Value=value;
     Section("PRESETS");presetName=TextEntry("presetName",presetName,"Preset name");
     Hint(Path.Combine(outputRoot,"Presets"));
     GUILayout.BeginHorizontal();if(SceneButton("Save preset"))UIAction(()=>{if(invalidNumbers.Count>0)throw new FormatException("Finish entering valid numbers before saving");SavePreset(presetName,draft);});
     if(SceneButton("Load preset"))UIAction(()=>LoadPreset(presetName));GUILayout.EndHorizontal();
     if(!string.IsNullOrEmpty(presetMessage))GUILayout.Label(presetMessage);
     GUI.enabled=!draft.ManualFinish&&!busy&&!batchActive;
     DrawSeries();Section("REPEATABILITY");if(SceneButton("Run preset twice"))UIAction(()=>{if(invalidNumbers.Count>0)throw new FormatException("Finish entering valid numbers before running a batch");Handle(new Command{Id=Guid.NewGuid().ToString(),Action="batch",Trials=new[]{draft.Copy(),draft.Copy()}});});
     GUI.enabled=true;
     if(batchActive&&SceneButton("Cancel batch"))SubmitUI("cancel-batch");
     GUILayout.Label("Each run saves its scenario, native damage timeline, contacts, missile tracking and wall-clock frame times. Repeating conditions does not guarantee identical physics results.");
    }else DrawTrialTimeline();
    GUILayout.Space(8);GUILayout.EndScrollView();
    var line=GUILayoutUtility.GetRect(1,10,GUILayout.ExpandWidth(true));Fill(new Rect(line.x,line.y+2,line.width,1),Divider);
    var action=GUILayoutUtility.GetRect(1,36,GUILayout.ExpandWidth(true));
    var lhs=new Rect(action.x,action.y,action.width/2-3,action.height);
    var rhs=new Rect(action.center.x+3,action.y,lhs.width,action.height);
    bool live=state.Phase=="Running",armed=state.Phase=="Armed";
    if(live){
     if(KeyButton(lhs,state.Paused?"Resume":"Pause",state.Paused?"play":"pause"))SubmitUI(state.Paused?"resume":"pause");
     GUI.enabled=!batchActive;
     if(KeyButton(rhs,"Finish & save",null,true,false,Coral))SubmitUI("finish");
    }else{
     GUI.enabled=!busy&&!batchActive;
     if(KeyButton(lhs,armed?"Prepare again":"Prepare","tools"))SubmitUI("prepare");
     GUI.enabled=armed?!busy:!busy&&!batchActive;
     if(KeyButton(rhs,armed?"Release":"Run trial","play",true))SubmitUI(armed?"release":"run");
    }
    GUI.enabled=true;
    var info=GUILayoutUtility.GetRect(1,32,GUILayout.ExpandWidth(true));
    Caption(info,FormattableString.Invariant($"{state.Elapsed:0.00} s     /     {state.DamagedParts} damaged     /     {state.DetachedParts} detached     /     {state.RealFps:0.0} FPS"),Soft,12,true,Middle);
    if(scenario.WaypointEnabled)GUILayout.Label(FormattableString.Invariant($"Waypoint {(state.WaypointReached?"reached":state.WaypointDistance.ToString("F0")+" m")} | {state.CurrentG:F2} g | peak {state.PeakG:F2} g"));
    if(!string.IsNullOrEmpty(state.Message)){
     var note=GUILayoutUtility.GetRect(1,24,GUILayout.ExpandWidth(true));
     FitText(note,state.Message,Soft,12,false,Middle);
    }
    if(!string.IsNullOrEmpty(state.LastError))PanelError(state.LastError);

   }
   if(!string.IsNullOrEmpty(uiMessage)&&uiMessage!=state.LastError)PanelError(uiMessage);
   var endRow=GUILayoutUtility.GetRect(1,34,GUILayout.ExpandWidth(true));
   if(KeyButton(new Rect(endRow.x,endRow.y,endRow.width-128,34),"Leave lab and return to menu","left",false,true))UIAction(CloseIntegratedLab);
   if(KeyButton(new Rect(endRow.xMax-122,endRow.y,122,34),"Hide panel","minus"))panelVisible=false;
   GUI.DragWindow(new Rect(0,0,panelRect.width,48));
   textEntryFocused=GUI.GetNameOfFocusedControl().StartsWith("CrashLabText:",StringComparison.Ordinal);
  }
 }
}
