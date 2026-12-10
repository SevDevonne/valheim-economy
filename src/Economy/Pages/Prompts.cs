using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Linq;
using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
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

        private void BuildNativeStaleOffer(Transform root)
        {
            Transform modal = AddModal(root, "Bounty Updated", new Rect(205, 0, 450, 142 + NativeDialogButtonHeight + NativeDialogBottomPadding));
            AddText(modal, new Rect(26, 57, 398, 78),
                _staleOfferRefundFailed
                    ? "Your trade has been cancelled. Some materials could not be returned. Contact the server admin."
                    : "Your trade has been cancelled and inventory contents returned",
                17, false, Color.white, TextAnchor.MiddleCenter);
            Button view = NativeDialogSingleAction(modal, 450, 142 + NativeDialogButtonHeight + NativeDialogBottomPadding, () =>
            {
                _navigation.Set(MenuDialog.StaleOffer, false);
                _contract = MenuContract();
                _tradeMessage = null;
            });
            if (view != null)
            {
                foreach (Text label in view.GetComponentsInChildren<Text>(true))
                {
                    label.text = "Okay";
                }

                foreach (TMPro.TMP_Text label in view.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    label.fontStyle &= ~(TMPro.FontStyles.UpperCase | TMPro.FontStyles.SmallCaps);
                    label.text = "Okay";
                }
            }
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

        private void BuildNativeTradeConfirmation(Transform root)
        {
            BountySpec contract = _confirmedContract;
            var changes = new List<KeyValuePair<string, long>>();
            if (contract?.Items != null)
            {

                for (int i = 0; i < contract.Items.Length; i++)
                {
                    BountyItem item = contract.Items[i];
                    if (item == null)
                    {
                        continue;
                    }
                    // Use existing deposits first; confirmed amounts cover unpaid items only.
                    changes.Add(new KeyValuePair<string, long>(item.Prefab, -((long)item.Amount)));
                }
            }

            foreach (RewardItemSpec reward in BountyOffer.AllRewards(contract))
            {

                if (reward != null)
                {
                    changes.Add(new KeyValuePair<string, long>(reward.Prefab, reward.Amount));
                }
            }

            NativeAccountingConfirmation(root, contract != null && contract.Grand ? "Grand Bounty" : "Bounty", changes,
                CancelTradeConfirmation, ExecuteTrade, contract != null && CheckTrade().Ready, includePostage: true);
        }

        private void BuildNativeUpgradeConfirmation(Transform root)
        {
            MerchantState merchant = MenuState.FindMerchant(_merchant);
            int tier = merchant.Level;
            int target = _confirmedUpgradeTarget;
            bool ready = merchant.Level < Progression.MaximumTier && merchant.ConstructionEndsUtcTicks == 0L && merchant.Level + 1 <= MenuHighestUnlockedTier() &&
                MerchantUpgradeCatalog.HasRequiredMaterials(MenuState, merchant);

            var materialEntries = merchant.Contributions.Where(x => x != null && x.Amount > 0)
                .OrderBy(x => x.Prefab == Prefabs.Coins ? 0 : 1).ThenByDescending(x => x.Amount).ThenBy(x => ItemLabel(x.Prefab), StringComparer.OrdinalIgnoreCase).ToArray();
            int discountCurrent = Tuning.Progression.PurchaseDiscount(tier);
            int discountTarget = Tuning.Progression.PurchaseDiscount(target);
            int currentCount = BountyCatalog.CommodityCount(_merchant, tier);
            int targetCount = BountyCatalog.CommodityCount(_merchant, target);
            int metaRows = 3 + (Tuning.Progression.HasGrandBounties(target) ? 1 : 0) + (discountTarget > 0 ? 1 : 0) +
                (Tuning.Progression.HasThrivingEconomy(target) ? 1 : 0) + (Tuning.Progression.HasRemoteTrading(target) ? 1 : 0);
            const float rowPitch = 36f;
            int totalRows = metaRows + materialEntries.Length;
            float listHeight = Mathf.Clamp(totalRows * rowPitch + 4f, 72f, 450f);
            float y = 53f + NativeBorderWidth + NativeDialogContentGap;
            float height = y + listHeight + NativeDialogFooterHeight;
            Transform modal = AddModal(root, "Upgrade", new Rect((860f - ConfirmationWidth) / 2f, 0, ConfirmationWidth, height));
            Transform rows = AddScroll(modal, new Rect(20, y, ConfirmationContentWidth, listHeight), totalRows * rowPitch + 4f, "accounting_upgrade", false);
            int rowIndex = 0;
            Action<string, string, string, string> addMeta = (label, left, right, tooltip) =>
            {
                AddBenefitRow(rows, 4, 2 + rowIndex * rowPitch, ConfirmationRowWidth, label,
                    string.IsNullOrEmpty(right) ? left : left + "  →  " + right, tooltip);
                rowIndex++;
            };
            addMeta("Bounty Tier", ToRoman(tier), ToRoman(target), null);
            addMeta("Unique Commodities", currentCount.ToString("N0"), targetCount.ToString("N0"), null);
            if (discountTarget > 0)
            {
                addMeta("Purchase Discount", discountCurrent + "%", discountTarget + "%", null);
            }

            if (Tuning.Progression.HasGrandBounties(target))
            {
                addMeta("Grand Bounties", UnlocksGrandBounties(tier, target) ? "Unlocked" : "", null, GrandBountiesDescription);
            }

            if (Tuning.Progression.HasThrivingEconomy(target))
            {
                addMeta("Thriving Economy", UnlocksThrivingEconomy(tier, target) ? "Unlocked" : "", null, ThrivingEconomyDescription);
            }

            if (Tuning.Progression.HasRemoteTrading(target))
            {
                addMeta(MailOrderLabel, UnlocksMailOrders(tier, target) ? "Unlocked" : "", null, MailOrdersDescription);
            }

            addMeta("Construction Time", ConstructionDurationLabel(), null, null);
            foreach (var entry in materialEntries)
            {
                NativeConfirmationItem(rows, rowIndex++, entry.Prefab, NativeSignedQuantity(-((long)entry.Amount)), upgrade: true);
            }

            NativeDialogActions(modal, ConfirmationWidth, height, () => _navigation.Set(MenuDialog.Upgrade, false), BeginUpgrade, ready);
        }

        private int ContributionInventory()
        {
            unchecked
            {
                int hash = 17;
                if (IsDevelopment)
                {

                    foreach (var item in _pickerItems)
                    {
                        hash = hash * 31 + MenuInventoryAmount(item.Prefab);
                    }
                }
                else if (_commissionDepositContract?.Items != null)
                {
                    foreach (var item in _commissionDepositContract.Items)
                    {
                        if (item != null)
                        {
                            hash = hash * 31 + MenuInventoryAmount(item.Prefab);
                        }
                    }
                }

                return hash;
            }
        }

        private void BuildContributionPicker(Transform root)
        {
            bool development = IsDevelopment;
            MerchantState merchant = null;
            BountySpec contract = null;
            AssignedContract assignment = null;
            if (development)
            {
                merchant = MenuState.FindMerchant(_merchant);
                if (Player.m_localPlayer == null || merchant.Level != _pickerTier || merchant.ConstructionEndsUtcTicks > 0)
                {
                    _navigation.Set(MenuDialog.Contributions, false);
                    return;
                }
                var items = MerchantUpgradeCatalog.AdjustmentItems(MenuState, merchant,
                    Player.m_localPlayer.GetPlayerID(), merchant.Level, MenuRestrictionsRemoved);
                if (!items.Select(x => x.Prefab).SequenceEqual(_pickerItems.Select(x => x.Prefab)))
                {
                    _navigation.Set(MenuDialog.Contributions, false);
                    return;
                }
            }
            else
            {
                contract = MenuContract();
                if (!BountyOffer.SameContract(contract, _commissionDepositContract))
                {
                    _navigation.Set(MenuDialog.Contributions, false);
                    _staleOfferRefundFailed = false;
                    _navigation.Set(MenuDialog.StaleOffer, true);
                    BuildNativeStaleOffer(root);
                    return;
                }
                if (_navigation.Has(MenuDialog.DepositReview) && MenuMailMode)
                {
                    BuildNativeCommissionDepositConfirmation(root, contract);
                    return;
                }
                assignment = MenuAssignment();
            }

            _contributionInventory = ContributionInventory();
            int[] amounts = development ? _selectedUpgradeAmounts : _commissionDepositAmounts;
            var indexes = Enumerable.Range(0, amounts.Length);
            int[] order = (development ? indexes.OrderBy(i => _pickerItems[i].Prefab == Prefabs.Coins ? 0 : 1) : indexes).ToArray();
            int Limit(int index, MerchantState currentMerchant, AssignedContract currentAssignment) => development
                ? UpgradeAmountLimit(currentMerchant, index)
                : CommissionDepositLimit(contract.Items[index], currentAssignment);
            int[] caps = Enumerable.Range(0, amounts.Length).Select(i => Limit(i, merchant, assignment)).ToArray();
            float contentHeight = amounts.Length * ContributionStride + 4f;
            float listHeight = Mathf.Clamp(contentHeight, 92f, 388f);
            float height = 58f + listHeight + NativeDialogFooterHeight;
            Transform modal = AddModal(root, "Adjust Contributions", new Rect((860f - ContributionWidth) / 2f, 0, ContributionWidth, height), true);
            Button confirm = null, addAll = null;
            var steppers = new NativeQuantityStepper[amounts.Length];
            void Changed()
            {
                RefreshPrimaryConfirm(confirm, amounts.Any(value => value != 0));
                RefreshContributionAddAll(addAll, amounts, caps);
            }
            NativeResetButton(modal, new Rect(ContributionWidth - 264, 15, 43, 35), () =>
            {
                foreach (var stepper in steppers)
                {
                    stepper.Select(0, true);
                }
            }, rebuild: false);
            addAll = AddButton(modal, new Rect(ContributionWidth - 215, 15, 194, 35), "Add All", () =>
            {
                MerchantState currentMerchant = development ? MenuState?.FindMerchant(_merchant) : null;
                if (development && (!_navigation.Has(MenuDialog.Contributions) || currentMerchant == null))
                {
                    return;
                }

                AssignedContract currentAssignment = development ? null : MenuAssignment();
                for (int i = 0; i < amounts.Length; i++)
                {

                    steppers[i].Select(Limit(i, currentMerchant, currentAssignment), true);
                }
            }, rebuild: false);
            Image artwork = addAll != null ? addAll.targetGraphic as Image : null;
            Transform rows = AddScroll(modal, new Rect(20, 58, ContributionListWidth, listHeight), contentHeight,
                development ? "contributions" : "commission_contributions", false, ScrollStyle.Contributions);
            for (int rowIndex = 0; rowIndex < order.Length; rowIndex++)
            {
                int index = order[rowIndex];
                string prefab = development ? _pickerItems[index].Prefab : contract.Items[index].Prefab;
                string name = development ? _pickerItems[index].Name : ItemLabel(prefab);
                int deposited = development ? MenuState.Contributed(merchant, prefab) : assignment?.Deposited(prefab) ?? 0;
                int required = development ? MerchantUpgradeCatalog.RequiredAmount(merchant.Level, prefab) : contract.Items[index].Amount;
                int min = development ? -UpgradeWithdrawalLimit(merchant, index) : -(assignment?.WithdrawableDeposit(prefab, MenuRestrictionsRemoved) ?? 0);
                steppers[index] = NativeContributionRow(rows, rowIndex, prefab, name, deposited, required, min, caps[index], amounts, index,
                    Changed, artwork, !development && contract.Grand && prefab == contract.PreferredPrefab);
            }
            confirm = NativeDialogActions(modal, ContributionWidth, height, () => _navigation.Set(MenuDialog.Contributions, false), () =>
            {
                if (!amounts.Any(value => value != 0))
                {
                    return;
                }

                if (development)
                {
                    _navigation.Set(MenuDialog.Contributions, false);
                    SubmitMaterialAdjustments();
                }
                else if (MailMode)
                {
                    _navigation.Set(MenuDialog.DepositReview, true);
                }
                else
                {
                    SubmitCommissionDeposit();
                }
            }, amounts.Any(value => value != 0));
            Changed();
        }
    }
}
