using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace NuclearCrashLab
{
 public sealed partial class NativeLab
 {
  sealed class TimelineEntry
  {
   public float Time;
   public string Type,Subject,Source;
  }

  readonly List<TimelineEntry> timeline=new List<TimelineEntry>();
  readonly HashSet<string> milestoneTypes=new HashSet<string>();
  int timelinePage;

  void ResetTimeline()
  {
   timeline.Clear();
   milestoneTypes.Clear();
   timelinePage=0;
   state.FinishReason="";
  }

  [HarmonyPatch(typeof(Aircraft),"SpawnEjectingPilot")]
  class LabEjectionWitness
  {
   static void Postfix(Aircraft __instance,PilotIndex __0){
    var lab=Instance;
    if(!lab||!ReferenceEquals(lab.target,__instance)||lab.state.Phase!="Running")return;
    lab.Observe(()=>lab.AddTimeline("ejection","Seat "+(__0.Index+1),"Native Aircraft.SpawnEjectingPilot completed"));
   }
  }

  void AddTimeline(string type,string subject,string source="")
  {
   if(state.Phase!="Running")return;
   timeline.Add(new TimelineEntry{ Time=Time.time-began, Type=type, Subject=subject, Source=source });
  }

  void AddTimelineOnce(string type,string subject,string source)
  {
   if(milestoneTypes.Add(type))AddTimeline(type,subject,source);
  }

  void SampleObservedParts()
  {
   foreach(var watch in watches){
    if(watch.Gone)continue;
    if(watch.Part){
     if(!watch.Detached&&watch.Part.IsDetached()){
      watch.Detached=true;
      AddTimelineOnce("first-detachment",watch.Name,"Native detached state");
     }
     continue;
    }
    watch.Gone=true;
    Event(watch.Part,"destroyed","Native part object destroyed");
    AddTimeline(watch.Detached?"debris-removed":"part-removed",watch.Name,"Tracked object no longer exists. Removal cause unknown.");
   }
  }

  void WriteTimeline()
  {
   Atomic(Path.Combine(takeDir,"timeline.json"),new{
    timeUnit="simulation seconds",
    finishReason=state.FinishReason,
    entries=timeline,
    scope="Removal means a tracked physical part ceased to exist in the scene. Occlusion, culling and unrelated game debris are outside this record."
   });
  }

  void DrawTrialTimeline(){
   if(timeline.Count==0){
    GUILayout.Space(28);
    var blank=GUILayoutUtility.GetRect(1,148,GUILayout.ExpandWidth(true));
    Round(blank,Surface,8);
    Icon("replay",blank.center.x,blank.y+39,Mint,32);
    Caption(new Rect(blank.x,blank.y+61,blank.width,34),"No events yet",Ink,17,true,Middle);
    Caption(new Rect(blank.x,blank.y+96,blank.width,24),"Run a trial to see damage and contact times.",Soft,13,false,Middle);
    return;
   }
   const int pageSize=24;
   int lastPage=(timeline.Count-1)/pageSize;
   timelinePage=Mathf.Clamp(timelinePage,0,lastPage);
   int currentPage=lastPage-timelinePage;
   int start=currentPage*pageSize;
   var bar=GUILayoutUtility.GetRect(1,44,GUILayout.ExpandWidth(true));
   GUI.enabled=timelinePage<lastPage;
   if(KeyButton(new Rect(bar.x,bar.y+4,84,32),"Older","left"))timelinePage++;
   GUI.enabled=timelinePage>0;
   if(KeyButton(new Rect(bar.xMax-84,bar.y+4,84,32),"Newer","right"))timelinePage--;
   GUI.enabled=true;
   Caption(new Rect(bar.x+85,bar.y,bar.width-170,40),$"{start+1}–{Math.Min(start+pageSize,timeline.Count)} of {timeline.Count}",Ink,13,true,Middle);
   for(int i=start;i<Math.Min(start+pageSize,timeline.Count);i++){
    var entry=timeline[i];
    var r=GUILayoutUtility.GetRect(1,48,GUILayout.ExpandWidth(true));
    if((i&1)==0||Hot(r))Round(r,Surface,4);
    var kind=(entry.Type??"").Replace('-',' ');
    var tone=kind.Contains("detach")||kind.Contains("destroy")?Coral:kind.Contains("contact")?Mint:routeColors[1];
    Caption(new Rect(r.x+4,r.y,68,r.height),entry.Time.ToString("0.00")+" s",Soft,12,true,Right);
    Fill(new Rect(r.x+86,r.y,1,r.height),Divider);
    Dot(new Vector2(r.x+86,r.center.y),4,tone);
    FitText(new Rect(r.x+100,r.y+2,r.width-106,22),kind,tone,13,true);
    FitText(new Rect(r.x+100,r.y+22,r.width-106,23),entry.Subject,Ink,13);
   }
   if(state.Phase=="Complete")Hint("Saved in timeline.json with this trial.");
  }
 }
}
