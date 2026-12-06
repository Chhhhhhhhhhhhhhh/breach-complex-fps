# 行动代号：破坏工坊 / Breach Complex

基于 **Unity 6 (6000.6.6f1 / URP 17.6)** 打造的第一人称战术物理破坏大乱斗 FPS 游戏。**v2.0.1** 在 `v2.0.0` 全新 `112m × 112m` 三线大型港务地图、物理级 GPU 烘焙 GI 与真 3D 双渲染 PiP 狙击镜基础上，新增 **64 盏室内灯全纯烘焙提帧降温（`+33%–80%` FPS）**、**三档画质预设与 6 档帧率上限设置**、**腰射镭射与准星三点合一**，以及**低饱和耐看写实护眼调色 + 稳态无闪烁镭射 + SMAA 抗锯齿**。

> **免安装直接试玩（Windows x64）**：前往 [GitHub Releases](https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps/releases/latest) 下载 `BreachComplex_Windows_x64.zip`，解压后双击 `IronKillhouse.exe` 即可开玩。

![7 号港务货场室内实机 — GPU 烘焙 GI、暖阳冷影与天窗体积光](docs/previews/01_harbor_warehouse_gi.jpg)

---

## 核心特性 / Features

- **物理级日光、真 GPU 烘焙 GI 与性能/护眼优化（v2.0.1）**
  - 主太阳光与 `2048px BC6H` HDR 天空盒太阳盘 `0.0°` 方位精确锁定，移除穿墙反向补光，采用 `AmbientMode.Skybox` 与瑞利散射远山大气雾；**低饱和中性写实 ACES 调色**（压柔蓝光饱和度与水泥地高光眩光、关闭动态 `FilmGrain` 噪点、主相机开启 `SMAA` 抗锯齿与 8-bit `Dithering` 去色带），久玩不刺眼。
  - 三张地图全量烘焙 **Unity 6 Progressive GPU Lightmap（`IndirectOnly` + `CombinedDirectional` + `OpenImage` 降噪、3 次反弹与拐角 AO）**、`1,800` 个三维密集 `LightProbe`、`13` 个后烘焙盒投影 `256px` HDR `ReflectionProbe`；**64 盏室内固定点光与 4 盏灯塔聚光灯全部转为离线 `Baked`**（含 3 盏主灯柔和烘焙阴影），运行时点光阴影 Pass 归零，关闭碎屑阴影与无用全屏 `OpaqueTexture` 拷贝。
  - **动态可破坏物零烘焙残影**：全场景 `2,301` 个可破坏软墙/战术门/玻璃渲染器均排除在 `ContributeGI` 之外，轰穿软墙后阳光实时倾泻入室，绝无残余假影。
  - 自研 SRP-Batcher 兼容 **`TacOps/SunShaft`** 天窗斜射体积光、**`178` 块 `TacOps/ContactShadow`** 静态接地软影，以及全敌军 **`TacOpsEnemyGroundShadow`** 动态脚底接触阴影；严格能量守恒 PBR（`_BaseColor ≤ 1.0`）。
- **三张完整可破坏地图**
  - **7 号港务货场（`HarborDepot`，全新 `112m × 112m`）**：大型三线自由混战地图——西线军卡车队与警戒塔、中线双层 28 面可破坏软墙转运仓（含 10 扇可踹门、钢屋架与天窗体积光）、东线四色集装箱迷宫与高架狙击位，外围龙门吊、筒仓与海岸山脊天际线，30 个出生点、60 处掩体与 6 座军械补给站。
  - **破坏工坊（`BreachHouse`）**：`72m × 72m` 双层战术建筑复合体，25 面带木龙骨可破坏软墙（实弹/霰弹/轻机枪/破门手雷实时更新 AI 寻路）、可踹门、可击碎玻璃、喷射丙烷罐、烟雾灭火器与爆炸油桶。
  - **钢铁杀戮屋（`Killhouse_Main`）**：经典紧凑日光近战靶场，钢构栈桥、可翻越 HESCO 防爆墙与集装箱穿行通道。
- **8 把完整第一人称战术枪械（统一 53 骨无指甲战术手套手臂 + 0.000mm 零空隙握持 + 2K PBR）**
  - **`[1] P45`** — 战术手枪（12 发半自动，全新高握持 Thumbs-Forward 双手握姿与 3 点绿色氚光准星）
  - **`[2] HC-50`** — .50 重型手炮（7 发大口径高爆头倍率，拉丝不锈钢质感与微型红点）
  - **`[3] PDW-7`** — 战术冲锋枪（30 发 900 RPM 高机动近战，1.8mm 超薄微型红点）
  - **`[4] B12`** — 12 号破门霰弹枪（8 发泵动，8 颗扇形鹿弹，极细圆形准星，极高软墙破坏力）
  - **`[5] VX-4`** — 5.56 突击步枪（30 发 750 RPM，超薄边框开放式纯红点，全自动/半自动可切）
  - **`[6] KR-76`** — 7.62 重型突击步枪（30 发弯弹匣，哑光磷化铆接机匣与胡桃木护木，高穿甲破墙）
  - **`[7] MG-55`** — 班用轻机枪（75 发可见黄铜弹链供弹，持续火力压制与软墙拆迁）
  - **`[8] SR-7`** — .308 精确狙击步枪（**真 3D 双渲染 PiP 光学瞄准镜**，4×/8× 无黑边放大、白刻数字仰角/风偏旋钮、翡翠绿水平仪、镜外高斯景深虚化、`[Shift]` 屏息稳镜与镜内投影伤害字）
- **机动、枪感、打击反馈与空间声场**
  - 纯净零延迟 `Q/E` 左右探头、**奔跑中不断换弹**、`7.6m+` 战术长滑铲（支持滑铲跳取消）、`0.34s` 矮墙/HESCO/窗台翻越（`Space`）、`[I]` 双面枪械检视与自然动作惯性。
  - 双阶段分枪种后坐力、**稳态无闪烁战术镭射**（`≥2.5m` 平滑归零与准星/弹孔三点合一，`<1.0m` 贴墙保留自然视差，奔跑/滑铲/换弹/检视自动回归物理枪管直出）、`340–720 m/s` 高速金黄曳光弹、反应式护甲碎裂（`破甲!`）与动态弹性命中准星、连杀横幅、128 弹孔池、三弹跳黄铜弹壳、软墙破拆粉尘与物理倒地死亡演出。
  - `188` 条独立 48kHz 音效，支持 9 射线实时室内/室外混响切换、隔墙低通遮挡（`950–1400 Hz`）、`18–75m+` 远距枪声分层尾音与独立头盔/护甲受击闷响。
- **特种作战敌军 AI、极简 HUD 与完整大乱斗循环**
  - 3 套 53 骨写实敌军（突击兵双目夜视仪与五色迷彩、冲锋兵六角钢网面罩、重装机枪手 EOD 护颌面罩与多层肩甲），支持 `4–16` 名混战 AI、8 枪独立交火行为、手雷投掷、主动破墙/踹门与掩体探头。
  - **`[Tab]` 17 行实时大乱斗战绩榜**、击杀目标（`15/25/50/无尽`）与计时结算评级页、分图个人最佳纪录、极简自动淡隐 HUD、`512×512` 烘焙建筑平面小地图（带 `▲/▼` 高低层标记）、`[F]` 快捷购枪军械站（支持 **经济购买** 与 **全军火库解锁**）以及双栏自定义设置面板（**画质预设：流畅 / 均衡 / 极致**、**帧率上限：60 / 90 / 120 / 144 / 同步 / 无限**、按住/切换操控、准星实时预览、近准星环形换弹弧）。

---

## 实机截屏 / Screenshots

| 7 号港务货场全景（112m × 112m 三线） | 破坏工坊 1F 室内（烘焙 GI + 暖色吊灯） |
| :---: | :---: |
| ![HarborDepot Overview](docs/previews/02_harbor_depot_overview.jpg) | ![BreachHouse Interior](docs/previews/03_breachhouse_interior.jpg) |

| SR-7 真 3D 双渲染 PiP 狙击镜 + 镜外景深 | 写实特种作战敌军 & 动态脚底接触阴影 |
| :---: | :---: |
| ![SR-7 3D PiP Scope](docs/previews/04_sr7_pip_scope.jpg) | ![Spec-Ops Enemies](docs/previews/05_enemies_specops.jpg) |

| 软墙破拆实时采光（零烘焙阴影残影） | 钢铁杀戮屋 3/4 暖阳冷影对比 |
| :---: | :---: |
| ![Destructible Wall Breach](docs/previews/06_destructible_breach.jpg) | ![Killhouse Daylight](docs/previews/09_killhouse_daylight.jpg) |

| `[Tab]` 实时 17 行大乱斗战绩榜 | 精修版 `[F]` 8 枪战术军械补给站 |
| :---: | :---: |
| ![Live FFA Scoreboard](docs/previews/07_scoreboard_tab.jpg) | ![Armory Shop](docs/previews/08_armory_shop.jpg) |

| 双栏系统设置（含画质预设 & 帧率上限） |
| :---: |
| ![Graphics & FPS Settings](docs/previews/10_settings_graphics_fps.jpg) |

---

## 基础键位 / Controls

| 按键 | 功能 |
| --- | --- |
| `W A S D` / `Space` / `Shift` / `C` | 移动 / 跳跃与矮墙翻越 / 战术冲刺（支持奔跑换弹；狙击开镜按住屏息）/ 下蹲与长滑铲 |
| `鼠标左键` / `鼠标右键` | 开火 / 开镜瞄准（ADS，可在设置中切换按住/切换） |
| `1` – `8` / `鼠标滚轮` / `X` | 直接切枪 / 滚动切换已持有武器 / 快速切回上一把枪 |
| `Q` / `E` | 零延迟左/右探头；常态靠近可抓取物时按 `E` 拾取并投掷 |
| `R` / `B` / `I` / `L` / `G` | 换弹（奔跑不打断）/ 切射速（狙击开镜切换 4×/8×）/ 枪械检视 / 战术激光 / 破片手雷 |
| `F` / `Tab` | 补给站打开军械库（支持 `[1]–[8]` 快捷购买）或飞脚踹门 / 查看实时战绩榜 |
| `Esc` / `P` | 暂停与双栏系统设置（灵敏度、操控模式、准星预览、环形换弹、地图与武器模式） |

---

## 从源码打开与构建 / Building from Source

1. 使用 **Unity 6000.6.6f1**（安装 Universal Render Pipeline 模块与 Windows / WebGL Build Support）打开仓库根目录。
2. Build Settings 中默认包含三张已烘焙 GPU 光照贴图的完整场景：
   - `Assets/TacOps/Scenes/HarborDepot.unity`
   - `Assets/TacOps/Scenes/BreachHouse.unity`
   - `Assets/TacOps/Scenes/Killhouse_Main.unity`
3. 直接点击 Play 即可在编辑器中游玩，或通过 `File -> Build Profiles` 导出 Windows x64 / WebGL 版本。

---

## 第三方开源资源说明 / Third-Party Assets

本项目使用的所有 CC0 材质贴图与天空盒来源均记录在 [THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md)。

---

## 许可协议 / License（禁止商用）

本项目采用**非商业双许可协议**（详见 [LICENSE](LICENSE)）：

- **源代码**（C# 脚本、Shader、构建与校验工具等）：采用 [**PolyForm Noncommercial License 1.0.0**](LICENSE-CODE.txt) —— 允许个人学习、研究与非商业使用，**禁止任何形式的商业盈利与商业机构使用**。
- **原创游戏资源**（原创 3D 枪械/角色/建筑模型、动画、原创贴图、关卡场景、UI 与 48kHz 音效等）：采用 [**CC BY-NC-SA 4.0**](LICENSE-ASSETS.txt) —— 需保留署名、**禁止商业用途**，且衍生作品须以相同非商业协议共享。
- **第三方 CC0 素材**：继续遵循其原有 CC0 1.0 许可（见 [THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md)）。

未经作者书面授权，禁止将本项目源码、原创资源或可执行安装包用于任何商业用途、付费分发或盈利性二次打包。
