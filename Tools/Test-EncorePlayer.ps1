#requires -Version 7.0
# Check the output the player actually loads. Metadata only. Does not start a game.
[CmdletBinding()]
param([switch]$FullArsenal, [switch]$Staged)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$bin=Join-Path $root $(if ($Staged) { 'Build_EncoreStaging' } else { 'Build_TacOps' })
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
    EncoreAtmosphere='Apply','BeginMatch','TickWeather','UpdateParticles','Present','AdvanceSky'
    EncoreClouds='Render','Configure','Dispatch','Dispose'
    EncoreNoiseTable='Bind'
    EncoreWeather='NewPlan','Name','get_Preview'
    WeatherForecast='Start','At'
    WeatherFrame='Blend'
    EncoreDistrict='Outside','TryReturn'
    EncoreDistrictLighting='Sample'
    EncoreReflections='Setup','TrySurfaceBelow','Capture'
    TacOpsMapCatalog='IndexOf','IsDistrict','IsRange'
    FiringRange='Begin'
    EncoreYard='SetWet','Cladding'
    EncoreCircuit='Begin','UpdateGhost','RefreshPath'
    TacOpsShellController='TickPhotos','BuildEncoreHome','TickEncore','BuildPauseMenu','BuildClock','BuildResults','OpenLan','TickLan','TrackAllies'
    LanRoom='Open','Begin','Approve','Receive','ApplySpawn','ResolveAttack','SendFrames','ReadFrames','ApplyEvent','TickRound','IndexScene','Leave'
    TacOpsTacticalLaser='ComputeIsSuppressed','UpdateDualLayerLaserGeometry'
    TacOpsHudController='MountScore','MountElimination','ConfirmElimination','TickElimination','PushFeedRow','LayoutFeedRow','PlaceFeedIcon'
    FeedIcons='Get','Bounds'
    EliminationCrest='Prepare','Present','Fit','OnPopulateMesh','BakePlates','Travel','Quad','Relight','BakeRelief','Flare'
    GroundStride='Advance','Land','Surface'
    BootSteps='Play'
    TacOpsPlayerMotor='CarveSlide','TryWallPush','TryVaultPush','IntegrateLocomotion','BeginLandingSlide','CheckCounterStep','TrySideStep','DriveSideStep','ResolveLanding','get_SlideSupport','get_FootPlant'
    TacOpsWeaponController='RefreshShotSpread','InterruptReload','TickMagazineTransition','TickWeaponSwap','BeginWeaponSwap','SwapPhases','get_SwapDuration'
    TacOpsEnemyAI='PrepareArena','TickTactics','AnnounceBurst','TryBound','ResolveRevenge','UpdateTracking','ResolveAimTarget','BeginCorner','ReadReturn','TickHarborDuel','LastHarborExit','TrackMovement','LoseBalance','StepBalance','DeathVelocity',
        'TryFollowUp','ReadFootwork','ExpectingReturn','SightPlayer','PickMove','TryDuelMove','TryTravel','TickDuelMove',
        'SetDuelStance','ConsiderCounterMove','SlideContact','TickExchange','ChooseExchange','UpdateEvasion','BeginDuelStep','AdjustDuelCapsule',
        'StudyDuel','ObserveDischarge','KeepExample','TickImitation','CopyTravel','MatchBurst'
    HarborCrossfire='ReadExit'
    TacOpsEnemyAnimator='ShowRivalWraps','UpdateVisorGlintVisual','TriggerHitReaction','BreakWeight','ApplyDuelPose','PlantFoot','SlideLeg','JumpLeg','ApplyEvasionPose','BraceFoot','BraceOnImpact'
    TacOpsEnemyRagdoll='IsLeg','ActivateRagdoll','ApplyFatalImpulse','BodyLanded','StrideSpin','TransferContact'
    TacOpsWeaponPickup='OnCollisionEnter'
    TacOpsBodyContact='OnCollisionEnter'
    TacOpsVfxManager='ScatterArmorChips','StepCase','BounceCase','TickThermalWake','VentGas'
    TacOpsAudioManager='OnElimination','PlayElimination','PlayArmorBreakV10','GetMultiKillPitch','PlayBotSlide','PlayActionCycle','CreateActionClick','MeasureRoom','ShotCoverage','PlayRemoteRoomReturn'
    TacOpsCameraRig='ShotRay','CounterRecoil','get_ShakeGain'
    WeaponAttachmentConfig='NormalizeRails','get_HasLaser','get_HasVerticalGrip'
    BalisongView='Attack','StrikePose','SupportElbow','Present','Tick'
    KarambitView='ReadPose','Present','Tick','Thrust','Attack','get_ContactFraction'
    MatchKnife='Lock','get_UseKarambit'
    ProceduralWeaponRig='MotionLook','UpdateRecoilSpring','AdvanceSight','ApplyShotImpulse','BuildGripAttachment','BuildSideRailAttachment'
    ShotResponse='At','BurstWindow'
}
$found=@()
$required.TacOpsVfxManager+=@('BuildBloodVeil','EmitBloodVeil')
$required.TacOpsAudioManager+=@('PrepareFootfalls','PickContact','PlayContact','PlayRemoteStep','MixBoot','UpdateFootfalls')
$required.TacOpsShellController+=@('UpdateNav','OpenUpdates','CheckRelease','UpdateNow','AcknowledgeBoot','ToggleAutomaticUpdates','RefreshAutoSwitch','ShowProgress','RestartWithUpdate')
$required.EncoreDownload=@('Start','Pause','Run','Report')
$required.Installation=@('Plan','Prepare','CheckStaged')
$required.Transfer=@('Stage','Download','DownloadPatch')
$required.LanRoom+=@('Handshake','CheckGuest','get_WeatherPlan','get_WeatherSeconds')
$required.TacOpsShellController+=@('BuildWeatherSettings','ToggleWeather','PickWeather','SetWeatherMode')
$required.TacOpsShellController+=@('BuildSettingsPages','SwitchSettingsTab','SyncSettingsSwitches','ShowReset','RefreshSettingsPages','FeedbackRows','SetFeedback')
$required.EncoreRelease=@('Read','NewerThan')
try {
    $pe=[System.Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $md=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach ($handle in $md.TypeDefinitions){
            $t=$md.GetTypeDefinition($handle)
            $name=$md.GetString($t.Name)
            if($name -eq 'RenderSurveyTemp'){throw 'Temporary rendering benchmark included in player'}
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
    foreach ($lib in 'Assembly-CSharp','RecoilAnimation.Runtime','KAnimationCore.Runtime') {
        if (!(Test-Path -LiteralPath (Join-Path $data "Managed/$lib.dll"))) {throw "Missing field kit dependency $lib"}
    }
    $binary = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes($runtime))
    if ($binary -match 'RailTest|FieldCheck\x00|SoundCheck\x00|ActionCheck\x00') {throw 'Diagnostic runtime is not for shipping'}
    if (!$manifest.Contains("Encore/Operators",[StringComparison]::OrdinalIgnoreCase) -or $manifest.Contains("TacticalFPS/FieldOperators",[StringComparison]::OrdinalIgnoreCase)) {throw 'Unexpected bot wardrobe'}
    $kit = @('Ballistics','Karambit/Rig','Karambit/Moves','Balisong/Balisong','Balisong/Poses','Balisong/CloseHit',
        'Sights/DMCO','Sights/Holograph','Sights/MicroRedDot','Sights/MicroRedDot_Picatinny',
        'Rails/TR15_Grip','Rails/AngledForegrip','Rails/Zetco_MountedGrip','Rails/LS3_Flashlight',
        'Rails/Phantom_TAC','Rails/MicroRedDot_Canted','Rails/MCS_Suppressor','Rails/TR15_Suppressor',
        'Recoil/Recoil_AK105','Recoil/Recoil_Herrington_11-87','Recoil/Recoil_Mk14EBR',
        'Recoil/Recoil_Oryx_SRM-12','Recoil/Recoil_R08','Recoil/Recoil_TR15','Recoil/Recoil_WK-11_Viper',
        'Recoil/Shake_Pistol','Recoil/Shake_Revolver','Recoil/Shake_Rifle_Heavy','Recoil/Shake_Rifle_Light','Recoil/Shake_Shotgun')
    $kit += foreach($item in 'Micro','Iron','Holo','Reflex','Dual','Twin','DMCO','Phantom','TR15','MCS','Brake','TacticalLaser','VerticalGrip','Angled','Zetco','Flashlight'){"Workshop/$item"}
    $kit += foreach($take in 1..8){"Balisong/Twist0$take"}
    $kit += foreach($take in 1..7){"Balisong/Close0$take"}
    foreach ($resource in $kit) {
        if (!$manifest.Contains("TacticalFPS/$resource",[StringComparison]::OrdinalIgnoreCase)) {
            throw "Missing field kit resource $resource"
        }
    }
    $handling = Get-ChildItem -LiteralPath (Join-Path $root 'Assets/Resources/FieldReports/Handling') -File -Filter '*.wav'
    if ($handling.Count -ne 45) {throw 'Expected 45 handling clips'}
    foreach ($file in $handling) {
        if (!$manifest.Contains("FieldReports/Handling/$($file.BaseName)",[StringComparison]::OrdinalIgnoreCase)) {
            throw "Missing handling clip $($file.BaseName)"
        }
    }
    foreach ($surface in 'Stone','Steel','Wood','Soil','Snow','Wet','Roll','Drive','Brake','Land','Kit','Room') {
        foreach ($variant in 0..7) {
            $key = "Footfalls/$surface$variant"
            if (!$manifest.Contains($key,[StringComparison]::OrdinalIgnoreCase)) {
                throw "Missing footstep sample $key"
            }
        }
    }
    foreach ($id in 'M4A1','MP7','M1911','M870','KR76','MG55','SR7','HC50','Chigurh','Oryx') {
        $lastTake = if ($id -eq 'M4A1') {19} else {11}
        foreach ($take in 0..$lastTake) {
            $key = "FieldReports/$id/{0:D2}" -f $take
            if (!$manifest.Contains($key,[StringComparison]::OrdinalIgnoreCase)) {
                throw "Missing first-person gun sound $key"
            }
        }
        foreach ($prefix in 'TacticalFPS','TacticalFPS/Display','Arsenal') {
            if (!$manifest.Contains("$prefix/$id",[StringComparison]::OrdinalIgnoreCase)) {
                throw "Missing weapon resource $prefix/$id"
            }
        }
    }
    foreach ($take in 0..23) {
        $key = "FieldReports/Surfaces/{0:D2}" -f $take
        if (!$manifest.Contains($key,[StringComparison]::OrdinalIgnoreCase)) {throw "Missing material sound $key"}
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
$scenes='HarborDepot','Killhouse_Main','SummitLine','LastFerry','Blackout'
$lastEntry=-1
foreach($scene in $scenes){
    $entry=$manifest.IndexOf("/$scene.unity",[StringComparison]::Ordinal)
    if($entry -lt 0){throw "Missing scene entry $scene"}
    if($entry -le $lastEntry){throw "Unexpected scene order at $scene"}
    $lastEntry=$entry
}
if(Test-Path -LiteralPath (Join-Path $data 'level5')){throw 'Unexpected extra level in five-map build'}
$harbor=[Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data 'level0')))
$routes='South_BlueSpine','South_Transfer','South_Receiver','East_DropStack','Col_Linkspan','North_Customs','CP_Freight_WindowIn','CP_Freight_EastRoof'
foreach($route in $routes){
    if(!$harbor.Contains($route)){throw "Missing harbor route $route"}
}
foreach ($level in 0..1) {
    $mapText = if ($level -eq 0) { $harbor } else { [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data "level$level"))) }
    $stairs = @(6,2)[$level]
    $slopes = @(4,0)[$level]
    $towerPieces = @(8,0)[$level]
    if ([regex]::Matches($mapText,'Stair_Grating').Count -ne $stairs -or
        [regex]::Matches($mapText,'Stair_SteelFrame').Count -ne $stairs -or
        [regex]::Matches($mapText,'Stair_WalkSlope').Count -ne $slopes -or
        [regex]::Matches($mapText,'Tower_Steel').Count -ne $towerPieces) { throw "Unexpected stair geometry in level $level" }
    if ($level -eq 1) { continue }
    $count = 7
    $drums = 10
    foreach ($part in 'Col_Chassis','Col_Tine_L','Col_Tine_R','Col_CabRoof') {
        if ([regex]::Matches($mapText,$part).Count -ne $count) { throw "Unexpected forklift geometry $part in level $level" }
    }
    if ($mapText.Contains('Col_Forks') -or $mapText.Contains('Col_PalletReel') -or
        [regex]::Matches($mapText,'Col_SpoolLipFront').Count -ne $drums) { throw "Stale prop collision in level $level" }
}
$mapReport = @()
$newRoutes='Surfaces','Play space','Interactions','Reinforcements','Beyond the crossing','Ramp','Rail support','Armory'
# Unity may store a shared texture or material alongside the startup scene.
$commonArt=[Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data 'sharedassets0.assets')))
foreach ($index in 0..2) {
    $level = $index + 2
    $mapText = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data "level$level")))
    $id = @('09','07','03')[$index]
    $landmark = @('Steel caterpillar','Steel deck','Steel seats')[$index]
    foreach($part in ($newRoutes+@('Encore District','Cover 001','Tactical_Navigation','Glass_Pane_Intact',$landmark))){
        if(!$mapText.Contains($part)){throw "Missing $part in map $id"}
    }
    foreach($legacy in 'South_BlueSpine','North_Customs','Architecture_Static_L10','Environment_Killhouse','Harbor_FreightRoutes','Stair_WalkSlope'){
        if($mapText.Contains($legacy)){throw "Stale level object $legacy in $id"}
    }
    $counts = [ordered]@{
        '(?:Flank|Spawn) [0-9]{2}(?![0-9])' = @(47,40,39)[$index]
        'Cover [0-9]{3}(?![0-9])' = @(205,202,73)[$index]
        'Beyond the crossing' = @(3,1,6)[$index]
        'Rail support' = @(54,115,55)[$index]
        'Glass_Pane_Intact' = @(97,79,33)[$index]
        'PF_ResupplyStation' = @(9,8,7)[$index]
    }
    foreach($item in $counts.GetEnumerator()){
        $actual = [regex]::Matches($mapText,$item.Key).Count
        if($actual -ne $item.Value){throw "In map $id found $actual matches of $($item.Key), expected $($item.Value)"}
    }
    $art = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data "sharedassets$level.assets")))
    $markers = @("Lamp field $id","Transport $id","Finish $id.-1")
    $materials = @('SurfaceColour','SurfaceRelief','Safety glass','Practical glows')
    if($index -eq 0){ $materials += 'Imprints'; $markers += 'Rime' }
    if($index -eq 2){ $markers += 'Stressed pane' }
    foreach($key in $markers) {
        if(!$art.Contains($key)){throw "Missing packaged map art $key for $id"}
    }
    foreach($key in $materials) {
        if(!$art.Contains($key) -and !$commonArt.Contains($key)){throw "Missing packaged material $key for $id"}
    }
    $fittings=[regex]::Matches($art,'Fitting [0-9]+').Count
    if($fittings -ne @(86,68,56)[$index]){throw "Unexpected interactive mesh count in map $id. Found $fittings"}
    $art=$null
    $mapReport+=[PSCustomObject]@{Code=$id;Scene=$scenes[$level];Landmark=$landmark;Checks=$counts;Fittings=$fittings}
}
$commonArt=$null
$names='CloudVolume','CloudLight','Coast','District','Signal','Pavement','Yard','Yard0','Yard1','Yard2','DistrictSky','World','Glare','Updraft','Faceplate','Site09','Site07','Site03','Sky09','Sky07','Sky03','BarrelWake'
if ($FullArsenal) { $names+='FeedIcons' }
foreach($map in 0..4){foreach($sky in 0..2){$names+="Scene$map$sky"}}
$resources=[Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Join-Path $data 'resources.assets')))
foreach($name in $names){
    $asset="Encore/$name"
    if($manifest.Contains($asset,[StringComparison]::OrdinalIgnoreCase) -or $resources.Contains($name,[StringComparison]::OrdinalIgnoreCase)){continue}
    throw "Resource $asset not found in build"
}
[PSCustomObject]@{
    Product=$info[1]; Version=$version; Scenes=$scenes; ResourceNames=$names; Methods=$found; HarborRoutes=$routes; Districts=$mapReport
    RuntimeSHA256=(Get-FileHash -LiteralPath $runtime).Hash
}
