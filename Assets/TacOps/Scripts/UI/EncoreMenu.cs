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
        const int LowerMapCount=3;
        static int UpperMapCount=>MapCount-LowerMapCount;
        bool RangeSelected=>TacOpsMapCatalog.IsRange(_selectedMapScene);
        static readonly int MapCount=TacOpsMapCatalog.AllMaps.Length;
        const string LastMap = "Encore.Map";
        readonly TMP_Text[] navText = new TMP_Text[4], tabText = new TMP_Text[3], labels = new TMP_Text[5],
            values = new TMP_Text[5], maps = new TMP_Text[MapCount];
        readonly Image[] rules = new Image[5];
        readonly RawImage[] photos = new RawImage[MapCount];
        readonly Texture2D[,] views = new Texture2D[MapCount,3];
        readonly Image[] modeLines=new Image[3], mapLines=new Image[MapCount];
        RectTransform home, deck, operatorPlate;
        RawImage backdrop, mapBackdrop;
        CanvasGroup previewShade;
        readonly EncoreHover[] mapHover=new EncoreHover[MapCount];
        float drift, stillTime, reveal, previewUntil;
        int hoverMap=-1;
        TMP_Text rangeTitle, tagline, begin, bestTitle, bestLine, selectedZone, overview, info, help;
        TMP_FontAsset face;
        int region, photoVariant;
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
            UpdateBench();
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
        string Zone(int i)
        {
            if ((uint)i >= (uint)MapCount) return "";
            var map=TacOpsMapCatalog.AllMaps[i];
            return TacOpsMapCatalog.IsHarborDepot(map.SceneName)
                ? L("7号港务货场","Harbor Depot")
                : L(map.DisplayNameZh,map.DisplayNameEn);
        }

        // The first row holds the port and range. Give both rows the same outer edges.
        static UnityEngine.Rect MapTile(int index,float x,float y,float width,float gap,float height,float step)
        {
            bool upper=index<UpperMapCount;
            int columns=upper?UpperMapCount:LowerMapCount;
            int column=upper?index:index-UpperMapCount;
            float pitch=(width+gap)/columns;
            return new UnityEngine.Rect(x+column*pitch,y+(upper?0:step),pitch-gap,height);
        }

        static UnityEngine.Rect MapCrop(float width,float height)
        {
            float v=height*16f/(width*9f);
            if(v>1) return new UnityEngine.Rect((1-1/v)*.5f,0,1/v,1);
            return new UnityEngine.Rect(0,(1-v)*.5f,1,v);
        }

        void ChangeMapRow()
        {
            bool upper=region<UpperMapCount;
            int from=upper?UpperMapCount:LowerMapCount;
            int to=upper?LowerMapCount:UpperMapCount;
            int col=upper?region:region-UpperMapCount;
            PickMap((upper?UpperMapCount:0)+Mathf.FloorToInt((col+.5f)*to/from));
        }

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
            mapBackdrop=Photo(home,"Map preview");
            mapBackdrop.enabled=false;
            Shade(home,true,RGB(0x04090C,.92f),RGB(0x080F11,0),.35f,.46f);
            Shade(home,false,RGB(0x05090D,.83f),RGB(0x040C0E,0),.23f,1);
            Shade(home,false,RGB(0x050C10,0),RGB(0x04090D,.98f),.52f,.13f);
            // The station roof and the ferry lights pass behind pale labels
            // during map preview. Fade the local contrast with the photo,
            // keeping the operator artwork and centre of the image unchanged.
            var veil=Rect(home,"Preview contrast",0,0,1,1);
            Fill(veil);
            previewShade=veil.gameObject.AddComponent<CanvasGroup>();
            previewShade.alpha=0;
            previewShade.blocksRaycasts=false;
            previewShade.interactable=false;
            var left=Rect(veil,"Settings contrast",0,0,1,1);
            Fill(left);
            left.anchorMax=new Vector2(.584f,1);
            Shade(left,true,RGB(0x040B0E,.695f),RGB(0x040B0E,0),.62f,.087f);
            var shadeFrame=Center(veil,"Map contrast");
            var above=Rect(shadeFrame,"Upper fade",586,374,1614,172);
            var below=Rect(shadeFrame,"Lower fade",586,546,1614,80);
            TacOpsHudController.FieldShade(above,"Falloff",new Vector2(.5f,0),1614,172,.827f);
            TacOpsHudController.FieldShade(below,"Falloff",new Vector2(.5f,1),1614,80,.827f);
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
            rangeTitle=Caption(deck,"",95,320,580,62,32,Gold);
            rangeTitle.fontStyle=FontStyles.Bold;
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
            selectedZone=Fit(Caption(deck,"",958,514,360,58,34,Frost),34,23);
            selectedZone.fontStyle=FontStyles.Bold;
            overview=Fit(Caption(deck,"",1326,520,500,52,21,Soft,End),21,17);
            bestTitle=Caption(deck,"",1000,965,615,50,19,Soft,End);
            bestLine=Fit(Caption(deck,"",1634,965,193,50,21,Frost,End),21);
            for(int j=0;j<MapCount;j++)
            {
                int i=j;
                var tile=MapTile(i,958,585,868,14,173,187);
                var t=Box(deck,"Map"+j,tile.x,tile.y,tile.width,tile.height,Ink);
                var ph=Rect(t.transform,"Photograph",0,0,tile.width,tile.height).gameObject.AddComponent<RawImage>();
                ph.raycastTarget=false;ph.uvRect=MapCrop(tile.width,tile.height);photos[j]=ph;
                Shade(ph.transform,false,RGB(0x091316,0),RGB(0x03090D,.98f),.345f,.117f);
                var key=Box(t.transform,"Shortcut",14,12,30,29,RGB(0x091114,.87f));
                Caption(key.transform,(i+1).ToString(),0,-1,30,30,19,Frost,Middle);
                maps[j]=Fit(Caption(t.transform,"",18,tile.height-58,tile.width-33,47,23,Frost),23);
                mapLines[j]=Box(t.transform,"Selected",0,tile.height-4,tile.width,4,Gold);
                Press(t,()=>PickMap(i));
                mapHover[j]=t.GetComponent<EncoreHover>();
            }
            help=Fit(Caption(deck,"",95,968,784,50,18,Soft),18);
            string scene=SceneManager.GetActiveScene().name;
            if(!s_UserSelectedMap && _currentState==GameState.Title)
            {
                string saved=PlayerPrefs.GetString(LastMap,scene);
                if(TacOpsMapCatalog.IndexOf(saved)>=0 && TacOpsMapCatalog.IsSceneLoadable(saved))scene=saved;
            }
            region=Mathf.Max(0,TacOpsMapCatalog.IndexOf(scene));
            _selectedMapScene=TacOpsMapCatalog.AllMaps[region].SceneName;
            RefreshEncore();
        }

        void PreviewSelection()
        {
            // A stationary cursor might still be over another card after a
            // round or a keyboard selection. Only a new pointer entry should
            // supersede the photo explicitly requested by the player.
            foreach(var item in mapHover)
                if(item) item.ClearFocus();
            hoverMap=-1;
            stillTime=0;
            previewUntil=Time.unscaledTime+1.75f;
        }

        void PickMap(int index)
        {
            region=(index+MapCount)%MapCount;
            PreviewSelection();
            s_UserSelectedMap=true;
            _selectedMapScene=TacOpsMapCatalog.AllMaps[region].SceneName;
            PlayerPrefs.SetString(LastMap,_selectedMapScene);
            RefreshMapSelectorVisuals();
            RefreshTitlePersonalBest();
            RefreshEncore();
        }

        void PickMode(int mode)
        {
            if(RangeSelected)return;
            if(!Match.IsKillhouseClearMode) Match.RememberRules();
            SelectGameMode((GameModeType)(mode%3));
            RefreshEncore();
        }

        void Adjust(int row,int delta)
        {
            if(RangeSelected || Match.IsCircuit || (Match.IsKillhouseClearMode && row!=0))return;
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
            begin.text=L("正在进入","LOADING");
            OnDeployClicked();
        }

        Texture2D MapPhoto(int index,int variant)
        {
            if(!views[index,variant])
                views[index,variant]=Resources.Load<Texture2D>($"Encore/Scene{index}{variant}");
            return views[index,variant];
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
            var active=TacOpsMapCatalog.AllMaps[region];
            bool range=RangeSelected;
            rangeTitle.gameObject.SetActive(range);
            bool district=TacOpsMapCatalog.IsDistrict(active.SceneName);
            selectedZone.text=Zone(region);
            photoVariant=EncoreWeather.Preview;
            for(int j=0;j<3;j++)
            {
                tabText[j].transform.parent.gameObject.SetActive(!range);
                modeLines[j].enabled=mode==j;
                tabText[j].color=mode==j?Gold:Soft;
            }
            for(int j=0;j<MapCount;j++)
            {
                photos[j].texture=MapPhoto(j,photoVariant);
                bool chosen=j==region;
                mapLines[j].enabled=chosen;
                maps[j].text=Zone(j);
                maps[j].color=chosen?Gold:Frost;
                photos[j].color=chosen?Color.white:RGB(0xA3AFB5);
            }
            overview.text=range?L("固定靶    /    横移靶","Static and moving targets"):
                district?L(active.SubtitleZh,active.SubtitleEn):L("港口仓库    /    三线货场","Freight hall   /   Three lanes");
            help.text=(range?"":L("TAB   切换模式      ","TAB   Mode       "))+
                L("1–5   选择地图      空格   预览      F1   操作说明","1–5   Map       SPACE   Preview       F1   Controls");
            if(range)
            {
                rangeTitle.text=L("自由练枪","Free practice");
                tagline.text=L("单人不限时，备弹自动补充。按 Tab 免费换枪，按退格键重置靶场。","Unlimited reserves. Tab to swap weapons for free. Backspace to reset.");
                foreach(var row in rules)row.gameObject.SetActive(false);
                info.gameObject.SetActive(false);
                bestTitle.enabled=bestLine.enabled=false;
                begin.text=L("进入靶场","ENTER RANGE");
                return;
            }
            bestTitle.text=L("本图个人最佳","PERSONAL BEST");
            bestLine.text=L("暂无记录","No record");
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
            // Only the already resident weather photographs are sampled. Hovering
            // on a card never changes the map selected for deployment.
            int hover=-1;
            for(int i=0;i<mapHover.Length;i++) if(mapHover[i].Hovered)hover=i;
            if(hover!=hoverMap){hoverMap=hover;stillTime=0;}
            stillTime+=Mathf.Min(Time.unscaledDeltaTime,.05f);
            bool hold=kb!=null && kb.spaceKey.isPressed;
            bool inspect=!hold && hoverMap>=0 && stillTime>.26f;
            bool requested=inspect || hold || Time.unscaledTime<previewUntil;
            var photo=views[inspect?hoverMap:region,photoVariant];
            if(requested && reveal<.001f) mapBackdrop.texture=photo;
            bool blendIn=requested && photo && mapBackdrop.texture==photo;
            float t=Mathf.MoveTowards(reveal,blendIn?1:0,Time.unscaledDeltaTime*(blendIn?3.6f:6f));
            if(t!=reveal)
            {
                reveal=t;
                mapBackdrop.enabled=t>0;
                previewShade.alpha=Mathf.SmoothStep(0,1,t);
                mapBackdrop.color=new Color(.94f,.98f,1,previewShade.alpha);
            }
            if(kb==null || _titleScreen.Alpha<.98f) return;

            if(kb.tabKey.wasPressedThisFrame) PickMode((int)Match.GameMode+1);
            else if(kb.leftArrowKey.wasPressedThisFrame) PickMap(region-1);
            else if(kb.rightArrowKey.wasPressedThisFrame) PickMap(region+1);
            else if(kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) ChangeMapRow();
            else
            {
                for(int i=0;i<MapCount;i++)
                {
                    if(!kb[(Key)((int)Key.Digit1+i)].wasPressedThisFrame &&
                       !kb[(Key)((int)Key.Numpad1+i)].wasPressedThisFrame) continue;
                    PickMap(i);
                    return;
                }
                if(kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Deploy();
            }
        }
    }
}
