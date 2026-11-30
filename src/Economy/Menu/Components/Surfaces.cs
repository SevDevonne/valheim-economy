using System;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        /// <summary>
        /// Positions a UI element using top-left coordinates.
        /// </summary>
        private static void SetRect(GameObject element, Rect rect)
        {
            RectTransform rt = element.GetComponent<RectTransform>();
            if (rt == null)
                return;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(rect.x, -rect.y);
            rt.sizeDelta = new Vector2(rect.width, rect.height);
        }

        private static GameObject AddContainer(Transform parent, Rect rect, bool background = true)
        {
            GameObject go = new GameObject("Economy_Group", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            SetRect(go, rect);
            if (background)
            {
                Image image = go.AddComponent<Image>();
                image.color = NativeRowColor;
                image.raycastTarget = false;
            }
            return go;
        }

        private static GameObject AddMainPanel(Transform parent, Rect rect)
        {
            GameObject group = AddContainer(parent, rect);
            group.GetComponent<Image>().color = NativePanelColor;
            return group;
        }

        // Settings-style section outline: no additional backing surface or input interception.
        private static GameObject AddOutlinedPanel(Transform parent, Rect rect)
        {
            GameObject group = AddContainer(parent, rect, false);
            // Preserve the original atlas artwork and corner geometry. No fill or tint.
            Sprite sprite = GUIManager.Instance.GetSprite("panel_border_128");
            if (sprite != null && sprite.border.sqrMagnitude > 0f)
            {
                Image border = group.AddComponent<Image>();
                border.sprite = sprite;
                border.type = Image.Type.Sliced;
                border.fillCenter = false;
                border.color = Color.white;
                border.raycastTarget = false;
                Image highlight = AddContainer(group.transform, new Rect(0, 0, rect.width, rect.height), false).AddComponent<Image>();
                highlight.sprite = sprite;
                highlight.type = Image.Type.Sliced;
                highlight.fillCenter = false;
                highlight.color = NativeWithAlpha(Color.white, .65f);
                highlight.raycastTarget = false;
                return group;
            }

            // Compatibility fallback if the native sprite or its slice metadata is unavailable.
            const float stroke = NativeBorderWidth;
            Color gold = NativeGoldBorder;
            AddFill(group.transform, new Rect(0, 0, rect.width, stroke), gold);
            AddFill(group.transform, new Rect(0, rect.height - stroke, rect.width, stroke), gold);
            AddFill(group.transform, new Rect(0, stroke, stroke, rect.height - 2f * stroke), gold);
            AddFill(group.transform, new Rect(rect.width - stroke, stroke, stroke, rect.height - 2f * stroke), gold);
            return group;
        }

        private static Font _cachedNativeHeadingFont;
        private static bool _nativeHeadingResolved;
        private static Font NativeHeadingFont()
        {
            if (!_nativeHeadingResolved)
            {
                _nativeHeadingResolved = true;
                foreach (Font font in Resources.FindObjectsOfTypeAll<Font>())
                    if (font != null && font.name.IndexOf("Norsebold", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _cachedNativeHeadingFont = font;
                        break;
                    }
            }
            return _cachedNativeHeadingFont != null ? _cachedNativeHeadingFont : GUIManager.Instance.AveriaSerifBold;
        }

        private static Text AddText(Transform parent, Rect rect, string value, int size = 16,
            bool heading = false, Color? tint = null, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            GameObject go = GUIManager.Instance.CreateText(value ?? "", parent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                heading ? NativeHeadingFont() : GUIManager.Instance.AveriaSerif,
                size, tint ?? Color.white, true, Color.black, rect.width, rect.height, false);
            SetRect(go, rect);
            Text text = go.GetComponent<Text>();
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(12, size - 2);
            text.resizeTextMaxSize = size;
            text.raycastTarget = false;
            return text;
        }

        private static Image AddIcon(Transform parent, Rect rect, string prefabName)
        {
            if (ObjectDB.instance == null || string.IsNullOrEmpty(prefabName))
                return null;
            GameObject prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
            Sprite sprite = drop?.m_itemData?.GetIcon();
            if (sprite == null)
                return null;
            GameObject go = AddContainer(parent, rect, false);
            Image image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform AddFill(Transform parent, Rect rect, Color color)
        {
            GameObject go = AddContainer(parent, rect, false);
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return go.GetComponent<RectTransform>();
        }
    }
}
