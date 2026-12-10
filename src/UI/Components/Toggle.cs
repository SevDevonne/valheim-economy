using UnityEngine;
using UnityEngine.UI;

namespace ValeriusUI
{
    internal static partial class UI
    {

        internal static void NativeGate(Transform parent, Rect rect, string label, bool met, string iconPrefab = null)
        {
            Transform row = AddContainer(parent, rect).transform;
            if (!string.IsNullOrEmpty(iconPrefab))
            {
                AddIcon(row, new Rect(7, 2, 28, 28), iconPrefab);
            }

            Text gateLabel = AddText(row, new Rect(47, 0, rect.width - 105, rect.height), label, 17, false, met ? NativeDisabledText : Color.white);
            if (met)
            {
                NativeStrikeText(gateLabel);
            }

            NativeTierDisc(row, new Rect(rect.width - 39f + (NativeIndicatorSize - NativeTierIndicatorSize) / 2f,
                (rect.height - NativeTierIndicatorSize) / 2f, NativeTierIndicatorSize, NativeTierIndicatorSize),
                met ? NativeHeadingColor : NativeInactiveTierColor);
        }

    }
}
