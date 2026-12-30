using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // All hit testing, map projection and the live overlay share logical pixels.
  static float UiScale=>Mathf.Min(Screen.width/1080f,Screen.height/690f,
   Mathf.Max(1,Mathf.Floor(Mathf.Min(Screen.width/1390f,Screen.height/840f)*8)/8));
  static float UiW=>Screen.width/UiScale;
  static float UiH=>Screen.height/UiScale;
  static float SideWidth=>Mathf.Clamp(Mathf.Round(UiW*.255f),342,388);
  static readonly Color Divider=new Color32(48,60,76,255),Surface=new Color32(25,33,45,255),
   Soft=new Color32(205,216,229,255),Good=new Color32(91,219,170,255),Glass=new Color32(14,20,29,244);
  const TextAnchor Middle=TextAnchor.MiddleCenter,Right=TextAnchor.MiddleRight;
  bool OverDeck(Vector2 pos){
   if(sandboxOpen)return sandboxMap||pos.x<SideWidth||pos.y<70||pos.y>UiH-65;
   if(panelRect.Contains(pos))return true;
   if(worldActive)return pos.y<74||showLinks&&pos.x>UiW-351&&pos.y<321;
   if(!Editing||state.Phase=="Running")return false;
   return choiceFold||pos.y<135||pos.y>UiH-91;
  }
  static bool Hot(Rect r)=>GUI.enabled&&r.Contains(UnityEngine.Event.current.mousePosition);
  static void Round(Rect r,Color color,float radius=6,float border=0){
   if(UnityEngine.Event.current.type!=EventType.Repaint||r.width<=0||r.height<=0)return;
   GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,border,radius);
  }
  static void Dot(Vector2 at,float radius,Color c,float stroke=0){
   Round(new Rect(at.x-radius,at.y-radius,radius*2,radius*2),c,radius,stroke);
  }
  static void Floating(Rect r){
   Round(new Rect(r.x-2,r.y+2,r.width+4,r.height+3),new Color(0,0,0,.23f),10);
   Round(r,Glass,9);Round(r,new Color(1,1,1,.13f),9,1);
  }
  // Stroke icons in a 24-unit square. Rasterize once per glyph for clean
  // small controls without a font or a new draw call for each stroke.
  readonly Dictionary<string,Texture2D> icons=new Dictionary<string,Texture2D>();
  readonly Dictionary<int,Texture2D> planesArt=new Dictionary<int,Texture2D>();
  Texture2D Glyph(string id){
   if(icons.TryGetValue(id,out var sprite))return sprite;
   const int k=2,w=24*k;
   var pixels=new Color32[w*w];
   void PathLine(params int[] pts){
    for(int n=2;n<pts.Length;n+=2){
     Vector2 a=new Vector2(pts[n-2],pts[n-1])*k,b=new Vector2(pts[n],pts[n+1])*k;
     var v=b-a;float m=Mathf.Max(v.sqrMagnitude,.1f);
     for(int y=0;y<w;y++)for(int x=0;x<w;x++){
      Vector2 p=new Vector2(x+.5f,y+.5f)-a;
      float dist=(p-v*Mathf.Clamp01(Vector2.Dot(p,v)/m)).magnitude;
      int i=(w-y-1)*w+x;
      byte alpha=(byte)(255*Mathf.Clamp01(2.45f-dist));
      pixels[i]=new Color32(255,255,255,Math.Max(alpha,pixels[i].a));
     }
    }
   }
   switch(id){
    case "map":PathLine(2,6,9,3,15,6,22,3,22,18,15,21,9,18,2,21,2,6);PathLine(9,3,9,18);PathLine(15,6,15,21);break;
    case "cube":PathLine(3,7,12,2,21,7,21,17,12,22,3,17,3,7,12,12,21,7);PathLine(12,12,12,22);break;
    case "plus":PathLine(4,12,20,12);PathLine(12,4,12,20);break;
    case "minus":PathLine(4,12,20,12);break;
    case "x":PathLine(5,5,19,19);PathLine(5,19,19,5);break;
    case "copy":PathLine(8,8,21,8,21,21,8,21,8,8);PathLine(4,16,3,16,3,3,16,3,16,4);break;
    case "play":PathLine(6,3,20,12,6,21,6,3);PathLine(8,7,16,12,8,17,8,7);PathLine(10,10,13,12,10,14,10,10);break;
    case "pause":PathLine(8,4,8,20);PathLine(16,4,16,20);break;
    case "camera":PathLine(2,6,15,6,15,18,2,18,2,6);PathLine(15,10,22,6,22,18,15,14);break;
    case "tools":PathLine(3,6,21,6);PathLine(8,3,8,9);PathLine(3,12,21,12);PathLine(16,9,16,15);PathLine(3,18,21,18);PathLine(10,15,10,21);break;
    case "target":PathLine(12,1,12,7);PathLine(12,17,12,23);PathLine(1,12,7,12);PathLine(17,12,23,12);PathLine(4,8,7,4,17,4,20,8);PathLine(4,16,7,20,17,20,20,16);break;
    case "undo":PathLine(8,4,2,10,8,16);PathLine(2,10,15,10,19,12,21,16,21,20);break;
    case "left":PathLine(15,5,8,12,15,19);break;
    case "right":PathLine(9,5,16,12,9,19);break;
    case "check":PathLine(3,12,9,18,21,5);break;
    case "layers":PathLine(2,8,12,3,22,8,12,13,2,8);PathLine(2,12,12,17,22,12);PathLine(2,16,12,21,22,16);break;
    case "fit":PathLine(3,9,3,3,9,3);PathLine(15,3,21,3,21,9);PathLine(3,15,3,21,9,21);PathLine(15,21,21,21,21,15);break;
    case "out":PathLine(4,15,4,21,20,21,20,15);PathLine(12,2,12,16);PathLine(7,11,12,16,17,11);break;
    case "replay":PathLine(4,5,4,11,10,11);PathLine(4,11,6,6,11,3,16,4,20,8,21,13,19,18,14,21,9,20,6,18);break;
    case "down":PathLine(5,9,12,16,19,9);break;
    case "search":PathLine(16,16,22,22);PathLine(7,3,13,3,17,7,17,13,13,17,7,17,3,13,3,7,7,3);break;
    case "folder":PathLine(2,5,9,5,12,8,22,8,22,20,2,20,2,5);break;
   }
   sprite=new Texture2D(w,w,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
   sprite.SetPixels32(pixels);sprite.Apply(true,true);skinTiles.Add(sprite);icons[id]=sprite;return sprite;
  }
  void Icon(string id,float x,float y,Color c,float size=17){
   if(UnityEngine.Event.current.type!=EventType.Repaint)return;
   var old=GUI.color;GUI.color=c;
   GUI.DrawTexture(new Rect(Mathf.Round(x-size*.5f),Mathf.Round(y-size*.5f),size,size),Glyph(id));GUI.color=old;
  }
  bool KeyButton(Rect r,string label,string icon=null,bool active=false,bool clear=false,Color? accent=null){
   bool hot=Hot(r);
   var main=accent??Mint;
   var text=!GUI.enabled?Soft:active?Depth:hot?Color.white:Ink;
   if(active&&GUI.enabled)Round(r,hot?Color.Lerp(main,Color.white,.18f):main);
   else if(hot||!clear)Round(r,hot?Hover:GUI.enabled?Slate:Surface);
   if(icon!=null){
    float mid=label.Length==0?r.center.x:r.x+17;
    Icon(icon,mid,r.center.y,text,label.Length==0?18:16);
   }
   var bounds=r;
   if(icon!=null)bounds.xMin+=26;
   if(label.Length>0)FitText(new Rect(bounds.x+3,bounds.y,bounds.width-6,bounds.height),label,text,13,active,Middle);
   return GUI.Button(r,GUIContent.none,GUIStyle.none);
  }
  bool Underline(Rect r,string label,bool selected,string icon=null){
   var ink=selected?Mint:Hot(r)?Ink:Muted;
   if(Hot(r))Round(new Rect(r.x,r.y+5,r.width,r.height-10),Surface,5);
   if(selected)Fill(new Rect(r.x,r.yMax-3,r.width,3),Mint);
   var box=r;
   if(icon!=null){Icon(icon,r.x+17,r.center.y,ink,17);box.xMin+=22;}
   Caption(box,label,ink,13,selected,Middle);
   return GUI.Button(r,GUIContent.none,GUIStyle.none);
  }
  // Lab headers only. The J hook and p bowl share a radius. The crossbar
  // of the T sweeps back over the p. Bake once, including the accent colour.
  Texture2D Signature(){
   if(icons.TryGetValue("jpt",out var mark)&&mark)return mark;
   const int k=4,w=64*k,h=32*k;
   Color32 letters=Ink,accent=Mint;
   var pixels=new Color32[w*h];
   for(int y=0;y<h;y++)for(int x=0;x<w;x++){
    float v=(y+.5f)/k,u=(x+.5f)/k-(24-v)*.10f;
    float hook=(u-9)*(u-9)+(v-16)*(v-16);
    float bowl=(u-27.5f)*(u-27.5f)+(v-16)*(v-16);
    bool j=v<16?v>=2&&u>=12.5f&&u<17:hook>=12.25f&&hook<64;
    bool p=(bowl>=12.25f&&bowl<64)||(u>=19.5f&&u<24&&v>=16&&v<30-(u-19.5f)*.5f);
    bool dot=(u-38.5f)*(u-38.5f)+(v-21.5f)*(v-21.5f)<6.25f;
    bool wing=v>=2&&v<6.5f&&u>=20+(v-2)*3.6f&&u<60-(v-2)*1.4f;
    bool stem=u>=44&&u<49&&v>=6&&v<25-(u-44)*.45f;
    var pixel=u<36?letters:accent;
    if(wing)pixel=accent;
    if(!(j||p||dot||wing||stem))pixel.a=0;
    pixels[(h-1-y)*w+x]=pixel;
   }
   mark=new Texture2D(w,h,TextureFormat.RGBA32,true){name="Jp.T",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
   mark.SetPixels32(pixels);mark.Apply(true,true);skinTiles.Add(mark);icons["jpt"]=mark;
   return mark;
  }
  void Wordmark(float x,float y,bool welcome=false){
   if(UnityEngine.Event.current.type!=EventType.Repaint)return;
   float width=welcome?64:48;
   float divider=x+width+(welcome?9:6);
   GUI.DrawTexture(new Rect(x,y-width*13/64,width,width*.5f),Signature());
   Fill(new Rect(divider,y-width*3/16,1,width*6/16),Divider);
   // Leave room for the fixed version badge even at fractional UI scales.
   FitText(new Rect(divider+(welcome?12:9),y-18,welcome?126:101,36),LabIdentity.MenuTitle,Ink,welcome?19:16,true);
  }
  // Constrain long mod labels to their own row. Hovering over an abbreviated
  // label reveals the full value outside the scroll view.
  string hoverText;
  GUIStyle measureStyle;
  void FitText(Rect r,string value,Color colour,int size=13,bool bold=false,TextAnchor align=TextAnchor.MiddleLeft){
   if(UnityEngine.Event.current.type!=EventType.Repaint||r.width<=0)return;
   value=(value??"").Replace('\n',' ').Replace('\r',' ');
   if(measureStyle==null)measureStyle=new GUIStyle(GUI.skin.label){padding=new RectOffset(),wordWrap=false};
   measureStyle.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
   var content=new GUIContent(value);
   float Width(){measureStyle.fontSize=size;return measureStyle.CalcSize(content).x;}
   while(size>12&&Width()>r.width)size--;
   if(Width()>r.width){
    if(Hot(r))hoverText=value;
    int lo=0,hi=value.Length;
    while(hi-lo>1){
     int mid=(lo+hi)/2;content.text=value.Substring(0,mid)+"…";
     if(Width()>r.width)hi=mid;else lo=mid;
    }
    value=value.Substring(0,lo)+"…";
   }
   Caption(r,value,colour,size,bold,align);
  }
  void HoverNote(){
   if(string.IsNullOrEmpty(hoverText)||UnityEngine.Event.current.type!=EventType.Repaint)return;
   var m=UnityEngine.Event.current.mousePosition;
   float w=Mathf.Min(408,UiW-28);
   var content=new GUIContent(hoverText);
   float height=Mathf.Min(UiH-24,16+GUI.skin.label.CalcHeight(content,w-26));
   float y=m.y+23+height<UiH?m.y+23:m.y-12-height;
   var rect=new Rect(Mathf.Clamp(m.x+12,12,UiW-w-12),Mathf.Max(12,y),w,height);
   Floating(rect);GUI.Label(new Rect(rect.x+13,rect.y+8,w-26,height-16),content);
  }
  string EditField(Rect r,string key,string value,string hint="",bool numeric=false){
   bool focused=GUI.GetNameOfFocusedControl()=="CrashLabText:"+key;
   var bad=numeric&&invalidNumbers.Contains(key);
   Round(r,Depth,5);Round(r,bad?Coral:focused?Mint:Hot(r)?Soft:Divider,5,1);
   if(key=="vehicleFilter"||key=="planeSearch"||key=="modSearch"){
    Icon("search",r.x+17,r.center.y,Soft);
    r.xMin+=24;
   }
   bool canClear=(key=="vehicleFilter"||key=="planeSearch"||key=="modSearch")&&!string.IsNullOrEmpty(value);
   var inner=new Rect(r.x+3,r.y+2,r.width-(canClear?36:6),r.height-4);
   GUI.SetNextControlName("CrashLabText:"+key);
   var answer=GUI.TextField(inner,value??"",numeric?numericField:searchField);
   if(string.IsNullOrEmpty(answer)&&!focused)Caption(new Rect(inner.x+7,inner.y,inner.width-12,inner.height),hint,Muted,13);
   if(canClear&&KeyButton(new Rect(r.xMax-31,r.y+2,29,r.height-4),"","x",false,true)){GUI.FocusControl(null);answer="";}
   if(Hot(r)&&bad)hoverText="Enter a valid number.";
   else if(Hot(r)&&!focused&&answer.Length>inner.width/8)hoverText=answer;
   return answer;
  }
  string NumberRow(string field,string label,string value){
   var r=GUILayoutUtility.GetRect(1,35,GUILayout.ExpandWidth(true));
   if(Hot(r))Round(r,Surface,5);
   FitText(new Rect(r.x+4,r.y,r.width-112,r.height),label,invalidNumbers.Contains(field)?Coral:Ink);
   return EditField(new Rect(r.xMax-100,r.y+2,98,31),field,value,"",true);
  }
  void Hint(string text,bool warning=false){
   var msg=new GUIContent(text);
   var rect=GUILayoutUtility.GetRect(msg,hintStyle,GUILayout.ExpandWidth(true));
   Round(rect,warning?new Color32(56,34,34,255):Surface,5);
   if(warning)Round(new Rect(rect.x,rect.y+3,3,rect.height-6),Coral,1);
   GUI.Label(rect,msg,hintStyle);
  }
  bool FoldRow(string title,bool expanded){
   var r=GUILayoutUtility.GetRect(1,39,GUILayout.ExpandWidth(true));
   r.y+=2;r.height-=4;
   Round(r,Hot(r)?Hover:Slate);
   Icon(expanded?"down":"right",r.xMax-18,r.center.y,expanded?Mint:Soft,15);
   FitText(new Rect(r.x+12,r.y,r.width-40,r.height),title,expanded?Mint:Ink,13,true);
   return GUI.Button(r,GUIContent.none,GUIStyle.none)?!expanded:expanded;
  }
  bool ToggleRow(bool value,string text){
   var r=GUILayoutUtility.GetRect(1,34,GUILayout.ExpandWidth(true));
   if(Hot(r))Round(r,Surface,4);
   var c=GUI.enabled?value?Mint:Hover:Divider;
   Round(new Rect(r.xMax-37,r.center.y-9,34,18),c,9);
   Dot(new Vector2(r.xMax-(value?12:28),r.center.y),6,value?Depth:Ink);
   FitText(new Rect(r.x+3,r.y,r.width-45,r.height),text,GUI.enabled?Ink:Muted,13);
   return GUI.Button(r,GUIContent.none,GUIStyle.none)?!value:value;
  }
  // Native icon atlases include both opaque and alpha-backed silhouettes.
  // Normalize the mask once per aircraft so all thumbnails share one backdrop.
  void DrawIcon(Rect area,Sprite icon){
   if(!icon||!icon.texture||UnityEngine.Event.current.type!=EventType.Repaint)return;
   int id=icon.GetInstanceID();
   if(!planesArt.TryGetValue(id,out var shape)){
    var uv=UnityEngine.Sprites.DataUtility.GetOuterUV(icon);
    float scale=Mathf.Min(160f/icon.rect.width,160f/icon.rect.height);
    int w=Mathf.Max(1,Mathf.RoundToInt(icon.rect.width*scale)),h=Mathf.Max(1,Mathf.RoundToInt(icon.rect.height*scale));
    var prev=RenderTexture.active;
    var buffer=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
    try{
     Graphics.Blit(icon.texture,buffer,new Vector2(uv.z-uv.x,uv.w-uv.y),new Vector2(uv.x,uv.y));
     RenderTexture.active=buffer;
     shape=new Texture2D(w,h,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
     shape.ReadPixels(new Rect(0,0,w,h),0,0);
     var px=shape.GetPixels32();
     for(int i=0;i<px.Length;i++){
      var p=px[i];px[i]=new Color32(255,255,255,(byte)(p.a*Math.Max(p.r,Math.Max(p.g,p.b))/255));
     }
     shape.SetPixels32(px);shape.Apply(true,true);skinTiles.Add(shape);planesArt[id]=shape;
    }finally{RenderTexture.active=prev;RenderTexture.ReleaseTemporary(buffer);}
   }
   GUI.DrawTexture(area,shape,ScaleMode.ScaleToFit);
  }
  // Unity's RotateAroundPivot prepends a rotation in unscaled screen
  // coordinates. Compose it before the UI scale, including scroll/group offsets.
  static void RotateUI(float degrees,Vector2 local,Vector3? stretch=null){
   var scale=GUI.matrix;
   GUI.matrix=Matrix4x4.identity;
   Vector3 pivot=GUIUtility.GUIToScreenPoint(local);
   GUI.matrix=scale*Matrix4x4.TRS(pivot,Quaternion.Euler(0,0,degrees),stretch??Vector3.one)*Matrix4x4.Translate(-pivot);
  }
  void Blueprint(Rect area,Sprite icon,Color tint){
   if(UnityEngine.Event.current.type!=EventType.Repaint)return;
   var center=area.center;
   for(int i=-2;i<=2;i++){
    Fill(new Rect(area.x,center.y+i*area.height/5,area.width,1),new Color(1,1,1,.055f));
    Fill(new Rect(center.x+i*area.width/5,area.y,1,area.height),new Color(1,1,1,.055f));
   }
   Dot(center,area.width*.47f,new Color(1,1,1,.15f),1);
   var matrix=GUI.matrix;var old=GUI.color;
   RotateUI(33,center);
   GUI.color=tint;DrawIcon(area,icon);GUI.color=old;GUI.matrix=matrix;
  }
 }
}
