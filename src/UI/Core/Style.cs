using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {
        private static readonly BepInEx.Logging.ManualLogSource UiLog = BepInEx.Logging.Logger.CreateLogSource("ValeriusUI");
        internal static Color NativeHeadingColor => GUIManager.Instance.ValheimOrange;
        internal static readonly Color NativeRowColor = new Color(0.10f, 0.08f, 0.055f, 0.44f);
        private static readonly Color NativePanelColor = NativeWithAlpha(NativeRowColor, .56f);
        internal static readonly Color NativeDimRowColor = NativeWithAlpha(NativeRowColor, .20f);
        private static readonly Color NativeGoldBorder = new Color(.94f, .72f, .32f, 1f);
        internal static readonly Color NativeNegativeColor = new Color(1f, .50f, .42f);
        private static readonly Color NativePositiveColor = new Color(.74f, .88f, .64f);
        internal static readonly Color NativeProgressColor = new Color(.90f, .64f, .23f, 1f);
        internal static readonly Color NativeProgressTrack = new Color(.16f, .14f, .12f, 1f);
        internal static readonly Color NativeDisabledText = new Color(.53f, .51f, .48f);
        private static readonly Color NativeButtonText = new Color(.88f, .85f, .78f);
        internal static readonly Color NativeResetTint = new Color(.88f, .82f, .72f, .82f);
        private static readonly Color NativeTooltipColor = new Color(.12f, .09f, .06f, .97f);
        internal static readonly Color NativeSecondaryText = new Color(.80f, .76f, .70f);
        internal static readonly Color NativeOldValueColor = new Color(.72f, .69f, .63f);
        internal static readonly Color NativeDimIcon = new Color(.57f, .57f, .57f, .8f);
        private static readonly Color NativeScrollBackground = new Color(0.07f, 0.055f, 0.045f, 0.30f);
        internal static readonly Color NativeGridLine = new Color(.57f, .47f, .37f, .18f);
        internal static readonly Color NativeRavenTint = new Color(.34f, .36f, .39f, 1f);
        internal static readonly Color NativeModalShade = new Color(0, 0, 0, .90f);
        internal static readonly Color NativeHitArea = new Color(0f, 0f, 0f, .01f);

        private static readonly Color NativeSliderWithdrawal = new Color(.68f, .36f, .24f, 1f);
        private static readonly Color NativeSliderAddition = new Color(.47f, .52f, .34f, 1f);
        private static readonly Color NativeSliderAvailable = new Color(.36f, .23f, .085f, 1f);
        private static readonly Color NativeSliderUnavailable = new Color(.12f, .105f, .09f, 1f);
        private static readonly Color NativeScrollbarTrack = new Color(.12f, .08f, .045f, .72f);
        internal const float NativeIndicatorSize = 24f;
        internal const float NativeTierIndicatorSize = 21f;
        internal const float NativeBorderWidth = 1.5f;
        private const float NativeProgressOpacity = .40f;
        internal const float NativeMutedTierBlend = .22f;

        internal static Color NativeWithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        internal static void AddDivider(Transform parent, float x, float y, float width)
        {
            Sprite sprite = GUIManager.Instance.GetSprite("panel_separator");
            if (sprite == null)
            {
                AddFill(parent, new Rect(x, y, width, NativeBorderWidth), NativeGoldBorder);
                return;
            }
            Image divider = AddContainer(parent, new Rect(x, y, width, NativeBorderWidth), false).AddComponent<Image>();
            divider.sprite = sprite;
            divider.type = Image.Type.Simple;
            divider.color = Color.white;
            divider.raycastTarget = false;
        }

        internal static string NativeSignedQuantity(long value, bool signed = true, string format = "N0")
        {
            string digits = Math.Abs(value).ToString(format);
            return signed && value < 0
                ? "<color=#" + ColorUtility.ToHtmlStringRGB(NativeNegativeColor) + ">−</color> " + digits
                : digits;
        }
    }
}
