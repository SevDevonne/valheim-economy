
using Jotunn.Managers;
using UnityEngine;

namespace ValeriusUI
{
    internal static partial class UI
    {

        private void FitWindow()
        {
            if (_nativeRoot == null)
            {
                return;
            }

            RectTransform rect = _nativeRoot.GetComponent<RectTransform>();
            RectTransform parent = rect.parent as RectTransform;
            if (parent == null || parent.rect.width <= 0f || parent.rect.height <= 0f)
            {
                return;
            }

            float scale = Mathf.Min(1.16f, Mathf.Min(parent.rect.width / (rect.rect.width + 40f),
                parent.rect.height / (rect.rect.height + 60f)));
            Vector3 target = Vector3.one * scale;
            if (rect.localScale != target)
            {
                rect.localScale = target;
            }
        }

        private void CreateNativeRoot()
        {
            Transform parent = GUIManager.CustomGUIFront.transform;
            _nativeRoot = new GameObject("Economy_Window", typeof(RectTransform));
            _nativeRoot.layer = parent.gameObject.layer;
            _nativeRoot.transform.SetParent(parent, false);
            RectTransform rect = _nativeRoot.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(880f, 700f);
        }
    }
}