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
        static void PressFeedback(Transform t)
        {
            if(t && !t.GetComponent<EncoreHover>()&&!t.GetComponent<TacOpsTactileButton>())
                t.gameObject.AddComponent<EncoreHover>();
        }
    }
}
