using System;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::Jotunn.Managers;
    using global::UnityEngine.UI;

    public partial class Plugin
    {
        private static string NativeRequirementQuantity(int contributed, int required)
        {
            return contributed >= required ? required.ToString("N0") : contributed.ToString("N0") + " / " + required.ToString("N0");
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
