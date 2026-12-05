using UnityEngine.UI;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::System;

    public partial class Plugin
    {
        private static void NativeGate(Transform parent, Rect rect, string label, bool met, string iconPrefab = null)
        {
            Transform row = AddContainer(parent, rect).transform;
            if (!string.IsNullOrEmpty(iconPrefab))
            {
                AddIcon(row, new Rect(7, 2, 28, 28), iconPrefab);
            }

            Text gateLabel = AddText(row, new Rect(47, 0, rect.width - 105, rect.height), label, 17, false, met ? NativeDisabledText : Color.white);
            if (met)
            {
                NativeStrikeText(gateLabel);
            }

            NativeTierDisc(row, new Rect(rect.width - 39f + (NativeIndicatorSize - NativeTierIndicatorSize) / 2f,
                (rect.height - NativeTierIndicatorSize) / 2f, NativeTierIndicatorSize, NativeTierIndicatorSize),
                met ? NativeHeadingColor : NativeInactiveTierColor);
        }

        private static NativeRoundedSurface NativeRounded(Transform parent, Rect rect, Color color)
        {
            var surface = AddContainer(parent, rect, false).AddComponent<NativeRoundedSurface>();
            surface.color = color;
            surface.raycastTarget = false;
            return surface;
        }

        private static Color NativeActiveTierColor => NativeHeadingColor;

        private static Color NativeInactiveTierColor => Color.Lerp(NativeProgressTrack,
            Color.Lerp(NativeHeadingColor, NativeProgressTrack, NativeMutedTierBlend), .35f);

        private static Graphic NativeTierDisc(Transform parent, Rect rect, Color color, bool goldRim = true)
        {
            var disc = AddContainer(parent, rect, false).AddComponent<NativeTierDiscGraphic>();
            disc.color = color;
            disc.Track = NativeProgressTrack;
            disc.Rim = goldRim ? NativeGoldBorder : NativeProgressTrack;
            disc.FaceInner = Color.Lerp(color, Color.white, .16f);
            disc.FaceOuter = Color.Lerp(color, NativeProgressTrack, .18f);
            disc.raycastTarget = false;
            return disc;
        }

        private static void NativeMarkerFace(Transform parent, Rect rect, int tier, int current, bool highlightNext, out GameObject marker)
        {
            marker = AddContainer(parent, rect, false);
            Image hit = marker.AddComponent<Image>();
            hit.color = NativeHitArea;
            Color face = tier == current ? NativeActiveTierColor : tier < current
                ? Color.Lerp(NativeHeadingColor, NativeProgressTrack, NativeMutedTierBlend) : NativeInactiveTierColor;
            bool outlined = tier == current || (highlightNext && tier == current + 1);
            NativeTierDisc(marker.transform, new Rect(0, 0, rect.width, rect.height), face, outlined);
        }

        private void NativeTierMarker(Transform parent, Rect rect, int tier, int current, Text hint, bool highlightNext = false)
        {
            NativeMarkerFace(parent, rect, tier, current, highlightNext, out GameObject marker);
            NativeMarkerTooltip(marker, hint, () => "Tier " + ToRoman(tier) + "  " +
                BountyCatalog.CommodityCount(_merchant, tier) + " commodities");
        }

        private static void NativeMarkerTooltip(GameObject marker, Text tooltip, Func<string> text)
        {
            if (TryNativeTooltip(marker, text()))
            {
                return;
            }
            // Preserve inline tier hints if the vanilla tooltip prefab is unavailable.

            var trigger = marker.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var enter = new UnityEngine.EventSystems.EventTrigger.Entry
            {
                eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter
            };
            enter.callback.AddListener(_ => { if (tooltip != null) { tooltip.text = text(); } });
            trigger.triggers.Add(enter);
            var leave = new UnityEngine.EventSystems.EventTrigger.Entry
            {
                eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit
            };
            leave.callback.AddListener(_ => { if (tooltip != null) { tooltip.text = ""; } });
            trigger.triggers.Add(leave);
        }
    }

    internal sealed class NativeTierDiscGraphic : MaskableGraphic
    {
        internal Color Track;
        internal Color Rim;
        internal Color FaceInner;
        internal Color FaceOuter;
        private const int Steps = 64;
        private static readonly Vector2[] Directions = CreateDirections();

        private static Vector2[] CreateDirections()
        {
            var directions = new Vector2[Steps];
            for (int i = 0; i < Steps; i++)
            {
                float angle = -2f * Mathf.PI * i / Steps;
                directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return directions;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float radius = Mathf.Min(rect.width, rect.height) * .5f;
            if (radius < 3f)
            {
                return;
            }

            const int steps = Steps;
            Vector2 center = rect.center;
            float faceRadius = radius * .54f;
            float innerRim = radius - 1.35f;
            Color faceInner = FaceInner.a > 0f ? FaceInner : Color.Lerp(color, Color.white, .16f);
            Color faceOuter = FaceOuter.a > 0f ? FaceOuter : Color.Lerp(color, Track, .18f);
            float[] radii = { faceRadius * .40f, faceRadius - .35f, faceRadius + .35f, innerRim - .35f,
                innerRim + .25f, radius - .55f, radius };
            Color rimTransparent = Rim;
            rimTransparent.a = 0f;
            Color[] colors = { faceInner, color, faceOuter, Track, Rim, Rim, rimTransparent };
            mesh.AddVert(center, faceInner, Vector2.zero);
            for (int band = 0; band < radii.Length; band++)
            {
                for (int i = 0; i < steps; i++)
                {
                    mesh.AddVert(center + Directions[i] * radii[band], colors[band], Vector2.zero);
                }
            }
            for (int i = 0; i < steps; i++)
            {
                int next = (i + 1) % steps;
                mesh.AddTriangle(0, 1 + i, 1 + next);
                for (int band = 1; band < radii.Length; band++)
                {
                    int inner = 1 + (band - 1) * steps;
                    int outer = inner + steps;
                    mesh.AddTriangle(inner + i, outer + i, outer + next);
                    mesh.AddTriangle(inner + i, outer + next, inner + next);
                }
            }
        }
    }

    internal sealed class NativeRoundedSurface : MaskableGraphic
    {
        internal float Radius = 4f;
        internal float Feather;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            float radius = Mathf.Clamp(Radius, 0f, Mathf.Min(rect.width, rect.height) * .5f);
            float feather = Mathf.Clamp(Feather, 0f, radius);
            mesh.AddVert(rect.center, color, Vector2.zero);
            const int steps = 6;
            const int count = 4 * (steps + 1);
            AddRing(mesh, rect, radius, radius - feather, color);
            for (int i = 0; i < count; i++)
            {
                mesh.AddTriangle(0, 1 + i, 1 + (i + 1) % count);
            }

            if (feather <= 0f)
            {
                return;
            }

            Color transparent = color;
            transparent.a = 0f;
            AddRing(mesh, rect, radius, radius, transparent);
            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                mesh.AddTriangle(1 + i, 1 + count + i, 1 + count + next);
                mesh.AddTriangle(1 + i, 1 + count + next, 1 + next);
            }
        }

        private static void AddRing(VertexHelper mesh, Rect rect, float radius, float ringRadius, Color tint)
        {
            const int steps = 6;
            for (int corner = 0; corner < 4; corner++)
            {
                float x = corner < 2 ? rect.xMax - radius : rect.xMin + radius;
                float y = corner == 0 || corner == 3 ? rect.yMin + radius : rect.yMax - radius;
                for (int i = 0; i <= steps; i++)
                {
                    float angle = (-90f + corner * 90f + 90f * i / steps) * Mathf.Deg2Rad;
                    mesh.AddVert(new Vector2(x + Mathf.Cos(angle) * ringRadius, y + Mathf.Sin(angle) * ringRadius), tint, Vector2.zero);
                }
            }
        }
    }
    // Native-style sort caret independent of font glyph availability.
    internal sealed class NativeSortTriangle : MaskableGraphic
    {
        internal bool Ascending;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            float edge = Ascending ? rect.yMin : rect.yMax;
            float tip = Ascending ? rect.yMax : rect.yMin;
            mesh.AddVert(new Vector2(rect.xMin, edge), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, edge), color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.center.x, tip), color, Vector2.zero);
            mesh.AddTriangle(0, 1, 2);
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System;

    public partial class Plugin
    {
        private sealed class NativeProgressBar
        {
            internal RectTransform Fill;
            internal Text Caption;
            internal float Width;

            internal void Set(float ratio, string caption)
            {
                // Clip the full-size artwork to keep its shading aligned.
                if (Fill != null)
                {
                    Fill.sizeDelta = new Vector2(Width * Mathf.Clamp01(ratio), Fill.sizeDelta.y);
                }

                if (Caption != null)
                {
                    Caption.text = caption;
                }
            }
        }

        private static readonly Dictionary<Sprite, Sprite> NativeAmberProgressSprites = new Dictionary<Sprite, Sprite>();

        private static readonly Dictionary<Sprite, Sprite> NativeNeutralProgressSprites = new Dictionary<Sprite, Sprite>();

        private static Sprite NativeAmberProgressSprite(Sprite source, bool neutral = false)
        {
            if (source == null)
            {
                return null;
            }

            var cache = neutral ? NativeNeutralProgressSprites : NativeAmberProgressSprites;
            if (cache.TryGetValue(source, out Sprite cached))
            {

                return cached;
            }

            cache[source] = null;
            Color tint = neutral ? Color.white : NativeProgressColor;
            Sprite recolored = RecolourSprite(source, neutral ? "Economy_NeutralProgress" : "Economy_AmberProgress", pixels =>
            {
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color pixel = pixels[i];
                    float shade = Mathf.Clamp01(.36f + 1.5f * pixel.grayscale);
                    pixels[i] = new Color(tint.r * shade, tint.g * shade, tint.b * shade, pixel.a);
                }
                return true;
            }, "Could not recolour native progress artwork; using amber overlay: {0}", preserveBorder: true);
            cache[source] = recolored;
            return recolored;
        }

        private static Sprite RecolourSprite(Sprite source, string name, Func<Color[], bool> recolour,
            string fallback, bool preserveBorder = false)
        {
            RenderTexture buffer = null;
            RenderTexture previous = RenderTexture.active;
            Texture2D texture = null;
            try
            {
                if (source.packed && source.packingRotation != SpritePackingRotation.None)
                {
                    return null;
                }

                Rect bounds = source.textureRect;
                int width = Mathf.RoundToInt(bounds.width), height = Mathf.RoundToInt(bounds.height);
                if (width < 1 || height < 1)
                {

                    return null;
                }

                Texture2D atlas = source.texture;
                buffer = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(atlas, buffer, new Vector2(bounds.width / atlas.width, bounds.height / atlas.height),
                    new Vector2(bounds.x / atlas.width, bounds.y / atlas.height));
                RenderTexture.active = buffer;
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply(false);
                Color[] pixels = texture.GetPixels();
                if (!recolour(pixels))
                {

                    return null;
                }

                texture.SetPixels(pixels);
                if (preserveBorder)
                {
                    texture.filterMode = atlas.filterMode;
                    texture.wrapMode = TextureWrapMode.Clamp;
                }
                texture.Apply(false, true);
                texture.name = name;
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f),
                    source.pixelsPerUnit, 0, SpriteMeshType.FullRect, preserveBorder ? source.border : Vector4.zero);
                sprite.name = name;
                texture = null; // The sprite retains the texture.
                return sprite;
            }
            catch (Exception ex)
            {
                Log?.LogWarning(string.Format(fallback, ex.Message));
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                if (buffer != null)
                {
                    RenderTexture.ReleaseTemporary(buffer);
                }

                if (texture != null)
                {
                    UnityEngine.Object.Destroy(texture);
                }
            }
        }

        private NativeProgressBar NativeProgress(Transform parent, Rect rect, float ratio, string caption)
        {
            const float inset = 6f;
            Button frame = AddButton(parent, rect, "", null, true);
            Image frameImage = frame != null ? frame.targetGraphic as Image : null;
            if (frame != null)
            {
                frame.transition = Selectable.Transition.None;
                frame.interactable = false;
                foreach (Graphic graphic in frame.GetComponentsInChildren<Graphic>(true))
                {
                    graphic.raycastTarget = false;
                }

                if (frame.targetGraphic != null)
                {
                    frame.targetGraphic.canvasRenderer.SetColor(Color.white);
                }
            }
            float width = rect.width - 2f * inset;
            float height = rect.height - 2f * inset;
            Transform clip = AddContainer(parent, new Rect(rect.x + inset, rect.y + inset, width, height), false).transform;
            clip.gameObject.AddComponent<RectMask2D>();
            Sprite amber = frameImage != null ? NativeAmberProgressSprite(frameImage.overrideSprite ?? frameImage.sprite) : null;
            if (amber != null)
            {
                // Resizing the sliced sprite would duplicate its rim.
                Image textured = AddContainer(clip, new Rect(-inset, -inset, rect.width, rect.height), false).AddComponent<Image>();
                textured.sprite = amber;
                textured.type = frameImage.type;
                textured.fillCenter = frameImage.fillCenter;
                textured.preserveAspect = frameImage.preserveAspect;
                textured.pixelsPerUnitMultiplier = frameImage.pixelsPerUnitMultiplier;
                textured.color = Color.white;
                textured.raycastTarget = false;
            }
            else
            {
                AddFill(clip, new Rect(0, 0, width, height), NativeWithAlpha(NativeProgressColor, NativeProgressOpacity));
            }
            var bar = new NativeProgressBar
            {
                Width = width,
                Fill = clip.GetComponent<RectTransform>(),
                Caption = AddText(parent, rect, "", 17, false, Color.white, TextAnchor.MiddleCenter)
            };
            bar.Set(ratio, caption);
            return bar;
        }

        private void NativeProgressFooter(Transform parent, Rect rect, float ratio)
        {
            NativeProgress(parent, rect, ratio, Mathf.Min(99, Mathf.FloorToInt(Mathf.Clamp01(ratio) * 100f)) + "% Complete");
        }
    }
}

namespace ValeriusYAMM
{
    using global::Jotunn.Managers;

    public partial class Plugin
    {
        private enum CoinAmountLayout
        {
            Price, Wallet, Total
        }

        private sealed class NativeCoinAmount
        {
            internal Image Icon;
            internal Text Label;
            internal Text Prefix;
            internal Rect Bounds;
            internal CoinAmountLayout Layout;

            internal void Set(long amount, bool dimmed = false)
            {
                string text = NativeSignedQuantity(amount);
                if (Label.text != text)
                {
                    Label.text = text;
                }

                Label.supportRichText = true;
                Label.color = dimmed ? NativeDisabledText : Color.white;
                if (Icon != null)
                {
                    Icon.color = dimmed ? NativeDimIcon : Color.white;
                }

                if (Layout == CoinAmountLayout.Total && Prefix != null)
                {
                    const float gapTotal = 8f;
                    float prefixWidth = Prefix.preferredWidth + 4f;
                    float amountWidth = Mathf.Clamp(Label.preferredWidth + 4f, 18f, Bounds.width - prefixWidth - gapTotal - 12f);
                    float left = (Bounds.width - prefixWidth - gapTotal - amountWidth) / 2f;
                    SetRect(Prefix.gameObject, new Rect(left, 0, prefixWidth, Bounds.height));
                    SetRect(Label.gameObject, new Rect(left + prefixWidth + gapTotal, 0, amountWidth, Bounds.height));
                    return;
                }
                if (Layout != CoinAmountLayout.Total && Layout != CoinAmountLayout.Wallet)
                {
                    return;
                }

                const float iconSize = 28f, gap = 8f;
                float textWidth = Mathf.Min(Label.preferredWidth + 4f, Bounds.width - iconSize - gap - 8f);
                Label.resizeTextMinSize = 8;
                Label.horizontalOverflow = HorizontalWrapMode.Wrap;
                float xSingle = (Bounds.width - iconSize - gap - textWidth) / 2f;
                if (Icon != null)
                {
                    SetRect(Icon.gameObject, new Rect(xSingle, (Bounds.height - iconSize) / 2f, iconSize, iconSize));
                }

                SetRect(Label.gameObject, new Rect(xSingle + iconSize + gap, 0, textWidth, Bounds.height));
            }
        }

        private static NativeCoinAmount AddCoins(Transform parent, Rect rect, long amount, CoinAmountLayout layout)
        {
            Transform group = AddContainer(parent, rect, false).transform;
            bool price = layout == CoinAmountLayout.Price;
            bool total = layout == CoinAmountLayout.Total;
            if (!price)
            {

                AddFill(group, new Rect(0, 0, rect.width, rect.height), NativeRowColor);
            }

            float size = price ? 14f : 20f;
            float iconX = price ? rect.width - 18f : 8f;
            float textX = price ? 4f : 34f;
            float textWidth = price ? rect.width - 26f : rect.width - textX - 6f;
            Image icon = total ? null : AddIcon(group, new Rect(iconX, (rect.height - size) / 2f, size, size), Prefabs.Coins);
            Text prefix = total ? AddText(group, new Rect(8, 0, 50, rect.height), "Total:", 18, false, Color.white, TextAnchor.MiddleCenter) : null;
            Text label = AddText(group, new Rect(textX, 0, textWidth, rect.height), amount.ToString("N0"),
                total ? 18 : 16, false, Color.white, price ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter);
            if (price)
            {
                label.font = GUIManager.Instance.AveriaSerifBold;
            }

            var badge = new NativeCoinAmount { Icon = icon, Label = label, Prefix = prefix, Bounds = rect, Layout = layout };
            badge.Set(amount);
            return badge;
        }
    }
}
