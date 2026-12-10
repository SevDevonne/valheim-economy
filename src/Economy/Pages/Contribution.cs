using ValeriusUI;
using static ValeriusUI.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ValeriusYAMM
{
    public partial class Plugin
    {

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