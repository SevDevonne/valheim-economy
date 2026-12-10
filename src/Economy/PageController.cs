using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ValeriusUI;
using static ValeriusUI.UI;

namespace ValeriusYAMM
{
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

        private static string NativeRequirementQuantity(int contributed, int required)
        {
            return contributed >= required ? required.ToString("N0") : contributed.ToString("N0") + " / " + required.ToString("N0");
        }

        private const float ConfirmationWidth = 390f;
        private const float ConfirmationContentWidth = ConfirmationWidth - 40f;
        private const float ConfirmationRowWidth = ConfirmationContentWidth - 18f;
        private Button NativeAccountingConfirmation(Transform root, string title,
            IEnumerable<KeyValuePair<string, long>> changes, Action cancel, Action execute,
            bool enabled, bool includePostage = false, bool receivedOnly = false)
        {
            var grouped = changes.Where(x => receivedOnly ? x.Value > 0 : x.Value != 0).GroupBy(x => new { x.Key, Positive = x.Value > 0 })
                .Select(g => new KeyValuePair<string, long>(g.Key.Key, g.Sum(x => x.Value)))
                .Where(x => x.Value != 0);
            var entries = grouped
                .OrderBy(x => x.Key == Prefabs.Coins ? 0 : 1)
                .ThenBy(x => x.Value > 0 ? 0 : 1)
                .ThenByDescending(x => Math.Abs(x.Value))
                .ThenBy(x => ItemLabel(x.Key), StringComparer.OrdinalIgnoreCase).ToArray();
            bool showPostage = includePostage && MenuMailMode;
            if (showPostage && !entries.Any(x => x.Key == Prefabs.Coins))
            {

                entries = new[] { new KeyValuePair<string, long>(Prefabs.Coins, 0L) }.Concat(entries).ToArray();
            }

            int postageIndex = entries.Count(x => x.Key == Prefabs.Coins);
            int rowCount = entries.Length + (showPostage ? 1 : 0);
            float listHeight = Mathf.Clamp(rowCount * 36f + 4f, 68f, 450f);
            float listY = 53f + NativeBorderWidth + NativeDialogContentGap;
            float height = listY + listHeight + NativeDialogFooterHeight;
            Transform modal = AddModal(root, title, new Rect((860f - ConfirmationWidth) / 2f, 0, ConfirmationWidth, height));
            Transform rows = AddScroll(modal, new Rect(20, listY, ConfirmationContentWidth, listHeight), rowCount * 36 + 4, "accounting_" + title, false);
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                string valueText = NativeSignedQuantity(entry.Value);
                int rowIndex = showPostage && i >= postageIndex ? i + 1 : i;
                NativeConfirmationItem(rows, rowIndex, entry.Key, valueText);
            }
            if (showPostage)
            {
                Sprite mail = GUIManager.Instance.GetSprite("mail");
                if (mail == null)
                {
                    mail = NativeSprite("mail", ref _mailSprite);
                }

                NativeConfirmationItem(rows, postageIndex, null, NativeSignedQuantity(MenuRestrictionsRemoved ? 0 : -Postage) + " coins", label: PostageLabel, icon: mail);
            }
            return receivedOnly ? NativeDialogSingleAction(modal, ConfirmationWidth, height, execute, "Okay")
                : NativeDialogActions(modal, ConfirmationWidth, height, cancel, execute, enabled && (!showPostage || CanPayPostage), "Confirm");
        }

        private static void NativeConfirmationItem(Transform rows, int index, string prefab, string valueText, bool upgrade = false, string label = null, Sprite icon = null)
        {
            float left = upgrade ? NativeUpgradeLeftPadding : 7f;
            float right = upgrade ? NativeUpgradeRightPadding : 9f;
            Transform row = AddItemRow(rows, new Rect(4, 2 + index * 36, ConfirmationRowWidth, 32), prefab, label ?? ItemLabel(prefab), "", leftPadding: left, rightPadding: right);
            if (icon != null)
            {
                AddSprite(row, new Rect(left, 2f, 28f, 28f), icon);
            }

            Text amount = AddText(row, new Rect(ConfirmationRowWidth - 136f - right, 0, 136, 32), valueText,
                17, false, Color.white, TextAnchor.MiddleRight);
            amount.supportRichText = true;
            amount.resizeTextForBestFit = false;
            amount.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private static Sprite _mailSprite;
        private void BuildPrompt(Transform root)
        {
            if (!IsMenuOpen || MenuState == null || IsLeaderboard)
            {
                return;
            }

            switch (_navigation.ActiveDialog)
            {
                case MenuDialog.StaleOffer:
                    BuildNativeStaleOffer(root);
                    break;
                case MenuDialog.Cart:
                    BuildNativeCartConfirmation(root);
                    break;
                case MenuDialog.Contributions:
                    BuildContributionPicker(root);
                    break;
                case MenuDialog.Upgrade:
                    if (!UpgradeConfirmationCurrent(MenuState.FindMerchant(_merchant)))
                    {
                        _navigation.Set(MenuDialog.Upgrade, false);
                        _tradeMessage = "Merchant development changed. Review the current upgrade.";
                        _nativeDirty = true;
                        return;
                    }
                    BuildNativeUpgradeConfirmation(root);
                    break;
                case MenuDialog.Settlement:
                    // Reject outdated confirmations so they cannot settle a different offer.
                    if (!GalleryActive && (!BountyOffer.SameContract(MenuContract(), _confirmedContract) ||
                        !BountyValidation.HasExactPayment(MenuAssignment(), _confirmedContract, _confirmedAmounts)))
                    {
                        _navigation.Set(MenuDialog.Settlement, false);
                        _confirmedContract = null;
                        _confirmedAmounts = null;
                        _staleOfferRefundFailed = false;
                        _navigation.Set(MenuDialog.StaleOffer, true);
                        BuildNativeStaleOffer(root);
                        return;
                    }
                    BuildNativeTradeConfirmation(root);
                    break;
            }
        }
    }

    internal enum Notice
    {
        OrdersRefreshed, BountyReady, MerchantUpgraded
    }


}