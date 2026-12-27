using UnityEngine;

namespace TacOps.Core
{
    // Immutable-in-use samples. No texture loads, volume lookups or allocations
    // when sampling a transition, including a change of mind halfway through.
    internal struct WeatherFrame
    {
        public Color haze, high, cloud, halo, sunlight;
        public Quaternion direction;
        public float intensity, shadow, density, cover, dusk, whiteout, local;
        public float rain, snow, moisture, motes, wind;
        public float exposure, contrast, saturation, warmth, dark, original;

        static float Ease(float a, float b, float t) => Mathf.SmoothStep(a, b, t);

        public static WeatherFrame Blend(in WeatherFrame a, in WeatherFrame b, float t)
        {
            if (t <= 0) return a;
            if (t >= 1) return b;
            // Clouds lead the first drops. The last drops leave the road
            // reflective for a while, even after the sky starts to clear.
            float sky = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(b.cover > a.cover ? 0 : .12f,
                b.cover > a.cover ? .82f : 1, t));
            float front = Mathf.SmoothStep(0, 1, t);
            float wet = Mathf.InverseLerp(.29f, 1, t);
            float arrive = Mathf.InverseLerp(.21f, .94f, t);
            float leave = Mathf.InverseLerp(0, .68f, t);
            return new WeatherFrame {
                haze = Color.Lerp(a.haze,b.haze,front), high = Color.Lerp(a.high,b.high,sky),
                cloud = Color.Lerp(a.cloud,b.cloud,sky), halo = Color.Lerp(a.halo,b.halo,sky),
                sunlight = Color.Lerp(a.sunlight,b.sunlight,front),
                direction = Quaternion.Slerp(a.direction,b.direction,front),
                intensity = Mathf.Lerp(a.intensity,b.intensity,front), shadow = Mathf.Lerp(a.shadow,b.shadow,sky),
                density = Mathf.Lerp(a.density,b.density,front), cover = Mathf.Lerp(a.cover,b.cover,sky),
                dusk = Mathf.Lerp(a.dusk,b.dusk,front), whiteout = Mathf.Lerp(a.whiteout,b.whiteout,front),
                local = Mathf.Lerp(a.local,b.local,front),
                rain = Ease(a.rain,b.rain,b.rain>a.rain ? arrive : leave),
                snow = Ease(a.snow,b.snow,b.snow>a.snow ? arrive : leave),
                moisture = Ease(a.moisture,b.moisture,wet),
                motes = Mathf.Lerp(a.motes,b.motes,sky), wind = Mathf.Lerp(a.wind,b.wind,sky),
                exposure = Mathf.Lerp(a.exposure,b.exposure,front), contrast = Mathf.Lerp(a.contrast,b.contrast,front),
                saturation = Mathf.Lerp(a.saturation,b.saturation,front), warmth = Mathf.Lerp(a.warmth,b.warmth,front),
                dark = Mathf.Lerp(a.dark,b.dark,front), original = Mathf.Lerp(a.original,b.original,front)
            };
        }
    }

    internal static class EncoreDistrictLighting
    {
        static Color C(int rgb) => new Color32((byte)(rgb >> 16),(byte)(rgb >> 8),(byte)rgb,255);

        // The two yards retain their own light calibration. Each district keeps
        // its baked time of day in slot 0, independent of the standard presets.
        internal static WeatherFrame Sample(int id, int w, bool port, Quaternion rotation, Color lamp, float energy)
        {
            bool yard = id == 0, alpine = id == 9;
            float light = yard ? energy : alpine ? 2.52f : 3.05f;
            float yaw = yard ? rotation.eulerAngles.y : alpine ? 114 : id == 7 ? 26 : 46;
            float pitch = yard ? rotation.eulerAngles.x : 49;
            float fogScale = yard ? (port ? 1.14f : 1.55f) : alpine ? .73f : 1;
            var f = new WeatherFrame {
                haze=C(yard?0xc3d5e1:alpine?0xbed2ec:0xa9c7e1), high=C(0x1e63af), cloud=C(0xfaf9ef),
                halo=C(0xffefd1), sunlight=yard?lamp:C(0xffecd4), intensity=light*(yard?.91f:1),
                direction=Quaternion.Euler(pitch,yaw,0), shadow=alpine?.78f:.86f,
                density=(alpine?.0037f:.0046f)*fogScale, motes=0, wind=.24f, local=id==3?.29f:.64f,
                exposure=yard?-.16f:alpine?-.123f:-.03f,
                contrast=yard?4:6, saturation=yard?-7:-2, warmth=2
            };
            if (w == 1) return f;
            f.local = .64f;
            f.motes = 0;
            switch (w)
            {
                case 0:
                    f.original=1;
                    f.local=1;
                    if (alpine)
                    {
                        f.direction=Quaternion.Euler(17.3f,114,0);
                        f.sunlight=C(0xffcc8d); f.halo=C(0xffbf74);
                        f.snow=.19f; f.intensity=3.26f;
                    }
                    else if (yard)
                    {
                        f.dusk=1; f.motes=1; f.direction=Quaternion.Euler(19,yaw+8,0);
                        f.high=C(0x29507c); f.haze=C(0xd2bcae); f.cloud=C(0xffc58f); f.halo=C(0xffba66);
                        f.sunlight=C(0xffdab2); f.intensity=light*.94f; f.shadow=.82f;
                        f.density=port?.00676f:.0089f; f.exposure=-.1f; f.saturation=-10; f.warmth=4;
                    }
                    else
                    {
                        bool night=id==3;
                        f.direction=night?Quaternion.Euler(38,57,0):Quaternion.Euler(22,21,0);
                        f.haze=C(night?0x182936:0x5c7894); f.high=C(night?0x08121f:0x0b1e30);
                        f.cloud=C(night?0x233c4e:0x577592); f.sunlight=C(0xadcdff);
                        f.intensity=night?.471f:.96f; f.dusk=f.dark=1;
                        f.cover=night?1:.938f; f.shadow=night?.67f:.51f; f.wind=night?.67f:.45f;
                        f.density=night?.0083f:.0041f; f.exposure=night?.257f:.204f;
                        f.contrast=night?7:8; f.saturation=night?-9:-4; f.warmth=night?2:-1;
                        f.rain=night?.71f:0; f.moisture=night?1:0;
                    }
                    break;
                case 2: // A broken cloud layer with gaps of sunlight.
                    f.haze=C(0x8ba5b3); f.high=C(0x355578); f.cloud=C(0x92a1af);
                    f.sunlight=C(0xd4e7ff); f.intensity=light*.62f; f.shadow=.58f;
                    f.density=.0075f*fogScale; f.cover=.71f; f.wind=.52f;
                    f.rain=.43f; f.moisture=.63f; f.saturation=-9; f.exposure=.03f; f.warmth=-1;
                    break;
                case 3:
                    f.haze=C(0xb3bfc8); f.high=C(0x526983); f.cloud=C(0xc7cdd4);
                    f.sunlight=C(0xe1ebf7); f.intensity=light*.75f; f.shadow=.42f;
                    f.density=.0056f*fogScale; f.cover=.58f; f.wind=.41f;
                    f.warmth=0; f.saturation=-6; f.motes=.22f;
                    break;
                case 4:
                    f.haze=C(0xb9c0bf); f.high=C(0x81949f); f.cloud=C(0xcad2d0);
                    f.direction=Quaternion.Euler(26,yaw,0); f.sunlight=C(0xffede0);
                    f.intensity=light*.69f; f.shadow=.37f; f.whiteout=.73f;
                    f.density=yard?(port?.0138f:.017f):alpine?.0102f:.0124f;
                    f.cover=.77f; f.wind=.08f; f.contrast=3; f.saturation=-13; f.warmth=1;
                    break;
                case 5:
                    f.haze=C(0x637d90); f.high=C(0x1c3049); f.cloud=C(0x707f8b);
                    f.sunlight=C(0xb6cde7); f.intensity=light*.43f; f.shadow=.35f;
                    f.density=.0102f*fogScale; f.cover=f.wind=f.rain=f.moisture=1;
                    f.exposure=yard?.1f:.065f; f.saturation=-14; f.warmth=-4;
                    break;
                case 6:
                    f.haze=C(0xadc0d2); f.high=C(0x456481); f.cloud=C(0xcaddf1);
                    f.sunlight=C(0xd3e4ff); f.intensity=light*.58f; f.shadow=.46f;
                    f.density=alpine?.0093f:.0091f*fogScale; f.whiteout=.9f; f.cover=.82f;
                    f.snow=1; f.wind=.62f; f.saturation=-12; f.warmth=-3;
                    break;
                case 7:
                    f.haze=C(0xe4c3ae); f.high=C(0x42659c); f.cloud=C(0xffb897);
                    f.halo=C(0xffbd77); f.sunlight=C(0xffd8b5); f.direction=Quaternion.Euler(13,yaw-19,0);
                    f.intensity=light*.81f; f.shadow=.76f; f.density=.0079f*fogScale;
                    f.dusk=.39f; f.wind=.17f; f.motes=.82f; f.warmth=6; f.saturation=-3;
                    break;
            }
            return f;
        }
    }
}
