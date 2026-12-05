using ValeriusUI;
using static ValeriusUI.UI;
using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private Button AddPrimaryButton(Transform parent, Rect rect,
    string caption, Action handler, bool enabled = true,
    bool pulseCaption = false)
        {
            Button button = AddButton(parent, rect, caption, handler, enabled);

            if (button == null || !enabled)
            {
                return button;
            }

            foreach (Graphic graphic in ButtonCaptions(button))
            {
                graphic.color = NativeHeadingColor;

                if (pulseCaption)
                {
                    var pulse = graphic.gameObject.AddComponent<NativePulseGraphic>();
                    pulse.Target = graphic;
                    pulse.BaseColor = NativeHeadingColor;
                    pulse.PulseColor = Color.white;
                    pulse.Speed = 1f / 1.4f;
                }
            }

            return button;
        }

        private static Sprite _refreshSprite;
        private static Sprite _journalSprite;
        private static Sprite _mailSprite;

        // Fall back to text if the native refresh sprite is missing.
        private Button NativeResetButton(Transform parent, Rect rect, Action reset, bool enabled = true, bool rebuild = true, bool refresh = false)
        {
            Sprite sprite = NativeSprite("refresh_icon", ref _refreshSprite);
            string label = refresh ? "Refresh" : "Reset";
            string fallback = refresh ? "↻" : label;
            Button button = AddButton(parent, rect, sprite == null ? fallback : "", reset, enabled, rebuild);
            if (button != null && sprite != null)
            {
                float size = Mathf.Min(8f, Mathf.Min(rect.width, rect.height) - 20f);
                Image icon = AddSprite(button.transform, new Rect((rect.width - size) / 2f, (rect.height - size) / 2f, size, size), sprite);
                icon.color = NativeResetTint;
            }
            if (button != null)
            {
                NativeHoverLabel(button, rect, label);
            }

            return button;
        }

    }
}
