using System;
using System.Text.RegularExpressions;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    // One popup per appearance page, outside the inventory's scroll mask.
    // The item supplies its own tooltip text, including modded item stats.
    internal sealed class ShopkeeperEquipmentTooltip
    {
        private const float Width = 360f;
        private const float Padding = 10f;
        private static readonly Regex Tokens = new Regex(@"\$[a-zA-Z0-9_]+");
        private readonly RectTransform _page, _popup;
        private readonly Text _title, _body;
        private RectTransform _hovered;

        internal ShopkeeperEquipmentTooltip(RectTransform page)
        {
            _page = page;
            var background = NativeUI.CreateImage(page, new Color(.12f, .09f, .06f, .97f),
                new Rect(0, 0, Width, 1));
            _popup = background.rectTransform;
            _popup.name = "ShopkeeperEquipmentTooltip";
            _title = NativeUI.CreateText(_popup, "", new Rect(Padding, Padding, Width - 2 * Padding, 1),
                19, null, NativeHeadingColor, TextAnchor.UpperLeft);
            _body = NativeUI.CreateText(_popup, "", new Rect(Padding, Padding, Width - 2 * Padding, 1),
                16, null, Color.white, TextAnchor.UpperLeft);
            foreach (var label in new[] { _title, _body })
            {
                label.supportRichText = true;
                label.resizeTextForBestFit = false;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.raycastTarget = false;
            }
            _popup.gameObject.SetActive(false);
        }

        private static string Localize(string text) => Tokens.Replace(text ?? "", token =>
        {
            string translation = LocalizationManager.Instance.TryTranslate(token.Value);
            return string.IsNullOrEmpty(translation) ? token.Value : translation;
        });

        internal void Show(ItemDrop.ItemData item, RectTransform slot)
        {
            if (_popup == null || item == null || slot == null) return;
            _hovered = slot;
            _title.text = Localize(item.m_shared.m_name);
            _body.text = Localize(item.GetTooltip());
            _popup.SetAsLastSibling();
            _popup.gameObject.SetActive(true);

            float titleHeight = Mathf.Max(24f, _title.preferredHeight);
            float bodyHeight = Mathf.Max(20f, _body.preferredHeight);
            float height = Padding * 2 + titleHeight + 4f + bodyHeight;
            NativeUI.SetRect(_title.gameObject, new Rect(Padding, Padding, Width - 2 * Padding, titleHeight));
            NativeUI.SetRect(_body.gameObject, new Rect(Padding, Padding + titleHeight + 4f, Width - 2 * Padding, bodyHeight));

            // Keep the entire tooltip within the page; scale unusually long
            // tooltips rather than dropping text or hiding stats behind the edge.
            float scale = Mathf.Min(1f, (_page.rect.height - 16f) / height, (_page.rect.width - 16f) / Width);
            scale = Mathf.Max(.1f, scale);
            float displayWidth = Width * scale, displayHeight = height * scale;
            Vector3 corner = _page.InverseTransformPoint(slot.TransformPoint(new Vector3(slot.rect.xMin, slot.rect.yMax)));
            float slotX = corner.x - _page.rect.xMin;
            float slotY = _page.rect.yMax - corner.y;
            float x = Mathf.Clamp(slotX - displayWidth - 8f, 8f, Mathf.Max(8f, _page.rect.width - displayWidth - 8f));
            float y = Mathf.Clamp(slotY, 8f, Mathf.Max(8f, _page.rect.height - displayHeight - 8f));
            NativeUI.SetRect(_popup.gameObject, new Rect(x, y, Width, height));
            _popup.localScale = new Vector3(scale, scale, 1f);
        }

        internal void Hide(RectTransform slot = null)
        {
            if (slot != null && _hovered != slot) return;
            _hovered = null;
            if (_popup != null) _popup.gameObject.SetActive(false);
        }
    }

    internal sealed class ShopkeeperEquipmentHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        internal Action Enter, Exit;
        public void OnPointerEnter(PointerEventData eventData) => Enter?.Invoke();
        public void OnPointerExit(PointerEventData eventData) => Exit?.Invoke();
        private void OnDisable() => Exit?.Invoke();
    }
}
