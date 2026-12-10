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
        private const float ContributionWidth = 823f;
        private const float ContributionStride = 44f;
        private const float ContributionListWidth = ContributionWidth - 40f;
        private const float ContributionRowWidth = ContributionListWidth - 18f;

        private static void RefreshContributionAddAll(Button button, int[] amounts, int[] caps)
        {
            bool available = false;

            for (int i = 0; i < amounts.Length; i++)
            {
                if (caps[i] > 0 && amounts[i] < caps[i])
                {
                    available = true;
                    break;
                }
            }

            SetNativeButtonState(button, available);
        }

        private NativeQuantityStepper NativeContributionRow(Transform rows, int rowIndex, string prefab, string name,
            int deposited, int required, int min, int cap,
            int[] amounts, int index, Action changed, Image artwork, bool grand = false)
        {
            amounts[index] = Mathf.Clamp(amounts[index], min, cap);
            Transform row = AddContainer(rows, new Rect(4, 2 + rowIndex * ContributionStride, ContributionRowWidth, 40)).transform;
            AddIcon(row, new Rect(7, 6, 28, 28), prefab);
            AddText(row, new Rect(47, 0, 209, 40), name, 17, false, grand ? NativeProgressColor : Color.white);

            // Show the full requirement but limit travel to available inventory.
            int maximum = Math.Max(cap, Math.Max(0, required - deposited));
            bool adjustable = cap > min;
            var slider = NativeBoundedSlider(row, new Rect(286, 8, 304, 24), min, maximum, cap, amounts[index], deposited >= required && required > 0,
                value => Math.Max(0L, (long)deposited + value).ToString("N0") + " / " + required.ToString("N0"),
                rows.parent.parent, artwork, GalleryActive);

            NativeQuantityStepper stepper = AddStepper(row, new Rect(614, 6, 144, 28), false,
                amounts[index], min, cap, adjustable, value =>
                {
                    amounts[index] = value;
                    slider.Set(value);
                    changed?.Invoke();
                });
            if (!GalleryActive && adjustable)
            {
                slider.Slider.onValueChanged.AddListener(value => stepper.Select(Mathf.Clamp(Mathf.RoundToInt(value), min, cap), true));
            }

            slider.Set(amounts[index]);
            return stepper;
        }

        private static void RefreshPrimaryConfirm(Button button, bool available)
        {
            if (button == null || button.interactable == available)
            {
                return;
            }

            SetNativeButtonState(button, available);

            if (available)
            {
                foreach (Graphic graphic in ButtonCaptions(button))
                {
                    graphic.color = NativeHeadingColor;
                }
            }
        }
    }
}
