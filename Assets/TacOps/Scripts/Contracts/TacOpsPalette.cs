using UnityEngine;

namespace TacOps.Contracts
{
    /// <summary>
    /// Single source of truth for the OPERATION: IRON KILLHOUSE visual palette.
    /// Zero untinted white or Default-Material surfaces should be used anywhere in TacOps.
    /// </summary>
    public static class TacOpsPalette
    {
        // Primary Architecture & Cover
        public static readonly Color FloorAsphalt    = FromHex("#2C3138");
        public static readonly Color WallConcrete    = FromHex("#4A5058");
        public static readonly Color SteelDark       = FromHex("#1F252D");
        public static readonly Color CoverOlive      = FromHex("#475245");
        public static readonly Color CoverRust       = FromHex("#6E3F32");
        public static readonly Color ShadowSlate     = FromHex("#121822");
        public static readonly Color SkyDusk         = FromHex("#3A4E66");

        // Tactical Signal Accents
        public static readonly Color AccentAmber     = FromHex("#F59E0B");
        public static readonly Color ThreatCrimson   = FromHex("#E53935");
        public static readonly Color FriendlyCyan    = FromHex("#38BDF8");

        // HUD Typography & Surfaces
        public static readonly Color HudTextPrimary  = FromHex("#E8EDF2");
        public static readonly Color HudTextMuted    = FromHex("#8D99A8");
        public static readonly Color HudPanelBg      = new Color(0.051f, 0.067f, 0.090f, 0.80f);
        public static readonly Color HudPanelBorder  = new Color(0.227f, 0.306f, 0.400f, 0.72f);

        // Lighting & Atmosphere
        public static readonly Color KeyLightCool    = FromHex("#B8D0EB");
        public static readonly Color AmbientEquator  = FromHex("#252D38");
        public static readonly Color AmbientGround   = FromHex("#191512");
        public static readonly Color FloodlightAmber = FromHex("#FFB454");
        public static readonly Color InteriorCyan    = FromHex("#7DD3FC");
        public static readonly Color FogSlate        = FromHex("#18202B");
        public static readonly Color VignetteDark    = FromHex("#0D1117");

        // Daylight Atmosphere & Tactical Laser Accents
        public static readonly Color DaySunWarm        = FromHex("#FFF1D6");
        public static readonly Color DaySkyZenith      = FromHex("#4A7FB5");
        public static readonly Color DayAmbientEquator = FromHex("#8BA3BA");
        public static readonly Color DayAmbientGround  = FromHex("#4D4944");
        public static readonly Color DayFogMist        = FromHex("#B8C9D9");
        public static readonly Color LaserBeamCrimson  = FromHex("#FF1E2D");
        public static readonly Color LaserBeamGreen    = FromHex("#22FF66");

        // Optic Reticle Colors
        public static readonly Color ReticleAmber    = FromHex("#F59E0B");
        public static readonly Color ReticleCrimson  = FromHex("#FF1A1A");
        public static readonly Color ReticleCyan     = FromHex("#38BDF8");
        public static readonly Color ReticleGreen    = FromHex("#22C55E");

        public static Color FromHex(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color parsed))
            {
                return parsed;
            }
            return Color.magenta;
        }

        public static Color GetReticleColor(ReticleColorOption option)
        {
            switch (option)
            {
                case ReticleColorOption.Crimson: return ReticleCrimson;
                case ReticleColorOption.Cyan:    return ReticleCyan;
                case ReticleColorOption.Green:   return ReticleGreen;
                case ReticleColorOption.Amber:
                default:                         return ReticleAmber;
            }
        }
    }
}
