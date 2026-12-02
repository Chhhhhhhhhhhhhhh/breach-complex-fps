# 行动代号：破坏工坊 / Breach Complex

基于 **Unity 6 (6000.6.6f1 / URP)** 打造的第一人称战术物理破坏大乱斗 FPS 游戏。支持双地图自由混战、全场景可破坏软墙与物理道具、8 把全套第一人称骨骼动画枪械、高速金黄曳光弹与 48kHz 战术枪声。

> **免安装直接试玩（Windows x64）**：前往 [GitHub Releases](https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps/releases/latest) 下载 `BreachComplex_Windows_x64.zip`，解压后双击 `IronKillhouse.exe` 即可开玩。

![破坏工坊室内实机](docs/previews/01_breachhouse_interior.jpg)

---

## 核心特性 / Features

- **物理破坏沙盒与双地图作战**
  - **破坏工坊（`BreachHouse`）**：`72m × 72m` 双层战术建筑复合体，包含 25 面带木龙骨的可破坏软墙（实弹/霰弹/轻机枪/破门手雷均可轰开穿行缺口并实时更新 AI 寻路）、可踹开的战术门、可击碎玻璃、受击喷射乱飞的丙烷罐、致盲烟雾灭火器与冲击波油桶。
  - **钢铁杀戮屋（`Killhouse_Main`）**：经典紧凑日光近战靶场，钢构栈桥、集装箱穿行通道与多路线掩体交火。
- **8 把完整第一人称战术枪械（统一 53 骨手臂 + 60 FPS 动画 + 48kHz 独立音效）**
  - **`[1] P45`** — 战术手枪（12 发半自动，经济局开局副武器）
  - **`[2] HC-50`** — .50 重型手炮（7 发大口径高爆头倍率，双色拉丝金属与氚光+微型红点）
  - **`[3] PDW-7`** — 战术冲锋枪（30 发 900 RPM 高机动近战，1.8mm 超薄微型红点）
  - **`[4] B12`** — 12 号破门霰弹枪（8 发泵动，8 颗扇形鹿弹，极高软墙破坏力）
  - **`[5] VX-4`** — 5.56 突击步枪（30 发 750 RPM，超薄边框开放式纯红点瞄准镜，全自动/半自动可切）
  - **`[6] KR-76`** — 7.62 重型突击步枪（30 发弯弹匣，高单发威力与穿甲破墙，全自动/半自动可切）
  - **`[7] MG-55`** — 班用轻机枪（75 发可见黄铜弹链供弹，持续火力压制与软墙拆迁）
  - **`[8] SR-7`** — .308 精确狙击步枪（10 发高伤穿头一击必杀，2.6× 清晰 3D 高倍镜与红十字密位分划）
- **跟手射击与沉浸反馈**
  - 零延迟即时命中判定 + `180ms` 半自动输入缓冲，分枪种 `340–720 m/s` 高速金黄曳光弹、彩色区分命中准星与世界空间浮空伤害字。
  - 物理倒地死亡演出（重力跌落侧翻、仰视击杀者、URP 去饱和血丝暗角与低通闷响）与 `3.0s` 枪声感知安全复活。
- **自由大乱斗 AI 与双武器模式**
  - 支持 `4–16` 名独立混战 AI 人机、`新兵 / 老兵 / 精英 / 大师` 四档难度。
  - 主界面与军械站 `[F]` 均支持切换 **「经济购买（手枪开局，击杀赚积分买枪买甲）」** 或 **「全军火库解锁（8 枪全开直接试玩）」**。

---

## 实机截屏 / Screenshots

| VX-4 超薄红点瞄准镜（ADS） | 高速金黄曳光弹与实弹交火 |
| :---: | :---: |
| ![VX-4 Red Dot ADS](docs/previews/02_vx4_reddot_ads.jpg) | ![High-Velocity Tracers](docs/previews/03_tracers_combat.jpg) |

| SR-7 精确狙击枪 2.6× 清晰倍镜 | MG-55 弹链轻机枪轰穿可破坏软墙 |
| :---: | :---: |
| ![SR-7 Sniper Scope](docs/previews/04_sr7_sniper_scope.jpg) | ![MG-55 Wall Breach](docs/previews/05_mg55_wall_breach.jpg) |

| 分类 8 枪战术军械补给站 `[F]` |
| :---: |
| ![Armory Shop](docs/previews/06_armory_shop.jpg) |

---

## 基础键位 / Controls

| 按键 | 功能 |
| --- | --- |
| `W A S D` / `Space` / `Shift` / `C` | 移动 / 跳跃 / 战术冲刺 / 下蹲与滑铲 |
| `鼠标左键` / `鼠标右键` | 开火 / 开镜瞄准（ADS） |
| `1` – `8` / `鼠标滚轮` / `轻按 Q` | 直接切枪 / 滚动切换已持有武器 / 快速切回上一把枪 |
| `长按 Q` / `E` | 左/右探头；靠近可抓取物时按 `E` 拾取并投掷 |
| `R` / `B` / `L` / `G` | 换弹 / 切换全自动·半自动 / 战术激光开关 / 投掷破片手雷 |
| `F` | 补给站打开战术军械库 / 近距离飞脚踹门 |
| `Esc` / `P` | 暂停菜单（支持随时调整灵敏度、地图与武器模式） |

---

## 从源码打开与构建 / Building from Source

1. 使用 **Unity 6000.6.6f1**（安装 Universal Render Pipeline 模块与 Windows / WebGL Build Support）打开仓库根目录。
2. Build Settings 中默认包含两张完整场景：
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
