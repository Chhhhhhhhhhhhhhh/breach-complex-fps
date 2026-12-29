using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using TacOps.Contracts;
using TacOps.Weapons;
using TacOps.Core;
using static TacOps.UI.EncoreDesign;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    internal static class KnifeSelection
    {
        const string PrefKey = "TacOps_KnifeChoice_v1";
        public static bool SelectedKarambit
        {
            get => PlayerPrefs.GetInt(PrefKey, 0) == 1;
            set
            {
                if (value == SelectedKarambit) return;
                PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
    }

    public sealed partial class TacOpsShellController
    {
        RectTransform bench, rack, choices;
        TMP_FontAsset benchFont;
        TMP_Text benchTitle, benchClass, benchBack, benchDeploy, benchSave, benchPrimary, benchSide, benchTools, benchReticle, benchSlot, benchClose;
        readonly BenchTrace[] benchColors = new BenchTrace[4];
        readonly BenchCard[] knifeOptions = new BenchCard[2], mounts = new BenchCard[4], weapons = new BenchCard[10], options = new BenchCard[7];
        readonly Image[] benchDeltas = new Image[4];
        BenchTrace leader;
        Material benchPhoto;
        EncoreMark benchMouse;
        int benchEdit=-1;
        WeaponId lastInspect;
        const float StageX=179, StageY=53, DeckY=776;
        static readonly Color BenchInk=RGB(0x101820), BenchMute=RGB(0xA6B6C2), BenchGlass=RGB(0x283641,.60f);
        static readonly int[] Barrel={0,1,2}, PistolSight={0,1,2}, LongSight={0,1,2,3,4,6}, ScopeSight={0,5,6,1,2,3,4},
            Grips={0,(int)UnderbarrelAttachment.VerticalGrip,(int)UnderbarrelAttachment.Angled,(int)UnderbarrelAttachment.Zetco},
            RailDevices={0,(int)UnderbarrelAttachment.TacticalLaser,(int)UnderbarrelAttachment.Flashlight}, Integral={1};
        static int[] FittingList(WeaponId id,int slot)
        {
            bool pistol=LoadoutSlotRules.IsPistolWeapon(id);
            if(slot==1)return id==WeaponId.Chigurh?Integral:Barrel;
            if(slot==2)return pistol?Array.Empty<int>():Grips;
            if(slot==3)return RailDevices;
            return pistol?PistolSight:id is WeaponId.SR7 or WeaponId.Oryx ? ScopeSight:LongSight;
        }
        static string SlotTitle(int i)=>i switch{
            0=>L("瞄具","OPTIC"),1=>L("枪口","MUZZLE"),2=>L("前握把","FOREGRIP"),_=>L("战术配件","TACTICAL")};
        static int PartValue(WeaponAttachmentConfig c,int i)=>i switch{
            0=>(int)c.Optic,1=>(int)c.Muzzle,2=>(int)c.Underbarrel,_=>(int)c.SideRail};
        static string ArtKey(WeaponId id,int slot,int part)
        {
            if(slot is 2 or 3)return part==0?null:((UnderbarrelAttachment)part).ToString();
            if(slot==1)return part==2?"Brake":part==0?null:id is WeaponId.M4A1 or WeaponId.MG55 or WeaponId.SR7?"TR15":"MCS";
            bool scope=id is WeaponId.Oryx or WeaponId.SR7;
            bool pistol=LoadoutSlotRules.IsPistolWeapon(id);
            return (OpticAttachment)part switch{
                OpticAttachment.IronSights=>"Iron",OpticAttachment.MicroReflex=>pistol?"Reflex":"Micro",
                OpticAttachment.Dual=>scope?"Twin":"Dual",OpticAttachment.Phantom=>"Phantom",
                OpticAttachment.Default=>scope?"DMCO":pistol||id is WeaponId.Chigurh or WeaponId.M870?"Iron":id==WeaponId.MP7?"Micro":"Holo",
                _=>"Holo"
            };
        }
        static string PartTitle(WeaponId id,int slot,int part)
        {
            if(slot is 2 or 3)return part==0?L("未安装","Empty"):TacOpsLoc.GetUnderbarrelAttachmentName((UnderbarrelAttachment)part);
            if(slot==1)return id==WeaponId.Chigurh?L("一体消音","Integral"):part==0?L("原厂枪口","Standard"):TacOpsLoc.GetMuzzleAttachmentName((MuzzleAttachment)part);
            if(part==0)return ArtKey(id,0,0) switch{
                "DMCO"=>L("原厂 DMCO","Stock DMCO"),"Iron"=>L("原厂机瞄","Stock irons"),"Micro"=>L("原厂红点","Stock dot"),_=>L("原厂全息","Stock holo")};
            return TacOpsLoc.GetOpticAttachmentName((OpticAttachment)part);
        }
        static string Category(WeaponId id)=> id switch{
            WeaponId.M1911=>L("手枪","Pistol"),WeaponId.HC50=>L("左轮手枪","Revolver"),
            WeaponId.M870 or WeaponId.Chigurh=>L("霰弹枪","Shotgun"),WeaponId.MP7=>L("冲锋枪","Submachine gun"),
            WeaponId.MG55=>L("机枪","Machine gun"),WeaponId.Oryx=>L("狙击步枪","Sniper rifle"),
            WeaponId.SR7=>L("精确射手步枪","Marksman rifle"),_=>L("突击步枪","Assault rifle")
        };
        TMP_Text BenchText(Transform p,string str,float x,float y,float w,float h,float size,Color c,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
        {
            return Fit(EncoreUI.Type(p,benchFont,str,x,y,w,h,size,c,align),size,size*.72f);
        }
        static RawImage Plate(Transform p,float x,float y,float w,float h)
        {
            var img=EncoreUI.Rect(p,"Model",x,y,w,h).gameObject.AddComponent<RawImage>();
            img.raycastTarget=false;
            return img;
        }
        sealed class BenchCard
        {
            public Image surface, edge;
            public GameObject tint;
            public TMP_Text title,slot;
            public RawImage image;
            public Button button;
            public EncoreHover hover;
            public MaskableGraphic mark;
            public int code;
            public void Focus(bool active)
            {
                edge.enabled=active;
                title.color=active?Gold:Frost;
                surface.color=Color.clear;
                tint.SetActive(active);
            }
            public void Part(WeaponId id,int category,int value,bool active)
            {
                string key=ArtKey(id,category,value);
                title.text=PartTitle(id,category,value);
                code=value;
                image.texture=key==null?null:Resources.Load<Texture2D>("TacticalFPS/Workshop/"+key);
                image.enabled=image.texture;
                mark.enabled=!image.enabled;
                Focus(active);
            }
        }

        static BenchTrace Glyph(Transform p,string name,float x,float y,float w,float h, BenchTrace.Kind kind,Color tint)
        {
            var glyph=EncoreUI.Rect(p,name,x,y,w,h).gameObject.AddComponent<BenchTrace>();
            glyph.raycastTarget=false;glyph.shape=kind;glyph.color=tint;
            return glyph;
        }
        BenchCard MakeCard(Transform parent,string name,float x,float y,float w,float h,bool mount,UnityEngine.Events.UnityAction action)
        {
            var b=new BenchCard();
            b.surface=Box(parent,name,x,y,w,h,BenchGlass);
            var t=b.surface.transform;
            b.button=Press(b.surface,action,true);
            b.hover=t.GetComponent<EncoreHover>();
            var glow=EncoreUI.Rect(t,"Tint",0,0,w,h);
            b.tint=glow.gameObject;
            if(mount)Shade(glow,true,RGB(0x879B45,.14f),RGB(0xBCD272,.015f));
            else Shade(glow,false,RGB(0xA2CF60,0),RGB(0x889E42,.16f),.4f,.16f);
            if(mount){
                b.edge=Box(t,"Selected",0,0,3,h,Gold);
                b.image=Plate(t,4,12,104,65);
                b.slot=BenchText(t,"",118,11,w-155,25,18,BenchMute);
                b.title=BenchText(t,"",118,36,w-154,38,24,Frost);
                b.mark=Icon(t,"plus",45,33,21,21,BenchMute);
                Icon(t,"next",w-32,35,16,16,BenchMute);
            }else{
                b.image=Plate(t,w*.5f-67,0,134,84);
                b.edge=Box(t,"Selected",0,h-3,w,3,Gold);
                b.title=BenchText(t,"",7,h-46,w-14,34,21,Frost,TextAlignmentOptions.Center);
                b.mark=Icon(t,"plus",w*.5f-11,32,22,22,BenchMute);
            }
            if(benchPhoto)b.image.material=benchPhoto;
            return b;
        }

        void WorkshopHeader()
        {
            Box(bench,"HeaderRule",64,91,1792,1,Rule);
            var back=Box(bench,"Back",42,14,72,64,Color.clear);
            Press(back,()=>{if(benchEdit>=0)OpenRail(-1);else OnReturnToTitleClicked();});
            Icon(back.transform,"prev",21,17,30,30,Frost);
            benchBack=BenchText(bench,"",124,13,440,66,31,Frost);

            for(int n=0;n<knifeOptions.Length;n++){
                bool claw=n==1;
                var card=knifeOptions[n]=new BenchCard();
                card.surface=Box(bench,claw?"Karambit":"Balisong",1126+n*175,12,168,66,Color.clear);
                card.button=Press(card.surface,()=>{KnifeSelection.SelectedKarambit=claw;RefreshKnifeSelection();});
                var t=card.surface.transform;
                card.mark=Glyph(t,"Blade",11,13,48,40,claw?BenchTrace.Kind.Claw:BenchTrace.Kind.Butterfly,Frost);
                card.title=BenchText(t,"",67,0,101,66,21,Frost);
            }
            Box(bench,"Divider",1492,31,1,30,Rule);
            benchReticle=BenchText(bench,"",1504,16,132,60,19,BenchMute,TextAlignmentOptions.MidlineRight);
            for(int n=0;n<4;n++){
                var tint=_workshopReticleBgs[n];
                var b=Box(bench,"Reticle"+n,1658+n*51,20,48,52,Color.clear);
                Press(b,()=>tint.GetComponent<Button>().onClick.Invoke(),true);
                var dot=tint.transform.Find("SwatchDot").GetComponent<Image>();
                Glyph(b.transform,"Tint",11,13,26,26,BenchTrace.Kind.Dot,dot.color);
                benchColors[n]=Glyph(b.transform,"Chosen",5,7,38,38,BenchTrace.Kind.Ring,Frost);
            }
        }

        void LayoutWorkshop()
        {
            var parent=_loadoutScreen.Root.transform;
            if(bench || !_eightWeaponLoadoutRoot || !_loadout3DPreviewImage)return;
            var legacy=parent.Find("LoadoutCard");
            if(!legacy)return;
            benchFont=_inspectTitleText.font;
            legacy.gameObject.SetActive(false);
            var background=Plate(parent,0,0,1,1);
            Fill(background.rectTransform);
            benchPhoto=background.gameObject.AddComponent<BenchStudio>().Create(background);
            bench=Center(parent,"Gunsmith");
            var raw=_loadout3DPreviewImage.rectTransform;
            raw.SetParent(bench,false);
            // Crop the empty render margins. Zoom and drag stay inside the turntable.
            At(raw,424,94,1468,611);
            _loadout3DPreviewImage.uvRect=new UnityEngine.Rect((424-StageX)/1920f,1f-(705-StageY)/720f,1468f/1920f,611f/720f);
            if(_inspectSilhouette){
                var fallback=_inspectSilhouette.rectTransform;fallback.SetParent(bench,false);
                At(fallback,StageX+417,230,1086,344);_inspectSilhouette.preserveAspect=true;
            }

            WorkshopHeader();
            Box(bench,"ClassAccent",66,157,29,3,Gold);
            benchClass=BenchText(bench,"",110,138,550,40,21,Soft);
            benchTitle=BenchText(bench,"",61,172,350,89,69,Frost);
            leader=Glyph(bench,"Anchor",0,0,1920,1080,BenchTrace.Kind.Leader,Frost);
            leader.enabled=false;
            for(int i=0;i<mounts.Length;i++){
                int index=i;
                var b=mounts[i]=MakeCard(bench,"Mount"+i,64,289+96*i,345,88,true,()=>OpenRail(benchEdit==index?-1:index));
                if(i!=0)Box(b.surface.transform,"Separator",0,-4,345,1,Rule);
            }
            benchMouse=Icon(bench,"mouse",1456,657,25,25,BenchMute);
            benchTools=BenchText(bench,"",1489,650,365,40,19,BenchMute,TextAlignmentOptions.MidlineRight);
            LayoutArmoryRack();
            LayoutBenchFooter();
            RefreshEightWeaponLoadoutVisuals();
        }

        void LayoutArmoryRack()
        {
            Box(bench,"Deck",-1920,710,5760,1450,RGB(0x080E14,.82f));
            Box(bench,"Horizon",64,710,1792,1,Rule);
            rack=EncoreUI.Rect(bench,"Firearms",64,DeckY,1792,140);
            choices=EncoreUI.Rect(bench,"Fittings",64,DeckY,1792,140);
            benchPrimary=BenchText(rack,"",0,-58,600,52,22,Soft);
            benchSide=BenchText(rack,"",1456,-58,336,52,22,Soft);
            Box(rack,"Divider",1432,-39,1,169,Rule);
            int rifles=0,pistols=0;
            for(int i=0;i<weapons.Length;i++){
                var id=_loadoutWeaponButtons[i].WeaponId;
                bool side=LoadoutSlotRules.IsPistolWeapon(id);
                float x=side?1456+172*pistols++:177*rifles++,w=side?164:169;
                var tile=weapons[i]=MakeCard(rack,"Equip_"+id,x,0,w,135,false,()=>{
                    TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick,.68f);
                    SelectPrimaryWeapon(id);
                });
                tile.title.text=TacOpsWeaponPresets.GetShortTag(id);
                tile.image.texture=Portrait(id)?.texture;
                At(tile.image.transform,3,20,w-6,(w-6)*.3125f);
                tile.mark.enabled=false;
                tile.mark=Glyph(tile.surface.transform,"Equipped",w-28,7,20,20,BenchTrace.Kind.Check,Gold);
            }
            var close=Box(choices,"All guns",0,-58,167,51,Color.clear);
            Press(close,()=>OpenRail(-1));Icon(close.transform,"prev",0,14,23,23,Frost);
            benchClose=BenchText(close.transform,"",30,0,130,51,20,Frost);
            Box(choices,"Divider",184,-45,1,24,Rule);
            benchSlot=BenchText(choices,"",212,-58,840,51,22,Gold);
            for(int n=0;n<options.Length;n++){
                int i=n;
                options[i]=MakeCard(choices,"Part"+i,256*i,0,246,135,false,()=>ChooseFitting(options[i].code));
            }
        }

        void LayoutBenchFooter()
        {
            Box(bench,"FooterRule",64,943,1792,1,Rule);
            var panel=_eightWeaponLoadoutRoot.transform.Find("WeaponInspectorCard");
            for(int n=0;n<4;n++){
                var slot=EncoreUI.Rect(bench,"Performance"+n,64+n*291,972,248,80);
                void Adopt(Transform v,float x,float y,float width,float height){v.SetParent(slot,false);At(v,x,y,width,height);}
                var caption=_inspectStatLabels[n];
                Adopt(caption.transform,0,0,149,40);Fit(caption,19);caption.color=Soft;
                var value=_inspectStatValues[n];
                Adopt(value.transform,143,0,105,40);Fit(value,22);value.color=Frost;
                var track=panel.Find("Track_"+n);
                Adopt(track,0,51,248,4);
                Flat(track.GetComponent<Image>(),RGB(0x2A3740));
                Flat(_inspectStatFills[n].GetComponent<Image>(),Frost);
                var delta=benchDeltas[n]=Box(track,"Delta",0,0,0,0,Soft);
                delta.enabled=false;
            }
            var save=Box(bench,"Save",1292,973,240,72,RGB(0x7D96A7,.055f));
            benchSave=BenchText(save.transform,"",0,0,240,72,22,Frost,TextAlignmentOptions.Center);
            Press(save,OnSaveLoadoutAndBackClicked,true);
            var deploy=Box(bench,"Deploy",1552,973,304,72,Gold);
            benchDeploy=BenchText(deploy.transform,"",0,0,274,72,25,Ink,TextAlignmentOptions.Center);
            Icon(deploy.transform,"next",249,23,26,26,Ink);
            Press(deploy,OnDeployClicked,true);
        }
        void RefreshKnifeSelection()
        {
            knifeOptions[0].title.text=L("蝴蝶刀","Butterfly");
            knifeOptions[1].title.text=L("爪刀","Karambit");
            for(int i=0;i<knifeOptions.Length;i++){
                var card=knifeOptions[i];
                card.mark.color=card.title.color=KnifeSelection.SelectedKarambit==(i==1)?Gold:BenchMute;
            }
        }
        void ChooseFitting(int value)
        {
            if(benchEdit<0)return;
            var w=lastInspect;
            var list=FittingList(w,benchEdit);
            int index=Array.IndexOf(list,value);
            if(index<0)return;
            int before=Array.IndexOf(list,PartValue(_loadout.GetAttachmentsFor(w),benchEdit));
            if(before==index)return;
            CycleInspectedWeaponAttachment(benchEdit,index-Mathf.Max(0,before));
        }
        void OpenRail(int slot)
        {
            if(slot>=0 && FittingList(lastInspect,slot).Length<=1)return;
            benchEdit=slot;
            TacOpsServices.Audio?.PlayUI(SoundEventId.UiClick,.65f);
            DrawBench(lastInspect,_loadout.GetAttachmentsFor(lastInspect));
        }
        void DrawBench(WeaponId id, WeaponAttachmentConfig cfg)
        {
            if(!bench)return;
            if(id!=lastInspect){lastInspect=id;benchEdit=-1;}
            benchBack.text=L("武器配装","GUNSMITH");
            RefreshKnifeSelection();
            benchReticle.text=L("准星颜色","Reticle");
            benchSave.text=L("保存并返回","Save and exit");
            benchDeploy.text=L("开始对局","Deploy");
            string model=TacOpsWeaponPresets.GetCleanDisplayName(id);
            int split=model.Length>15?model.IndexOf(' '):-1;
            benchClass.text=split>0 ? Category(id)+"   /   "+model.Substring(0,split) : Category(id);
            benchTitle.text=split>0 ? model.Substring(split+1) : model;
            benchPrimary.text=L("主武器","PRIMARY");
            benchSide.text=L("副武器","SIDEARM");
            benchTools.text=L("拖动旋转       滚轮缩放       双击复位","Drag to rotate     Scroll to zoom     Double-click to reset");
            At(benchMouse.transform,TacOpsLoc.IsChinese?1518:1451,656,26,26);
            for(int i=0;i<4;i++)benchColors[i].enabled=_loadout.ReticleColor==(i switch{
                0=>ReticleColorOption.Amber,1=>ReticleColorOption.Crimson,2=>ReticleColorOption.Cyan,_=>ReticleColorOption.Green});
            int row=0;
            for(int i=0;i<mounts.Length;i++){
                var b=mounts[i];
                int count=FittingList(id,i).Length;
                b.surface.gameObject.SetActive(count>0);
                if(count==0)continue;
                At(b.surface.transform,64,289+96*row++,345,88);
                b.Part(id,i,PartValue(cfg,i),benchEdit==i);
                b.slot.text=SlotTitle(i);
                b.button.interactable=count>1;
                b.surface.transform.Find("next").gameObject.SetActive(count>1);
            }
            rack.gameObject.SetActive(benchEdit<0);
            choices.gameObject.SetActive(benchEdit>=0);
            if(benchEdit<0){
                for(int i=0;i<weapons.Length;i++){
                    var w=_loadoutWeaponButtons[i].WeaponId;
                    var b=weapons[i];
                    bool focus=w==id;
                    b.Focus(focus);
                    b.mark.enabled=w==_loadout.PrimaryWeapon||w==_loadout.SecondaryWeapon;
                    b.mark.color=focus?Gold:Soft;
                }
            }else{
                var list=FittingList(id,benchEdit);
                int selected=PartValue(cfg,benchEdit);
                benchClose.text=L("返回武器","Weapons");
                benchSlot.text=SlotTitle(benchEdit);
                for(int i=0;i<options.Length;i++){
                    var b=options[i];
                    b.surface.gameObject.SetActive(i<list.Length);
                    if(i<list.Length){
                        b.Part(id,benchEdit,list[i],list[i]==selected);
                        At(b.surface.transform,(1792-256*list.Length)*.5f+5+i*256,0,246,135);
                    }
                }
            }
        }

        void BenchStat(int i,float value,float stock)
        {
            var delta=benchDeltas[i];
            float start=Mathf.Min(value,stock),end=Mathf.Max(value,stock);
            var fill=_inspectStatFills[i];
            fill.anchorMax=new Vector2(start,1);
            fill.GetComponent<Image>().color=RGB(0xD4DFE6);
            delta.rectTransform.anchorMin=new Vector2(start,0);
            delta.rectTransform.anchorMax=new Vector2(end,1);
            delta.color=value>stock?RGB(0x6DDEBA):RGB(0xF98278);
            delta.enabled=end-start>=.005f;
        }

        void UpdateBench()
        {
            if(!bench||!bench.gameObject.activeInHierarchy)return;
            var rect=((RectTransform)bench.parent).rect;
            float scale=Mathf.Min(rect.width/1920,rect.height/1080);
            if(scale>0 && Mathf.Abs(bench.localScale.x-scale)>.0001f)bench.localScale=new Vector3(scale,scale,1);
            int focus=benchEdit;
            for(int i=0;i<mounts.Length;i++){
                var card=mounts[i];
                if(card.button.isActiveAndEnabled && card.hover.Hovered && card.button.interactable){focus=i;break;}
            }
            if(focus<0 || !_loadoutPreviewStage || !_loadoutPreviewStage.ProjectFitting(focus,out var uv)){
                leader.enabled=false;
                return;
            }
            var pin=new Vector2(StageX+1920*uv.x,StageY+720*uv.y);
            var row=mounts[focus].surface.rectTransform;
            var start=new Vector2(row.anchoredPosition.x+row.rect.width,-row.anchoredPosition.y+row.rect.height/2);
            leader.enabled=pin.x>start.x+36 && pin.x<1878 && pin.y>107 && pin.y<688;
            if(leader.enabled)leader.Set(start,pin,focus==benchEdit);
        }
    }
}
