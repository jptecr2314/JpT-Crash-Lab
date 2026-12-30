using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  int boxDrag=-1,boxComponent;
  readonly List<Rect> boxTags=new List<Rect>();
  readonly Vector2[] boxPoints=new Vector2[20];
  readonly float[] boxHeights=new float[20];
  readonly string[] boxViews={"Follow","Orbit","Free"};
  bool BoxPrepared()=>state.Phase=="Armed"&&scenario.Sandbox!=null&&
    Newtonsoft.Json.JsonConvert.SerializeObject(scenario.Sandbox)==Newtonsoft.Json.JsonConvert.SerializeObject(sandboxDraft);
  bool BoxTag(int index,Rect chart,out Rect tag){
   var pt=boxPoints[index];
   for(int row=0;row<=4;row++){
    float y=pt.y-24+(row%2==1?1:-1)*((row+1)/2)*54;
    for(int side=0;side<=1;side++){
     var r=new Rect(pt.x+(side==0?25:-193),y,168,49);
     if(r.xMin<5||r.xMax>chart.width-5||r.yMin<56||r.yMax>chart.height-28)continue;
     if(boxTags.Any(a=>a.Overlaps(r)))continue;
     bool clear=true;
     for(int k=0;k<sandboxDraft.Objects.Count;k++)if(new Rect(boxPoints[k].x-22,boxPoints[k].y-22,44,44).Overlaps(r)){clear=false;break;}
     if(clear){boxTags.Add(r);tag=r;return true;}
    }
   }
   tag=default;return false;
  }
  string boxFault="Engine failure";
  float boxZoom=1;
  readonly string[] boxFaults={"Engine failure","Wheel failure","Control loss"};
  void BoxEdit(string action,SandboxItem item=null){
   var copy=sandboxDraft.Copy();
   ChangeBox(copy,action,sandboxSelection,item);
   sandboxDraft=copy;
   sandboxSelection=action=="remove"?Math.Max(0,sandboxSelection-1):copy.Objects.Count-1;
  }
  void BoxAdd(string kind){
   var item=kind=="Block"?BlockItem():new SandboxItem();
   if(kind=="Vehicle"){
    item.Key=panelCatalog.First(v=>v.Kind=="Ground vehicle").Key;
    item.Kind=kind;item.Y=2;item.Z=0;item.Speed=item.Pitch=0;
   }
   for(int k=1;k<20;k++){
    item.X=(k%2==1?1:-1)*((k+1)/2)*70;
    if(sandboxDraft.Objects.All(a=>Vector3.Distance(BoxPosition(a),BoxPosition(item))>=15))break;
   }
   BoxEdit("add",item);
  }
  void DrawSandbox(){
   var plan=sandboxDraft;var items=plan.Objects;
   sandboxSelection=Mathf.Clamp(sandboxSelection,0,items.Count-1);
   var o=items[sandboxSelection];
   bool live=state.Phase=="Running",locked=live||busy||batchActive;
   var w=SideWidth;HeaderBase();
   if(Underline(new Rect(251,0,128,63),"Sandbox",true,"cube"))sandboxMap=true;
   GUI.enabled=!locked;
   if(Underline(new Rect(393,0,106,63),"Lab tools",false,"tools")){
    sandboxOpen=false;panelTab=0;panelScroll=Vector2.zero;boxDrag=-1;return;
   }
   GUI.enabled=true;
   AgentToggle(new Rect(518,14,143,36));
   GUI.enabled=!busy&&!batchActive;
   bool release=BoxPrepared();
   if(live){
    if(KeyButton(new Rect(UiW-380,14,107,36),state.Paused?"Resume":"Pause",state.Paused?"play":"pause"))SubmitUI(state.Paused?"resume":"pause");
    if(KeyButton(new Rect(UiW-263,14,116,36),"Restart","undo"))UIAction(()=>SandboxRun(false,true));
    if(KeyButton(new Rect(UiW-137,14,116,36),"Finish",null,true,false,Coral))UIAction(()=>Handle(new Command{Action="finish"}));
   }else{
    if(KeyButton(new Rect(UiW-280,14,103,36),"Prepare"))UIAction(()=>SandboxRun(true,false));
    if(KeyButton(new Rect(UiW-167,14,146,36),release?"Release":"Run sandbox","play",true))
     UIAction(()=>{if(release)Handle(new Command{Action="release"});else SandboxRun(false,false);sandboxMap=false;});
   }
   GUI.enabled=true;
   Fill(new Rect(0,64,w,UiH-64),Paper);
   var rw=w-38;
   Caption(new Rect(19,78,170,24),"Objects",Ink,18,true);
   Caption(new Rect(w-123,78,104,24),items.Count+" / 20",Muted,13,true,Right);
   GUI.enabled=!locked;
   string[] kinds={"Aircraft","Vehicle","Block"};
   for(int i=0;i<3;i++){
    var k=kinds[i];
    if(KeyButton(new Rect(19+i*(rw+6)/3,112,(rw-12)/3,32),k,"plus"))UIAction(()=>BoxAdd(k));
   }
   GUI.enabled=true;
   string label=o.Kind=="Block"?"Obstacle":DisplayName(o.Key);
   int Step(float y,string name,bool available=true){
    GUI.enabled=available;
    var area=new Rect(19,y,rw,35);Round(area,Surface,5);
    int delta=0;
    if(KeyButton(new Rect(19,y,33,35),"","left",false,true))delta=-1;
    FitText(new Rect(55,y,rw-72,35),name,Ink,13,true,Middle);
    if(KeyButton(new Rect(w-52,y,33,35),"","right",false,true))delta=1;
    GUI.enabled=true;return delta;
   }
   var shift=Step(156,(sandboxSelection+1).ToString("00")+"    /    "+label,items.Count>1);
   if(shift!=0)sandboxSelection=(sandboxSelection+shift+items.Count)%items.Count;
   GUI.enabled=!locked;
   if(KeyButton(new Rect(19,199,rw*.55f-3,30),"Duplicate","copy"))UIAction(()=>BoxEdit("duplicate"));
   GUI.enabled=!locked&&sandboxSelection!=0;
   if(KeyButton(new Rect(22+rw*.55f,199,rw*.45f-3,30),"Remove",null,false,false,Coral))UIAction(()=>BoxEdit("remove"));
   GUI.enabled=true;
   float y=242;
   if(!locked){
    if(o.Kind!="Block"){
     var options=panelCatalog.Where(a=>a.Kind==(o.Kind=="Vehicle"?"Ground vehicle":"Aircraft")).ToArray();
     var current=Array.FindIndex(options,v=>v.Key==o.Key);
     var delta=Step(y,"Model    /    "+label,options.Length>1);
     if(delta!=0)o.Key=options[(current+delta+options.Length)%options.Length].Key;
     y+=42;
    }
    void Value(string name,ref float value,float lo,float hi,string unit){
     Caption(new Rect(20,y,85,29),name,Soft);
     var x=GUI.HorizontalSlider(new Rect(106,y+7,w-221,20),value,lo,hi);
     if(Mathf.Abs(x-value)>.001f)value=Mathf.Round(x*10)/10;
     Caption(new Rect(w-112,y,93,29),value.ToString("0.#")+unit,Ink,13,false,Right);
     y+=31;
    }
    if(o.Kind=="Block"){
     float floor=o.Y-o.Height*.5f;
     Value("Width",ref o.Width,1,200," m");Value("Depth",ref o.Depth,1,200," m");Value("Height",ref o.Height,1,150," m");
     o.Y=Mathf.Max(0,floor+o.Height*.5f);
    }else Value("Speed",ref o.Speed,0,600," m/s");
    Value("Elevation",ref o.Y,o.Kind=="Aircraft"?2:o.Kind=="Vehicle"?.2f:0,1500," m");
    Value("Heading",ref o.Yaw,-360,360,"°");Value("Pitch",ref o.Pitch,-90,90,"°");Value("Bank",ref o.Roll,-180,180,"°");
    if(o.Kind=="Aircraft"){
     if(KeyButton(new Rect(19,y+4,rw,30),o.Gear?"Landing gear down":"Landing gear up",null,o.Gear))o.Gear=!o.Gear;
     y+=39;
    }
    y+=6;Fill(new Rect(19,y,rw,1),Divider);y+=8;
    Value("Duration",ref plan.Seconds,0,180,plan.Seconds==0?"   Free":" s");
    if(plan.Seconds>0&&plan.Seconds<1)plan.Seconds=1;
    if(KeyButton(new Rect(19,y+6,rw,30),plan.Video?"Video on   /   720p30":"Record video   /   Off","camera",plan.Video))plan.Video=!plan.Video;
   }else{
    Caption(new Rect(19,y,rw,26),"LIVE FAULT   /   "+o.Kind.ToUpperInvariant(),Muted,12,true);
    int change=Step(y+36,boxFault,!busy&&o.Kind=="Aircraft");
    boxFault=boxFaults[(Array.IndexOf(boxFaults,boxFault)+change+3)%3];
    boxComponent=Mathf.Clamp(boxComponent+Step(y+78,"Component   "+(boxComponent+1),!busy&&o.Kind=="Aircraft"),0,127);
    GUI.enabled=live&&o.Kind=="Aircraft"&&!batchActive;
    if(KeyButton(new Rect(19,y+123,rw,35),"Trigger fault",null,true,false,Coral))UIAction(()=>SandboxFault(sandboxSelection,boxFault,boxComponent));
    GUI.enabled=true;
    Caption(new Rect(19,y+184,rw,28),"LEAD AIRCRAFT",Muted,12,true);
    Caption(new Rect(19,y+216,rw,28),state.DamagedParts+" damaged     /     "+state.DetachedParts+" separated",Ink,15,true);
    Caption(new Rect(19,y+252,rw,28),"First contact     "+(state.FirstContactTime<0?"—":state.FirstContactTime.ToString("0.000")+" s"),Soft);
   }
   var chart=new Rect(w,64,UiW-w,UiH-122);
   if(sandboxMap)DrawBoxMap(chart,!locked);
   var x0=w+17;
   if(KeyButton(new Rect(x0,80,100,34),"Layout","map",sandboxMap))sandboxMap=true;
   GUI.enabled=scenario.Sandbox!=null&&target&&!busy;
   if(KeyButton(new Rect(x0+106,80,101,34),"3D view","cube",!sandboxMap))sandboxMap=false;
   if(!sandboxMap)foreach(var mode in boxViews){
    if(KeyButton(new Rect(x0+217+Array.IndexOf(boxViews,mode)*85,80,80,34),mode,null,scenario.CameraMode==mode))SetLabCameraMode(mode);
   }
   GUI.enabled=true;
   if(sandboxMap){
    if(KeyButton(new Rect(UiW-144,80,37,34),"−"))boxZoom=Mathf.Max(.35f,boxZoom*.8f);
    if(KeyButton(new Rect(UiW-101,80,37,34),"+"))boxZoom=Mathf.Min(5,boxZoom*1.25f);
    if(KeyButton(new Rect(UiW-58,80,37,34),"","target"))boxZoom=1;
   }
   Fill(new Rect(0,UiH-58,UiW,58),Glass);
   Caption(new Rect(19,UiH-50,77,38),"Time",Soft,14,true);
   var rates=new[]{.1f,.25f,.5f,1,2};
   for(int i=0;i<rates.Length;i++)if(KeyButton(new Rect(77+i*52,UiH-45,48,32),rates[i]+"×",null,plan.Rate==rates[i])){
    plan.Rate=rates[i];if(live){LiveRate(plan.Rate);scenario.Sandbox.Rate=plan.Rate;}
   }
   string msg=uiMessage.Length>0?uiMessage:state.Phase=="Error"?state.LastError:"";
   FitText(new Rect(x0,UiH-54,UiW-x0-22,49),msg.Length>0?msg:locked?
    state.Phase+"     /     "+state.Elapsed.ToString("0.0")+" s      /      "+(state.Contacts+state.SceneContacts)+" contact events":
    sandboxMap?"Drag a marker to move it.   Scroll to zoom.   The lead aircraft is 01.":"Prepare after edits to refresh the view.   Run to launch.",msg.Length>0?Coral:Soft,13);
  }
  void DrawBoxMap(Rect chart,bool editable){
   Fill(chart,new Color32(12,24,36,255));
   var e=UnityEngine.Event.current;var mouse=e.mousePosition;
   bool hit=chart.Contains(mouse)&&mouse.y>122;
   if(hit&&e.type==EventType.ScrollWheel){boxZoom=Mathf.Clamp(boxZoom*Mathf.Exp(-e.delta.y*.07f),.35f,5);e.Use();}
   float scale=Mathf.Min(chart.width,chart.height)/530*boxZoom;
   var center=chart.center+new Vector2(0,15);
   GUI.BeginGroup(chart);
   try{
    center-=chart.position;mouse-=chart.position;
    for(int j=-12;j<=12;j++){
     float offset=j*50*scale;
     var line=j==0?new Color32(56,86,103,255):new Color32(29,49,65,255);
     Fill(new Rect(center.x+offset,0,1,chart.height),line);Fill(new Rect(0,center.y+offset,chart.width,1),line);
    }
    var list=sandboxDraft.Objects;
    for(int i=list.Count-1;i>=0;i--){
     var o=list[i];var v=BoxPosition(o);
     if(!editable&&scenario.Sandbox!=null&&state.Phase=="Running"&&arena){
      var u=i==0?target:sandboxBodies.FirstOrDefault(b=>b.Slot==i)?.Unit;
      if(u)v=u.transform.position-arena.transform.position;
     }
     boxPoints[i]=center+new Vector2(v.x,-v.z)*scale;boxHeights[i]=v.y;
    }
    boxTags.Clear();
    for(int k=0;k<list.Count;k++){
     int i=(sandboxSelection+k)%list.Count;
     var o=list[i];var p=boxPoints[i];
     var dir=new Vector2(Mathf.Sin(o.Yaw*Mathf.Deg2Rad),-Mathf.Cos(o.Yaw*Mathf.Deg2Rad));
     var c=i==sandboxSelection?Mint:o.Kind=="Block"?Coral:new Color32(88,199,247,255);
     if(o.Kind=="Block"){
      var a=new Vector2(-dir.y,dir.x)*o.Width*.5f*scale;var b=dir*o.Depth*.5f*scale;
      DrawSegment(p-a-b,p+a-b,c,2);DrawSegment(p+a-b,p+a+b,c,2);DrawSegment(p+a+b,p-a+b,c,2);DrawSegment(p-a+b,p-a-b,c,2);
     }else{
      float len=Mathf.Clamp(o.Speed*scale*2,34,330);var tip=p+len*dir;
      DrawSegment(p,tip,c,1.5f);DrawSegment(tip,tip-dir*10+new Vector2(dir.y,-dir.x)*5,c,2);DrawSegment(tip,tip-dir*10-new Vector2(dir.y,-dir.x)*5,c,2);
     }
     if(i==sandboxSelection){Dot(p,23,new Color(c.r,c.g,c.b,.18f));Dot(p,17,c);}
     else Dot(p,15,c);
     Caption(new Rect(p.x-17,p.y-13,34,26),(i+1).ToString("00"),Paper,13,true,Middle);
     string label=o.Kind=="Block"?"Obstacle":DisplayName(o.Key);
     if(BoxTag(i,chart,out var tag)){
      Round(tag,Glass,4);
      FitText(new Rect(tag.x+9,tag.y+2,151,23),label,c,13,true);
      var delta=(p-center)/scale;
      Caption(new Rect(tag.x+9,tag.y+24,151,21),delta.x.ToString("0")+" E   "+(-delta.y).ToString("0")+" N   "+boxHeights[i].ToString("0")+" m",Soft,12);
     }
     if(hit&&e.type==EventType.MouseDown&&e.button==0&&Vector2.Distance(mouse,p)<20){sandboxSelection=i;boxDrag=editable?i:-1;e.Use();}
    }
    if(e.type==EventType.MouseUp)boxDrag=-1;
    if(editable&&boxDrag>=0&&boxDrag<list.Count&&e.type==EventType.MouseDrag){
     var d=(mouse-center)/scale;
     list[boxDrag].X=Mathf.Clamp(Mathf.Round(d.x),-550,550);list[boxDrag].Z=Mathf.Clamp(Mathf.Round(-d.y),-550,550);e.Use();
    }
    Caption(new Rect(19,chart.height-37,300,25),"50 m grid     /     North up",Muted,12);
   }finally{GUI.EndGroup();}
  }
 }
}
