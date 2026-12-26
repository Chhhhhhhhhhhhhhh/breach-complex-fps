# Iron Killhouse Encore · v2.1.1

**[下载 Windows 64 位游戏](https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps/releases/download/v2.1.1/IronKillhouse_Encore_2.1.1_Win64.zip)**　·　[版本说明与校验值](https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps/releases/tag/v2.1.1)　·　[中文操作指南](docs/Encore.zh-CN.txt)　·　[English guide](docs/RELEASE_README.md)

解压整个 `IronKillhouse_Encore_2.1.1_Win64.zip`，打开文件夹，双击 `IronKillhouse.exe`。请让它与 `IronKillhouse_Data` 和 `MonoBleedingEdge` 留在同一目录。Encore 1.1.0 的玩家可继续使用原有设置和纪录。

![夕照下的 7 号港务货场，南门外的集装箱、钢梯和仓库](Assets/Resources/Encore/Scene10.jpg)

## 从 7 号港务货场开始

想试身法，可以选「信标竞速」，跟随蓝线穿过八道光环。第二次跑时，橙色轨迹会标出你的个人最佳路线。想试枪，可以选「自由乱斗」和「全部开放」，在配装页挑好武器后直接进场。「计时清剿」则要求按顺序清理四个区域。

- **争夺出口**　从南门蓝箱一侧探身，缩回来，再换另一侧开火。敌人会记住你露头的位置，精英搭档还能分头封锁出口。高连杀会招来猎手。
- **在移动中射击**　向前冲刺后滑铲，贴墙起跳时可以蹬墙反跳。翻上矮箱时按住方向键再次起跳，就能从侧面跳出。急停、换枪和换弹都有相应的开火时机。
- **看准空隙**　叉车驾驶室侧窗、楼梯踏板与扶手之间的空隙可穿过子弹，金属立柱和横杆仍能挡弹。
- **十把武器**　从 TR15 到 Oryx SRM-12，第一人称动作、装填节奏和枪声随武器变化。破甲、爆头和连续击杀有各自的声效，敌人的失衡与倒地会随命中部位变化。

## 常用按键

| 动作 | 默认按键 |
| --- | --- |
| 移动、冲刺、跳跃 | WASD、左 Shift、空格 |
| 侧闪、探身 | 单按 A 或 D 时轻点左 Shift、Q 或 E |
| 滑铲 | 向前冲刺时按左 Ctrl 或 C |
| 瞄准、射击、换弹 | 鼠标右键、左键、R |
| 战术据枪、开关镭射 | 装好镭射后按 N 或 H、L |
| 切回上一把枪、检视武器 | X、I |
| 交互、丢枪 | F、T |
| 按键帮助、战绩、截图 | F1、Tab、F12 |

## 从源码构建

使用 Unity **6000.6.6f1** 和 Windows Build Support 打开仓库根目录。工程包含破坏工坊、7 号港务货场和钢铁杀戮屋三个已保存的场景。

公开仓库提供游戏代码、原创资源和武器适配工具。Windows 成品使用 KINEMATION Tactical FPS Animations 4.1.1。该素材包、由它生成的模型和预览图、配套音频需单独准备。只想体验完整游戏的玩家请使用上方的 Windows 下载包。

1. 持有素材授权的开发者可将适配过的模型、材质、预制体和动画放在 `Assets/KINEMATION/TacticalShooterPack/`。运行 `TacOps → Weapons → Rebuild Tactical FPS viewmodels` 和 `Render arsenal portraits` 生成持枪模型与配装图。适配代码见 [TacticalViewmodelBuilder.cs](Assets/TacOps/Scripts/Editor/TacticalViewmodelBuilder.cs)。
2. 完整音频使用 `Assets/Resources/FieldActions` 和 `Assets/Resources/FieldShots` 下的动作及射击音效。资源名和触发时机见 [TacOpsAudioManager.cs](Assets/TacOps/Scripts/Audio/TacOpsAudioManager.cs)。
3. 选择 `TacOps → Build → Build Windows x64 Player Only`。该操作会先清空输出目录 `Build_TacOps`，请将个人文件保存在其他位置。
4. 构建后在项目根目录用 PowerShell 7 运行 `./Tools/Test-EncorePlayer.ps1`。完整配装版可加 `-FullArsenal` 检查武器与音效，再运行 `./Tools/Pack-Encore.ps1` 打包并校验压缩文件。

## 项目与许可

本作延续 [Breach Complex v2.1.0](https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps/tree/v2.1.0) 的开发。旧版操作说明、截图和构建记录见[原版文档](https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps/blob/v2.1.0/README.md)。

源码采用 [PolyForm Noncommercial 1.0.0](LICENSE-CODE.txt)，原创游戏资源采用 [CC BY-NC-SA 4.0](LICENSE-ASSETS.txt)。第三方素材保留各自的授权条款。详见[项目许可](LICENSE)和[第三方素材清单](THIRD_PARTY_ASSETS.md)。
