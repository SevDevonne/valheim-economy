using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        internal static Sprite RecolourSprite(Sprite source, string name, Func<Color[], bool> recolour,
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
                texture = null;
                return sprite;
            }
            catch (Exception ex)
            {
                UiLog.LogWarning(string.Format(fallback, ex.Message));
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

        internal static Sprite NativeSprite(string name, ref Sprite cached)
        {
            if (cached == null)
            {
                cached = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(sprite => sprite != null && sprite.name == name);
            }

            return cached;
        }
    }
}
