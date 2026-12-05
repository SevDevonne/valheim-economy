using System;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::Jotunn.Managers;
    using global::UnityEngine.UI;

    public partial class Plugin
    {
        private static Color NativeHeadingColor => GUIManager.Instance.ValheimOrange;
        private static readonly Color NativeRowColor = new Color(0.10f, 0.08f, 0.055f, 0.44f);
        private static readonly Color NativePanelColor = NativeWithAlpha(NativeRowColor, .56f);
        private static readonly Color NativeDimRowColor = NativeWithAlpha(NativeRowColor, .20f);
        private static readonly Color NativeGoldBorder = new Color(.94f, .72f, .32f, 1f);
        private static readonly Color NativeNegativeColor = new Color(1f, .50f, .42f);
        private static readonly Color NativePositiveColor = new Color(.74f, .88f, .64f);
        private static readonly Color NativeProgressColor = new Color(.90f, .64f, .23f, 1f);
        private static readonly Color NativeProgressTrack = new Color(.16f, .14f, .12f, 1f);
        private static readonly Color NativeDisabledText = new Color(.53f, .51f, .48f);
        private static readonly Color NativeButtonText = new Color(.88f, .85f, .78f);
        private static readonly Color NativeResetTint = new Color(.88f, .82f, .72f, .82f);
        private static readonly Color NativeTooltipColor = new Color(.12f, .09f, .06f, .97f);
        private static readonly Color NativeSecondaryText = new Color(.80f, .76f, .70f);
        private static readonly Color NativeOldValueColor = new Color(.72f, .69f, .63f);
        private static readonly Color NativeDimIcon = new Color(.57f, .57f, .57f, .8f);
        private static readonly Color NativeScrollBackground = new Color(0.07f, 0.055f, 0.045f, 0.30f);
        private static readonly Color NativeGridLine = new Color(.57f, .47f, .37f, .18f);
        private static readonly Color NativeRavenTint = new Color(.34f, .36f, .39f, 1f);
        private static readonly Color NativeModalShade = new Color(0, 0, 0, .90f);
        private static readonly Color NativeHitArea = new Color(0f, 0f, 0f, .01f);

        private static readonly Color NativeSliderWithdrawal = new Color(.68f, .36f, .24f, 1f);
        private static readonly Color NativeSliderAddition = new Color(.47f, .52f, .34f, 1f);
        private static readonly Color NativeSliderAvailable = new Color(.36f, .23f, .085f, 1f);
        private static readonly Color NativeSliderUnavailable = new Color(.12f, .105f, .09f, 1f);
        private static readonly Color NativeScrollbarTrack = new Color(.12f, .08f, .045f, .72f);
        private const float NativeIndicatorSize = 24f;
        private const float NativeTierIndicatorSize = 21f;
        private const float NativeBorderWidth = 1.5f;
        private const float NativeProgressOpacity = .40f;
        private const float NativeMutedTierBlend = .22f;

        private static Color NativeWithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static void AddDivider(Transform parent, float x, float y, float width)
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

        private static string NativeRequirementQuantity(int contributed, int required)
        {
            return contributed >= required ? required.ToString("N0") : contributed.ToString("N0") + " / " + required.ToString("N0");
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

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private static string TradeMessage(TradeCheck check)
        {
            switch (check.Status)
            {
                case TradeStatus.Settling:
                    return "Waiting for bounty settlement";
                case TradeStatus.Waiting:
                    return "Waiting for the server";
                case TradeStatus.Cooldown:
                    return "Next trade in " + FormatCooldown(check.RemainingCooldownTicks);
                case TradeStatus.MissingItem:
                    return "Missing item prefab: " + check.Prefab;
                case TradeStatus.MissingReward:
                    return "Missing reward prefab: " + check.Prefab;
                case TradeStatus.Postage:
                    return "Not enough coins for postage.";
                case TradeStatus.Ready:
                    return "Ready to submit";
                default:
                    return "Bounty requirements not met";
            }
        }

        private static string PurchaseMessage(PurchaseStatus status)
        {
            switch (status)
            {
                case PurchaseStatus.Waiting:
                    return "Waiting for server economy state.";
                case PurchaseStatus.InvalidListing:
                    return "Invalid or unavailable listing.";
                case PurchaseStatus.NotOffered:
                    return "Item not offered this refresh.";
                case PurchaseStatus.BountyReserved:
                    return "Requested by your current bounty. Temporarily unavailable.";
                case PurchaseStatus.OutOfStock:
                    return "OUT OF STOCK: Restocks hourly.";
                case PurchaseStatus.QuantityTooLarge:
                    return "Quantity too large.";
                case PurchaseStatus.MissingCoins:
                    return "Coins item unavailable.";
                case PurchaseStatus.InsufficientCoins:
                    return "Not enough Coins.";
                case PurchaseStatus.Ready:
                    return "Ready to purchase.";
                default:
                    throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        private static string ItemLabel(string prefab)
        {
            if (string.IsNullOrEmpty(prefab))
            {

                return "";
            }

            if (prefab == "TrophyForestTroll" || prefab == "TrophyTroll")
            {

                return "Troll Trophy";
            }

            GameObject item = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(prefab);
            ItemDrop drop = item == null ? null : item.GetComponent<ItemDrop>();
            string token = drop == null || drop.m_itemData == null ? null : drop.m_itemData.m_shared.m_name;
            if (string.IsNullOrEmpty(token) || Localization.instance == null)
            {

                return prefab;
            }

            string label = Localization.instance.Localize(token);
            return string.IsNullOrEmpty(label) || label.StartsWith("$", StringComparison.Ordinal)
                ? prefab : label;
        }

        private static string ToRoman(int n)
        {
            switch (n)
            {
                case 1:
                    return "I";
                case 2:
                    return "II";
                case 3:
                    return "III";
                case 4:
                    return "IV";
                case 5:
                    return "V";
                case 6:
                    return "VI";
                case 7:
                    return "VII";
                default:
                    return "?";
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Linq;

    internal enum Notice
    {
        OrdersRefreshed, BountyReady, MerchantUpgraded
    }

    public partial class Plugin
    {
        private const string CoinSound = "sfx_coins_placed";
        private const string UpgradeSound = "sfx_build_hammer_wood";
        private const string FallbackSound = "sfx_gui_craftitem_end";

        private string _eventTitle;
        private string _eventDetail;
        private float _eventUntil;

        private void PushNotice(Notice notice, string detail, float seconds)
        {
            string sound;
            switch (notice)
            {
                case Notice.OrdersRefreshed:
                    _eventTitle = "ORDERS REFRESHED";
                    sound = CoinSound;
                    break;
                case Notice.BountyReady:
                    _eventTitle = "BOUNTY READY";
                    sound = CoinSound;
                    break;
                case Notice.MerchantUpgraded:
                    _eventTitle = "MERCHANT UPGRADED";
                    sound = UpgradeSound;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(notice));
            }
            _eventDetail = detail;
            _eventUntil = Time.unscaledTime + seconds;
            PlayMerchantSound(sound);
        }

        // Use ZSFX without requiring UnityEngine.AudioModule.
        private static void PlayMerchantSound(string prefabName)
        {
            try
            {
                if (ZNetScene.instance == null || Player.m_localPlayer == null)
                {
                    return;
                }

                string[] candidates = { prefabName, CoinSound, FallbackSound };
                foreach (string candidate in candidates)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(candidate);
                    if (prefab == null)
                    {
                        continue;
                    }

                    Component sfx = prefab.GetComponentInChildren<ZSFX>(true);
                    if (sfx == null)
                    {
                        continue;
                    }

                    var field = sfx.GetType().GetField("m_audioClips", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    Array clips = field == null ? null : field.GetValue(sfx) as Array;
                    if (clips == null || clips.Length == 0)
                    {
                        continue;
                    }

                    Type audio = Type.GetType("UnityEngine.AudioSource, UnityEngine.AudioModule");
                    if (audio == null)
                    {
                        Log.LogWarning("UnityEngine.AudioModule not available for merchant sounds");
                        return;
                    }
                    var play = audio.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                        .FirstOrDefault(m => m.Name == "PlayClipAtPoint" && m.GetParameters().Length == 3);
                    if (play == null)
                    {
                        Log.LogWarning("AudioSource.PlayClipAtPoint overload unavailable");
                        return;
                    }
                    play.Invoke(null, new object[] { clips.GetValue(0), Player.m_localPlayer.transform.position, 0.35f });
                    return;
                }
                Log.LogWarning(string.Format("No usable merchant notification SFX: {0}", prefabName));
            }
            catch (Exception e) { Log.LogWarning(string.Format("Merchant notification sound unavailable: {0}", e)); }
        }
    }
}
