using System;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private static void NativeGate(Transform parent, Rect rect, string label, bool met, string iconPrefab = null)
        {
            Transform row = AddContainer(parent, rect).transform;
            if (!string.IsNullOrEmpty(iconPrefab))
                AddIcon(row, new Rect(7, 2, 28, 28), iconPrefab);
            Text gateLabel = AddText(row, new Rect(47, 0, rect.width - 105, rect.height), label, 17, false, met ? NativeDisabledText : Color.white);
            if (met)
                NativeStrikeText(gateLabel);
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

        // Shared dim face for unchecked tiers.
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
                return;
            // Preserve inline tier hints if the vanilla tooltip prefab is unavailable.
            var trigger = marker.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            var enter = new UnityEngine.EventSystems.EventTrigger.Entry
            {
                eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter
            };
            enter.callback.AddListener(_ => { if (tooltip != null) tooltip.text = text(); });
            trigger.triggers.Add(enter);
            var leave = new UnityEngine.EventSystems.EventTrigger.Entry
            {
                eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit
            };
            leave.callback.AddListener(_ => { if (tooltip != null) tooltip.text = ""; });
            trigger.triggers.Add(leave);
        }
    }

    // Shared radial mesh with feathered edges for tiers, boss gates and slider thumbs.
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
                return;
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

    // Rounded UI surfaces with optional feathering for non-masking backgrounds.
    internal sealed class NativeRoundedSurface : MaskableGraphic
    {
        internal float Radius = 4f;
        internal float Feather;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
                return;
            float radius = Mathf.Clamp(Radius, 0f, Mathf.Min(rect.width, rect.height) * .5f);
            float feather = Mathf.Clamp(Feather, 0f, radius);
            mesh.AddVert(rect.center, color, Vector2.zero);
            const int steps = 6;
            const int count = 4 * (steps + 1);
            AddRing(mesh, rect, radius, radius - feather, color);
            for (int i = 0; i < count; i++)
                mesh.AddTriangle(0, 1 + i, 1 + (i + 1) % count);
            if (feather <= 0f)
                return;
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
