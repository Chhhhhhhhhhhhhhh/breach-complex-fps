using TMPro;
using UnityEngine;
using TacOps.Contracts;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TacOps.UI
{
    /// <summary>
    /// Centralized serialized reference bundle for all TacOps UI fonts and sprites.
    /// Eliminates all Resources.Load usage while guaranteeing zero untinted white default UI squares.
    /// </summary>
    [CreateAssetMenu(fileName = "TacOpsUiAssets", menuName = "TacOps/UI Assets")]
    public sealed class TacOpsUiAssetsSO : ScriptableObject
    {
        public const string DefaultAssetPath = "Assets/TacOps/UI/Sprites/TacOpsUiAssets.asset";
        public const string DefaultFontPath = "Assets/TacOps/UI/Fonts/Rajdhani-Bold SDF.asset";
        public const string DefaultSpritesFolder = "Assets/TacOps/UI/Sprites";

        [Header("Typography")]
        public TMP_FontAsset FontAsset;

        [Header("Panels, Buttons & Bars")]
        public Sprite PanelChamfer;
        public Sprite ButtonTac;
        public Sprite BarTac;

        [Header("Reticle & Combat Feedback")]
        public Sprite CrosshairBar;
        public Sprite CrosshairDot;
        public Sprite ShotgunSpreadRing;
        public Sprite HitmarkerX;
        public Sprite DamageArc;
        public Sprite VignetteDamage;

        [Header("Radar & Compass Blips")]
        public Sprite RadarRing;
        public Sprite RadarSweep;
        public Sprite BlipDot;
        public Sprite BlipCone;
        public Sprite BlipTriangle;

        [Header("Weapon Silhouettes")]
        public Sprite WeaponM4A1;
        public Sprite WeaponMP7;
        public Sprite WeaponM1911;
        public Sprite WeaponM870;
        public Sprite WeaponHC50;
        public Sprite WeaponKR76;
        public Sprite WeaponMG55;
        public Sprite WeaponSR7;

        [Header("Tactical Icons")]
        public Sprite IconFrag;
        public Sprite IconHeadshot;
        public Sprite IconAmmo;

        /// <summary>
        /// Returns the exact bespoke white weapon silhouette sprite for the given weapon ID
        /// with zero cross-weapon fallback to M4A1 or M1911.
        /// </summary>
        public Sprite GetWeaponSprite(WeaponId weaponId)
        {
            if (Application.isPlaying && EncoreDesign.Portrait(weaponId) is Sprite portrait)
                return portrait;
            switch (weaponId)
            {
                case WeaponId.M4A1:    return WeaponM4A1;
                case WeaponId.MP7:     return WeaponMP7;
                case WeaponId.M1911:   return WeaponM1911;
                case WeaponId.M870:    return WeaponM870;
                case WeaponId.HC50:    return WeaponHC50;
                case WeaponId.KR76:    return WeaponKR76;
                case WeaponId.MG55:    return WeaponMG55;
                case WeaponId.SR7:     return WeaponSR7;
                case WeaponId.FragM67: return IconFrag;
                default:               return null;
            }
        }

        /// <summary>
        /// Validates that every font, core UI sprite, shotgun spread ring, and all 8 weapon silhouettes are populated.
        /// </summary>
        public bool IsComplete()
        {
            return FontAsset != null
                && PanelChamfer != null
                && ButtonTac != null
                && BarTac != null
                && CrosshairBar != null
                && CrosshairDot != null
                && ShotgunSpreadRing != null
                && HitmarkerX != null
                && DamageArc != null
                && VignetteDamage != null
                && RadarRing != null
                && RadarSweep != null
                && BlipDot != null
                && BlipCone != null
                && BlipTriangle != null
                && WeaponM4A1 != null
                && WeaponMP7 != null
                && WeaponM1911 != null
                && WeaponM870 != null
                && WeaponHC50 != null
                && WeaponKR76 != null
                && WeaponMG55 != null
                && WeaponSR7 != null
                && IconFrag != null
                && IconHeadshot != null
                && IconAmmo != null;
        }

        /// <summary>
        /// Returns a comma-separated list of any unassigned serialized fields (or "none" when complete).
        /// </summary>
        public string DescribeMissingAssets()
        {
            System.Collections.Generic.List<string> missing = new System.Collections.Generic.List<string>(8);
            if (FontAsset == null) missing.Add(nameof(FontAsset));
            if (PanelChamfer == null) missing.Add(nameof(PanelChamfer));
            if (ButtonTac == null) missing.Add(nameof(ButtonTac));
            if (BarTac == null) missing.Add(nameof(BarTac));
            if (CrosshairBar == null) missing.Add(nameof(CrosshairBar));
            if (CrosshairDot == null) missing.Add(nameof(CrosshairDot));
            if (ShotgunSpreadRing == null) missing.Add(nameof(ShotgunSpreadRing));
            if (HitmarkerX == null) missing.Add(nameof(HitmarkerX));
            if (DamageArc == null) missing.Add(nameof(DamageArc));
            if (VignetteDamage == null) missing.Add(nameof(VignetteDamage));
            if (RadarRing == null) missing.Add(nameof(RadarRing));
            if (RadarSweep == null) missing.Add(nameof(RadarSweep));
            if (BlipDot == null) missing.Add(nameof(BlipDot));
            if (BlipCone == null) missing.Add(nameof(BlipCone));
            if (BlipTriangle == null) missing.Add(nameof(BlipTriangle));
            if (WeaponM4A1 == null) missing.Add(nameof(WeaponM4A1));
            if (WeaponMP7 == null) missing.Add(nameof(WeaponMP7));
            if (WeaponM1911 == null) missing.Add(nameof(WeaponM1911));
            if (WeaponM870 == null) missing.Add(nameof(WeaponM870));
            if (WeaponHC50 == null) missing.Add(nameof(WeaponHC50));
            if (WeaponKR76 == null) missing.Add(nameof(WeaponKR76));
            if (WeaponMG55 == null) missing.Add(nameof(WeaponMG55));
            if (WeaponSR7 == null) missing.Add(nameof(WeaponSR7));
            if (IconFrag == null) missing.Add(nameof(IconFrag));
            if (IconHeadshot == null) missing.Add(nameof(IconHeadshot));
            if (IconAmmo == null) missing.Add(nameof(IconAmmo));
            return missing.Count == 0 ? "none" : string.Join(", ", missing);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Populates all serialized font and sprite references from the canonical Assets/TacOps/UI paths.
        /// </summary>
        public bool PopulateFromProjectAssets()
        {
            FontAsset         = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DefaultFontPath);
            PanelChamfer      = LoadSprite("UI_PanelChamfer.png");
            ButtonTac         = LoadSprite("UI_ButtonTac.png");
            BarTac            = LoadSprite("UI_BarTac.png");
            CrosshairBar      = LoadSprite("UI_CrosshairBar.png");
            CrosshairDot      = LoadSprite("UI_CrosshairDot.png");
            ShotgunSpreadRing = LoadSprite("UI_ShotgunSpreadRing.png");
            HitmarkerX        = LoadSprite("UI_HitmarkerX.png");
            DamageArc         = LoadSprite("UI_DamageArc.png");
            VignetteDamage    = LoadSprite("UI_VignetteDamage.png");
            RadarRing         = LoadSprite("UI_RadarRing.png");
            RadarSweep        = LoadSprite("UI_RadarSweep.png");
            BlipDot           = LoadSprite("UI_BlipDot.png");
            BlipCone          = LoadSprite("UI_BlipCone.png");
            BlipTriangle      = LoadSprite("UI_BlipTriangle.png");
            WeaponM4A1        = LoadSprite("UI_Weapon_M4A1.png");
            WeaponMP7         = LoadSprite("UI_Weapon_MP7.png");
            WeaponM1911       = LoadSprite("UI_Weapon_M1911.png");
            WeaponM870        = LoadSprite("UI_Weapon_M870.png");
            WeaponHC50        = LoadSprite("UI_Weapon_HC50.png");
            WeaponKR76        = LoadSprite("UI_Weapon_KR76.png");
            WeaponMG55        = LoadSprite("UI_Weapon_MG55.png");
            WeaponSR7         = LoadSprite("UI_Weapon_SR7.png");
            IconFrag          = LoadSprite("UI_Icon_Frag.png");
            IconHeadshot      = LoadSprite("UI_Icon_Headshot.png");
            IconAmmo          = LoadSprite("UI_Icon_Ammo.png");

            EditorUtility.SetDirty(this);
            return IsComplete();
        }

        private static Sprite LoadSprite(string fileName)
        {
            string path = $"{DefaultSpritesFolder}/{fileName}";
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
#endif
    }
}
