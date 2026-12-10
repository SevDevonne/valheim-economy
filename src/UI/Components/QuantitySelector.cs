using System;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        internal sealed class NativeQuantityStepper
        {
            internal GameObject Root;
            internal InputField Field;
            internal Text Stock;
            internal Button Minus, Plus;
            private int _minimum, _maximum, _value;
            private bool _enabled;
            internal Action<int> Changed;

            internal void Set(int value, int minimum, int maximum, bool enabled, bool forceText = false)
            {
                _minimum = minimum;
                _maximum = Math.Max(minimum, maximum);
                _value = Mathf.Clamp(value, _minimum, _maximum);
                _enabled = enabled && _maximum > _minimum;
                bool outside = int.TryParse(Field.text, out int typed) && (typed < _minimum || typed > _maximum);
                if (forceText || !Field.isFocused || outside || !_enabled)
                {
                    Field.SetTextWithoutNotify(_value.ToString());
                }

                Field.interactable = _enabled;
                if (Stock != null)
                {
                    Stock.text = _maximum.ToString("N0");
                }

                SetNativeButtonState(Minus, _enabled && _value > _minimum, ButtonKind.Decrease);
                SetNativeButtonState(Plus, _enabled && _value < _maximum, ButtonKind.Increase);
            }

            internal void Select(int value, bool forceText)
            {
                if (!_enabled)
                {
                    return;
                }

                Set(value, _minimum, _maximum, true, forceText);
                Changed?.Invoke(_value);
            }

            internal void Edit(string raw, bool finished)
            {
                Select(int.TryParse(raw, out int value) ? value : 0, finished);
            }

            internal void Step(int direction)
            {
                int target = direction < 0 ? _minimum : _maximum;
                Select(ShiftHeld ? target : _value + direction, true);
            }
        }

        internal static NativeQuantityStepper CreateStepper(Transform parent, Rect rect, bool showStock,
            int amount, int minimum, int maximum, bool enabled, Action<int> changed, bool preview)
        {
            const float height = 28f;
            float buttonWidth = showStock ? 24f : 28f;
            float gap = showStock ? 6f : 8f;
            float fieldWidth = rect.width - 2f * (buttonWidth + gap) - (showStock ? 2f : 0f);
            GameObject root = AddContainer(parent, rect, false);
            InputField field = AddInput(root.transform,
                new Rect(buttonWidth + gap, 0, fieldWidth, height),
                showStock ? new Rect(2, 0, 27, height) : new Rect(2, 0, fieldWidth - 4, height),
                amount.ToString(), showStock ? 16 : 17,
                showStock ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter,
                InputField.ContentType.IntegerNumber);
            GameObject surface = field.gameObject;
            field.characterLimit = showStock ? 5 : 9;
            var stepper = new NativeQuantityStepper { Root = root, Field = field, Changed = changed };
            if (showStock)
            {
                AddText(surface.transform, new Rect(29, 0, 8, height), "/", 14, false, Color.white, TextAnchor.MiddleCenter);
                stepper.Stock = AddText(surface.transform, new Rect(38, 0, fieldWidth - 40, height), maximum.ToString("N0"), 16);
            }
            else
            {
                Text display = AddText(surface.transform, new Rect(2, 0, fieldWidth - 4, height), "", 17,
                    false, Color.white, TextAnchor.MiddleCenter);
                display.supportRichText = true;
                var signedDisplay = field.gameObject.AddComponent<NativeSignedInputDisplay>();
                signedDisplay.Field = field;
                signedDisplay.Display = display;
            }
            stepper.Minus = CreateButton(root.transform, new Rect(0, 0, buttonWidth, height), "−", preview ? null : (Action)(() => stepper.Step(-1)), true, true, ButtonKind.Decrease);
            stepper.Plus = CreateButton(root.transform, new Rect(rect.width - buttonWidth, 0, buttonWidth, height), "+", preview ? null : (Action)(() => stepper.Step(1)), true, true, ButtonKind.Increase);
            if (!preview)
            {
                field.onValueChanged.AddListener(raw => stepper.Edit(raw, false));
                field.onEndEdit.AddListener(raw => stepper.Edit(raw, true));
            }
            stepper.Set(amount, minimum, maximum, enabled, true);
            return stepper;
        }

        // Store the plain integer; formatting is visual only.
        public sealed class NativeSignedInputDisplay : MonoBehaviour
        {
            public InputField Field;
            public Text Display;

            private string _lastText;
            private bool? _editing;
            private RectTransform _displayRect;
            private Vector2 _basePosition;

            private void LateUpdate()
            {
                if (Field == null || Display == null)
                {
                    return;
                }

                if (_displayRect == null)
                {
                    _displayRect = Display.GetComponent<RectTransform>();
                    if (_displayRect != null)
                    {
                        _basePosition = _displayRect.anchoredPosition;
                    }
                }
                bool editing = Field.isFocused;
                if (_editing != editing)
                {
                    _editing = editing;
                    Display.enabled = !editing;
                    Field.textComponent.color = editing ? Color.white : Color.clear;
                }
                if (!editing && _lastText != Field.text)
                {
                    _lastText = Field.text;
                    if (int.TryParse(_lastText, out int value))
                    {
                        Display.text = UI.NativeSignedQuantity(value, true, "0");
                        if (_displayRect != null)
                        {
                            _displayRect.anchoredPosition = _basePosition + new Vector2(value < 0 ? -4f : 0f, 0f);
                        }
                    }
                    else
                    {
                        Display.text = _lastText;
                        if (_displayRect != null)
                        {

                            _displayRect.anchoredPosition = _basePosition;
                        }
                    }
                }
            }
        }

    }
}