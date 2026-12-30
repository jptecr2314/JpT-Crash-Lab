using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  void ExtendedReview(Command cmd){
   if(!IsPrivateProfile)return;
   switch(cmd.Index){
    case 60:
     var plan=Share(draft);var original=draft.Copy();
     var notes=ImportShare(plan);var invalid=draft.Copy();invalid.Scene=null;invalid.VehicleKey="MissingAircraftForTest";
     bool rejected=false;try{ImportShare(Share(invalid));}catch(IOException){rejected=true;}
     Atomic(Path.Combine(root,"exchange.json"),new{notes,original,loaded=draft,rejected});
     StartCalibration(draft);break;
    case 61:
     var movie=Share(JsonConvert.DeserializeObject<Scenario>(File.ReadAllText(Path.Combine(run.Folder,"scenario.json"))),run.Folder);
     var dir=ImportShare(movie);
     Atomic(Path.Combine(root,"import.json"),new{dir,movie,exchangeNote});
     break;
    case 62:stamp=true;ExportGrid();break;
    case 63:
     spreadView=.72f;overlayIntact=true;showLinks=true;lensMode=0;WorldSeek(timestamps.First());PositionGhosts();FocusWorld();FrameStructure();break;
    case 64:
     slice=true;spreadView=0;overlayIntact=false;PositionGhosts();FrameStructure();var anchor=ReplayAnchor();
     cutDistance=Vector3.Dot(anchor.Actual-camera.transform.position,camera.transform.forward);UpdateOptics();break;
    case 65:
     ResetInspection();WorldSeek(timestamps.Last());ScanGaps();
     var branch=lensNodes.Values.First(n=>n.Plane==0&&n.Parent!=0&&lensNodes.ContainsKey(n.Parent));SelectPart(branch.Parent);
     int parentSelected=run.Audit.Nodes.Where(n=>n.Plane==worldPlane).ElementAt(lensIndex).Id;
     Atomic(Path.Combine(root,"analysis-check.json"),new{parentSelected,branch.Parent,
       disjoint=DistanceBounds(new Bounds(Vector3.zero,Vector3.one),new Bounds(Vector3.right*3,Vector3.one)),
       overlapping=DistanceBounds(new Bounds(Vector3.zero,Vector3.one),new Bounds(Vector3.right*.25f,Vector3.one))});
     largest=true;followOffset=-camera.transform.forward*32;adaptive=true;
     inspectTab=1;useLens=defocus=true;filmLens=45;focusMetres=30;UpdateOptics();AnimateDirector();break;
    case 66:
     ResetInspection();inspectTab=1;WorldSeek(timestamps.First());FocusWorld();FrameStructure();
     var g=ReplayAnchor();if(g!=null){SelectPart(g.PartId);LockPiece();}
     stamp=true;BeginRender();break;
    case 67:Atomic(Path.Combine(root,"extended-state.json"),new{stamp,mediaStatus,lastMedia,mediaBusy=mediaJob!=null||render3D!=null,
       rendered,worldActive,worldTime,spreadView,overlayIntact,slice,cutDistance,clip=camera.nearClipPlane,originalNear,largest,
       heaviestId,adaptive,rate=worldActive?DirectorRate():0,defocus,fov=camera.fieldOfView,filmLens,
       gapCount=possibleGaps.Count,rateCount=rates.Count,ghosts=ghosts.Count,offsets=ghosts.Count(g=>Vector3.Distance(g.Root.position,g.Actual)>.05f),
       tints=tints.Select(t=>t.Last).Distinct(),bodies=ghostRoot?ghostRoot.GetComponentsInChildren<Rigidbody>(true).Length:0,
       colliders=ghostRoot?ghostRoot.GetComponentsInChildren<Collider>(true).Length:0,compatibility=capacityNote});break;
    case 68:StartRecordingPair();break;
    case 69:
     var source=angles[0];string partial=Path.Combine(root,"simulated-interruption.mp4");
     byte[] bytes=File.ReadAllBytes(source);File.WriteAllBytes(partial,bytes.Take(bytes.Length*82/100).ToArray());
     Recover(partial);break;
    case 70:runs=3;varySpeed=varyHeight=varyAngle=0;Handle(new Command{Action="batch",Trials=Series(draft)});break;
    case 71:inspectTab=0;showLinks=true;lensMode=5;WorldSeek(timestamps.First());FocusWorld();FrameStructure();RefreshLens();break;
    case 72:capacityOpen=templatesOpen=true;sharingOpen=true;break;
    case 73:stamp=true;ExportGrid(true);break;
   }
  }
 }
}
