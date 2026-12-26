using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TacOps.Contracts;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        void DressRooms()
        {
            DressCard(_loadoutScreen.Root.transform.Find("LoadoutCard"),1);
            DressCard(_armoryScreen.Root.transform.Find("ArmoryShopCard"),1.19f);
            DressCard(_settingsScreen.Root.transform.Find("SettingsCard"),1.08f);
            var results=_afterActionScreen.Root.transform.Find("AfterActionCard");
            DressCard(results,1.20f);
            if(results)
            {
                var tiles=new[]{"Kills","Headshots","Accuracy","Streak","Time","Score"};
                for(int j=0;j<tiles.Length;j++)
                {
                    var tile=results.Find("Tile_"+tiles[j]);if(!tile)continue;
                    var val=tile.Find("Value")?.GetComponent<TMP_Text>();
                    if(val){val.color=j==5?Gold:Frost;val.fontStyle|=FontStyles.Bold;}
                    Flat(tile.GetComponent<Image>(),Color.clear);
                    Box(tile,"Top rule",1,0,262,1,Rule);
                }
            }
            if(_controlsGuideRoot)DressCard(_controlsGuideRoot.transform.Find("ControlsGuideCard"),1.31f);
            LayoutWorkshop();
            LayoutOffers();
        }

        void DressCard(Transform t,float scale)
        {
            if(!t||t.Find("Frame line"))return;
            Resize(t,scale);
            Flat(t.GetComponent<Image>(),Panel);
            var ink=Box(t.parent,"Field shade",0,0,1,1,RGB(0x060D11,t.name=="ArmoryShopCard"?.67f:.95f));
            Fill(ink.rectTransform);ink.transform.SetSiblingIndex(t.GetSiblingIndex());
            if(t.name!="ArmoryShopCard"){
                var art=Photo(ink.transform,"Backdrop");art.texture=Resources.Load<Texture2D>("EncoreOperator");
                art.color=new Color(.78f,.87f,.93f,.29f);
                Shade(ink.transform,true,RGB(0x010809,.47f),RGB(0x081618,.14f));
            }
            foreach(var img in t.GetComponentsInChildren<Image>(true))
            {
                var n=img.name;
                if(n=="DaylightBacking" || n=="TopAccent"||n=="HeaderAccent"||n=="Pip"||n=="HeaderTick"||n=="AccentBar"||n=="CheckMark"){img.gameObject.SetActive(false);continue;}
                if(n=="SwatchDot" || n=="ColorPreview" || n.Contains("Crosshair")||n=="InspectSilhouette")continue;
                if(n.StartsWith("GuideRow") || n.StartsWith("Row_") || n.StartsWith("Keybind_") || n.StartsWith("KeybindRow"))
                    Flat(img,RGB(0x94ABBA,.043f));
                if(n.StartsWith("Tile_") || n=="KeycapBadge" || n=="Keycap")Flat(img,Slate);
                if(n=="Toggle")Flat(img,img.color);
                if(n=="Handle" && img.transform.parent.name=="HandleSlideArea"){
                    Flat(img,Frost);
                    var knob=img.rectTransform;
                    knob.sizeDelta=new Vector2(7,-5);
                }
                if(n=="Background" && img.transform.parent.name=="Slider"){
                    Flat(img,RGB(0x445056)); img.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,4);
                    var track=img.transform.parent.Find("FillArea") as RectTransform;
                    if(track)track.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,4);
                }
                if(img.GetComponent<UnityEngine.UI.Button>()) {img.sprite=null;img.type=Image.Type.Simple;PressFeedback(img.transform);}
                if(n=="CreditsPill")Flat(img,Color.clear);
                if(n=="Fill" && img.color.r>.7f && img.color.g<.85f)Flat(img,Gold);
                if(n.Contains("Divider"))Flat(img,Rule);
            }
            foreach(var label in t.GetComponentsInChildren<TMP_Text>(true)){
                if(label.name=="Label"&&label.transform.parent.name.Contains("Reticle"))continue;
                var col=label.color;
                if(col.r>.82f&&col.g>.46f&&col.g<.8f&&col.b<.38f)label.color=Gold;
                else if(col.b>col.r+.32f && col.g>col.r+.13f)label.color=Aqua;
                if(label.name=="SettingsTitle") Fit(label,30,23);
                if(label.transform.parent.name.StartsWith("Header_")){label.color=Gold;Fit(label,15,13);}
                if(label.name=="ValueText")label.color=Frost;
                if(label.name.EndsWith("Title")||label.name=="AarVerdict")label.fontStyle|=FontStyles.Bold;
            }
            if(t.name=="AfterActionCard"){
                var grade=t.Find("GradeEmblem")?.GetComponent<Image>();
                if(grade)grade.enabled=false;
            }
            var line=Box(t,"Frame line",0,0,1,1,Rule);
            line.rectTransform.anchorMax=Vector2.one;
            line.rectTransform.sizeDelta=new Vector2(0,1);
            if(t.name=="ArmoryShopCard"){
                var pause=t.Find("ArmoryPausedBadge");
                if(pause){
                    foreach(var icon in pause.GetComponentsInChildren<Image>(true))icon.enabled=false;
                    var label=pause.Find("PauseLabel")?.GetComponent<TMP_Text>();
                    if(label){label.alignment=TextAlignmentOptions.MidlineRight; label.color=Soft;}
                }
                t.Find("ArmoryWeaponsColumn/StarterWeaponBadge")?.gameObject.SetActive(false);
                var credits=t.Find("CreditsPill/CreditsText")?.GetComponent<TMP_Text>();
                if(credits)credits.alignment=TextAlignmentOptions.MidlineRight;
            }
        }
    }
}
