# Windows 更新与发布

## 玩家使用

### v2.3.4 更新后仍显示旧界面

1. 退出游戏，下载并运行 [EncoreRepair.exe](https://github.com/Chhhhhhhhhhhhhhh/breach-complex-fps/releases/download/v2.3.4/EncoreRepair.exe)。如果工具与游戏放在一起，就会检查该目录。在其他位置运行时，请选中平时使用的 `IronKillhouse.exe`。电脑里有多份游戏时，请核对窗口下方的路径。
2. 工具用 v2.3.4 的签名清单检查 221 个文件。若提示异常，点击「修复并启动游戏」。配装模块、版本记录、主程序和更新器等六个文件已内置，其他缺失或损坏的文件会按需从 GitHub 下载。若主程序缺失，请把工具放到原游戏目录，工具需要匹配的版本记录才能恢复主程序。
3. 若校验通过，点击「启动已验证的游戏」。如果从这里启动时界面正常，请检查桌面快捷方式的目标。工具不会降级更新的游戏。请保留游戏自带的 `EncoreUpdate.exe`。

v2.3.4 原包的游戏内检查只比较版本号，现有玩家需单独运行上面的工具。主分支增加了启动时的核心文件检查和「验证游戏完整性」入口。使用这些源码构建的游戏可先查看异常数量和预计下载量，再点击「下载修复文件」和「重启并修复」。

### 常规升级

v2.3.0 玩家可从主菜单完成一次升级，旧版会打开独立更新窗口。v2.2.0 玩家先退出游戏，从正式版发布页下载 `EncoreUpdate.exe`，放到原有 `IronKillhouse.exe` 旁边并运行。游戏目录应独立且可写。后台安装程序使用 .NET Framework 4.8。

从 v2.3.1 起，主菜单默认自动检查正式版。关闭「系统设置 → 系统」中的「自动检查更新」后，启动时跳过检查，仍可手动点击主菜单顶部的「检查更新」。下载和安装分别需要玩家确认。

1. 点击「下载更新」后，游戏在工作线程比对本地文件、下载并校验本次选择的版本。可暂停、续传，也可选择「后台继续」回到游戏。
2. 只有校验通过后才会出现「重启并更新」。如果选择「稍后重启」，可从主菜单顶部再次打开更新面板。游戏不会在对局中重启。
3. 点击「重启并更新」后，游戏与后台安装程序确认交接。安装程序等待游戏退出，复核同一份签名清单和暂存文件，完成替换后重新启动。正常安装不需要单独的更新窗口或再次联网。

更新期间可以暂停下载，已接收的部分保存在游戏目录的 `.encore-update` 中。在游戏中选择继续下载即可恢复。安装开始后请等待游戏重启。若更新被意外中断，请退出游戏，再运行同目录的更新器。请勿自行删除待恢复的文件。确认新版主菜单成功载入后，更新器会清除本次暂存的游戏文件。玩家设置、纪录和 F12 截图保存在游戏目录之外。

## 发布准备

使用 Windows、PowerShell 7.3 或更高版本和项目指定的 Unity 编辑器。先准备好上一正式版的干净解压目录，放在项目输出目录之外。保留原包的文件结构，避免把玩家个人文件、修改版游戏或待恢复的更新目录作为增量基准。

1. 同步修改项目版本、`TacOpsWindowsBuilder.ReleaseBundleVersion` 和中英文指南中的版本。在 Unity 运行 `Build Windows x64 Player Only`。构建器会使用系统的 .NET Framework 编译器和 `Tools/Updater/compile.rsp` 编译更新器。
2. 在项目根目录执行下面的命令。打包脚本会从未签名的托管程序集调试记录中清除本机编译路径。若检测到需要处理的已签名文件，会停止打包。将 `$baseline` 设为上一正式版干净解压目录的完整路径，替换本次更新说明。

```powershell
./Tools/Test-EncorePlayer.ps1 -FullArsenal
./Tools/Pack-Encore.ps1
./Tools/New-EncoreFeed.ps1 -PreviousDirectory $baseline -Chinese '本次更新要点' -English 'Release highlights'
```

3. 将 `IronKillhouse_Encore_<版本>_Win64.zip`、`Build_TacOps/EncoreUpdate.exe`、`Library/Encore-Win64.json` 和 `Library/Encore-Delta.bin` 一起上传到同一个 GitHub Release 草稿，保持名称不变。对比四个文件的 SHA-256 后再发布为最新正式版。若跳过增量基准，清单只提供 ZIP 更新路径，此时仅上传前三项。
4. 匿名访问最新正式版中的清单，验证清单签名、版本和资产下载。独立更新器和主菜单都从固定仓库读取已签名清单，不需要玩家账号或令牌。

## 签名与恢复

签名脚本使用当前 Windows 用户密钥存储中的 RSA 密钥 `IronKillhouse.Encore.Release.v1`。签名使用 SHA-256，客户端内置公钥。请按项目的密钥保管流程单独保护签名密钥和加密备份，确保能在更换发布电脑前恢复。不要在仓库、发布附件、日志或命令行参数中写入私钥。若失去签名密钥，旧客户端无法直接信任新密钥，需要单独分发带新公钥的更新器。

发布脚本按 8 KiB 分块比较相邻版本，将不同的块压缩到增量包中。更新器按实际文件散列选择补丁或 ZIP 字节范围请求。文件损坏或跨版本时可单独读取变化的 ZIP 条目。服务器不支持范围请求时回退到完整下载。只处理签名清单列出的文件，移除旧文件前需匹配旧散列。

安装前先验证暂存文件，记录待恢复清单。若新版在确认主菜单前退出，更新器恢复原文件。如果进程仍在运行但迟迟没有确认，关闭游戏后重新运行更新器即可恢复。更新器不会强制终止游戏。

## 回归测试

### 同版本修复

在项目根目录运行以下命令。使用与本地 `Build_TacOps` 一致的正式版签名清单。工具只读取已签名的内容，不需要签名私钥。单独发布 `EncoreRepair.exe` 时保留原发布版中的四个附件。

```powershell
./Tools/New-EncoreRepair.ps1 -Index ./Library/Encore-Win64.json
```

将同版本完整游戏复制到新的临时目录，赋值给 `$fixture`，并在该副本中创建空文件 `.disposable-fixture`。下面的测试会改写副本中的运行库、启动配置、更新器和主程序。只在这个副本上运行。网络测试读取 GitHub 正式包的 ZIP 条目，离线测试使用内置文件。测试用回调模拟启动成功或失败，不启动游戏。

```powershell
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$options = Get-Content Tools/Updater/compile.rsp | Where-Object { $_ -notmatch '^/(target|win32manifest)' }
& $compiler '/out:Library\RepairChecks.exe' '/target:exe' '/main:TacOps.Updates.RepairChecks' @options 'Tools\Updater\RepairChecks.cs' 'Assets\TacOps\Scripts\Core\EncoreDownload.cs'
if ($LASTEXITCODE) { throw 'Test build failed' }
& ./Library/RepairChecks.exe $fixture ./Library/Encore-Win64.json
if ($LASTEXITCODE) { throw 'Network repair test failed' }
./Tools/New-EncoreRepair.ps1 -Destination ./Library/RepairChecks.exe -TestBuild
& ./Library/RepairChecks.exe $fixture ./Library/Encore-Win64.json --bundled
if ($LASTEXITCODE) { throw 'Offline repair test failed' }
```

### 跨版本升级

`Tools/Updater/Checks.cs` 是独立测试入口，不随游戏编译。把上一正式版复制到一个全新的临时目录，将其路径赋给 `$fixture`，在该副本根目录建立空文件 `.disposable-fixture`。测试会修改副本，包括模拟损坏一个运行库文件。不要指向正式游戏或基准目录。

```powershell
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$options = Get-Content Tools/Updater/compile.rsp | Where-Object { $_ -notmatch '^/(target|win32manifest)' }
& $compiler '/out:Library\EncoreChecks.exe' '/target:exe' '/main:TacOps.Updates.Checks' @options 'Tools\Updater\Checks.cs'
if ($LASTEXITCODE) { throw 'Test build failed' }
$version = (Get-Item Build_TacOps/IronKillhouse.exe).VersionInfo.ProductVersion
& ./Library/EncoreChecks.exe $fixture ./Library/Encore-Win64.json "IronKillhouse_Encore_$($version)_Win64.zip" ./Library/Encore-Delta.bin
```

在发布前检查篡改的清单和补丁被拒绝、错误路径被拦截、启动失败后原文件恢复、缺文件时回退、安装后文件散列一致，以及用户附加文件仍在。
