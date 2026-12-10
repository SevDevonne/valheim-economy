using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {


        internal enum ButtonKind
        {
            Normal, Increase, Decrease
        }

        internal static IEnumerable<Graphic> ButtonCaptions(Button button)
        {
            return button.GetComponentsInChildren<Graphic>(true)
                .Where(graphic => graphic is Text or TMPro.TMP_Text);
        }
        internal static void SetNativeButtonState(Button button, bool enabled,
    ButtonKind kind = ButtonKind.Normal, bool force = false)
        {
            if (button == null || (!force && button.interactable == enabled))
            {
                return;
            }

            button.interactable = enabled;

            Color color = !enabled ? NativeDisabledText : kind switch
            {
                ButtonKind.Decrease => NativeNegativeColor,
                ButtonKind.Increase => NativePositiveColor,
                _ => NativeButtonText
            };

            foreach (Graphic graphic in ButtonCaptions(button))
            {
                graphic.color = color;
            }
        }

        internal static Button CreateButton(Transform parent, Rect rect, string caption, Action handler, bool enabled = true, bool repeat = false, ButtonKind kind = ButtonKind.Normal)
        {
            GameObject go = GUIManager.Instance.CreateButton(caption ?? "", parent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                rect.width, rect.height);
            SetRect(go, rect);
            Button button = go.GetComponent<Button>();
            // Keep Jötunn’s native button transitions; caption colours are intentional.

            SetNativeButtonState(button, enabled, kind, force: true);
            if (kind != ButtonKind.Normal)
            {
                NativeTrimStepperBorder(button, rect);
            }
            if (handler != null)
            {
                if (repeat)
                {
                    var component = go.AddComponent<NativeRepeatButton>();
                    component.Button = button;
                    component.Action = handler;
                    button.onClick.AddListener(component.Click);
                }
                else
                {
                    button.onClick.AddListener(() => handler());
                }
            }
            return button;
        }

        private static void NativeTrimStepperBorder(Button button, Rect rect)
        {
            if (!(button.targetGraphic is Image original) || original.sprite == null)
            {
                return;
            }

            const float crop = 5f;
            GameObject clip = AddContainer(button.transform, new Rect(0, 0, rect.width, rect.height), false);
            clip.transform.SetAsFirstSibling();
            clip.AddComponent<RectMask2D>();
            Image face = AddContainer(clip.transform, new Rect(-crop, -crop, rect.width + 2f * crop, rect.height + 2f * crop), false).AddComponent<Image>();
            face.sprite = original.sprite;
            face.type = original.type;
            face.material = original.material;
            face.color = original.color;
            face.pixelsPerUnitMultiplier = original.pixelsPerUnitMultiplier;
            face.canvasRenderer.SetColor(original.canvasRenderer.GetColor());
            original.enabled = false;
            button.targetGraphic = face;
        }
    }

    internal sealed class NativeRepeatButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        internal Button Button;
        internal Action Action;
        private bool _held, _repeated;
        private float _next;
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || Button == null || !Button.interactable)
            {
                return;
            }

            _held = true;
            _repeated = false;
            _next = Time.unscaledTime + .35f;
        }
        public void OnPointerUp(PointerEventData data)
        {
            _held = false;
        }
        public void OnPointerExit(PointerEventData data)
        {
            _held = false;
        }
        private void OnDisable()
        {
            _held = false;
            _repeated = false;
        }
        private void Update()
        {
            if (!_held)
            {
                return;
            }

            if (!Input.GetMouseButton(0) || Button == null || !Button.interactable)
            {
                _held = false;
                return;
            }
            if (Time.unscaledTime < _next)
            {
                return;
            }

            _repeated = true;
            _next = Time.unscaledTime + .075f;
            Action?.Invoke();
        }
        internal void Click()
        {
            if (!_repeated)
            {
                Action?.Invoke();
            }

            _repeated = false;
        }
    }
}