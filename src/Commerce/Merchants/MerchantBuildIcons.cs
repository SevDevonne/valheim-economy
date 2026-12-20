using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValeriusYAMM
{
    internal static class MerchantBuildIcons
    {
        private const int Size = 128;
        private const int BadgeSize = 68;
        private static readonly Dictionary<string, Sprite> Icons = new Dictionary<string, Sprite>();

        // Use the same bag as the Shopkeeper and the same commodity as the leaderboard.
        internal static void Apply(Sprite bag)
        {
            if (bag == null || ObjectDB.instance == null || ZNetScene.instance == null) return;
            foreach (string merchant in EconomyState.Types)
            {
                var piece = ZNetScene.instance.GetPrefab(Prefabs.Merchant(merchant))?.GetComponent<Piece>();
                if (piece == null) continue;
                if (!Icons.TryGetValue(merchant, out var icon) || icon == null)
                {
                    piece.m_icon = bag;
                    try
                    {
                        var item = ObjectDB.instance.GetItemPrefab(Plugin.FavouriteIcon(merchant))?.GetComponent<ItemDrop>();
                        var badge = item?.m_itemData.GetIcon();
                        if (badge == null) continue;
                        icon = Overlay(bag, badge);
                        Icons[merchant] = icon;
                    }
                    catch (Exception)
                    {
                        Plugin.LogWarningOnce("Could not create the " + merchant + " merchant icon.");
                        continue;
                    }
                }
                piece.m_icon = icon;
            }
        }

        private static Sprite Overlay(Sprite bag, Sprite badge)
        {
            Color[] pixels = Read(bag, Size);
            Color[] detail = Read(badge, BadgeSize);
            const int xStart = Size - BadgeSize - 3, yStart = 3;
            for (int y = 0; y < BadgeSize; y++)
                for (int x = 0; x < BadgeSize; x++)
                {
                    int index = (yStart + y) * Size + xStart + x;
                    Color front = detail[y * BadgeSize + x], back = pixels[index];
                    float alpha = front.a + back.a * (1f - front.a);
                    if (alpha <= 0f) continue;
                    pixels[index] = new Color(
                        (front.r * front.a + back.r * back.a * (1f - front.a)) / alpha,
                        (front.g * front.a + back.g * back.a * (1f - front.a)) / alpha,
                        (front.b * front.a + back.b * back.a * (1f - front.a)) / alpha, alpha);
                }
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(.5f, .5f));
        }

        // Vanilla icons may use non-readable textures. Read their atlas rectangle via GPU.
        private static Color[] Read(Sprite sprite, int size)
        {
            var source = sprite.texture;
            Rect rect;
            try { rect = sprite.textureRect; }
            catch (UnityException)
            {
                // Tight-packed sprites do not expose textureRect; use their UV bounds.
                var uv = sprite.uv;
                Vector2 min = Vector2.one, max = Vector2.zero;
                foreach (var point in uv)
                {
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
                rect = Rect.MinMaxRect(min.x * source.width, min.y * source.height,
                    max.x * source.width, max.y * source.height);
            }
            var temporary = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var copy = new Texture2D(size, size, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(source, temporary, new Vector2(rect.width / source.width, rect.height / source.height),
                    new Vector2(rect.x / source.width, rect.y / source.height));
                RenderTexture.active = temporary;
                copy.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                return copy.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
                UnityEngine.Object.Destroy(copy);
            }
        }
    }
}
