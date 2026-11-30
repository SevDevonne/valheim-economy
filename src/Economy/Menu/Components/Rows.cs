using System;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private static Transform AddItemRow(Transform parent, Rect rect, string prefab,
            string name, string quantity, bool fulfilled = false,
            float leftPadding = 7f, float rightPadding = 9f, bool grand = false)
        {
            Transform row = AddContainer(parent, rect).transform;
            float iconSize = Mathf.Min(31f, rect.height - 4f);
            AddIcon(row, new Rect(leftPadding, (rect.height - iconSize) / 2f, iconSize, iconSize), prefab);
            Color tint = grand ? NativeProgressColor : fulfilled ? NativeDisabledText : Color.white;
            bool narrow = rect.width < 330f;
            float quantityWidth = narrow ? 110f : 136f;
            float quantityX = rect.width - quantityWidth - rightPadding;
            float nameX = leftPadding + 40f;
            Text nameText = AddText(row, new Rect(nameX, 0, Mathf.Max(1f, quantityX - nameX - (narrow ? 5f : 3f)), rect.height), name, narrow ? 16 : 17,
                false, tint);
            if (fulfilled)
                NativeStrikeText(nameText);
            if (!string.IsNullOrEmpty(quantity))
            {
                Text quantityText = AddText(row, new Rect(quantityX, 0, quantityWidth, rect.height), quantity, narrow ? 16 : 17,
                    false, tint, TextAnchor.MiddleRight);
                if (fulfilled)
                    NativeStrikeText(quantityText);
            }
            return row;
        }

        // Shared insets for benefit rows and the upgrade accounting rows.
        private const float NativeUpgradeLeftPadding = 12f;
        private const float NativeUpgradeRightPadding = 20f;

        private void AddBenefitRow(Transform parent, float x, float y, float width, string label, string value, string tooltip = null)
        {
            const float height = 32f, labelGap = 10f, valueSpacing = 72f, slack = 4f;
            int size = width >= ConfirmationRowWidth ? 17 : 16;
            Transform row = AddContainer(parent, new Rect(x, y, width, height)).transform;
            float right = width - NativeUpgradeRightPadding;
            if (!string.IsNullOrEmpty(tooltip))
            {
                const float infoSize = 18f, gap = 8f;
                Button info = NativeInfoButton(row, new Rect(right - infoSize, (height - infoSize) / 2f, infoSize, infoSize));
                if (info != null)
                {
                    ScrollRect scroll = parent.GetComponentInParent<ScrollRect>();
                    Transform panel = scroll != null ? scroll.transform.parent : parent;
                    NativeFallbackTooltip(info.gameObject, panel, new Rect(0, 0, 320, 42), tooltip, info.transform as RectTransform);
                }
                right -= infoSize + gap;
            }

            float labelEnd = right;
            if (!string.IsNullOrEmpty(value))
            {
                int arrow = value.IndexOf("→", StringComparison.Ordinal);
                string result = arrow < 0 ? value : value.Substring(arrow + 1).Trim();
                Text next = AddText(row, new Rect(0, 0, width, height), result, size, false,
                    Color.white, TextAnchor.MiddleRight);
                float nextWidth = NativeBenefitTextWidth(next);
                float nextLeft = right - nextWidth;
                SetRect(next.gameObject, new Rect(nextLeft - slack, 0, nextWidth + slack, height));
                labelEnd = nextLeft - labelGap;

                if (arrow >= 0)
                {
                    // Fixed right edges keep values aligned; centre the arrow in the visible gap, not at the edge of either column.
                    float currentRight = right - valueSpacing;
                    Text current = AddText(row, new Rect(0, 0, width, height), value.Substring(0, arrow).Trim(),
                        size, false, NativeOldValueColor, TextAnchor.MiddleRight);
                    float currentWidth = NativeBenefitTextWidth(current);
                    float currentLeft = currentRight - currentWidth;
                    SetRect(current.gameObject, new Rect(currentLeft - slack, 0, currentWidth + slack, height));
                    Text change = AddText(row, new Rect(0, 0, width, height), "→", size, false,
                        Color.white, TextAnchor.MiddleCenter);
                    float arrowWidth = NativeBenefitTextWidth(change) + slack;
                    float arrowCenter = (currentRight + nextLeft) * .5f;
                    SetRect(change.gameObject, new Rect(arrowCenter - arrowWidth * .5f, 0, arrowWidth, height));
                    labelEnd = currentLeft - labelGap;
                }
            }

            Text heading = AddText(row, new Rect(NativeUpgradeLeftPadding, 0,
                Mathf.Max(1f, labelEnd - NativeUpgradeLeftPadding), height), label, size);
            heading.horizontalOverflow = HorizontalWrapMode.Overflow;
            heading.resizeTextForBestFit = false;
            while (heading.fontSize > heading.resizeTextMinSize && heading.preferredWidth > heading.rectTransform.rect.width)
                heading.fontSize--;
        }

        private static float NativeBenefitTextWidth(Text text)
        {
            text.resizeTextForBestFit = false;
            text.fontSize = text.resizeTextMaxSize;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            return Mathf.Ceil(text.preferredWidth);
        }

        // Legacy Unity Text does not support the TMP strikethrough tag. Draw the strike over the actual generated glyph bounds instead.
        private static void NativeStrikeText(Text label)
        {
            var go = AddContainer(label.transform, new Rect(0, 0, 0, 0), false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = label.rectTransform.pivot;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var strike = go.AddComponent<NativeStrikethrough>();
            strike.Label = label;
            strike.color = label.color;
            strike.raycastTarget = false;
            strike.SetVerticesDirty();
        }
    }

    internal sealed class NativeStrikethrough : MaskableGraphic
    {
        internal Text Label;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (Label == null || Label.font == null || string.IsNullOrEmpty(Label.text))
                return;
            var generator = Label.cachedTextGenerator;
            generator.Populate(Label.text, Label.GetGenerationSettings(Label.rectTransform.rect.size));
            var verts = generator.verts;
            var lines = generator.lines;
            int glyphCount = verts.Count / 4;
            if (glyphCount == 0 || lines.Count == 0 || Label.pixelsPerUnit <= 0f)
                return;
            float scale = 1f / Label.pixelsPerUnit;
            Vector2 first = (Vector2)verts[0].position * scale;
            Vector2 rounding = Label.PixelAdjustPoint(first) - first;

            for (int line = 0; line < lines.Count; line++)
            {
                int start = Mathf.Clamp(lines[line].startCharIdx, 0, glyphCount);
                int end = line + 1 < lines.Count
                    ? Mathf.Clamp(lines[line + 1].startCharIdx, start, glyphCount) : glyphCount;
                float left = float.PositiveInfinity, bottom = float.PositiveInfinity;
                float right = float.NegativeInfinity, top = float.NegativeInfinity;
                for (int glyph = start; glyph < end; glyph++)
                {
                    float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity;
                    float xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        Vector2 v = (Vector2)verts[glyph * 4 + corner].position * scale + rounding;
                        xMin = Mathf.Min(xMin, v.x);
                        xMax = Mathf.Max(xMax, v.x);
                        yMin = Mathf.Min(yMin, v.y);
                        yMax = Mathf.Max(yMax, v.y);
                    }
                    // Exclude spaces, line breaks and the generator's trailing empty quad.
                    if (xMax - xMin < .01f || yMax - yMin < .01f)
                        continue;
                    left = Mathf.Min(left, xMin);
                    right = Mathf.Max(right, xMax);
                    bottom = Mathf.Min(bottom, yMin);
                    top = Mathf.Max(top, yMax);
                }
                if (!(right > left && top > bottom))
                    continue;
                float y = Mathf.Lerp(bottom, top, .53f);
                const float halfThickness = .75f;
                int index = mesh.currentVertCount;
                mesh.AddVert(new Vector2(left, y - halfThickness), color, Vector2.zero);
                mesh.AddVert(new Vector2(left, y + halfThickness), color, Vector2.zero);
                mesh.AddVert(new Vector2(right, y + halfThickness), color, Vector2.zero);
                mesh.AddVert(new Vector2(right, y - halfThickness), color, Vector2.zero);
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
            }
        }
    }
}
