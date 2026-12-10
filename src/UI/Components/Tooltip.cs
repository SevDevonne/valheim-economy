using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {


        internal static void NativeHoverLabel(Button button, Rect rect, string caption)
        {
            if (button == null || TryNativeTooltip(button.gameObject, caption))
            {
                return;
            }

            float width = 120f;
            float x = Mathf.Clamp(rect.x + (rect.width - width) / 2f, 0f, Mathf.Max(0f, ((RectTransform)button.transform.parent).rect.width - width));
            NativeFallbackTooltip(button.gameObject, button.transform.parent, new Rect(x,
                rect.y + (rect.y < 50f ? rect.height + 3f : -27f), width, 24), caption);
        }

        // Reuse the tooltip without callbacks or cross-world caching.
        internal static bool TryNativeTooltip(GameObject target, string caption)
        {
            if (target == null || InventoryGui.instance == null)
            {
                return false;
            }

            Button craftButton = InventoryGui.instance.m_craftButton;
            UITooltip source = craftButton == null ? null : craftButton.GetComponent<UITooltip>();
            if (source == null || source.m_tooltipPrefab == null)
            {

                return false;
            }

            UITooltip tooltip = target.GetComponent<UITooltip>();
            if (tooltip == null)
            {
                tooltip = target.AddComponent<UITooltip>();
            }

            tooltip.m_tooltipPrefab = source.m_tooltipPrefab;
            tooltip.Set("", caption ?? "", null, Vector2.zero);
            tooltip.enabled = true;
            return true;
        }

        internal static void NativeFallbackTooltip(GameObject target, Transform panel, Rect rect,
            string caption, RectTransform anchor = null)
        {
            GameObject tip = AddContainer(panel, rect);
            tip.GetComponent<Image>().color = NativeTooltipColor;
            Text label = AddText(tip.transform, new Rect(3, 0, rect.width - 6, rect.height),
                caption, 14, false, Color.white, TextAnchor.MiddleCenter);
            label.supportRichText = false;
            tip.SetActive(false);
            var hint = target.AddComponent<NativeHoverHint>();
            hint.Tip = tip;
            hint.Anchor = anchor;
        }
    }

    internal sealed class NativeHoverHint : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal GameObject Tip;
        internal RectTransform Anchor;

        // Place tooltips outside the scroll mask.
        private void PositionTip()
        {
            if (Anchor == null || Tip == null)
            {
                return;
            }

            var tip = Tip.GetComponent<RectTransform>();
            var panel = tip.parent as RectTransform;
            if (panel == null)
            {
                return;
            }

            Vector3 local = panel.InverseTransformPoint(Anchor.TransformPoint(Vector3.zero));
            float x = Mathf.Clamp(local.x, 8f, Mathf.Max(8f, panel.rect.width - tip.rect.width - 8f));
            float y = Mathf.Clamp(local.y + 3f + tip.rect.height, -panel.rect.height + tip.rect.height, 0f);
            tip.anchoredPosition = new Vector2(x, y);
        }

        private void LateUpdate()
        {
            if (Tip != null && Tip.activeSelf)
            {
                PositionTip();
            }
        }
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (Tip != null)
            {
                PositionTip();
                Tip.transform.SetAsLastSibling();
                Tip.SetActive(true);
            }
        }
        public void OnPointerExit(PointerEventData eventData)
        {
            if (Tip != null)
            {
                Tip.SetActive(false);
            }
        }
        private void OnDisable()
        {
            if (Tip != null)
            {

                Tip.SetActive(false);
            }
        }

    }
}