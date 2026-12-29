using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TacOps.Contracts;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;

namespace TacOps.UI
{
    // A mesh fade rather than a solid panel keeps the surroundings visible on bright maps.
    sealed class FieldFalloff : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r=rectTransform.rect;
            var pivot=rectTransform.pivot;
            const int cols=24, rows=12;
            for(int y=0;y<=rows;y++)for(int x=0;x<=cols;x++)
            {
                var uv=new Vector2(x/(float)cols,y/(float)rows);
                float tx=Mathf.Abs(uv.x-pivot.x)*(pivot.x==.5f?2:1);
                float ty=Mathf.Abs(uv.y-pivot.y);
                Color c=color;
                c.a*=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.33f,1,tx)))*
                     (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.2f,1,ty)));
                int p=vh.currentVertCount;
                vh.AddVert(UnityEngine.Rect.NormalizedToPoint(r,uv),c,Vector2.zero);
                if(x==0||y==0)continue;
                vh.AddTriangle(p-cols-2,p-1,p);
                vh.AddTriangle(p-cols-2,p,p-cols-1);
            }
        }
    }

    public sealed partial class TacOpsHudController
    {
        CanvasGroup fieldMap, feedGroup;
        RectTransform standingsPanel;
        int previousLineCount=-1;

        void StyleStandings(Transform card)
        {
            standingsPanel=(RectTransform)card;
            standingsPanel.localScale=Vector3.one*1.16f;
            HideDecor(card,"TopAccent","DaylightBacking","ScoreboardFooterHint","FooterDivider");
            Flat(card.GetComponent<Image>(),Panel);
            Flat(card.Find("ScoreboardColumnHeader")?.GetComponent<Image>(),Slate);
            Flat(card.Find("HeaderDivider")?.GetComponent<Image>(),Rule);
            foreach(string n in new[]{"ScoreboardModeBadge","ScoreboardPlayerRankPill"})
                Flat(card.Find(n)?.GetComponent<Image>(),Color.clear);
            foreach(var img in card.GetComponentsInChildren<Image>(true))
                if(img.name.StartsWith("ScoreboardRow_"))Flat(img,img.color);
                else if(img.name=="WeaponIcon")img.gameObject.SetActive(false);
            foreach(var txt in card.GetComponentsInChildren<TMP_Text>(true))
            {
                if(txt.name=="ModeText" || txt.name=="ScoreboardMapNameText" || txt.name.StartsWith("Col"))
                    txt.color=Soft;
                if(txt.name=="ScoreboardTitle")txt.color=Frost;
                if(txt.name=="ScoreboardPlayerRankText"){txt.color=Gold;txt.alignment=TextAlignmentOptions.MidlineRight;}
                if(txt.name=="WeaponText")At(txt.transform,390,3,212,26);
                if(txt.name=="ModeText")txt.alignment=TextAlignmentOptions.MidlineLeft;
            }
        }
        void FitStandings(int count)
        {
            if(!standingsPanel || previousLineCount==count)return;
            previousLineCount=count;
            standingsPanel.sizeDelta=new Vector2(1080,152+35*Mathf.Max(1,count));
        }

        RectTransform vestReadout, helmetReadout;
        TMP_Text fieldLaser, fieldKnife;
        bool bladeVisible;
        void SyncKnifeDisplay()
        {
            if(!fieldKnife)return;
            var owner=TacOps.Weapons.TacOpsWeaponController.Instance;
            bool show=owner && owner.IsKnifeEquipped;
            if(bladeVisible!=show)
            {
                bladeVisible=show;
                fieldKnife.enabled=show;
                if(_weaponNameText)_weaponNameText.enabled=!show;
                if(_magAmmoText)_magAmmoText.enabled=!show;
                if(_reserveAmmoText)_reserveAmmoText.enabled=!show;
                if(_fireModeText)_fireModeText.enabled=!show;
                if(!show && _hasWeaponState)RefreshWeaponDisplay();
            }
            if(show)
            {
                var title=owner.IsKarambitEquipped ? L("爪刀","Karambit") : L("蝴蝶刀","Balisong");
                if(fieldKnife.text!=title)fieldKnife.text=title;
                if(fieldLaser)fieldLaser.enabled=false;
            }
        }
        internal static void FieldShade(Transform parent,string label,Vector2 corner,float w,float h,float opacity)
        {
            var r=Rect(parent,label,0,0,w,h);
            r.anchorMin=r.anchorMax=r.pivot=corner;
            r.SetAsFirstSibling();
            var fade=r.gameObject.AddComponent<FieldFalloff>();
            fade.raycastTarget=false;fade.color=RGB(0x03090D,opacity);
        }

        static void HideDecor(Transform t,params string[] names)
        {
            foreach(var name in names)t.Find(name)?.gameObject.SetActive(false);
        }

        static void PlaceReadout(TMP_Text t,float x,float y,float w,float h,float size,TextAlignmentOptions align)
        {
            if(!t)return;
            At(t.transform,x,y,w,h);
            t.alignment=align;t.margin=Vector4.zero;t.color=Frost;
            Fit(t,size,size*.72f);
        }

        void StyleFieldHud()
        {
            var root=_hudRootGroup.transform;
            var left=root.Find("BottomLeftRadarAndHealth") as RectTransform;
            var right=root.Find("BottomRightWeaponCard") as RectTransform;
            if(!left || !right)return;
            var health=left.Find("HealthStripCard");
            var gun=right.Find("WeaponCard");
            var radar=left.Find("TacticalRadar") as RectTransform;
            const TextAlignmentOptions start=TextAlignmentOptions.MidlineLeft;
            const TextAlignmentOptions end=TextAlignmentOptions.MidlineRight;
            if(!health||!gun||!radar)return;
            left.anchorMin=left.anchorMax=left.pivot=Vector2.zero;
            left.sizeDelta=new Vector2(312,124);
            left.anchoredPosition=Vector2.zero;
            right.anchorMin=right.anchorMax=right.pivot=Vector2.right;
            right.sizeDelta=new Vector2(400,144);
            right.anchoredPosition=Vector2.zero;
            FieldShade(left,"Vitals contrast",Vector2.zero,466,219,.83f);
            FieldShade(right,"Weapon contrast",Vector2.right,502,247,.83f);

            // One source for bearings. Preserve the floorplan, north and hostile/objective tracks.
            fieldMap=Rect(root,"Navigation",0,0,246,252).gameObject.AddComponent<CanvasGroup>();
            fieldMap.blocksRaycasts=false;
            fieldMap.transform.SetSiblingIndex(left.GetSiblingIndex());
            FieldShade(fieldMap.transform,"Map contrast",Vector2.up,328,344,.61f);
            radar.SetParent(fieldMap.transform,false);
            radar.anchorMin=radar.anchorMax=Vector2.up;
            radar.pivot=Vector2.one*.5f;
            radar.anchoredPosition=new Vector2(123,-122);
            radar.localScale=Vector3.one*1.02f;
            HideDecor(radar,"RadarSweep");
            var north=radar.Find("NorthPip/NorthLabel")?.GetComponent<TMP_Text>();
            if(north){north.color=Gold;Fit(north,16);}
            HideDecor(root,"TopCompassAndWaveHeader/CompassCard","TopCompassAndWaveHeader/BearingPill");
            var feed=root.Find("KillFeedStack") as RectTransform;
            if(feed){
                feed.anchoredPosition=new Vector2(-37,-34);
                feedGroup=EnsureNonBlockingCanvasGroup(feed.gameObject);
            }

            // Numbers first. Empty armour slots have no placeholder text or empty meters.
            At(health,42,4,264,100);
            health.GetComponent<Image>().enabled=false;
            HideDecor(health,"LeftAccent","HpCaption","BodyArmorIcon","BodyArmorTrack","HelmetArmorIcon","HelmetArmorTrack");
            Icon(health,"plus",1,38,24,24,Gold);
            PlaceReadout(_healthValueText,36,17,90,65,53,start);
            PlaceReadout(_stanceStatusText,111,29,138,40,18,end);
            var track=health.Find("HealthBarTrack");
            At(track,0,84,248,5);Flat(track.GetComponent<Image>(),RGB(0xE7ECEF,.23f));
            Flat(_healthBarFillImage,Gold);
            vestReadout=Rect(health,"Vest",0,-12,119,26);
            helmetReadout=Rect(health,"Helmet",125,-12,119,26);
            void Armor(Transform parent,string key,TMP_Text amount)
            {
                var caption=health.Find(key+"ArmorCaption")?.GetComponent<TMP_Text>();
                if(!caption||!amount)return;
                caption.transform.SetParent(parent,false); amount.transform.SetParent(parent,false);
                PlaceReadout(caption,0,0,67,26,16,start);caption.color=Soft;
                PlaceReadout(amount,68,0,51,26,19,start);
            }
            Armor(vestReadout,"Body",_bodyArmorValueText);
            Armor(helmetReadout,"Helmet",_helmetArmorValueText);
            RefreshArmorDisplay(true);

            At(gun,8,3,350,108);
            gun.GetComponent<Image>().enabled=false;
            HideDecor(gun,"RightAccent","WeaponSilhouette","AmmoIcon","SlotKeyHints","TacStancePill","LaserStatusPill");
            PlaceReadout(_weaponNameText,98,1,147,32,21,end);
            At(gun.Find("FireModePill"),246,1,104,32);
            PlaceReadout(_fireModeText,0,0,104,32,18,end);
            fieldKnife=Type(gun,_weaponNameText.font,"",147,45,203,56,30,Frost,end);
            fieldKnife.enabled=false;
            fieldLaser=Type(gun,_weaponNameText.font,"",0,1,91,32,16,Gold,end);
            PlaceReadout(_magAmmoText,157,30,105,83,75,end);
            PlaceReadout(_reserveAmmoText,274,50,76,54,32,end);
            _reserveAmmoText.color=Soft;
            At(gun.Find("FragIcon"),59,63,23,26);
            var frag=gun.Find("FragIcon")?.GetComponent<Image>();
            if(frag){frag.color=Frost;frag.preserveAspect=true;}
            PlaceReadout(_fragCountText,88,53,50,45,28,start);
            Box(gun,"Separator",139,55,1.5f,39,RGB(0xFFFFFF,.36f));
            if(_reloadBarContainer)At(_reloadBarContainer.transform,151,114,199,4);
            if(_weaponSlotStripGroup)
            {
                At(_weaponSlotStripGroup.transform,8,-34,350,27);
                foreach(var chip in _weaponSlotChips)
                    if(chip!=null && chip.LabelText)Fit(chip.LabelText,16,12);
            }
            if(_reloadWarningRect){
                _reloadWarningRect.anchorMin=_reloadWarningRect.anchorMax=_reloadWarningRect.pivot=Vector2.right;
                _reloadWarningRect.anchoredPosition=new Vector2(-41,156);
                _reloadWarningRect.sizeDelta=new Vector2(244,30);
                Fit(_reloadWarningText,18,14);
            }
            HideDecor(root,"SpawnInvulnBanner/TopCyanAccent","SpawnInvulnBanner/ShieldPip");
            var spawn=root.Find("SpawnInvulnBanner");
            if(spawn){
                spawn.GetComponent<Image>().enabled=false;
                PlaceReadout(spawn.Find("SpawnInvulnText")?.GetComponent<TMP_Text>(),0,0,316,34,19,TextAlignmentOptions.Midline);
            }
            StyleClearReadout(root);
        }

        void StyleClearReadout(Transform root)
        {
            var clear=root.Find("KillhouseClearHudRoot") as RectTransform;
            if(!clear)return;
            clear.anchoredPosition=new Vector2(0,-19);
            HideDecor(clear,"ClearTimerCard/TopAccent","ClearPaceBar");
            var clock=clear.Find("ClearTimerCard");
            if(clock)clock.GetComponent<Image>().enabled=false;
            _clearBadgeText.gameObject.SetActive(false);
            _clearGradeBg.enabled=false;
            Fit(_clearGradeText,26,20);
            Fit(_clearTimerText,38,28);
            if (_clearTimerText) _clearTimerText.rectTransform.anchoredPosition=new Vector2(0,-1);
            foreach(var label in new[]{_clearHostilesText,_clearRoomsText,_clearHostagesText})
            {
                if(!label)continue;
                var item=(RectTransform)label.transform.parent;
                item.anchoredPosition=new Vector2(item.anchoredPosition.x,-58);
                item.sizeDelta=new Vector2(170,35);
                item.GetComponent<Image>().enabled=false;
                label.color=Frost;
                Fit(label,19,15);
            }
            if(_clearParLegendText)_clearParLegendText.gameObject.SetActive(false);
            FieldShade(clear,"Clock contrast",Vector2.up+Vector2.right*.5f,860,198,.79f);
            var shade=(RectTransform)clear.Find("Clock contrast");
            shade.anchoredPosition=new Vector2(0,19);
        }

        void FocusField()
        {
            if(!fieldMap)return;
            float focus=1-Mathf.Max(_scoreboardAlpha,_scopeOverlayAlpha*.94f);
            if(_bottomLeftHudGroup)_bottomLeftHudGroup.alpha=_hudDimAlpha*(1-_scoreboardAlpha);
            if(_bottomRightHudGroup)_bottomRightHudGroup.alpha=_hudDimAlpha*(1-_scoreboardAlpha);
            if(scoreGroup)scoreGroup.alpha=focus*_hudDimAlpha;
            if(feedGroup)feedGroup.alpha=1-_scoreboardAlpha;
            fieldMap.alpha=TacOpsMatchSettings.InRange ? 0f : focus*_hudDimAlpha*Mathf.Lerp(1f,.54f,ResolveEffectiveAdsBlend());
            if(creditLabel)creditLabel.alpha=fieldMap.alpha;
            if(_ffaTopBarRoot&&creditLabel)
                creditLabel.enabled=_ffaTopBarRoot.activeSelf;
        }

        void UpdateArmorSlots(int vest,int helmet)
        {
            if(!vestReadout||!helmetReadout)return;
            if(vestReadout.gameObject.activeSelf!=(vest>0))vestReadout.gameObject.SetActive(vest>0);
            if(helmetReadout.gameObject.activeSelf!=(helmet>0))helmetReadout.gameObject.SetActive(helmet>0);
            helmetReadout.anchoredPosition=new Vector2(vest>0?125:0,12);
        }
    }
}