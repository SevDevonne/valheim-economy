using UnityEngine;
using UnityEngine.UI;

using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {

        private static GameObject NativeMarkerFace(Transform parent, Rect rect, int tier, int current, bool highlightNext)
        {
            GameObject marker = AddContainer(parent, rect, false);
            Image hit = marker.AddComponent<Image>();
            hit.color = NativeHitArea;
            Color face = NativeInactiveTierColor;
            if (tier == current)
            {
                face = NativeActiveTierColor;
            }
            else if (tier < current)
            {
                face = Color.Lerp(NativeHeadingColor, NativeProgressTrack, NativeMutedTierBlend);
            }
            bool outlined = tier == current || (highlightNext && tier == current + 1);
            NativeTierDisc(marker.transform, new Rect(0, 0, rect.width, rect.height), face, outlined);
            return marker;
        }
    }
}
