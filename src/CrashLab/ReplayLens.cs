using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // All renderers here belong to replay-only mesh copies under ghostRoot.
  static readonly string[] lensLabels={"Intact","Damaged","Joint notice","Mount broken","With parent","Separated"};
  static readonly Color[] lensColors={
   new Color32(60,210,157,255),new Color32(255,220,59,255),new Color32(255,135,24,255),
   new Color32(246,61,70,255),new Color32(179,105,255,255),new Color32(239,103,143,255)};
  static int LensState(NodeLog n,float t){
   if(n.Break>=0&&n.Break<=t)return 3;
   if(n.Detach>=0&&n.Detach<=t)return n.Known&&n.Parent!=0?4:5;
   if(n.Joint>=0&&n.Joint<=t)return 2;
   if(n.Damage>=0&&n.Damage<=t)return 1;
   return 0;
  }
  sealed class Tint {
   public MeshRenderer Surface;
   public Material[] Original;
   public NodeLog Node;
   public int Last=-1;
  }
  bool showLinks,visualFX;
  int lensIndex,renderedFx;
  readonly List<Tint> tints=new List<Tint>();
  readonly Dictionary<int,NodeLog> lensNodes=new Dictionary<int,NodeLog>();
  readonly Material[] colors3d=new Material[19];
  int[] lensCounts=new int[6];
  // Batched billboards in camera space, with normal hardware depth testing.
  Mesh fxMesh; Material fxMaterial; Texture2D fxPalette;
  readonly List<Vector3> fxPoints=new List<Vector3>();
  readonly List<Vector2> fxUV=new List<Vector2>();
  readonly List<int> fxIndices=new List<int>();
  static readonly Color[] tones={
   new Color(.77f,.94f,1),new Color(.12f,.095f,.06f),new Color(1,.68f,.18f),
   new Color(.77f,.91f,1),new Color(.59f,.43f,.27f),new Color(.28f,.30f,.34f),new Color(.12f,.14f,.16f)};
  void MakeFX(){
   if(fxMesh)return;
   var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Universal Render Pipeline/Lit");if(!shader)return;
   fxMaterial=new Material(shader);
   if(fxMaterial.HasProperty("_Smoothness"))fxMaterial.SetFloat("_Smoothness",0);
   if(fxMaterial.HasProperty("_BaseColor"))fxMaterial.SetColor("_BaseColor",Color.white);
   fxMaterial.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
   fxMaterial.SetFloat("_Surface",1);fxMaterial.SetInt("_Cull",0);
   fxMaterial.SetInt("_SrcBlend",5);fxMaterial.SetInt("_DstBlend",10);fxMaterial.SetInt("_ZWrite",0);
   fxMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");fxMaterial.SetOverrideTag("RenderType","Transparent");
   fxMaterial.SetShaderPassEnabled("DepthOnly",false);fxMaterial.SetShaderPassEnabled("ShadowCaster",false);fxMaterial.renderQueue=3001;
   fxPalette=new Texture2D(32*8,32*16,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
   var pixels=new Color32[256*512];
   for(int i=0;i<8;i++)for(int y=0;y<512;y++)for(int x=0;x<32;x++){
    var c=tones[i%7];float u=(x-15.5f)/15f,v=(y%32-15.5f)/15f;
    c.a=Mathf.Pow(Mathf.Clamp01(1-u*u-v*v),2)*(y/32)/15f;
    pixels[y*256+i*32+x]=c;
   }
   fxPalette.SetPixels32(pixels);fxPalette.Apply(false,true);fxMaterial.SetTexture("_BaseMap",fxPalette);
   fxMesh=new Mesh{name="Replay effects"};fxMesh.MarkDynamic();
  }
  void Poly(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color,bool line){
   if(fxPoints.Count>=64000||color.a<.025f)return;
   int i=fxPoints.Count;fxPoints.Add(a);fxPoints.Add(b);fxPoints.Add(c);fxPoints.Add(d);
   int k=color.r>.95f?2:color.b>.85f?0:color.r>.5f?4:color.r>.2f?5:color.g>.11f?6:1;
   float x=(k+.5f)/8,y=(Mathf.Clamp(Mathf.RoundToInt(color.a*15),1,15)+.5f)/16;
   float u=line?0:.058f,v=line?0:.029f;
   fxUV.Add(new Vector2(x-u,y-v));fxUV.Add(new Vector2(x+u,y-v));fxUV.Add(new Vector2(x+u,y+v));fxUV.Add(new Vector2(x-u,y+v));
   fxIndices.Add(i);fxIndices.Add(i+1);fxIndices.Add(i+2);fxIndices.Add(i);fxIndices.Add(i+2);fxIndices.Add(i+3);
  }
  void LateEffects(){
   if(!visualFX||run.Audit==null||!camera)return;
   MakeFX();if(!fxMesh)return;
   fxPoints.Clear();fxUV.Clear();fxIndices.Clear();DrawReplayEffects();
   fxMesh.Clear();if(fxPoints.Count==0)return;
   fxMesh.SetVertices(fxPoints);fxMesh.SetUVs(0,fxUV);fxMesh.SetTriangles(fxIndices,0,true);fxMesh.RecalculateNormals();
   Graphics.DrawMesh(fxMesh,Matrix4x4.identity,fxMaterial,0,camera,0,null,UnityEngine.Rendering.ShadowCastingMode.Off,false,null,UnityEngine.Rendering.LightProbeUsage.Off);
  }
  void PrepareLens(){
   showLinks=visualFX=false;lensIndex=0;renderedFx=0;
   if(run.Audit==null)return;
   var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Unlit/Color");
   foreach(var n in run.Audit.Nodes)lensNodes[n.Id]=n;
   if(!shader)return;
   for(int k=0;k<colors3d.Length;k++){
    colors3d[k]=new Material(shader){name="Lab inspection "+k};
    Color shade=k<6?lensColors[k]:k==18?Color.gray:k==17?new Color(.45f,.72f,.86f,.09f):Color.Lerp(lensColors[0],lensColors[3],(k-6)/10f);
    var m=colors3d[k];m.SetColor(m.HasProperty("_BaseColor")?"_BaseColor":"_Color",shade);
    if(k==17){
     m.SetFloat("_Surface",1);m.SetInt("_SrcBlend",5);m.SetInt("_DstBlend",10);m.SetInt("_ZWrite",0);
     m.SetOverrideTag("RenderType","Transparent");m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=3000;
     m.SetShaderPassEnabled("DepthOnly",false);m.SetShaderPassEnabled("ShadowCaster",false);
    }
   }
   foreach(var g in ghosts)if(!g.Seat&&lensNodes.TryGetValue(g.PartId,out var node))
    foreach(var mesh in g.Root.GetComponentsInChildren<MeshRenderer>(true))
     tints.Add(new Tint{Surface=mesh,Original=mesh.sharedMaterials,Node=node});
  }
  void RefreshLens(){
   Array.Clear(lensCounts,0,lensCounts.Length);
   foreach(var n in lensNodes.Values)if(n.Removed<0||n.Removed>worldTime)lensCounts[LensState(n,worldTime)]++;
   var chosen=lensMode==2?CurrentGhost():null;
   foreach(var tint in tints){
    int k=showLinks?LensState(tint.Node,worldTime):-1;
    if(showLinks&&lensMode==1){float loss=LossAt(tint.Node,worldTime);k=loss<0?18:6+Mathf.RoundToInt(loss*10);}
    if(showLinks&&lensMode==2)k=chosen?.PartId==tint.Node.Id?1:17;
    if(showLinks&&lensMode==5)k=RateIndex(tint.Node);
    if(tint.Last==k||!tint.Surface)continue;
    tint.Surface.sharedMaterials=k<0?tint.Original:Enumerable.Repeat(colors3d[k],tint.Original.Length).ToArray();tint.Last=k;
   }
  }
  void DisposeLens(){
   foreach(var c in colors3d)if(c)Object.Destroy(c);
   if(fxMesh)Object.Destroy(fxMesh);if(fxMaterial)Object.Destroy(fxMaterial);if(fxPalette)Object.Destroy(fxPalette);fxMesh=null;fxMaterial=null;fxPalette=null;
   lensNodes.Clear();tints.Clear();showLinks=visualFX=false;
  }
  void DrawLens(){
   if(run.Audit==null)return;

   float x=UiW-351;
   Floating(new Rect(x,16,335,showLinks?305:59));
   GUI.enabled=tints.Count>0;
   if(KeyButton(new Rect(x+10,28,153,34),showLinks?"Hide structure":"Inspect structure","",showLinks)){
    showLinks=!showLinks;lensMode=0;RefreshLens();
   }
   GUI.enabled=true;
   GUI.enabled=run.Audit.Profile!="Lightweight";if(KeyButton(new Rect(x+169,28,154,34),!GUI.enabled?"FX  /  Light":visualFX?"Effects on":"Effects off","",visualFX))visualFX=!visualFX;
   GUI.enabled=true;if(!showLinks)return;
   for(int j=0;j<6;j++){
    float left=x+16+153*(j%2),y=78+27*(j/2);
    Dot(new Vector2(left+4,y+10),4,lensColors[j]);
    Caption(new Rect(left+16,y,132,21),lensLabels[j]+"  "+lensCounts[j],Ink,12,true);
   }
   var nodes=run.Audit.Nodes.Where(n=>n.Plane==worldPlane).ToArray();
   if(nodes.Length==0)return;
   lensIndex=Mathf.Clamp(lensIndex,0,nodes.Length-1);
   if(KeyButton(new Rect(x+10,166,34,32),"","left")){lensIndex=(lensIndex+nodes.Length-1)%nodes.Length;RefreshLens();}
   if(KeyButton(new Rect(x+289,166,34,32),"","right")){lensIndex=(lensIndex+1)%nodes.Length;RefreshLens();}
   var item=nodes[lensIndex];var parent=lensNodes.TryGetValue(item.Parent,out var par)?par.Name:"No tracked parent";
   FitText(new Rect(x+50,166,232,32),item.Name,Ink,14,true,Middle);
   FitText(new Rect(x+13,202,305,23),"P"+(worldPlane+1)+"   /   Parent   "+parent,Soft,13);
   var ghost=ghosts.FirstOrDefault(g=>!g.Seat&&g.PartId==item.Id);
   bool visible=ghost!=null&&ghost.Root.gameObject.activeSelf;
   int stage=LensState(item,worldTime);
   Caption(new Rect(x+13,226,305,26),(visible?lensLabels[stage]:"Untracked")+"    /    "+item.Mass.ToString("0.0")+" kg    /    "+item.Warnings+" notices",lensColors[stage],13,true);
   GUI.enabled=visible;
   if(KeyButton(new Rect(x+11,262,99,34),"Focus","fit")){
    var point=ghost.Root.position;
    camera.transform.position=point-camera.transform.forward*22;SeedFreeCamera();
   }
   GUI.enabled=item.Damage>=0;
   if(KeyButton(new Rect(x+115,262,97,34),"Damage")){worldPlaying=false;WorldSeek(item.Damage+.04f);}
   GUI.enabled=item.Detach>=0;
   if(KeyButton(new Rect(x+217,262,106,34),"Separation")){worldPlaying=false;WorldSeek(item.Detach+.04f);}
   GUI.enabled=true;
  }
  // The free camera projects the recorded global contact points. The deterministic
  // overlay has no colliders, terrain writes, particles or game RNG side effects.
  void DrawReplayEffects(){
   renderedFx=0;
   if(!camera)return;
   Vector3 Project(Vector3 v){
    var point=camera.WorldToViewportPoint(v);
    return new Vector3(point.x*UiW,(1-point.y)*UiH,point.z);
   }
   bool Visible(Vector3 v)=>v.z>1&&v.x>=-60&&v.x<UiW+60&&v.y>=-60&&v.y<UiH+60;
   float Scale(float z)=>UiH/(2*Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad)*Mathf.Max(2,z));
   void Cloud(Vector3 at,float radius,Color color){
    var v=Project(at);if(!Visible(v))return;
    float size=Mathf.Clamp(radius*Scale(v.z),1,160)/Scale(v.z);
    var right=camera.transform.right*size;var up=camera.transform.up*size;
    Poly(at-right-up,at+right-up,at+right+up,at-right+up,color,false);
   }
   void Line(Vector3 from,Vector3 to,Color c,float width){
    var a=Project(from);var b=Project(to);if(!Visible(a)||!Visible(b))return;
    var delta=Vector3.Cross(camera.transform.forward,to-from).normalized*.5f*width/Scale(a.z);
    Poly(from-delta,to-delta,to+delta,from+delta,c,true);
   }
   int used=0;
   for(int j=run.Audit.Effects.Count-1;j>=0&&used<(run.Audit.Profile=="Cinematic"?72:24);j--){
    var hit=run.Audit.Effects[j];float age=worldTime-hit.At;
    if(age<0)continue;
    bool water=hit.Surface=="Water",soil=hit.Surface=="Soil",ground=soil||hit.Surface=="Hard";
    if(!ground&&age>2.4f)continue;
    var point=World(Vec(hit.Point));var screen=Project(point);
    if(!Visible(screen))continue;
    float level=Mathf.Clamp(hit.Speed/110,.12f,1.5f);
    var normal=Vec(hit.Normal);if(ground)point+=normal*.08f;var slip=Vec(hit.Slide);float ppm=Scale(screen.z);
    if(water){
     // Expanding foam on the recorded water plane and a ballistic curtain of spray.
     for(int i=0;i<48;i++){
      float angle=i*2.399963f+.33f*j;
      var outward=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
      var drift=Vector3.ProjectOnPlane(slip,Vector3.up)*Mathf.Min(.06f,age*.14f);
      float velocity=7+(i%7)*1.8f;
      float lift=Mathf.Max(0,age*(12+i%11)-11*age*age);
      float radius=(1+velocity*age)*level;
      var crest=point+outward*radius+drift;
      var high=crest+Vector3.up*lift*level+outward*level*(i%3)*age;
      float strength=Mathf.Clamp01(1-age/2.3f);
      Cloud(crest,level*(1+age*.7f),new Color(.77f,.94f,1,.68f*strength));
      if(lift>0){
       var mid=Vector3.Lerp(crest,high,.56f)-outward*radius*.32f;
       Cloud(mid,level*(1.15f+age*1.5f),new Color(.76f,.91f,.98f,.37f*strength));
       Line(high,Vector3.Lerp(high,mid,.35f),new Color(.9f,.97f,1,.53f*strength),.9f);
       Cloud(high,level*(1.2f+age*2.4f),new Color(.84f,.95f,1,.51f*strength));
      }
     }
    }
    if(ground){
     // A dark impact footprint and a scrape along the recorded tangent.
     var side=Vector3.Cross(normal,Mathf.Abs(normal.y)>.98f?Vector3.forward:Vector3.up).normalized;
     var tangent=Vector3.Cross(side,normal);
     float size=level*(soil?3.2f:1.4f);
     var scar=new Color(.12f,.095f,.06f,.65f);
     for(int k=0;k<10;k++){
      float t=.62832f*k;
      Vector3 Edge(float m)=>point+(side*Mathf.Cos(m)+tangent*Mathf.Sin(m))*size*(.93f+.12f*Mathf.Sin(3*m+j));
      Line(Edge(t),Edge(t+.62832f),scar,Mathf.Clamp(ppm*size*.55f,1,14));
     }
     Cloud(point,size*1.5f,scar);
     if(slip.sqrMagnitude>1)Line(point,point+slip.normalized*Mathf.Min(14,slip.magnitude*Mathf.Min(.12f,age)),scar,Mathf.Clamp(ppm*.32f,1,8));
    }
    used++;renderedFx++;
    if(age>2.4f)continue;
    float fade=Mathf.Clamp01(1-age/2.4f);
    for(int k=0;k<8;k++){
     float a=k*2.39996f+j*1.31f;
     var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
     if(!water&&age<.52f){
      var vel=(radial*(6+k)+normal*(12-k))*level;
      var tip=point+vel*age-Vector3.up*(age*age*6);
      Line(tip,tip-vel*.038f,new Color(1,.62f+.035f*k,.18f,1-age/.52f),1.65f);
     }
     var cloudColor=water?new Color(.77f,.91f,1,.55f):soil?new Color(.59f,.43f,.27f,.38f):new Color(.28f,.30f,.34f,.22f);
     cloudColor.a*=fade;
     float height=water?Mathf.Max(0,(15+k)*age-10*age*age):age*(1.6f+.32f*k);
     Cloud(point+(Vector3.up*height+radial*age*(1+k*.36f))*level,(1+age*3)*level,cloudColor);
    }
   }
   // Smoke is a visualization of a damaged part, not a claim of native fire.
   int trails=0;
   foreach(var g in ghosts){
    if(trails>=12)break;
    if(g.Seat||!g.Root.gameObject.activeSelf||!lensNodes.TryGetValue(g.PartId,out var n)||n.Damage<0)continue;
    float dt=worldTime-n.Damage;
    if(dt<0||dt>4||!Visible(Project(g.Root.position)))continue;
    trails++;
    for(int i=0;i<5;i++){
     float s=dt*i*.24f;
     Cloud(g.Root.position+Vector3.up*s*2+Vector3.right*Mathf.Sin(s+n.Id%7)*s,.65f+s,
      new Color(.12f,.14f,.16f,.24f*(1-dt/4)));
    }
   }
  }
 }
}
