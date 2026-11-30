using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private sealed class NativeProgressBar
        {
            internal RectTransform Fill;
            internal Text Caption;
            internal float Width;

            internal void Set(float ratio, string caption)
            {
                // Only the clipping rectangle changes. The artwork remains aligned with the full-size native button, including its vignette.
                if (Fill != null)
                    Fill.sizeDelta = new Vector2(Width * Mathf.Clamp01(ratio), Fill.sizeDelta.y);
                if (Caption != null)
                    Caption.text = caption;
            }
        }

        private static readonly Dictionary<Sprite, Sprite> NativeAmberProgressSprites = new Dictionary<Sprite, Sprite>();

        private static readonly Dictionary<Sprite, Sprite> NativeNeutralProgressSprites = new Dictionary<Sprite, Sprite>();

        private static Sprite NativeAmberProgressSprite(Sprite source, bool neutral = false)
        {
            if (source == null)
                return null;
            var cache = neutral ? NativeNeutralProgressSprites : NativeAmberProgressSprites;
            if (cache.TryGetValue(source, out Sprite cached))
                return cached;
            cache[source] = null;
            Color tint = neutral ? Color.white : NativeProgressColor;
            Sprite recolored = RecolourSprite(source, neutral ? "Economy_NeutralProgress" : "Economy_AmberProgress", pixels =>
            {
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color pixel = pixels[i];
                    // Retain the native artwork's shading instead of painting a flat overlay.
                    float shade = Mathf.Clamp01(.36f + 1.5f * pixel.grayscale);
                    pixels[i] = new Color(tint.r * shade, tint.g * shade, tint.b * shade, pixel.a);
                }
                return true;
            }, Diagnostic.ProgressArtworkFallback, preserveBorder: true);
            cache[source] = recolored;
            return recolored;
        }

        private static Sprite RecolourSprite(Sprite source, string name, Func<Color[], bool> recolour,
            Diagnostic fallback, bool preserveBorder = false)
        {
            RenderTexture buffer = null;
            RenderTexture previous = RenderTexture.active;
            Texture2D texture = null;
            try
            {
                if (source.packed && source.packingRotation != SpritePackingRotation.None)
                    return null;
                Rect bounds = source.textureRect;
                int width = Mathf.RoundToInt(bounds.width), height = Mathf.RoundToInt(bounds.height);
                if (width < 1 || height < 1)
                    return null;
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
                    return null;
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
                Log?.LogWarning(Diagnostics.Message(fallback, ex.Message));
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                if (buffer != null)
                    RenderTexture.ReleaseTemporary(buffer);
                if (texture != null)
                    UnityEngine.Object.Destroy(texture);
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
                    graphic.raycastTarget = false;
                if (frame.targetGraphic != null)
                    frame.targetGraphic.canvasRenderer.SetColor(Color.white);
            }
            float width = rect.width - 2f * inset;
            float height = rect.height - 2f * inset;
            Transform clip = AddContainer(parent, new Rect(rect.x + inset, rect.y + inset, width, height), false).transform;
            clip.gameObject.AddComponent<RectMask2D>();
            Sprite amber = frameImage != null ? NativeAmberProgressSprite(frameImage.overrideSprite ?? frameImage.sprite) : null;
            if (amber != null)
            {
                // Clip the original full-size artwork; resizing the sliced sprite to the fill width would duplicate its rim.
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
