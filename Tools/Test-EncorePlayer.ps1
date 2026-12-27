#requires -Version 7.0
# Check the output the player actually loads. Metadata only. Does not start a game.
[CmdletBinding()]
param([switch]$FullArsenal)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$bin=Join-Path $root 'Build_TacOps'
$data=Join-Path $bin 'IronKillhouse_Data'
$info=Get-Content -LiteralPath (Join-Path $data 'app.info')
if ($info[1] -ne 'Iron Killhouse Encore'){throw 'Unexpected product. The current build would use the wrong local profile.'}
$settings=Get-Content -LiteralPath (Join-Path $root 'ProjectSettings\ProjectSettings.asset') -Raw
if ($settings -notmatch '(?m)^\s*bundleVersion:\s*(\d+\.\d+\.\d+)\s*$'){throw 'Missing Unity bundle version'}
$version=$Matches[1]
$player=Get-Item -LiteralPath (Join-Path $bin 'IronKillhouse.exe')
$updater=Get-Item -LiteralPath (Join-Path $bin 'EncoreUpdate.exe')
if($updater.VersionInfo.ProductName -ne 'Iron Killhouse Encore'){throw 'Missing Windows updater'}
if ($player.VersionInfo.ProductVersion -ne $version){throw "Expected Windows player version $version"}
foreach ($guide in 'README.txt','新版说明.txt') {
    $header=(Get-Content -LiteralPath (Join-Path $bin $guide) -TotalCount 3) -join ' '
    if ($header -notmatch ('ENCORE\s+'+[regex]::Escape($version)+'(?![\d.])')){throw "Version mismatch in $guide"}
}
$runtime=Join-Path $data 'Managed\TacOps.Runtime.dll'
foreach($library in 'Unity.Netcode.Runtime.dll','Unity.Networking.Transport.dll'){
    if(!(Test-Path -LiteralPath (Join-Path $data "Managed\$library"))){throw "Missing LAN dependency $library"}
}
$stream=[IO.File]::OpenRead($runtime)
$required=@{
    EncoreAtmosphere='Apply'
    EncoreYard='SetWet'
    EncoreCircuit='Begin','UpdateGhost','RefreshPath'
    TacOpsShellController='TickPhotos','BuildEncoreHome','TickEncore','BuildPauseMenu','BuildClock','BuildResults','OpenLan','TickLan','TrackAllies'
    LanRoom='Open','Begin','Approve','Receive','ApplySpawn','ResolveAttack','SendFrames','ReadFrames','ApplyEvent','TickRound','IndexScene','Leave'
    TacOpsTacticalLaser='ComputeIsSuppressed','UpdateDualLayerLaserGeometry'
    TacOpsHudController='MountScore'
    TacOpsPlayerMotor='CarveSlide','TryWallPush','TryVaultPush','IntegrateLocomotion','BeginLandingSlide','CheckCounterStep','TrySideStep','DriveSideStep','ResolveLanding'
    TacOpsWeaponController='RefreshShotSpread','InterruptReload','TickMagazineTransition','TickWeaponSwap'
    TacOpsEnemyAI='PrepareArena','TickTactics','AnnounceBurst','TryBound','ResolveRevenge','UpdateTracking','ResolveAimTarget','BeginCorner','ReadReturn','TickHarborDuel','LastHarborExit','TrackMovement','LoseBalance','StepBalance','DeathVelocity',
        'TryFollowUp','ReadFootwork','ExpectingReturn','SightPlayer','PickMove','TryDuelMove','TryTravel','TickDuelMove',
        'SetDuelStance','ConsiderCounterMove','SlideContact','TickExchange','ChooseExchange','UpdateEvasion','BeginDuelStep','AdjustDuelCapsule',
        'StudyDuel','ObserveDischarge','KeepExample','TickImitation','CopyTravel','MatchBurst'
    HarborCrossfire='ReadExit'
    TacOpsEnemyAnimator='ShowRivalWraps','UpdateVisorGlintVisual','TriggerHitReaction','BreakWeight','BendLeg','ApplyDuelPose','PlantFoot','SlideLeg','JumpLeg','ApplyEvasionPose','BraceFoot'
    TacOpsEnemyRagdoll='IsLeg','ActivateRagdoll','ApplyFatalImpulse','BodyLanded'
    TacOpsWeaponPickup='OnCollisionEnter'
    TacOpsBodyContact='OnCollisionEnter'
    TacOpsVfxManager='ScatterArmorChips'
    TacOpsAudioManager='OnElimination','PlayElimination','PlayArmorBreakV10','GetMultiKillPitch','PlayBotSlide'
}
$found=@()
$required.TacOpsShellController+=@('UpdateNav','OpenUpdates','CheckRelease','UpdateNow','AcknowledgeBoot','ToggleAutomaticUpdates','RefreshAutoSwitch','ShowProgress','RestartWithUpdate')
$required.EncoreDownload=@('Start','Pause','Run','Report')
$required.Installation=@('Plan','Prepare','CheckStaged')
$required.Transfer=@('Stage','Download','DownloadPatch')
$required.LanRoom+=@('Handshake','CheckGuest')
$required.EncoreRelease=@('Read','NewerThan')
try {
    $pe=[System.Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $md=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach ($handle in $md.TypeDefinitions){
            $t=$md.GetTypeDefinition($handle)
            $name=$md.GetString($t.Name)
            if(!$required.ContainsKey($name)){continue}
            $methods=foreach($m in $t.GetMethods()){$md.GetString($md.GetMethodDefinition($m).Name)}
            foreach($method in $required[$name]){
                if($method -notin $methods){throw "Missing compiled method $name.$method"}
                $found+="$name.$method"
            }
            $required.Remove($name)
        }
    } finally { $pe.Dispose() }
} finally { $stream.Dispose() }
if($required.Count){throw "Missing runtime types $($required.Keys -join ', ')"}
$manifest=[Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data 'globalgamemanagers')))
if ($FullArsenal) {
    # Unity keeps the Resources paths in the player manifest, not in the object payload.
    foreach ($id in 'M4A1','MP7','M1911','M870','KR76','MG55','SR7','HC50','Chigurh','Oryx') {
        foreach ($prefix in 'TacticalFPS','TacticalFPS/Display','Arsenal') {
            if (!$manifest.Contains("$prefix/$id",[StringComparison]::OrdinalIgnoreCase)) {
                throw "Missing weapon resource $prefix/$id"
            }
        }
    }
    foreach ($folder in 'FieldActions','FieldShots') {
        $clips=@(Get-ChildItem -LiteralPath (Join-Path $root "Assets/Resources/$folder") -File -Filter '*.wav')
        $expected=if ($folder -eq 'FieldActions') {29} else {7}
        if ($clips.Count -ne $expected){throw "Expected $expected clips in $folder"}
        foreach ($clip in $clips) {
            $key="$folder/$($clip.BaseName)"
            if (!$manifest.Contains($key,[StringComparison]::OrdinalIgnoreCase)){throw "Missing weapon sound $key"}
        }
    }
}
$scenes='BreachHouse','HarborDepot','Killhouse_Main'
foreach($scene in $scenes){
    if(!$manifest.Contains("/$scene.unity")){throw "Missing scene entry $scene"}
}
$harbor=[Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data 'level1')))
$routes='South_BlueSpine','South_Transfer','South_Receiver','East_DropStack','Col_Linkspan','North_Customs','CP_Freight_WindowIn','CP_Freight_EastRoof'
foreach($route in $routes){
    if(!$harbor.Contains($route)){throw "Missing harbor route $route"}
}
foreach ($level in 0..2) {
    $mapText = if ($level -eq 1) { $harbor } else { [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data "level$level"))) }
    $stairs = @(4,6,2)[$level]
    $slopes = @(2,4,0)[$level]
    $towerPieces = @(0,8,0)[$level]
    if ([regex]::Matches($mapText,'Stair_Grating').Count -ne $stairs -or
        [regex]::Matches($mapText,'Stair_SteelFrame').Count -ne $stairs -or
        [regex]::Matches($mapText,'Stair_WalkSlope').Count -ne $slopes -or
        [regex]::Matches($mapText,'Tower_Steel').Count -ne $towerPieces) { throw "Unexpected stair geometry in level $level" }
    if ($level -eq 2) { continue }
    $count = if ($level -eq 1) { 7 } else { 2 }
    $drums = if ($level -eq 1) { 10 } else { 8 }
    foreach ($part in 'Col_Chassis','Col_Tine_L','Col_Tine_R','Col_CabRoof') {
        if ([regex]::Matches($mapText,$part).Count -ne $count) { throw "Unexpected forklift geometry $part in level $level" }
    }
    if ($mapText.Contains('Col_Forks') -or $mapText.Contains('Col_PalletReel') -or
        [regex]::Matches($mapText,'Col_SpoolLipFront').Count -ne $drums) { throw "Stale prop collision in level $level" }
}
$names='Coast','District','Signal','Pavement','Yard','Yard0','Yard1','Yard2'
foreach($map in 0..2){foreach($sky in 0..2){$names+="Scene$map$sky"}}
$resources=[Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data 'resources.assets')))
foreach($name in $names){
    $asset="Encore/$name"
    if($manifest.Contains($asset,[StringComparison]::OrdinalIgnoreCase) -or $resources.Contains($name,[StringComparison]::OrdinalIgnoreCase)){continue}
    throw "Resource $asset not found in build"
}
[PSCustomObject]@{
    Product=$info[1]; Version=$version; Scenes=$scenes; ResourceNames=$names; Methods=$found; HarborRoutes=$routes
    RuntimeSHA256=(Get-FileHash -LiteralPath $runtime).Hash
}
