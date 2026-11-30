using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        // Keep Jotunn's field artwork and input behaviour; only adapt text geometry and typography to the existing economy layout.
        private static InputField AddInput(Transform parent, Rect rect, Rect textRect,
            string value, int size, TextAnchor alignment, InputField.ContentType contentType,
            bool heading = false, string placeholderText = "")
        {
            GameObject go = GUIManager.Instance.CreateInputField(parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero,
                contentType, placeholderText, size, rect.width, rect.height);
            SetRect(go, rect);
            foreach (Transform child in go.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = parent.gameObject.layer;
            InputField field = go.GetComponent<InputField>();
            ConfigureNativeInputText(field.textComponent, textRect, size, heading, alignment, Color.white);
            if (field.placeholder is Text placeholder)
            {
                ConfigureNativeInputText(placeholder, textRect, size, heading, alignment, NativeDisabledText);
                placeholder.text = placeholderText;
                if (heading)
                    placeholder.fontStyle = FontStyle.Italic;
            }
            field.text = value ?? "";
            return field;
        }

        private static void ConfigureNativeInputText(Text text, Rect rect, int size,
            bool heading, TextAnchor alignment, Color color)
        {
            SetRect(text.gameObject, rect);
            text.font = heading ? NativeHeadingFont() : GUIManager.Instance.AveriaSerif;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Max(12, size - 2);
            text.resizeTextMaxSize = size;
            text.supportRichText = false;
            text.raycastTarget = false;
        }

        // One signed/stock-aware editor; screens supply bounds and an amount callback.
        private sealed class NativeQuantityStepper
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
                    Field.SetTextWithoutNotify(_value.ToString());
                Field.interactable = _enabled;
                if (Stock != null)
                    Stock.text = _maximum.ToString("N0");
                SetNativeButtonState(Minus, _enabled && _value > _minimum, ButtonKind.Decrease);
                SetNativeButtonState(Plus, _enabled && _value < _maximum, ButtonKind.Increase);
            }

            internal void Select(int value, bool forceText)
            {
                if (!_enabled)
                    return;
                Set(value, _minimum, _maximum, true, forceText);
                Changed?.Invoke(_value);
            }

            internal void Edit(string raw, bool finished)
            {
                Select(int.TryParse(raw, out int value) ? value : 0, finished);
            }

            internal void Step(int direction)
            {
                Select(ShiftHeld ? (direction < 0 ? _minimum : _maximum) : _value + direction, true);
            }
        }

        /// <summary>
        /// Creates a bounded quantity input with repeatable increment and decrement controls.
        /// </summary>
        private NativeQuantityStepper AddStepper(Transform parent, Rect rect, bool showStock,
            int amount, int minimum, int maximum, bool enabled, Action<int> changed)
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
            stepper.Minus = AddButton(root.transform, new Rect(0, 0, buttonWidth, height), "−", () => stepper.Step(-1), true, false, ButtonKind.Decrease);
            stepper.Plus = AddButton(root.transform, new Rect(rect.width - buttonWidth, 0, buttonWidth, height), "+", () => stepper.Step(1), true, false, ButtonKind.Increase);
            if (!GalleryActive)
            {
                field.onValueChanged.AddListener(raw => stepper.Edit(raw, false));
                field.onEndEdit.AddListener(raw => stepper.Edit(raw, true));
            }
            _nativeQuantityFields.Add(field);
            stepper.Set(amount, minimum, maximum, enabled, true);
            return stepper;
        }
    }

    // InputField retains the actual signed integer. Rich text is presentation only.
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
                return;
            if (_displayRect == null)
            {
                _displayRect = Display.GetComponent<RectTransform>();
                if (_displayRect != null)
                    _basePosition = _displayRect.anchoredPosition;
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
                    Display.text = Plugin.NativeSignedQuantity(value, true, "0");
                    if (_displayRect != null)
                        _displayRect.anchoredPosition = _basePosition + new Vector2(value < 0 ? -4f : 0f, 0f);
                }
                else
                {
                    Display.text = _lastText;
                    if (_displayRect != null)
                        _displayRect.anchoredPosition = _basePosition;
                }
            }
        }
    }
}
