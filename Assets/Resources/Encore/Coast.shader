Shader "Encore/Coast" {
 Properties {
    _SunDir("Direction to sun",Vector)=(0,1,0,0)
    _Haze("Horizon",Color)=(1,1,1,1)
    _High("Zenith",Color)=(1,1,1,1)
    _Cloud("Cloud albedo",Color)=(1,1,1,1)
    _SunColor("Sunlight",Color)=(1,1,1,1)
    _Rain("Cloud cover",Float)=0
    _Dusk("Dusk",Float)=0
    _Whiteout("Alpine mist",Float)=0
    _Location("Location",Float)=0
    [NoScaleOffset] _CloudVolume("Density",3D)="white"{}
    [NoScaleOffset] _EarlierClouds("Previous illumination",2D)="black"{}
    [NoScaleOffset] _LaterClouds("Next illumination",2D)="black"{}
    _HasClouds("Volumetric lighting",Float)=0
    _CloudBlend("Lighting blend",Float)=0
    _CloudDrift("Advection",Vector)=(0,0,0,0)
    _SkyTime("Weather clock",Vector)=(0,0,0,0)
 }
 SubShader {
  Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
  Cull Off ZWrite Off
  UsePass "Encore/DistrictSky/ATMOSPHERE"
 }
}
