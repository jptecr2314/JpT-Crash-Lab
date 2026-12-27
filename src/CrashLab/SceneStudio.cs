using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  int videoImpact=-1;
  Vector2 galleryScroll;
  static Vector3 Offset(ScenePlane p)=>new Vector3(p.Right,p.Up,p.Ahead);
  static Vector3 TargetOffset(ScenePlane p,Vector3 tangent,float bank)=>
   p.LeadP1?Quaternion.LookRotation(tangent)*Quaternion.Euler(0,0,bank)*Offset(p):Vector3.zero;

  // Smallest positive solution of |delta + velocity*t| = speed*t.
  static bool TryLead(Vector3 delta,Vector3 velocity,float speed,out float eta){
   eta=0;
   double a=velocity.sqrMagnitude-speed*speed,b=2*Vector3.Dot(delta,velocity),c=delta.sqrMagnitude;
   double discriminant=b*b-4*a*c;
   if(discriminant<0||speed<1)return false;
   double q=-.5*(b+(b<0?-1:1)*Math.Sqrt(discriminant));
   double t1=a==0?-1:q/a,t2=q==0?-1:c/q;
   eta=(float)(t1>0&&t2>0?Math.Min(t1,t2):Math.Max(t1,t2));
   return eta>0&&eta<600;
  }
  static int Seats(string key){
   var def=LookupUnit(key);
   return def&&def.unitPrefab?def.unitPrefab.GetComponent<Aircraft>()?.pilots?.Length??0:0;
  }
  void DrawLead(ScenePlane p){
   var options=Enumerable.Range(0,draft.Scene.Planes.Count).Where(i=>i!=selectedPlane).ToArray();
   var current=Array.IndexOf(options,p.TargetPlane);
   int chosen=CycleItem("Intercept target",current,options.Select(i=>PlaneName(i,draft.Scene.Planes[i].Key)).ToArray());
   p.TargetPlane=options[chosen];
   p.LeadP1=ToggleRow(p.LeadP1,"Lead moving target during flight");
   if(p.LeadP1){
    var def=LookupUnit(draft.Scene.Planes[p.TargetPlane].Key);
    float side=def&&def.width>1?Mathf.Round(def.width*.32f):5;
    GUILayout.BeginHorizontal();
    if(SceneButton("Left wing",p.Right<0)){p.Right=-side;p.Ahead=p.Up=0;}
    if(SceneButton("Middle",p.Right==0)){p.Right=p.Up=p.Ahead=0;}
    if(SceneButton("Right wing",p.Right>0)){p.Right=side;p.Ahead=p.Up=0;}
    GUILayout.EndHorizontal();
    p.Right=Slide("Right",p.Right,-150,150," m",.5f);
    p.Up=Slide("Above",p.Up,-100,100," m",.5f);
    p.Ahead=Slide("Forward",p.Ahead,-150,150," m",.5f);
    GUILayout.Label("Offsets follow the target. Rebuild after changes. Turns and damage can cause a miss.");
   }
   meetSeconds=Slide("Arrival",meetSeconds,1,60," s",.1f);
   if(SceneButton("Rebuild approach to P"+(p.TargetPlane+1),true)){Remember();Intercept();}
  }

  static Sprite PlaneIcon(UnitDefinition d)=>!d?null:d.mapIcon?d.mapIcon:d.friendlyIcon;
  void DrawGallery(Rect r){
   Fill(r,Depth);
   GUILayout.BeginArea(new Rect(r.x+14,r.y+12,r.width-28,r.height-24));
   GUILayout.BeginHorizontal();
   Caption(GUILayoutUtility.GetRect(226,37,GUILayout.Width(226)),"Choose aircraft   /   P"+(selectedPlane+1),Ink,18,true);
   var field=GUILayoutUtility.GetRect(1,36,GUILayout.ExpandWidth(true));field.xMax-=9;
   var search=EditField(field,"planeSearch",planeSearch,"Search by name or code");
   if(search!=planeSearch){planeSearch=search;galleryScroll=Vector2.zero;}
   if(SceneButton("Close",false,GUILayout.Width(62)))choiceFold=false;
   GUILayout.EndHorizontal();
   var list=panelCatalog.Where(e=>e.Kind=="Aircraft"&&(DisplayName(e.Key)+" "+e.Code+" "+e.Key).IndexOf(planeSearch,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
   GUILayout.Label(list.Length==0?"No matches. Try another name or code.":list.Length+" aircraft available");GUILayout.Space(8);
   galleryScroll=GUILayout.BeginScrollView(galleryScroll);
   int columns=Mathf.Clamp((int)((r.width-35)/258),2,4);
   for(int i=0;i<list.Length;i+=columns){
    GUILayout.BeginHorizontal();
    for(int k=i;k<i+columns;k++){
     var rect=GUILayoutUtility.GetRect(10,98,GUILayout.ExpandWidth(true));
     rect=new Rect(rect.x+3,rect.y+3,rect.width-8,90);
     if(k>=list.Length)continue;
     var item=list[k];var icon=PlaneIcon(LookupUnit(item.Key));
     bool active=item.Key==Current.Key;
     var accent=routeColors[selectedPlane];
     Round(rect,active?Color.Lerp(Paper,accent,.13f):Hot(rect)?Slate:Surface,8);
     Round(rect,active?accent:Divider,8,1);
     Blueprint(new Rect(rect.x+9,rect.y+12,66,66),icon,active?accent:Ink);
     FitText(new Rect(rect.x+88,rect.y+16,rect.width-95,30),DisplayName(item.Key),active?accent:Ink,item.Name.Length>18?13:15,true);
     int seats=Seats(item.Key);
     FitText(new Rect(rect.x+88,rect.y+45,rect.width-95,22),(item.Code=="???"?"":item.Code+"   /   ")+seats+(seats==1?" seat":" seats"),Muted,12);
     if(GUI.Button(rect,GUIContent.none,GUIStyle.none)){
      if(!active){
       Remember();Current.Key=item.Key;Current.Paint=-1;Current.Loadout=null;
       foreach(var shot in draft.Scene.Cameras.Where(c=>c.Plane==selectedPlane))shot.Seat=0;
      }
      choiceFold=false;GUI.FocusControl(null);
     }
    }
    GUILayout.EndHorizontal();
   }
   GUILayout.EndScrollView();GUILayout.EndArea();
  }
  void ReviewStudio(Command cmd){
   if(cmd.Index>=31)ReviewDeck(cmd);
   if(cmd.Index==10){
    choiceFold=true;
    Atomic(Path.Combine(root,"gallery.json"),panelCatalog.Where(c=>c.Kind=="Aircraft").Select(c=>new{c.Key,icon=PlaneIcon(LookupUnit(c.Key))?.name,seats=Seats(c.Key),width=LookupUnit(c.Key).width}));
   }
   if(cmd.Index==11){
    choiceFold=false;selectedPlane=1;Current.LeadP1=true;Current.Right=cmd.Y;meetSeconds=cmd.Z;Intercept();
   }
   if(cmd.Index==20)OpenStudio();
   if(cmd.Index==21)SetCut((int)cmd.X,(int)cmd.Y,(int)cmd.Z);
   if(cmd.Index==22){grid=true;Seek((int)cmd.X);}
   if(cmd.Index==23)ExportFilm();
   if(cmd.Index==24)CloseStudio();
   if(cmd.Index==25){grid=false;playing=true;}
   if(cmd.Index==26)ReportStudio();
   if(cmd.Index==29){LoadRun((int)cmd.X);}
   if(cmd.Index==30){grid=true;Seek(impactMarkFrame);}
   if(cmd.Index==28){compare=true;playing=false;}
   if(cmd.Index==27){grid=false;Seek((int)cmd.X);}
  }
 }
}
