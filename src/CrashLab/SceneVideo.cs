using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  sealed class ShotWriter {
   public SceneShot Shot;
   public string File;
   public int SeatFrames; public string Eye;
   public VideoEncoder Stream;
  }
  readonly List<ShotWriter> writers=new List<ShotWriter>();
  void StartShots(string ffmpeg,string main){
   if(scenario.Scene==null)return;
   foreach(var shot in scenario.Scene.Cameras){
    string file=Path.ChangeExtension(main,null)+"-cam"+(writers.Count+2)+"-P"+(shot.Plane+1)+"-"+shot.View+(shot.View=="Crew"?(shot.Seat+1).ToString():"")+".mp4";
    writers.Add(new ShotWriter{Shot=shot,File=file,Stream=new VideoEncoder(ffmpeg,file,scenario.RecordWidth,scenario.RecordHeight,scenario.RecordFps)});
   }
  }
  void CaptureShots(){
   if(writers.Count==0)return;
   var pos=camera.transform.position;var rotation=camera.transform.rotation;var previous=cockpitAircraft;
   try{
    if(previous)LeaveCockpit();
    foreach(var writer in writers){
     var shot=writer.Shot;var f=flights[shot.Plane];var jet=f.Jet;
     var focus=jet?jet.transform.position:World(Along(f.Plan,Time.time-began));
     Quaternion basis=jet?jet.transform.rotation:f.Rotation;
     if(shot.View=="Interior"&&jet&&SeatPose(jet,0,out var interiorEye,out var interiorFacing)){
      EnterCockpit(jet);camera.transform.SetPositionAndRotation(interiorEye+interiorFacing*new Vector3(shot.OffsetX,shot.OffsetY,shot.OffsetZ),interiorFacing*Quaternion.Euler(shot.Pitch,shot.Yaw,0));
      writer.SeatFrames++;
     }else if(shot.View=="Placed"||shot.View=="Security"){
      camera.transform.position=World(new Vector3(shot.East,shot.ASL,shot.North));
      if(shot.Track)camera.transform.LookAt(focus);
      else camera.transform.rotation=Quaternion.Euler(shot.Pitch,shot.Yaw,0);
     }else if((shot.View=="Pilot"||shot.View=="Crew")&&SeatPose(jet,shot.View=="Pilot"?0:shot.Seat,out var point,out var facing)){
      EnterCockpit(jet);
      if(writer.SeatFrames++==0)writer.Eye=jet.transform.InverseTransformPoint(point).ToString("F3");
      camera.transform.SetPositionAndRotation(point,facing);
     }else{
      Vector3 position=focus+basis*new Vector3(8,16,-68);
      if(shot.View=="Orbit")position=focus+Quaternion.Euler(0,(Time.time-began)*15,0)*new Vector3(65,24,0);
      if(shot.View=="Wing")position=focus+basis*new Vector3(42,5,12);
      if(shot.View=="Overhead")position=focus+new Vector3(0,105,-1);
      if(shot.View=="Far")position=focus+basis*new Vector3(175,56,-120);
      if(shot.View=="Ground"){
       var anchor=prediction.A>=0?prediction.Position:f.Start;
       anchor.x+=100;anchor.y=GroundAt(anchor)+3;position=World(anchor);
      }
      if(shot.View=="Impact"){
       var hit=prediction.A>=0?prediction.Position:Pos(f.Plan.Path[f.Plan.Path.Count-1]);
       position=World(hit)+new Vector3(55,32,45);
      }
      camera.transform.position=position;camera.transform.LookAt(focus);
     }
     var image=captureSession.Readback(captureTarget);
     var buffer=writer.Stream.Rent();image.GetRawTextureData<byte>().CopyTo(buffer);writer.Stream.Enqueue(buffer);
     if(cockpitAircraft)LeaveCockpit();
    }
   }finally{
    if(cockpitAircraft)LeaveCockpit();
    if(previous)EnterCockpit(previous);
    camera.transform.SetPositionAndRotation(pos,rotation);
   }
  }
  void StopShots(){
   foreach(var writer in writers){
    try{
     writer.Stream.Complete();
     if(writer.Stream.Error!=null)state.LastError=writer.Stream.Error;
     Atomic(writer.File+".capture.json",new{writer.Shot,writer.SeatFrames,writer.Eye,writer.Stream.WrittenFrames,writer.Stream.Error,scenario.RecordFps,
       format=captureTarget.format.ToString(),synchronizedWith=Path.GetFileName(state.RecordingFile)});
    }catch(Exception e){state.LastError=e.Message;}
    finally{writer.Stream.Dispose();}
   }
   writers.Clear();
  }

  // Optional KRM bridge. Never stop a recording started elsewhere or force playback.
  object replayManager,replayRecorder;
  Task replayTask;
  bool replayStopping;
  static Type KellyType(){
   if(!BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.chiester3105.replayMod"))return null;
   foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()){
    var t=assembly.GetType("ReplayMod.Core.ReplayManager",false);if(t!=null){
     var manager=t.GetProperty("i",All)?.GetValue(null) as UnityEngine.Object;
     return manager?t:null;
    }
   }
   return null;
  }
  string ReplayMode()=>replayManager.GetType().GetMethod("GetState",All).Invoke(replayManager,null).ToString();
  Task ReplaySwitch(string mode){
   var m=replayManager.GetType().GetMethod("SwitchState",All);
   if(m==null||!typeof(Task).IsAssignableFrom(m.ReturnType))throw new InvalidOperationException("Unsupported KRM version");
   return (Task)m.Invoke(replayManager,new[]{Enum.Parse(m.GetParameters()[0].ParameterType,mode)});
  }
  void StartKelly(){
   if(scenario.Scene?.Kelly!=true)return;
   if(replayManager!=null){state.ReplayStatus="KRM is still finalizing the previous scene.";return;}
   try{
    var type=KellyType();
    replayManager=type?.GetProperty("i",All)?.GetValue(null);
    if(replayManager==null)throw new InvalidOperationException("KRM unavailable in this profile.");
    if(ReplayMode()!="Idle"||(bool)type.GetProperty("IsTransitioning",All).GetValue(replayManager))
     throw new InvalidOperationException("KRM is busy. Existing session left alone.");
    replayStopping=false;replayTask=ReplaySwitch("Record");state.ReplayStatus="Starting KRM";
   }catch(Exception e){ClearReplay(e.Message);}
  }
  void ClearReplay(string status){replayTask=null;replayManager=replayRecorder=null;state.ReplayStatus=status;replayStopping=false;}
  float nextReplayCheck;
  void PollReplay(){
   if(replayManager==null||replayTask!=null&&!replayTask.IsCompleted)return;
   if(replayTask==null&&Time.unscaledTime<nextReplayCheck)return;
   nextReplayCheck=Time.unscaledTime+.5f;
   try{
    if(replayTask!=null){
     replayTask.GetAwaiter().GetResult();replayTask=null;
     if(replayStopping){ClearReplay("KRM stopped. Check the replay studio.");return;}
     if(ReplayMode()!="Record"){ClearReplay("KRM did not start.");return;}
     replayRecorder=Get(replayManager,"_recorder");state.ReplayStatus="KRM recording";
    }
    if(ReplayMode()!="Record"||!ReferenceEquals(Get(replayManager,"_recorder"),replayRecorder)){ClearReplay("KRM session changed.");return;}
    if(state.Phase!="Running"||closing)StopKelly();
   }catch(Exception e){ClearReplay(e.Message);}
  }
  void StopKelly(){
   if(replayManager==null||replayStopping)return;
   if(replayTask!=null&&!replayTask.IsCompleted)return;
   try{
    if(replayTask!=null){replayTask.GetAwaiter().GetResult();replayRecorder=Get(replayManager,"_recorder");}
    if(replayRecorder==null||ReplayMode()!="Record"||!ReferenceEquals(Get(replayManager,"_recorder"),replayRecorder)){ClearReplay("KRM session changed.");return;}
    replayStopping=true;replayTask=ReplaySwitch("Idle");state.ReplayStatus="Saving KRM replay";
   }catch(Exception e){ClearReplay(e.Message);}
  }
 }
}
