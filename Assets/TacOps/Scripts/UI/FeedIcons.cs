using TacOps.Contracts;
using UnityEngine;

namespace TacOps.UI
{
    // Shared by the HUD and its editor baker. Each icon has its own aspect ratio and
    // a gutter inside its 256 x 64 cell, so mip filtering won't sample a neighbour.
    public static class FeedIcons
    {
        public const string Resource = "Encore/FeedIcons";
        public const int Skull = 13;
        public const int Scale = 3;
        public const int AtlasSize = 512;
        static readonly Sprite[] Icons = new Sprite[Skull + 1];

        public static RectInt Bounds(int index)
        {
            Vector2Int size = index == Skull ? new Vector2Int(15, 16) : (WeaponId)index switch
            {
                WeaponId.M4A1    => new Vector2Int(54, 18),
                WeaponId.MP7     => new Vector2Int(37, 18),
                WeaponId.M1911   => new Vector2Int(24, 17),
                WeaponId.FragM67 => new Vector2Int(16, 18),
                WeaponId.Melee   => new Vector2Int(35, 12),
                WeaponId.M870    => new Vector2Int(61, 14),
                WeaponId.KR76    => new Vector2Int(58, 18),
                WeaponId.MG55    => new Vector2Int(57, 18),
                WeaponId.SR7     => new Vector2Int(66, 15),
                WeaponId.HC50    => new Vector2Int(29, 17),
                WeaponId.Chigurh => new Vector2Int(61, 14),
                WeaponId.Oryx    => new Vector2Int(64, 17),
                _                => new Vector2Int(19, 18)
            };
            size *= Scale;
            return new RectInt((index % 2) * 256 + (256 - size.x) / 2,
                (index / 2) * 64 + (64 - size.y) / 2, size.x, size.y);
        }

        public static Sprite Get(int index)
        {
            if ((uint)index >= Icons.Length) index = 0;
            if (!Icons[index])
            {
                var atlas = Resources.Load<Texture2D>(Resource);
                if (!atlas) return null;
                var b = Bounds(index);
                Icons[index] = Sprite.Create(atlas, new Rect(b.x, b.y, b.width, b.height),
                    Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
                Icons[index].name = index == Skull ? "Headshot" : "Feed " + (WeaponId)index;
            }
            return Icons[index];
        }
    }
}
