using System;
using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        internal static Color NativeActiveTierColor => NativeHeadingColor;

        internal static Color NativeInactiveTierColor => Color.Lerp(NativeProgressTrack,
            Color.Lerp(NativeHeadingColor, NativeProgressTrack, NativeMutedTierBlend), .35f);

        internal static NativeTierDiscGraphic NativeTierDisc(Transform parent, Rect rect, Color color, bool goldRim = true)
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

        internal static void NativeMarkerTooltip(GameObject marker, Text tooltip, Func<string> text)
        {
            if (TryNativeTooltip(marker, text()))
            {
                return;
            }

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
}