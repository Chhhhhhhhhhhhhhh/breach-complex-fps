using TacOps.Contracts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacOps.UI
{
    public sealed partial class TacOpsHudController
    {
        // The serialized scenes all contain two labels and an old reticle icon. Reuse
        // those elements and create just one extra image per pooled row, never per kill.
        static void LayoutFeedRow(KillFeedSlot row, string left, string right, WeaponId? weapon,
            bool headshot, Color accent)
        {
            if (!row.ContentRect || !row.ReasonText || !row.PointsText) return;
            if (weapon.HasValue && !row.WeaponIcon)
            {
                var go = new GameObject("WeaponProfile", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.layer = row.ContentRect.gameObject.layer;
                go.transform.SetParent(row.ContentRect, false);
                row.WeaponIcon = go.GetComponent<Image>();
                row.WeaponIcon.raycastTarget = false;
            }

            if (row.WeaponIcon) row.WeaponIcon.gameObject.SetActive(weapon.HasValue);
            if (row.HeadshotIcon) row.HeadshotIcon.gameObject.SetActive(headshot);
            var gun = weapon.HasValue ? FeedIcons.Get((int)weapon.Value) : null;
            var skull = headshot ? FeedIcons.Get(FeedIcons.Skull) : null;
            float gap = gun ? 8f : 10f;
            float center = gap * 2 + (gun ? gun.rect.width / FeedIcons.Scale : 0)
                + (skull ? skull.rect.width / FeedIcons.Scale + (gun ? 4f : 0) : 0);

            var names = EncoreUI.RGB(0xF3F6F8);
            float leftWidth = PrepareFeedText(row.ReasonText, left, names);
            float rightWidth = PrepareFeedText(row.PointsText, right, weapon.HasValue ? names : accent);
            // Borrow spare room from the shorter label before truncating a long LAN name.
            float available = 310f - 10f - center;
            leftWidth = Mathf.Min(leftWidth, available - Mathf.Min(rightWidth, available * .5f));
            rightWidth = Mathf.Min(rightWidth, available - leftWidth);

            float cursor = 10;
            PlaceFeedItem(row.PointsText.rectTransform, cursor, rightWidth, 22);
            if (rightWidth > 0) cursor += rightWidth + gap;
            if (skull && row.HeadshotIcon)
            {
                cursor += PlaceFeedIcon(row.HeadshotIcon, skull, cursor, PrecisionTint);
                cursor += gun ? 4f : gap;
            }
            if (gun) cursor += PlaceFeedIcon(row.WeaponIcon, gun, cursor, Color.white) + gap;
            PlaceFeedItem(row.ReasonText.rectTransform, cursor, leftWidth, 22);

            var band = row.ContentRect;
            band.anchorMin = Vector2.right;
            band.anchorMax = Vector2.one;
            band.pivot = new Vector2(1f, .5f);
            band.sizeDelta = new Vector2(Mathf.Max(132, cursor + leftWidth + 45f), 0);
            band.anchoredPosition = Vector2.zero;
        }

        static float PrepareFeedText(TMP_Text label, string value, Color color)
        {
            label.enableAutoSizing = false;
            label.fontSize = 13;
            label.richText = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.alignment = TextAlignmentOptions.MidlineRight;
            label.color = color;
            label.text = (value ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
            return label.text.Length == 0 ? 0 : Mathf.Ceil(label.GetPreferredValues(label.text, 2000, 48).x) + 1;
        }

        static float PlaceFeedIcon(Image image, Sprite icon, float offset, Color tint)
        {
            image.sprite = icon;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = tint;
            Vector2 size = icon.rect.size / FeedIcons.Scale;
            PlaceFeedItem(image.rectTransform, offset, size.x, size.y);
            return size.x;
        }

        static void PlaceFeedItem(RectTransform rect, float offset, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, .5f);
            rect.anchoredPosition = new Vector2(-offset, 0);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
