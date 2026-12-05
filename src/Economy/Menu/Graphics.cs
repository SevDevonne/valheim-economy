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
        private static void NativeGate(Transform parent, Rect rect, string label, bool met, string iconPrefab = null)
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

        private void NativeTierMarker(Transform parent, Rect rect, int tier, int current, Text hint, bool highlightNext = false)
        {
            GameObject marker = NativeMarkerFace(parent, rect, tier, current, highlightNext);
            NativeMarkerTooltip(marker, hint, () => "Tier " + ToRoman(tier) + "  " +
                BountyCatalog.CommodityCount(_merchant, tier) + " commodities");
        }

        private void NativeProgressFooter(Transform parent, Rect rect, float ratio)
        {
            NativeProgress(parent, rect, ratio, Mathf.Min(99, Mathf.FloorToInt(Mathf.Clamp01(ratio) * 100f)) + "% Complete");
        }

        private enum CoinAmountLayout
        {
            Price, Wallet, Total
        }

        private sealed class NativeCoinAmount
        {
            internal Image Icon;
            internal Text Label;
            internal Text Prefix;
            internal Rect Bounds;
            internal CoinAmountLayout Layout;

            internal void Set(long amount, bool dimmed = false)
            {
                string text = NativeSignedQuantity(amount);
                if (Label.text != text)
                {
                    Label.text = text;
                }

                Label.supportRichText = true;
                Label.color = dimmed ? NativeDisabledText : Color.white;
                if (Icon != null)
                {
                    Icon.color = dimmed ? NativeDimIcon : Color.white;
                }

                if (Layout == CoinAmountLayout.Total && Prefix != null)
                {
                    const float gapTotal = 8f;
                    float prefixWidth = Prefix.preferredWidth + 4f;
                    float amountWidth = Mathf.Clamp(Label.preferredWidth + 4f, 18f, Bounds.width - prefixWidth - gapTotal - 12f);
                    float left = (Bounds.width - prefixWidth - gapTotal - amountWidth) / 2f;
                    SetRect(Prefix.gameObject, new Rect(left, 0, prefixWidth, Bounds.height));
                    SetRect(Label.gameObject, new Rect(left + prefixWidth + gapTotal, 0, amountWidth, Bounds.height));
                    return;
                }
                if (Layout != CoinAmountLayout.Total && Layout != CoinAmountLayout.Wallet)
                {
                    return;
                }

                const float iconSize = 28f, gap = 8f;
                float textWidth = Mathf.Min(Label.preferredWidth + 4f, Bounds.width - iconSize - gap - 8f);
                Label.resizeTextMinSize = 8;
                Label.horizontalOverflow = HorizontalWrapMode.Wrap;
                float xSingle = (Bounds.width - iconSize - gap - textWidth) / 2f;
                if (Icon != null)
                {
                    SetRect(Icon.gameObject, new Rect(xSingle, (Bounds.height - iconSize) / 2f, iconSize, iconSize));
                }

                SetRect(Label.gameObject, new Rect(xSingle + iconSize + gap, 0, textWidth, Bounds.height));
            }
        }

        private static NativeCoinAmount AddCoins(Transform parent, Rect rect, long amount, CoinAmountLayout layout)
        {
            Transform group = AddContainer(parent, rect, false).transform;
            bool price = layout == CoinAmountLayout.Price;
            bool total = layout == CoinAmountLayout.Total;
            if (!price)
            {

                AddFill(group, new Rect(0, 0, rect.width, rect.height), NativeRowColor);
            }

            float size = price ? 14f : 20f;
            float iconX = price ? rect.width - 18f : 8f;
            float textX = price ? 4f : 34f;
            float textWidth = price ? rect.width - 26f : rect.width - textX - 6f;
            Image icon = total ? null : AddIcon(group, new Rect(iconX, (rect.height - size) / 2f, size, size), Prefabs.Coins);
            Text prefix = total ? AddText(group, new Rect(8, 0, 50, rect.height), "Total:", 18, false, Color.white, TextAnchor.MiddleCenter) : null;
            Text label = AddText(group, new Rect(textX, 0, textWidth, rect.height), amount.ToString("N0"),
                total ? 18 : 16, false, Color.white, price ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter);
            if (price)
            {
                label.font = GUIManager.Instance.AveriaSerifBold;
            }

            var badge = new NativeCoinAmount { Icon = icon, Label = label, Prefix = prefix, Bounds = rect, Layout = layout };
            badge.Set(amount);
            return badge;
        }
    }
}
