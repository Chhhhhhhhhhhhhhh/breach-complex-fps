using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using TacOps.Contracts;
using TacOps.Weapons;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        // All scenes share the same serialized economy controls. Keep that input path and
        // instantiate the two additional offer views before listeners are wired.
        void ExtendArmory()
        {
            if(_armoryCards==null || _armoryCards.Length==0)return;
            var source=Array.Find(_armoryCards,x=>x!=null&&x.ItemId==ArmoryItemId.SniperSr7);
            if(source==null||!source.Button)return;
            var offers=new List<ArmoryCardSlot>(_armoryCards);
            foreach(var item in new[]{ArmoryItemId.ShotgunChigurh, ArmoryItemId.SniperOryx})
            {
                if(offers.Exists(x=>x!=null&&x.ItemId==item))continue;
                var go=Instantiate(source.Button.gameObject,source.Button.transform.parent,false);
                go.name="ArmoryWeapon_"+item;
                TMP_Text ReadText(string path)=>go.transform.Find(path)?.GetComponent<TMP_Text>();
                offers.Add(new ArmoryCardSlot{
                    ItemId=item,Button=go.GetComponent<UnityEngine.UI.Button>(),Tactile=go.GetComponent<TacOpsTactileButton>(),
                    CategoryTagText=ReadText("CategoryPill/CategoryText"),TitleText=ReadText("ItemTitle"),DescText=ReadText("ItemDesc"),
                    PriceText=ReadText("PriceText"),OwnedBadge=go.transform.Find("OwnedBadge")?.gameObject,OwnedBadgeText=ReadText("OwnedBadge/OwnedText"),
                    KeycapText=ReadText("KeycapBadge/KeycapText"),WeaponIconImage=go.transform.Find("WeaponIconFrame/WeaponSilhouette")?.GetComponent<Image>()
                });
            }
            _armoryCards=offers.ToArray();
        }

        void LayoutOffers()
        {
            foreach(var offer in _armoryCards)
            {
                if(offer==null || !offer.Button)continue;
                int slot=GetArmoryWeaponSlotNumber(offer.ItemId);
                if(slot<2)continue;
                int i=slot-2;
                var id=TacOpsWeaponPresets.ArsenalSlotOrder[slot-1];
                var t=offer.Button.transform;
                var layout=t.parent.GetComponent<VerticalLayoutGroup>();
                if(layout)layout.enabled=false;
                At(t,(i%3)*267,(i/3)*193,258,184);
                foreach(Transform ch in t)if(ch.name.StartsWith("Mini",StringComparison.Ordinal))ch.gameObject.SetActive(false);
                t.Find("AccentBar")?.gameObject.SetActive(false);
                var key=t.Find("KeycapBadge");At(key,12,10,27,25);
                if(key){At(key.Find("KeycapText"),0,0,27,25);key.Find("KeycapRim")?.gameObject.SetActive(false);}
                Flat(key?.GetComponent<Image>(),RGB(0xFFFFFF,.08f));
                Flat(t.Find("CategoryPill")?.GetComponent<Image>(),Color.clear);
                At(t.Find("CategoryPill"),46,10,99,25);
                At(t.Find("CategoryPill/CategoryText"),2,0,95,25);
                Fit(offer.CategoryTagText,15);
                if(offer.CategoryTagText){offer.CategoryTagText.color=Soft;offer.CategoryTagText.alignment=TextAlignmentOptions.MidlineLeft;}
                if(offer.KeycapText)offer.KeycapText.color=Frost;
                At(t.Find("WeaponIconFrame"),0,36,258,94);
                Flat(t.Find("WeaponIconFrame")?.GetComponent<Image>(),Color.clear);
                if(offer.WeaponIconImage){
                    var img=offer.WeaponIconImage;
                    img.sprite=Portrait(id);img.type=Image.Type.Simple;img.preserveAspect=true;
                    At(img.transform,14,4,230,85);
                    img.rectTransform.pivot=Vector2.one*.5f;
                    img.rectTransform.anchoredPosition=new Vector2(129,-47);
                }
                var glow=Rect(t,"Studio light",0,0,258,184);glow.SetAsFirstSibling();
                Shade(glow,false,RGB(0xAFC2CF,.025f),RGB(0x839EB0,.27f),.47f,1);
                Shade(glow,false,RGB(0x0D151B,0),RGB(0x0D151B,.95f),.49f,0);
                At(t.Find("PriceText"),147,8,99,30);
                Fit(offer.PriceText,19);
                At(t.Find("OwnedBadge"),147,8,101,28);At(t.Find("OwnedBadge/OwnedText"),0,0,101,28);
                At(t.Find("ItemTitle"),13,118,232,30);
                Fit(offer.TitleText,20,14);
                At(t.Find("ItemDesc"),13,148,232,26);Fit(offer.DescText,14,12);
                if(offer.DescText)offer.DescText.color=RGB(0xBAC5CA);
            }
        }

        static void Resize(Transform t,float scale)
        {
            if(!t)return;
            t.localScale=new Vector3(scale,scale,1);
        }
        void LayoutWorkshop()
        {
            var card=_loadoutScreen.Root.transform.Find("LoadoutCard");
            if(!card || !_eightWeaponLoadoutRoot)return;
            // Wide workbench, set apart from the modal settings layout.
            var cc=(RectTransform)card;
            cc.sizeDelta=new Vector2(1664,924);
            var body=_eightWeaponLoadoutRoot.transform;
            At(body,46,113,1572,706);
            At(card.Find("LoadoutTitle"),46,18,680,52);
            At(card.Find("LoadoutSubtitle"),47,68,904,29);
            At(card.Find("BtnLoadoutBack"),46,837,224,60);
            At(card.Find("BtnLoadoutDeploy"),1326,837,292,60);
            At(card.Find("BtnLoadoutSaveOnly"),1040,837,270,60);
            Icon(card,"crest",1544,21,70,56,Gold);
            Box(card,"Section",46,100,1572,1,Rule);
            Box(card,"Section",46,820,1572,1,Rule);
            At(body.Find("LongGunHeader"),0,0,600,27);
            At(body.Find("SidearmHeader"),0,425,600,29);
            At(body.Find("ReticleColorHeader"),0,559,600,27);
            foreach(var t in new[]{_loadoutLongHdrText,_loadoutSidearmHdrText,_loadoutReticleHdrText})Fit(t,18);
            for(int i=0;i<_loadoutWeaponButtons.Count;i++)
            {
                var b=_loadoutWeaponButtons[i];
                var tile=b.BgImage.transform;
                At(tile,i%2*346,i<8?34+i/2*97:460,336,89);
                At(tile.Find("Accent"),0,0,4,89);
                At(b.CodeText.transform,20,18,137,53);Fit(b.CodeText,23,17);
                b.SubText.gameObject.SetActive(false);
                Flat(b.BgImage,Slate);
                Shade(tile,true,RGB(0xAABBCE,0),RGB(0xAFBFCA,.20f),.43f,.3f);
                var thumb=Box(tile,"Weapon profile",142,8,179,73,Color.white);
                thumb.rectTransform.pivot=Vector2.one*.5f;
                thumb.rectTransform.anchoredPosition=new Vector2(230,-44);
                thumb.preserveAspect=true;thumb.sprite=Portrait(b.WeaponId);
                PressFeedback(tile);
            }
            for(int i=0;i<4;i++)
            {
                var t=_workshopReticleBgs[i].transform;
                At(t,i*173,591,163,44);At(t.Find("Label"),38,0,115,44);At(t.Find("SwatchDot"),16,16,12,12);
            }
            var summary=body.Find("WorkshopSummaryBox");
            if(summary)
            {
                At(summary,0,645,682,53);Flat(summary.GetComponent<Image>(),RGB(0x132025));
                foreach(string n in new[]{"BaseSpecs","ActiveReticleTxt"})summary.Find(n)?.gameObject.SetActive(false);
                At(summary.Find("EquippedPairSummary"),13,0,377,53);
                At(summary.Find("InspectLaser"),387,0,286,53);
                Fit(summary.Find("InspectLaser")?.GetComponent<TMP_Text>(),14,10);
            }
            var panel=body.Find("WeaponInspectorCard");
            if(!panel)return;
            At(panel,711,0,861,701);
            Flat(panel.GetComponent<Image>(),RGB(0x161F24));
            var view=panel.Find("Preview3DViewportBox");
            if(view)
            {
                At(view,0,0,861,378);
                At(view.Find("Preview3DRawImage"),0,0,861,378);
                Shade(view,false,RGB(0x070E11,.86f),RGB(0x070E11,0),.32f,1);
                Shade(view,false,RGB(0x071519,0),RGB(0x071519,.88f),.76f,0);
                view.GetChild(view.childCount-1).SetSiblingIndex(1);
                view.GetChild(view.childCount-1).SetSiblingIndex(1);
                At(view.Find("InspectTitle"),24,12,635,48);
                Fit(_inspectTitleText,32);
                At(view.Find("InspectEquipped"),664,19,174,36);
                At(view.Find("InspectOptic"),25,60,595,29);
                At(view.Find("PreviewHint"),24,320,592,30);
                Fit(view.Find("PreviewHint")?.GetComponent<TMP_Text>(),16);
            }
            At(panel.Find("AttachHeader"),18,388,803,30);
            Fit(panel.Find("AttachHeader")?.GetComponent<TMP_Text>(),17);
            int nRow=0;
            foreach(string name in new[]{"RowAttachOptic","RowAttachMuzzle","RowAttachUnderbarrel"})
            {
                var row=panel.Find(name);if(!row)continue;
                At(row,16,425+54*nRow++,829,48);
                Flat(row.GetComponent<Image>(),RGB(0x859CAC,.035f));
                foreach(var btn in row.GetComponentsInChildren<UnityEngine.UI.Button>(true))
                    Flat(btn.GetComponent<Image>(),RGB(0xA5B8CA,.05f));
                foreach(Transform ch in row){
                    if(ch.name=="BtnPrev")At(ch,262,4,51,40);
                    else if(ch.name=="BtnCenter")At(ch,320,4,443,40);
                    else if(ch.name=="BtnNext")At(ch,770,4,51,40);
                    else if(ch.GetComponent<TMP_Text>())At(ch,15,0,240,48);
                }
                foreach(var text in row.GetComponentsInChildren<TMP_Text>(true))Fit(text,18,14);
            }
            for(int i=0;i<4;i++){
                int x=23+(i%2)*417,y=590+53*(i/2);
                At(panel.Find("StatLbl_"+i),x,y,238,26);
                At(panel.Find("StatVal_"+i),x+256,y,136,26);
                At(panel.Find("Track_"+i),x,y+31,392,6);
            }
        }
        static void PressFeedback(Transform t)
        {
            if(t && !t.GetComponent<EncoreHover>()&&!t.GetComponent<TacOpsTactileButton>())
                t.gameObject.AddComponent<EncoreHover>();
        }
    }
}
