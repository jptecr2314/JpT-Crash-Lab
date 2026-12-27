using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  Button menuButton,workshopButton;float nextMenuSearch;
  static string ButtonLabel(Button button){
   var text=button.GetComponentInChildren<TMP_Text>(true);
   if(text)return text.text;
   var legacy=button.GetComponentInChildren<Text>(true);return legacy?legacy.text:"";
  }
  void EnsureMenuButton(){
   if(GameManager.gameState!=GameState.Menu||labActive)return;
   if(menuButton)return;
   if(Time.realtimeSinceStartup<nextMenuSearch)return;nextMenuSearch=Time.realtimeSinceStartup+1;
   var menu=Object.FindObjectOfType<MainMenu>();if(!menu)return;
   workshopButton=menu.GetComponentsInChildren<Button>(true).FirstOrDefault(b=>b.gameObject.activeInHierarchy&&ButtonLabel(b).Trim().Equals("WORKSHOP",StringComparison.OrdinalIgnoreCase));
   if(!workshopButton)return;
   var original=(RectTransform)workshopButton.transform;
   var clone=Object.Instantiate(workshopButton.gameObject,original.parent,false);clone.name="CrashLabMenuButton";clone.SetActive(false);
   menuButton=clone.GetComponent<Button>();menuButton.onClick=new Button.ButtonClickedEvent();menuButton.onClick.AddListener(OpenMenuPanel);
   void SetTitle(Graphic label){
    if(label.transform!=clone.transform)label.rectTransform.anchoredPosition+=Vector2.right*30;
   }
   foreach(var label in clone.GetComponentsInChildren<TMP_Text>(true)){label.text=LabIdentity.MenuTitle;SetTitle(label);}
   foreach(var label in clone.GetComponentsInChildren<Text>(true)){label.text=LabIdentity.MenuTitle;SetTitle(label);}
   var logo=new GameObject("Jp.T",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
   logo.transform.SetParent(clone.transform,false);logo.gameObject.layer=clone.layer;
   logo.raycastTarget=false;logo.texture=Signature();logo.color=Mint;
   logo.rectTransform.sizeDelta=new Vector2(54,24);
   logo.rectTransform.anchoredPosition=new Vector2(-61,0);
   var rect=(RectTransform)clone.transform;rect.SetSiblingIndex(original.GetSiblingIndex()+1);
   var layout=original.parent.GetComponent<VerticalLayoutGroup>();
   if(!layout||!layout.isActiveAndEnabled){
    // Reuse the native row spacing and anchors, including Canvas scaling.
    var above=original.parent.GetComponentsInChildren<Button>(true)
     .Where(b=>b!=menuButton&&b!=workshopButton&&b.transform.parent==original.parent)
     .Select(b=>(RectTransform)b.transform)
     .Where(r=>Mathf.Abs(r.anchoredPosition.x-original.anchoredPosition.x)<2&&r.anchoredPosition.y>original.anchoredPosition.y+1)
     .OrderBy(r=>r.anchoredPosition.y-original.anchoredPosition.y).FirstOrDefault();
    float spacing=above?above.anchoredPosition.y-original.anchoredPosition.y:original.rect.height*1.4f;
    rect.anchoredPosition=original.anchoredPosition+Vector2.down*spacing;
   }
   // Workshop can be disabled while Steam initializes. This offline action
   // still obeys the containing menu's CanvasGroup.
   menuButton.interactable=true;
   clone.SetActive(true);Logger.LogInfo("CRASH_LAB_MENU_BUTTON added below Workshop");
  }
  void OpenMenuPanel(){if(!labActive&&GameManager.gameState==GameState.Menu)panelVisible=true;}
  void SaveMenuLayout(){
   EnsureMenuButton();
   Atomic(Path.Combine(root,"menu-layout.json"),new{button=MenuButtonInfo(menuButton),workshop=MenuButtonInfo(workshopButton),
    buttons=Object.FindObjectOfType<MainMenu>()?.GetComponentsInChildren<Button>(true).Select(MenuButtonInfo).ToArray()});
  }
  static object MenuButtonInfo(Button button){
   if(!button)return null;
   var rect=(RectTransform)button.transform;var corners=new Vector3[4];rect.GetWorldCorners(corners);
   var signature=button.transform.Find("Jp.T")?.GetComponent<RawImage>();
   return new{name=button.name,label=ButtonLabel(button),signature=signature&&signature.texture&&!signature.raycastTarget,parent=rect.parent.name,sibling=rect.GetSiblingIndex(),active=button.gameObject.activeInHierarchy,
    interactable=button.IsInteractable(),x=rect.anchoredPosition.x,y=rect.anchoredPosition.y,width=rect.rect.width,height=rect.rect.height,
    corners=corners.Select(p=>new{x=p.x,y=p.y}).ToArray(),components=button.GetComponents<Component>().Select(c=>c?c.GetType().FullName:"missing").ToArray()};
  }
 }
}
