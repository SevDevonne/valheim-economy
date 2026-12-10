using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        internal static void SetRect(GameObject element, Rect rect)
        {
            RectTransform rt = element.GetComponent<RectTransform>();

            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(rect.x, -rect.y);
            rt.sizeDelta = new Vector2(rect.width, rect.height);
        }
    }
}

