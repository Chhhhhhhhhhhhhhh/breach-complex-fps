using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TacOps.Contracts;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        enum SettingsPage { Video, Controls, Bindings, Reticle, Audio, Weather, System, Count }
        const int PageCount = (int)SettingsPage.Count;
        const int ContentX = 352, ContentY = 106, PageWidth = 1144;
        readonly RectTransform[] settingsPages = new RectTransform[PageCount];
        readonly TMP_Text[] pageNames = new TMP_Text[PageCount];
        readonly Image[] pageTiles = new Image[PageCount];
        readonly Image[] pageBars = new Image[PageCount];
        readonly EncoreMark[] pageIcons = new EncoreMark[PageCount];
        readonly List<(TMP_Text label,string zh,string en)> sectionLabels = new();
        readonly List<(Toggle toggle,Image track,Image thumb)> switches = new();
        readonly List<(Toggle toggle,Image hold,Image tap)> inputModes = new();
        readonly (Image tile,TMP_Text label)[] shakeChoices = new (Image,TMP_Text)[3];
        TMP_Text markerState;
        Image markerTrack, markerThumb;
        TMP_Text pageHeading, resetQuestion, resetScope;
        Image chineseChoice, englishChoice;
        RectTransform settingsCard, confirmReset;
        bool resetKeysOnly;
        int rebindEndFrame = -1;

        static string CategoryName(SettingsPage page) => page switch
        {
            SettingsPage.Video => L("画面","Graphics"),
            SettingsPage.Controls => L("操控","Controls"),
            SettingsPage.Bindings => L("键位绑定","Keybinds"),
            SettingsPage.Reticle => L("准星与界面","Crosshair & HUD"),
            SettingsPage.Audio => L("音频","Audio"),
            SettingsPage.Weather => L("天气设置","Weather"),
            _ => L("系统","System")
        };

        TMP_Text SettingCaption(Transform parent,string zh,string en,float x,float y,float w,float h,
            float size,Color tint, TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
        {
            var t=Fit(Caption(parent,L(zh,en),x,y,w,h,size,tint,align),size,size*.76f);
            sectionLabels.Add((t,zh,en));
            return t;
        }

        void BuildSettingsPages()
        {
            if(settingsCard || _settingsScreen?.Root==null)return;
            settingsCard=_settingsScreen.Root.transform.Find("SettingsCard") as RectTransform;
            if(!settingsCard)return;
            // At this point scene controls, display options, weather, ambience and
            // update controls all exist. Reuse them so their live bindings survive.
            var card=settingsCard;
            card.sizeDelta=new Vector2(1544,932);
            FitSettingsCard();
            foreach(string name in new[]{"SettingRows","SettingRowsRight","GraphicsPerformanceStrip",
                "DisplayResolutionStrip","SettingsSubtitle","SettingsColumnDivider","SettingsHeaderDivider"})
                card.Find(name)?.gameObject.SetActive(false);

            var rail=Box(card,"Categories",0,0,304,932,RGB(0x0A1115)).rectTransform;
            Box(rail,"Edge",303,0,1,932,Rule);
            Icon(rail,"crest",34,29,51,51,Gold);
            var title=card.Find("SettingsTitle");
            title.SetParent(rail,false);
            At(title,102,18,187,73);
            Fit(title.GetComponent<TMP_Text>(),30,21);
            string[] marks={"monitor","mouse","keyboard","target","sound","cloud","gear"};
            for(int i=0;i<PageCount;i++)
            {
                int index=i;
                var page=(SettingsPage)i;
                var item=Box(rail,"Category"+page,14,128+91*i,276,74,Color.clear);
                pageTiles[i]=item;
                pageBars[i]=Box(item.transform,"Current",0,15,4,44,Gold);
                pageIcons[i]=Icon(item.transform,marks[i],22,21,32,32,Soft);
                pageNames[i]=Fit(Caption(item.transform,"",72,0,195,74,24,Frost),24,18);
                Press(item,()=>SwitchSettingsTab(index));
                settingsPages[i]=Rect(card,page+"Page",ContentX,ContentY,PageWidth,710);
            }
            pageHeading=Caption(card,"",ContentX,17,970,64,36,Frost);
            pageHeading.fontStyle=FontStyles.Bold;
            Box(card,"Top rule",ContentX,92,PageWidth,1,Rule);
            Box(card,"Bottom rule",ContentX,832,PageWidth,1,Rule);
            SettingCaption(rail,"Tab   下一分类","Tab   Next category",36,854,242,48,20,Soft);
            SettingCaption(card,"Shift + Tab   上一分类","Shift + Tab   Previous category",ContentX,854,400,48,19,Soft);
            var save=_settingsApplyButton.transform;
            At(save,1228,852,268,58);
            ButtonText(save,23);
            SettingCaption(card,"Esc","Esc",1115,852,89,58,20,Soft,End);

            var video=settingsPages[(int)SettingsPage.Video];
            Section(video,"显示","Display",0);
            var display=Row(video,"DisplayResolutionStrip/Row_DisplayMode",54,96);
            Options(display,display.GetComponentsInChildren<Button>(true));
            var res=Row(video,"DisplayResolutionStrip/Row_Resolution",154,96);
            PositionButton(res.Find("BtnResPrev"),404,22,66,52);
            PositionButton(res.Find("BtnResNext"),1054,22,66,52);
            At(_resolutionValueLabel.transform,478,0,568,96);
            Fit(_resolutionValueLabel,25,20);
            _resolutionValueLabel.alignment=Middle;
            SliderRow(video,"SettingRows/Row_Fov",254,96);
            Section(video,"渲染与性能","Rendering & performance",400);
            Options(Row(video,"GraphicsPerformanceStrip/Row_GraphicsQuality",454,96),_qualityPresetButtons);
            Options(Row(video,"GraphicsPerformanceStrip/Row_FpsLimit",554,96),_fpsLimitButtons);

            var controls=settingsPages[(int)SettingsPage.Controls];
            Section(controls,"鼠标","Mouse",0);
            SliderRow(controls,"SettingRows/Row_MouseSens",46,72);
            SliderRow(controls,"SettingRows/Row_AdsMult",122,72);
            ToggleRow(controls,"SettingRows/Row_InvertY",198,72);
            Section(controls,"动作与射击","Movement & shooting",286);
            ToggleRow(controls,"SettingRows/Row_ToggleAds",332,72,true);
            ToggleRow(controls,"SettingRows/Row_ToggleCrouch",408,72,true);
            ToggleRow(controls,"SettingRows/Row_ToggleLean",484,72,true);
            ToggleRow(controls,"SettingRows/Row_ShortRmbTacStance",560,72);
            ToggleRow(controls,"SettingRows/Row_AutoReload",636,72);

            var hud=settingsPages[(int)SettingsPage.Reticle];
            CrosshairStrip(hud);
            var style=Row(hud,"SettingRowsRight/Row_CrosshairStyle",168,70);
            Options(style,new[]{_crosshairClassicButton,_crosshairDotButton,_crosshairCompactButton});
            SliderRow(hud,"SettingRowsRight/Row_CrosshairThickness",242,70);
            SliderRow(hud,"SettingRowsRight/Row_CrosshairOpacity",316,70);
            Section(hud,"战斗提示","Combat feedback",398);
            FeedbackRows(hud);
            ToggleRow(hud,"SettingRowsRight/Row_ShowDamageNumbers",576,62);
            ToggleRow(hud,"SettingRowsRight/Row_ShowRadialReload",642,62);

            var audio=settingsPages[(int)SettingsPage.Audio];
            Section(audio,"输出","Output",0);
            SliderRow(audio,"SettingRowsRight/Row_MasterVol",56,110);
            Section(audio,"分项音量","Mix",224);
            SliderRow(audio,"SettingRowsRight/Row_SfxVol",280,110);
            SliderRow(audio,"SettingRowsRight/Row_AmbienceVol",398,110);
            SliderRow(audio,"SettingRowsRight/Row_MusicVol",516,110);

            MountKeybinds(settingsPages[(int)SettingsPage.Bindings]);
            weatherPanel.SetParent(settingsPages[(int)SettingsPage.Weather],false);
            At(weatherPanel,0,0,PageWidth,700);
            MountSystem(settingsPages[(int)SettingsPage.System]);
            BuildResetDialog();
            SwitchSettingsTab(0);
        }

        void FitSettingsCard()
        {
            // The shell scaler uses both dimensions. Very wide viewports have fewer UI units vertically.
            if(!settingsCard || settingsCard.parent is not RectTransform parent)return;
            var bounds=parent.rect;
            var size=settingsCard.sizeDelta;
            float scale=Mathf.Min(1f,Mathf.Min(bounds.width/(size.x+64),bounds.height/(size.y+64)));
            if(scale>0 && !Mathf.Approximately(settingsCard.localScale.x,scale)) Resize(settingsCard,scale);
        }

        void Section(Transform parent,string zh,string en,float y)
        {
            var title=SettingCaption(parent,zh,en,0,y,PageWidth,38,21,Gold);
            title.fontStyle=FontStyles.Bold;
        }

        static void ButtonText(Transform button,float size)
        {
            var label=button.GetComponentInChildren<TMP_Text>(true);
            if(!label)return;
            var r=label.rectTransform;
            Fill(r);
            r.offsetMin=new Vector2(6,1);
            r.offsetMax=new Vector2(-6,-1);
            label.alignment=Middle;
            Fit(label,size,size*.71f);
        }

        static void PositionButton(Transform button,float x,float y,float w,float h)
        {
            At(button,x,y,w,h);
            ButtonText(button,22);
        }

        RectTransform Row(Transform page,string path,float y,float h)
        {
            var row=(RectTransform)settingsCard.Find(path);
            row.SetParent(page,false);
            row.gameObject.SetActive(true);
            At(row,0,y,PageWidth,h);
            var bg=row.GetComponent<Image>();
            Flat(bg,RGB(0x1A242A,.81f));
            if(bg)bg.raycastTarget=false;
            var label=row.Find("Label").GetComponent<TMP_Text>();
            At(label.transform,24,0,362,h);
            label.alignment=TextAlignmentOptions.MidlineLeft;
            Fit(label,23,17);
            label.color=Frost;
            return row;
        }

        static void Options(RectTransform row,Button[] buttons)
        {
            const int gap=8;
            float w=(716f-(buttons.Length-1)*gap)/buttons.Length;
            for(int i=0;i<buttons.Length;i++)
            {
                var b=buttons[i].transform;
                var image=b.GetComponent<Image>();
                if(image)Flat(image,image.color);
                PositionButton(b,404+i*(w+gap),(row.sizeDelta.y-52)*.5f,w,52);
            }
        }

        void SliderRow(Transform page,string path,float y,float height)
        {
            var row=Row(page,path,y,height);
            var track=(RectTransform)row.Find("Slider");
            At(track,404,(height-46)*.5f,598,46);
            var bg=track.Find("Background").GetComponent<Image>();
            Flat(bg,RGB(0x48555D));
            // Leave a large, invisible hit area around the fine rail.
            bg.raycastTarget=false;
            var hit=track.gameObject.AddComponent<Image>();
            hit.color=Color.clear;
            hit.raycastTarget=true;
            foreach(string name in new[]{"Background","FillArea"})
            {
                var line=(RectTransform)track.Find(name);
                line.anchorMin=new Vector2(0,.5f);
                line.anchorMax=new Vector2(1,.5f);
                line.pivot=new Vector2(.5f,.5f);
                line.anchoredPosition=Vector2.zero;
                line.sizeDelta=new Vector2(0,5);
            }
            Flat(track.Find("FillArea/Fill").GetComponent<Image>(),Gold);
            var thumb=(RectTransform)track.Find("HandleSlideArea/Handle");
            thumb.sizeDelta=new Vector2(9,-19);
            var value=row.Find("ValueText").GetComponent<TMP_Text>();
            At(value.transform,1012,0,108,height);
            Fit(value,24,19);
            value.alignment=End;
        }

        void ToggleRow(Transform page,string path,float y,float h,bool mode=false)
        {
            var row=Row(page,path,y,h);
            var native=row.Find("Toggle").GetComponent<Toggle>();
            if(mode)
            {
                native.gameObject.SetActive(false);
                Image Choice(bool tap)
                {
                    var box=Box(row,tap?"ToggleMode":"HoldMode",tap?945:762,(h-46)*.5f,175,46,Slate);
                    SettingCaption(box.transform,tap?"切换":"按住",tap?"Toggle":"Hold",0,0,175,46,21,Frost,Middle);
                    Press(box,()=>native.isOn=tap);
                    return box;
                }
                inputModes.Add((native,Choice(false),Choice(true)));
                return;
            }
            var toggle=native.transform;
            At(toggle,939,(h-50)*.5f,181,50);
            native.transition=Selectable.Transition.None;
            var text=toggle.Find("StateText").GetComponent<TMP_Text>();
            At(text.transform,0,0,92,50);
            Fit(text,21,16);
            text.alignment=End;
            var track=Box(toggle,"Track",111,10,70,30,Slate);
            var thumb=Box(track.transform,"Thumb",4,4,22,22,Frost);
            switches.Add((native,track,thumb));
        }

        void FeedbackRows(Transform page)
        {
            var shake=Box(page,"CameraShake",0,444,PageWidth,62,RGB(0x1A242A,.81f)).transform;
            SettingCaption(shake,"镜头震动","Camera shake",24,0,362,62,23,Frost);
            const float width=700f/3;
            for(int i=0;i<shakeChoices.Length;i++)
            {
                int choice=i;
                var tile=Box(shake,"Choice"+i,404+i*(width+8),6,width,50,Slate);
                string zh=i==0?"标准":i==1?"减弱":"关闭";
                string en=i==0?"Normal":i==1?"Reduced":"Off";
                var label=SettingCaption(tile.transform,zh,en,0,0,width,50,22,Frost,Middle);
                label.fontStyle=FontStyles.Bold;
                shakeChoices[i]=(tile,label);
                Press(tile,()=>SetFeedback(choice,_settings.HideHitmarker));
            }

            var marker=Box(page,"Hitmarker",0,510,PageWidth,62,RGB(0x1A242A,.81f)).transform;
            SettingCaption(marker,"命中标记","Hitmarker",24,0,362,62,23,Frost);
            var button=Box(marker,"Switch",939,6,181,50,Color.clear);
            markerState=Caption(button.transform,"",0,0,92,50,21,Gold,End);
            markerState.fontStyle=FontStyles.Bold;
            markerTrack=Box(button.transform,"Track",111,10,70,30,Slate);
            markerThumb=Box(markerTrack.transform,"Thumb",4,4,22,22,Frost);
            Press(button,()=>SetFeedback(_settings.ShakeReduction,!_settings.HideHitmarker));
        }

        void SetFeedback(int shake,bool hide)
        {
            _settings.ShakeReduction=shake;
            _settings.HideHitmarker=hide;
            SyncSettingsSwitches();
            PushSettingsLive();
            SavePersistedSettings();
        }

        void SyncSettingsSwitches()
        {
            if(markerState)
            {
                for(int i=0;i<shakeChoices.Length;i++)
                {
                    bool active=i==Mathf.Clamp(_settings.ShakeReduction,0,2);
                    shakeChoices[i].tile.color=active?RGB(0x364035):Slate;
                    shakeChoices[i].label.color=active?Gold:Frost;
                }
                bool enabledMarker=!_settings.HideHitmarker;
                markerState.text=enabledMarker?L("开","On"):L("关","Off");
                markerState.color=enabledMarker?Gold:Soft;
                markerTrack.color=enabledMarker?Gold:RGB(0x47555C);
                markerThumb.color=enabledMarker?Ink:Frost;
                markerThumb.rectTransform.anchoredPosition=new Vector2(enabledMarker?44:4,-4);
            }
            foreach(var item in switches)
            {
                bool on=item.toggle.isOn;
                item.toggle.GetComponent<Image>().color=Color.clear;
                item.track.color=on?Gold:RGB(0x47555C);
                item.thumb.color=on?Ink:Frost;
                item.thumb.rectTransform.anchoredPosition=new Vector2(on?44:4,-4);
            }
            foreach(var item in inputModes)
            {
                var active=item.toggle.isOn?item.tap:item.hold;
                var idle=item.toggle.isOn?item.hold:item.tap;
                active.color=Gold;idle.color=Slate;
                active.GetComponentInChildren<TMP_Text>(true).color=Ink;
                idle.GetComponentInChildren<TMP_Text>(true).color=Frost;
            }
        }

        void CrosshairStrip(Transform page)
        {
            var strip=(RectTransform)settingsCard.Find("SettingRowsRight/SettingsCrosshairPreview");
            strip.SetParent(page,false);
            At(strip,0,0,PageWidth,146);
            Flat(strip.GetComponent<Image>(),Slate);
            strip.gameObject.AddComponent<RectMask2D>();
            var scene=Photo(strip,"Range");
            scene.texture=Resources.Load<Texture2D>("Encore/Scene11");
            scene.color=new Color(.54f,.60f,.62f);
            scene.transform.SetAsFirstSibling();
            var center=(RectTransform)strip.Find("PreviewCenter");
            center.anchorMin=center.anchorMax=center.pivot=new Vector2(.5f,.5f);
            center.anchoredPosition=Vector2.zero;
            strip.Find("PreviewSummaryLabel")?.gameObject.SetActive(false);
        }

        void MountKeybinds(Transform page)
        {
            var panel=_settingsKeybindsPanel.transform;
            panel.SetParent(page,false);
            At(panel,0,0,PageWidth,710);
            panel.gameObject.SetActive(true);
            foreach(var heading in new[]{_keybindCoreHeaderText,_keybindTacticalHeaderText})
                Fit(heading,19,15).color=Gold;
            foreach(var row in _keybindRows)
            {
                Fit(row.ActionLabel,20,14);
                Flat(row.ActionLabel.transform.parent.GetComponent<Image>(),RGB(0x1A242A,.81f));
                At(row.KeyPillBg.transform,349,5,196,36);
                At(row.ActionLabel.transform,16,0,323,46);
                ButtonText(row.KeyPillBg.transform,19);
            }
            PositionButton(panel.Find("BtnResetKeybinds"),0,650,300,54);
            PositionButton(panel.Find("BtnKeybindControlsGuide"),844,650,300,54);
        }

        void MountSystem(Transform page)
        {
            Section(page,"语言与更新","Language & updates",0);
            var lang=Row(page,"SettingRows/Row_Language",54,92);
            _languageValueText.gameObject.SetActive(false);
            _languageToggleButton.gameObject.SetActive(false);
            Image LanguageChoice(bool chinese)
            {
                var option=Box(lang,chinese?"Chinese":"English",chinese?656:892,20,228,52,Slate);
                Caption(option.transform,chinese?"简体中文":"English",0,0,228,52,22,Frost,Middle);
                Press(option,()=>{if(TacOpsLoc.IsChinese!=chinese)OnLanguageToggleClicked();},true);
                return option;
            }
            chineseChoice=LanguageChoice(true);
            englishChoice=LanguageChoice(false);

            var updates=autoLabel.transform.parent;
            updates.SetParent(page,false);
            At(updates,0,150,PageWidth,92);
            Flat(updates.GetComponent<Image>(),RGB(0x1A242A,.81f));
            At(autoLabel.transform,24,0,686,92);
            Fit(autoLabel,23,17).alignment=TextAlignmentOptions.MidlineLeft;
            At(autoValue.transform,926,0,106,92);
            Fit(autoValue,21,16).alignment=End;
            At(switchTrack.transform,1052,31,48,22);
            switchTrack.transform.localScale=Vector3.one*1.4f;

            Section(page,"恢复默认","Restore defaults",376);
            var line=Box(page,"ResetOnlySettings",0,430,PageWidth,94,RGB(0x1A242A,.81f));
            SettingCaption(line.transform,"保留自定义键位和自动检查更新偏好","Keeps custom keybinds and automatic update preferences",
                24,0,766,94,22,Frost);
            var reset=_settingsResetButton.transform;
            reset.SetParent(line.transform,false);
            PositionButton(reset,816,21,304,52);
        }

        void BuildResetDialog()
        {
            confirmReset=Box(settingsCard,"ConfirmReset",0,0,1544,932,RGB(0x03070B,.88f)).rectTransform;
            confirmReset.GetComponent<Image>().raycastTarget=true;
            var prompt=Box(confirmReset,"Dialog",352,312,840,308,RGB(0x19242C)).transform;
            resetQuestion=Fit(Caption(prompt,"",46,34,748,60,33,Frost),33,24);
            resetQuestion.fontStyle=FontStyles.Bold;
            resetScope=Fit(Caption(prompt,"",46,97,748,54,22,Soft),22,16);
            var cancel=Box(prompt,"Cancel",368,206,204,58,RGB(0x36464F));
            SettingCaption(cancel.transform,"取消","Cancel",0,0,204,58,22,Frost,Middle);
            Press(cancel,DismissReset);
            var yes=Box(prompt,"Confirm",590,206,204,58,Gold);
            SettingCaption(yes.transform,"确认恢复","Restore",0,0,204,58,22,Ink,Middle);
            Press(yes,()=>{
                DismissReset();
                if(resetKeysOnly)OnResetAllKeybindsClicked();
                else OnResetSettingsClicked();
            });
            DismissReset();
        }

        void ShowReset(bool keysOnly)
        {
            CancelActiveKeybindCapture();
            resetKeysOnly=keysOnly;
            resetQuestion.text=keysOnly?L("恢复默认键位？","Restore default keybinds?"):L("恢复默认设置？","Restore default settings?");
            resetScope.text=keysOnly?L("所有自定义键位将被重置，其他设置保持不变。","This clears custom keybinds and keeps other settings."):
                L("重置游戏和天气设置，保留键位和自动检查更新偏好。","Reset game and weather settings. Keep keybinds and update preferences.");
            confirmReset.gameObject.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        void DismissReset()
        {
            if(confirmReset)confirmReset.gameObject.SetActive(false);
        }

        void SwitchSettingsTab(int index)
        {
            if(!settingsCard)return;
            if(_activeRebindingAction!=null)CancelActiveKeybindCapture();
            DismissReset();
            _activeSettingsTab=Mathf.Clamp(index,0,PageCount-1);
            for(int i=0;i<PageCount;i++)settingsPages[i].gameObject.SetActive(i==_activeSettingsTab);
            RefreshSettingsPages();
            if(_activeSettingsTab==(int)SettingsPage.Bindings)RefreshKeybindButtonLabels();
        }

        void RefreshSettingsPages()
        {
            if(!settingsCard)return;
            pageHeading.text=CategoryName((SettingsPage)_activeSettingsTab);
            for(int i=0;i<PageCount;i++)
            {
                bool active=i==_activeSettingsTab;
                pageNames[i].text=CategoryName((SettingsPage)i);
                pageIcons[i].color=pageNames[i].color=active?Gold:Soft;
                pageTiles[i].color=active?RGB(0x28362C):RGB(0x111B20);
                pageBars[i].enabled=active;
            }
            foreach(var item in sectionLabels)item.label.text=L(item.zh,item.en);
            chineseChoice.color=TacOpsLoc.IsChinese?Gold:Slate;
            englishChoice.color=TacOpsLoc.IsChinese?Slate:Gold;
            chineseChoice.GetComponentInChildren<TMP_Text>(true).color=TacOpsLoc.IsChinese?Ink:Frost;
            englishChoice.GetComponentInChildren<TMP_Text>(true).color=TacOpsLoc.IsChinese?Frost:Ink;
            RefreshWeatherSettings();
            RefreshAutoSwitch();
            SyncSettingsSwitches();
        }
    }
}
