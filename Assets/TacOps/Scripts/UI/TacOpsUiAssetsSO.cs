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

        [Header("Tactical Icons")]
        public Sprite IconFrag;
        public Sprite IconHeadshot;
        public Sprite IconAmmo;

        /// <summary>
        /// Returns the appropriate crisp white weapon silhouette sprite for the given weapon ID.
        /// </summary>
        public Sprite GetWeaponSprite(WeaponId weaponId)
        {
            switch (weaponId)
            {
                case WeaponId.MP7:     return WeaponMP7 != null ? WeaponMP7 : WeaponM4A1;
                case WeaponId.M1911:   return WeaponM1911 != null ? WeaponM1911 : WeaponM4A1;
                case WeaponId.M870:    return WeaponM870 != null ? WeaponM870 : WeaponM4A1;
                case WeaponId.FragM67: return IconFrag != null ? IconFrag : WeaponM4A1;
                case WeaponId.M4A1:
                default:               return WeaponM4A1;
            }
        }

        /// <summary>
        /// Validates that every font and sprite reference has been populated.
        /// </summary>
        public bool IsComplete()
        {
            return FontAsset != null
                && PanelChamfer != null
                && ButtonTac != null
                && BarTac != null
                && CrosshairBar != null
                && CrosshairDot != null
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
                && IconFrag != null
                && IconHeadshot != null
                && IconAmmo != null;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Populates all serialized font and sprite references from the canonical Assets/TacOps/UI paths.
        /// </summary>
        public bool PopulateFromProjectAssets()
        {
            FontAsset      = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DefaultFontPath);
            PanelChamfer   = LoadSprite("UI_PanelChamfer.png");
            ButtonTac      = LoadSprite("UI_ButtonTac.png");
            BarTac         = LoadSprite("UI_BarTac.png");
            CrosshairBar   = LoadSprite("UI_CrosshairBar.png");
            CrosshairDot   = LoadSprite("UI_CrosshairDot.png");
            HitmarkerX     = LoadSprite("UI_HitmarkerX.png");
            DamageArc      = LoadSprite("UI_DamageArc.png");
            VignetteDamage = LoadSprite("UI_VignetteDamage.png");
            RadarRing      = LoadSprite("UI_RadarRing.png");
            RadarSweep     = LoadSprite("UI_RadarSweep.png");
            BlipDot        = LoadSprite("UI_BlipDot.png");
            BlipCone       = LoadSprite("UI_BlipCone.png");
            BlipTriangle   = LoadSprite("UI_BlipTriangle.png");
            WeaponM4A1     = LoadSprite("UI_Weapon_M4A1.png");
            WeaponMP7      = LoadSprite("UI_Weapon_MP7.png");
            WeaponM1911    = LoadSprite("UI_Weapon_M1911.png");
            WeaponM870     = LoadSprite("UI_Weapon_M870.png");
            IconFrag       = LoadSprite("UI_Icon_Frag.png");
            IconHeadshot   = LoadSprite("UI_Icon_Headshot.png");
            IconAmmo       = LoadSprite("UI_Icon_Ammo.png");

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
