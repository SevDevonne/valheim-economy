using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        private static readonly Dictionary<Sprite, Sprite> NativeAmberProgressSprites = new Dictionary<Sprite, Sprite>();

        private static readonly Dictionary<Sprite, Sprite> NativeNeutralProgressSprites = new Dictionary<Sprite, Sprite>();
        internal sealed class NativeProgressBar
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

        internal static NativeProgressBar NativeProgress(Transform parent, Rect rect, float ratio, string caption)
        {
            const float inset = 6f;
            Button frame = CreateButton(parent, rect, "", null, true);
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

        internal static void NativeProgressFooter(Transform parent, Rect rect, float ratio)
        {
            NativeProgress(parent, rect, ratio,
                Mathf.Min(99, Mathf.FloorToInt(Mathf.Clamp01(ratio) * 100f)) + "% Complete");
        }
    }

}