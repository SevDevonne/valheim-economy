using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        internal static Image AddIcon(Transform parent, Rect rect, string prefabName)
        {
            if (ObjectDB.instance == null || string.IsNullOrEmpty(prefabName))
            {
                return null;
            }

            GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
            Sprite sprite = drop?.m_itemData?.GetIcon();
            if (sprite == null)
            {

                return null;
            }

            return AddSprite(parent, rect, sprite);
        }

        private static Image AddImage(Transform parent, Rect rect, Color color)
        {
            Image image = AddContainer(parent, rect, false).AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal static Image AddSprite(Transform parent, Rect rect, Sprite sprite)
        {
            Image image = AddImage(parent, rect, Color.white);
            image.sprite = sprite;
            image.preserveAspect = true;
            return image;
        }

        internal static RectTransform AddFill(Transform parent, Rect rect, Color color)
        {
            return AddImage(parent, rect, color).rectTransform;
        }
    }
}