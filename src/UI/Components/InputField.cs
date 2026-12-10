using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{

    internal static partial class UI
    {
        // Keep Jötunn’s input behaviour and artwork; change only the text layout.
        internal static InputField AddInput(Transform parent, Rect rect, Rect textRect,
            string value, int size, TextAnchor alignment, InputField.ContentType contentType,
            bool heading = false, string placeholderText = "")
        {
            GameObject go = GUIManager.Instance.CreateInputField(parent,
                new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero,
                contentType, placeholderText, size, rect.width, rect.height);
            SetRect(go, rect);
            foreach (Transform child in go.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = parent.gameObject.layer;
            }

            InputField field = go.GetComponent<InputField>();
            ConfigureNativeInputText(field.textComponent, textRect, size, heading, alignment, Color.white);
            if (field.placeholder is Text placeholder)
            {
                ConfigureNativeInputText(placeholder, textRect, size, heading, alignment, NativeDisabledText);
                placeholder.text = placeholderText;
                if (heading)
                {
                    placeholder.fontStyle = FontStyle.Italic;
                }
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
            ConfigureTextLayout(text, size, alignment);
            text.color = color;
            text.supportRichText = false;
        }
    }
}