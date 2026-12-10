using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        private static Font _cachedNativeHeadingFont;
        private static bool _nativeHeadingResolved;
        private static Font NativeHeadingFont()
        {
            if (!_nativeHeadingResolved)
            {
                _nativeHeadingResolved = true;
                foreach (Font font in Resources.FindObjectsOfTypeAll<Font>())
                {

                    if (font != null && font.name.IndexOf("Norsebold", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _cachedNativeHeadingFont = font;
                        break;
                    }
                }
            }
            return _cachedNativeHeadingFont != null ? _cachedNativeHeadingFont : GUIManager.Instance.AveriaSerifBold;
        }

        internal static Text AddText(Transform parent, Rect rect, string value, int size = 16,
            bool heading = false, Color? tint = null, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            GameObject go = GUIManager.Instance.CreateText(value ?? "", parent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                heading ? NativeHeadingFont() : GUIManager.Instance.AveriaSerif,
                size, tint ?? Color.white, true, Color.black, rect.width, rect.height, false);
            SetRect(go, rect);
            Text text = go.GetComponent<Text>();
            ConfigureTextLayout(text, size, alignment);
            return text;
        }

        private static void ConfigureTextLayout(Text text, int size, TextAnchor alignment)
        {
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(12, size - 2);
            text.resizeTextMaxSize = size;
            text.raycastTarget = false;
        }

        internal static void NativeStrikeText(Text label)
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

        internal sealed class NativeStrikethrough : MaskableGraphic
        {
            internal Text Label;

            protected override void OnPopulateMesh(VertexHelper mesh)
            {
                mesh.Clear();
                if (Label == null || Label.font == null || string.IsNullOrEmpty(Label.text))
                {
                    return;
                }

                var generator = Label.cachedTextGenerator;
                generator.Populate(Label.text, Label.GetGenerationSettings(Label.rectTransform.rect.size));
                var verts = generator.verts;
                var lines = generator.lines;
                int glyphCount = verts.Count / 4;
                if (glyphCount == 0 || lines.Count == 0 || Label.pixelsPerUnit <= 0f)
                {
                    return;
                }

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
                        // Skip whitespace and the final empty glyph quad.
                        if (xMax - xMin < .01f || yMax - yMin < .01f)
                        {
                            continue;
                        }

                        left = Mathf.Min(left, xMin);
                        right = Mathf.Max(right, xMax);
                        bottom = Mathf.Min(bottom, yMin);
                        top = Mathf.Max(top, yMax);
                    }
                    if (!(right > left && top > bottom))
                    {
                        continue;
                    }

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
}