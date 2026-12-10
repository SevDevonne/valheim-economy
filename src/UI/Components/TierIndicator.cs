using UnityEngine;
using UnityEngine.UI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {

        private void NativeTierMarker(Transform parent, Rect rect, int tier, int current, Text hint, bool highlightNext = false)
        {
            GameObject marker = NativeMarkerFace(parent, rect, tier, current, highlightNext);
            NativeMarkerTooltip(marker, hint, () => "Tier " + ToRoman(tier) + "  " +
                BountyCatalog.CommodityCount(_merchant, tier) + " commodities");
        }
    }
}
