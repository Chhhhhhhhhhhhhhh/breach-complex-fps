using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TacOps.Contracts;
using TacOps.Core;
using static TacOps.UI.EncoreDesign;
using static TacOps.UI.EncoreUI;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        RectTransform weatherPanel;
        TMP_Text weatherEnabledLabel, weatherState, weatherModeLabel, weatherHeading, weatherSummary, weatherKeys;
        Image weatherTrack, weatherThumb;
        CanvasGroup weatherChoices;
        readonly Image[] modeOptions = new Image[2];
        readonly TMP_Text[] modeNames = new TMP_Text[2];
        readonly TMP_Text[] climateNames = new TMP_Text[EncoreWeather.Count];
        readonly Image[] climateLines = new Image[EncoreWeather.Count];
        readonly EncoreMark[] climateSymbols = new EncoreMark[EncoreWeather.Count];

        void BuildWeatherSettings(Transform card,TMP_FontAsset font)
        {
            weatherPanel=Rect(card,"WeatherSettings",38,100,1144,700);
            TMP_Text Label(Transform parent,float x,float y,float w,float h,float size,
                TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
                => Fit(Type(parent,font,"",x,y,w,h,size,Frost,align),size,size*.82f);

            var toggle=Box(weatherPanel,"EnableWeather",0,8,490,86,Slate);
            Press(toggle,ToggleWeather);
            weatherEnabledLabel=Label(toggle.transform,26,0,248,86,24);
            weatherState=Label(toggle.transform,282,0,89,86,22,End);
            weatherTrack=Box(toggle.transform,"Switch",392,28,70,30,Gold);
            weatherThumb=Box(weatherTrack.transform,"Thumb",44,4,22,22,Ink);

            weatherChoices=Rect(weatherPanel,"WeatherChoices",0,0,1144,700).gameObject.AddComponent<CanvasGroup>();
            weatherModeLabel=Label(weatherChoices.transform,528,8,201,86,23);
            for(int i=0;i<2;i++)
            {
                int index=i;
                var option=Box(weatherChoices.transform,i==0?"RandomWeather":"FixedWeather",744+i*204,18,196,66,Slate);
                modeOptions[i]=option;
                modeNames[i]=Label(option.transform,8,0,180,66,22,Middle);
                Press(option,()=>SetWeatherMode(index==0));
            }
            Box(weatherPanel,"Rule",0,124,1144,1,Rule);
            weatherHeading=Label(weatherPanel,0,140,324,54,26);
            weatherHeading.fontStyle=FontStyles.Bold;
            weatherSummary=Label(weatherPanel,332,140,812,54,20,End);
            weatherSummary.color=Soft;

            string[] glyphs={"dusk","sun","rain","cloud","mist","storm","snow","dawn"};
            int[] tints={0x855B54,0x316581,0x395A6C,0x586976,0x61797B,0x464C75,0x547896,0x866850};
            for(int i=0;i<EncoreWeather.Count;i++)
            {
                int index=i;
                float x=(i%4)*289,y=212+(i/4)*193;
                var tile=Box(weatherChoices.transform,"Weather"+i,x,y,277,181,Slate);
                Shade(tile.transform,false,RGB(tints[i]),RGB(0x142126),.42f,.32f);
                climateSymbols[i]=Icon(tile.transform,glyphs[i],108.5f,30,60,60,Frost);
                var number=Label(tile.transform,17,9,47,38,18);
                number.text=(i+1).ToString();
                number.color=Frost;
                climateNames[i]=Label(tile.transform,12,101,253,60,24,Middle);
                climateLines[i]=Box(tile.transform,"Selection",0,176,277,5,Gold);
                Press(tile,()=>PickWeather(index));
            }
            weatherKeys=Label(weatherPanel,0,610,1144,62,19);
            weatherKeys.color=Soft;
        }

        void RefreshWeatherSettings()
        {
            if(!weatherPanel) return;
            if(_activeSettingsTab!=(int)SettingsPage.Weather)return;
            bool on=EncoreWeather.Enabled, random=EncoreWeather.Randomize;
            weatherEnabledLabel.text=L("启用天气","Enable weather");
            weatherState.text=on?L("开","On"):L("关","Off");
            weatherState.color=on?Gold:Soft;
            weatherTrack.color=on?Gold:RGB(0x546368);
            weatherThumb.rectTransform.anchoredPosition=new Vector2(on?44:4,-4);
            weatherChoices.interactable=weatherChoices.blocksRaycasts=on;
            weatherChoices.alpha=on?1:.46f;
            weatherModeLabel.text=L("天气模式","Weather mode");
            modeNames[0].text=L("随机","Random");
            modeNames[1].text=L("固定","Fixed");
            for(int i=0;i<2;i++)
            {
                bool active=(i==0)==random;
                modeOptions[i].color=active?Gold:Slate;
                modeNames[i].color=active?Ink:Frost;
            }
            weatherHeading.text=L("固定天气","Fixed weather");
            weatherSummary.text=!on?L("关闭后保持晴天，重新开启时恢复原设置。","Clear skies. Turn weather on to restore your previous settings.") :
                random?L("选择下方任一天气即可切换为固定模式。","Choose a preset below to switch to fixed weather.") :
                L("地图原景会保留每张地图的特色光照和天气。","Signature uses each map’s own lighting and weather.");
            int preset=EncoreWeather.Fixed;
            for(int i=0;i<EncoreWeather.Count;i++)
            {
                bool active=on&&!random&&preset==i;
                climateNames[i].text=EncoreWeather.Name(i,!TacOpsLoc.IsChinese);
                climateNames[i].color=climateSymbols[i].color=active?Gold:Frost;
                climateLines[i].enabled=active;
            }
            weatherKeys.text=on?L("E   开关天气        R   切换模式        1–8   选择天气",
                "E   Toggle weather        R   Change mode        1–8   Select weather"):
                L("E   启用天气","E   Enable weather");
        }

        void SetWeatherMode(bool random)
        {
            if(!EncoreWeather.Enabled) return;
            EncoreWeather.Randomize=random;
            RefreshWeatherSettings();
        }

        void ToggleWeather()
        {
            EncoreWeather.Enabled=!EncoreWeather.Enabled;
            RefreshWeatherSettings();
        }

        void PickWeather(int preset)
        {
            if(!EncoreWeather.Enabled) return;
            EncoreWeather.Fixed=preset;
            EncoreWeather.Randomize=false;
            RefreshWeatherSettings();
        }

        void TickSettingsKeys(Keyboard kb)
        {
            if(!weatherPanel || kb.escapeKey.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame) return;
            if(kb.tabKey.wasPressedThisFrame)
            {
                SwitchSettingsTab((_activeSettingsTab+(kb.shiftKey.isPressed?PageCount-1:1))%PageCount);
                return;
            }
            if(_activeSettingsTab!=(int)SettingsPage.Weather) return;
            if(kb.eKey.wasPressedThisFrame) ToggleWeather();
            else if(kb.rKey.wasPressedThisFrame) SetWeatherMode(!EncoreWeather.Randomize);
            else for(int i=0;i<EncoreWeather.Count;i++)
            {
                if(!kb[(Key)((int)Key.Digit1+i)].wasPressedThisFrame &&
                   !kb[(Key)((int)Key.Numpad1+i)].wasPressedThisFrame) continue;
                PickWeather(i);
                break;
            }
        }
    }
}
