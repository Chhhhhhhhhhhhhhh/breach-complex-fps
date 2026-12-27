using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using TacOps.Combat;
using TacOps.Core;
using TacOps.Contracts;
using static TacOps.UI.EncoreUI;
using static TacOps.UI.EncoreDesign;
using Match = TacOps.Contracts.TacOpsMatchSettings;

namespace TacOps.UI
{
    public sealed partial class TacOpsShellController
    {
        const TextAlignmentOptions Middle = TextAlignmentOptions.Midline;
        const TextAlignmentOptions End = TextAlignmentOptions.MidlineRight;
        const string LastMap = "Encore.Map";
        readonly TMP_Text[] navText = new TMP_Text[4], tabText = new TMP_Text[3], labels = new TMP_Text[5],
            values = new TMP_Text[5], maps = new TMP_Text[3], skies = new TMP_Text[3];
        readonly Image[] rules = new Image[5];
        readonly RawImage[] photos = new RawImage[3];
        readonly Texture2D[,] views = new Texture2D[3,3];
        readonly Image[] modeLines=new Image[3], mapLines=new Image[3];
        readonly EncoreMark[] icons=new EncoreMark[3];
        RectTransform home, deck, operatorPlate;
        RawImage backdrop;
        float drift;
        TMP_Text tagline, begin, bestTitle, bestLine, overview, info, help;
        TMP_FontAsset face;
        int region, weather;
        bool pending;
        Camera world;
        UniversalAdditionalCameraData cameraData;
        int previousMask;
        CameraClearFlags previousClear;
        bool covered, previousPost;

        // Once the opaque lobby has finished fading in, leave only the canvas
        // camera to draw. Restore the original camera before the first frame of play.
        void LateUpdate()
        {
            bool hide=home && home.gameObject.activeInHierarchy && backdrop.texture &&
                _titleScreen.Alpha>=.999f && _currentState==GameState.Title && !_isSettingsOpen && !pending;
            if(covered==hide) return;
            if(!hide) { RestoreWorld(); return; }
            world=Camera.main;
            if(!world) return;
            previousMask=world.cullingMask;
            previousClear=world.clearFlags;
            cameraData=world.GetComponent<UniversalAdditionalCameraData>();
            if(cameraData) {previousPost=cameraData.renderPostProcessing;cameraData.renderPostProcessing=false;}
            world.clearFlags=CameraClearFlags.SolidColor;
            world.cullingMask=0;
            covered=true;
        }

        void RestoreWorld()
        {
            if(!covered)return;
            if(world) { world.cullingMask=previousMask;world.clearFlags=previousClear; }
            if(cameraData) cameraData.renderPostProcessing=previousPost;
            covered=false;
        }

        public bool HasModal => _isControlsGuideOpen || _isSettingsOpen || updatePanel;
        string Zone(int i) => i==0 ? L("破坏工坊","Breach House") : i==1 ? L("7号港务货场","Harbor Depot") : L("钢铁杀戮屋","Iron Killhouse");

        TMP_Text Caption(Transform p,string s,float x,float y,float w,float h,float size,Color color,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
            => Type(p,face,s,x,y,w,h,size,color,align);

        void BuildEncoreHome()
        {
            var parent=_titleScreen.Root.transform;
            face=_titleMainText.font;
            var old=parent.Find("TitleLeftRail");
            if (old) old.gameObject.SetActive(false);
            var canvas=parent.GetComponentInParent<CanvasScaler>(true);
            if(canvas) canvas.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            home=Rect(parent,"Encore",0,0,1,1); Fill(home);
            EncoreDesign.Hero(home,1);
            operatorPlate=(RectTransform)home.Find("Operator");
            backdrop=operatorPlate.GetComponent<RawImage>();
            Shade(home,true,RGB(0x04090C,.92f),RGB(0x080F11,0),.35f,.46f);
            Shade(home,false,RGB(0x05090D,.83f),RGB(0x040C0E,0),.23f,1);
            Shade(home,false,RGB(0x050C10,0),RGB(0x04090D,.98f),.52f,.13f);
            deck=Center(home,"Front end");
            var top=Rect(deck,"Navigation",0,16,1920,88);
            Icon(top,"crest",92,16,73,60,Gold);
            LanNav(top);
            UpdateNav(top);
            var brand=Caption(top,"ENCORE",193,17,212,55,25,Frost);
            brand.characterSpacing=12;
            string[] symbols={"case","gear","world","exit"};
            for(int j=0;j<4;j++)
            {
                int i=j;
                var item=Box(top,"Menu"+j,1142+177*j,14,162,60,Color.clear);
                Icon(item.transform,symbols[j],11,18,24,24,Frost);
                navText[j]=Fit(Caption(item.transform,"",50,0,111,60,21,Frost),21);
                Press(item,()=>{if(i==0) OnOpenLoadoutClicked(); else if(i==1) OnOpenSettingsClicked();
                    else if(i==2) OnLanguageToggleClicked();else OnQuitClicked();});
            }
            var logo=Fit(Caption(deck,"IRON KILLHOUSE",87,157,772,127,112,Frost),112);
            logo.characterSpacing=-1.7f;logo.fontStyle=FontStyles.Bold;
            for(int j=0;j<3;j++)
            {
                int i=j;
                var bg=Box(deck,"Mode"+j,94+j*202,320,190,62,Color.clear);

                tabText[j]=Fit(Caption(bg.transform,"",0,0,190,60,28,Frost),28);
                modeLines[j]=Box(bg.transform,"Selected",0,58,49,3,Gold);
                Press(bg,()=>PickMode(i),true);
            }
            tagline=Fit(Caption(deck,"",95,396,665,42,20,Soft),20);
            for(int j=0;j<5;j++)
            {
                int i=j;
                var row=Box(deck,"Rule"+j,94,479+j*64,580,64,Color.clear);
                rules[j]=row;
                labels[j]=Caption(row.transform,"",0,0,210,64,22,Soft);
                values[j]=Fit(Caption(row.transform,"",274,0,244,64,24,Frost,Middle),24);
                foreach(int delta in new[]{-1,1})
                {
                    var but=Box(row.transform,"Step"+delta,delta<0?216:522,4,58,56,Color.clear);
                    Icon(but.transform,delta<0?"prev":"next",18,16,23,24,Frost);
                    Press(but,()=>Adjust(i,delta));
                }
                if(j==0)Box(row.transform,"Rule",0,0,580,1.75f,Rule);
            }
            info=Caption(deck,"",95,705,673,102,21,Soft);
            var play=Box(deck,"Start",95,850,580,95,Gold);
            begin=Caption(play.transform,"",32,0,340,95,32,Ink);
            begin.fontStyle=FontStyles.Bold;
            Caption(play.transform,"ENTER",414,0,95,95,19,RGB(0x36410D),Middle).characterSpacing=4;
            Icon(play.transform,"next",521,33,27,29,Ink);
            Press(play,Deploy,true);
            // Keep the character and central sight line unobstructed. The three map
            // photographs already carry their names, so no second title is needed.
            overview=Fit(Caption(deck,"",958,726,370,48,21,Frost),21,16);
            bestTitle=Caption(deck,"",1000,965,615,50,19,Soft,End);
            bestLine=Fit(Caption(deck,"",1634,965,193,50,21,Frost,End),21);
            for(int j=0;j<3;j++)
            {
                int i=j;
                var t=Box(deck,"Map"+j,958+294*j,797,280,148,Ink);

                var ph=Rect(t.transform,"Photograph",0,0,280,148).gameObject.AddComponent<RawImage>();
                ph.raycastTarget=false;ph.uvRect=new UnityEngine.Rect(0,.03f,1,.94f);photos[j]=ph;
                Shade(ph.transform,false,RGB(0x091316,0),RGB(0x03090D,.98f),.35f,.06f);
                maps[j]=Fit(Caption(t.transform,"",18,90,247,47,23,Frost),23);
                mapLines[j]=Box(t.transform,"Selected",0,144,280,4,Gold);
                Press(t,()=>PickMap(i));
            }
            help=Fit(Caption(deck,"",95,968,784,50,18,Soft),18);
            for(int j=0;j<3;j++)
            {
                int i=j;
                var t=Box(deck,"Sky"+j,1370+155*j,726,146,48,Color.clear);

                skies[j]=Fit(Caption(t.transform,"",49,0,97,48,20,Frost),20);
                icons[j]=Icon(t.transform,new[]{"dusk","sun","rain"}[j],11,12,24,24,Frost);
                Press(t,()=>{weather=i; EncoreAtmosphere.Choose(i); RefreshEncore();});
            }
            string scene=SceneManager.GetActiveScene().name;
            if(!s_UserSelectedMap && _currentState==GameState.Title)
            {
                string saved=PlayerPrefs.GetString(LastMap,scene);
                if(TacOpsMapCatalog.IsSceneLoadable(saved))scene=saved;
            }
            weather=EncoreAtmosphere.Preference;
            region=TacOpsMapCatalog.IsBreachHouse(scene)?0:TacOpsMapCatalog.IsHarborDepot(scene)?1:2;
            _selectedMapScene=scene;
            RefreshEncore();
        }

        void PickMap(int index)
        {
            region=(index+3)%3;
            s_UserSelectedMap=true;
            _selectedMapScene=TacOpsMapCatalog.AllMaps[region].SceneName;
            PlayerPrefs.SetString(LastMap,_selectedMapScene);
            RefreshMapSelectorVisuals();
            RefreshTitlePersonalBest();
            RefreshEncore();
        }

        void PickMode(int mode)
        {
            if(!Match.IsKillhouseClearMode) Match.RememberRules();
            SelectGameMode((GameModeType)(mode%3));
            RefreshEncore();
        }

        void Adjust(int row,int delta)
        {
            if(Match.IsCircuit || (Match.IsKillhouseClearMode && row!=0))return;
            if(row==0) SelectBotDifficulty((BotDifficulty)(((int)Match.Difficulty+delta+4)%4));
            if(row==1) StepBotCount(delta);
            if(row==2) Match.CycleFfaKillTarget(delta);
            if(row==3) Match.CycleFfaTimeLimit(delta);
            if(row==4) SelectWeaponMode(Match.IsFullArsenalUnlocked ? WeaponProgressionMode.EconomyBuy : WeaponProgressionMode.FullArsenalUnlocked);
            Match.RememberRules();
            RefreshEncore();
        }

        void Deploy()
        {
            if (choosing || LanRoom.Current || pending || HasModal || _currentState!=GameState.Title) return;
            pending=true;
            RestoreWorld();
            Match.Remember();
            PlayerPrefs.SetString(LastMap,_selectedMapScene);
            PlayerPrefs.Save();
            var env=FindAnyObjectByType<EncoreAtmosphere>();
            if (env && env.Weather!=weather) env.Apply(weather);
            begin.text=L("正在进入","LOADING");
            OnDeployClicked();
        }

        void RefreshEncore()
        {
            if(!home) return;
            RefreshUpdateLink();
            int mode=(int)Match.GameMode;
            if(lanLink) lanLink.text=L("局域网联机","LAN play");
            navText[0].text=L("配装","Loadout");
            navText[1].text=L("系统设置","Settings");
            navText[2].text=L("ENGLISH","简体中文");
            navText[3].text=L("退出","Quit");
            tabText[0].text=L("自由乱斗","Free-for-all");
            tabText[1].text=L("计时清剿","Timed clear");
            tabText[2].text=L("信标竞速","Circuit");
            skies[0].text=L("夕照","Sundown");
            skies[1].text=L("晴昼","Daylight");
            skies[2].text=L("阵雨","Showers");
            for(int j=0;j<3;j++)
            {
                if(!views[j,weather]) views[j,weather]=Resources.Load<Texture2D>($"Encore/Scene{j}{weather}");
                photos[j].texture=views[j,weather];
                bool chosen=j==region;
                mapLines[j].enabled=chosen;
                maps[j].text=Zone(j);
                maps[j].color=chosen?Gold:Frost;
                photos[j].color=chosen?Color.white:RGB(0xA3AFB5);
                modeLines[j].enabled=mode==j;
                tabText[j].color=mode==j?Gold:Soft;
                icons[j].color=skies[j].color=weather==j?Gold:Soft;
            }
            overview.text=region==0?L("双层工坊    /    近距离穿行","Two floors   /   Close quarters"):
                region==1?L("港口仓库    /    三线货场","Freight hall   /   Three lanes"):L("露天训练场    /    高架步道","Open courtyard   /   Raised walkways");
            bestTitle.text=L("本图个人最佳","PERSONAL BEST");
            bestLine.text=L("暂无记录","No record");
            help.text=L("TAB   切换模式         1–3   选择地图         F1   操作说明","TAB   Mode          1–3   Map          F1   Controls");
            begin.text=mode==2?L("开始竞速","START RUN"):L("开始游戏","DEPLOY");
            tagline.text=mode==0?L("率先达到目标分数，或在时间结束时领先。","Reach the target or lead when the clock expires."):
                mode==1?L("完成四个区域的挑战，保护所有人质。","Complete all four sectors and protect the hostages."):
                L("按顺序穿过八个信标，移动后开始计时。","Cross eight gates in sequence. Move to start the clock.");
            info.gameObject.SetActive(mode!=0);
            for(int j=0;j<5;j++)
            {
                bool option=mode==0 || (mode==1 && j==0);
                rules[j].gameObject.SetActive(mode==0 || j<3);
                for(int n=2;n<4;n++) rules[j].transform.GetChild(n).gameObject.SetActive(option);
                values[j].alignment=option?Middle:End;
                values[j].rectTransform.anchoredPosition=new Vector2(option?274:336,0);
            }
            labels[0].text=L("对手难度","Difficulty");
            values[0].text=Match.Difficulty switch { BotDifficulty.Recruit=>L("新兵","Recruit"), BotDifficulty.Veteran=>L("老兵","Veteran"),BotDifficulty.Elite=>L("精英","Elite"),_=>L("大师","Master") };
            if(mode==0)
            {
                labels[1].text=L("对手数量","Opponents");values[1].text=Match.BotCount==0?L("独自探索","Explore solo"):Match.BotCount.ToString();
                labels[2].text=L("目标分数","Score limit");values[2].text=Match.IsEndlessKills?L("不限","Unlimited"):Match.FfaKillTarget.ToString();
                labels[3].text=L("时间限制","Time limit");values[3].text=Match.IsEndlessTime?L("不限","Unlimited"):(Match.FfaTimeLimitSeconds/60)+L(" 分钟"," min");
                labels[4].text=L("装备规则","Equipment");values[4].text=Match.IsFullArsenalUnlocked?L("全部开放","Full arsenal"):L("经济模式","Economy");
                var score=TacOpsGameLoop.GetMapPersonalBest(_selectedMapScene);
                if(score.HasRecord)bestLine.text=score.BestGrade+"   /   "+score.BestScore+" PTS";
                if(Match.BotCount==0)tagline.text=L("自由探索场地，不生成对手。","Explore the arena without opponents.");
                else if(Match.IsEndlessKills && Match.IsEndlessTime)tagline.text=L("无限制对局。可从暂停菜单离开。","No limits. Leave through the pause menu.");
                else if(Match.IsEndlessKills) tagline.text=L("时间结束时，得分最高的玩家获胜。","Lead when time runs out.");
                else if(Match.IsEndlessTime) tagline.text=L("率先达到目标分数的玩家获胜。","Be the first to reach the target.");
            }
            else if(mode==1)
            {
                GetParPreviewSeconds(_selectedMapScene,out float s,out float a,out float b);
                labels[1].text=L("区域","Sectors"); values[1].text="04";
                labels[2].text=L("评级目标","Time targets"); values[2].text=$"S {s}s   A {a}s   B {b}s";
                info.text=L("以最终用时评定等级。\n误伤人质会增加 5 秒。","Medals are based on adjusted time.\nEach hostage hit adds 5 seconds.");
                var record=TacOpsGameLoop.GetKillhouseClearBest(_selectedMapScene);
                if(record.HasRecord) bestLine.text=record.BestGrade+"   /   "+Clock(record.BestNetTimeSeconds);
            }
            else
            {
                float par=EncoreCircuit.Par(_selectedMapScene);
                labels[0].text=L("检查点","Gates"); values[0].text="08";
                labels[1].text=L("金牌目标","Gold time"); values[1].text=Clock(par);
                labels[2].text=L("个人影子","Best ghost");
                var record=EncoreCircuit.Read(_selectedMapScene);
                values[2].text=record==null?L("完赛后解锁","Finish to unlock"):L("已开启","On");
                if(record!=null)bestLine.text=Clock(record.time);
                info.text=L("沿蓝线找到下一个信标。\n橙色光迹会回放你最快一圈的路线。","Follow the blue line to the next gate.\nThe gold trail replays your fastest run.");
            }
            bool recordAvailable=bestLine.text!=L("暂无记录","No record");
            bestTitle.enabled=bestLine.enabled=recordAvailable;
        }

        void TickEncore(Keyboard kb)
        {
            if(!home || _currentState!=GameState.Title || HasModal || pending) return;
            drift+=Mathf.Min(Time.unscaledDeltaTime,.04f);
            if (operatorPlate) operatorPlate.localScale=Vector3.one*(1.002f+.009f*(1-Mathf.Cos(drift*.19f)));
            if(kb==null || _titleScreen.Alpha<.98f) return;
            if(kb.tabKey.wasPressedThisFrame) PickMode((int)Match.GameMode+1);
            else if(kb.leftArrowKey.wasPressedThisFrame) PickMap(region-1);
            else if(kb.rightArrowKey.wasPressedThisFrame) PickMap(region+1);
            else if(kb.digit1Key.wasPressedThisFrame) PickMap(0);
            else if(kb.digit2Key.wasPressedThisFrame) PickMap(1);
            else if(kb.digit3Key.wasPressedThisFrame) PickMap(2);
            else if(kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Deploy();
        }
    }
}
