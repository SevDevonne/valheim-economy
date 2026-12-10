using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        internal static GameObject AddContainer(Transform parent, Rect rect, bool background = true)
        {
            GameObject go = new GameObject("UI_Group", typeof(RectTransform));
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

        internal static GameObject AddMainPanel(Transform parent, Rect rect)
        {
            GameObject group = AddContainer(parent, rect);
            group.GetComponent<Image>().color = NativePanelColor;
            return group;
        }

        internal static GameObject AddOutlinedPanel(Transform parent, Rect rect)
        {
            GameObject group = AddContainer(parent, rect, false);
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

            const float stroke = NativeBorderWidth;
            Color gold = NativeGoldBorder;
            AddFill(group.transform, new Rect(0, 0, rect.width, stroke), gold);
            AddFill(group.transform, new Rect(0, rect.height - stroke, rect.width, stroke), gold);
            AddFill(group.transform, new Rect(0, stroke, stroke, rect.height - 2f * stroke), gold);
            AddFill(group.transform, new Rect(rect.width - stroke, stroke, stroke, rect.height - 2f * stroke), gold);
            return group;
        }
    }
}