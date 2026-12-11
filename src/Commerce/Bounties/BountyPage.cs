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
        private bool ValidateSettlementPrompt()
        {
            // Reject outdated confirmations so they cannot settle a different offer.
            if ((!BountyOffer.SameContract(CurrentContract(), _confirmedContract) ||
                !BountyValidation.HasExactPayment(CurrentAssignment(), _confirmedContract, _confirmedAmounts)))
            {
                _navigation.Set(MenuDialog.Settlement, false);
                _confirmedContract = null;
                _confirmedAmounts = null;
                _staleOfferRefundFailed = false;
                _navigation.Set(MenuDialog.StaleOffer, true);
                _menuUpdatePending = true;
                return false;
            }
            return true;
        }

        private bool _staleOfferRefundFailed;
        private Text _staleOfferText;

        private Text _nativeCommissionTimer;
        private Text _bountyTitle, _bountyPending, _bountyEmpty, _bountyRewardsHeading;
        private GameObject _bountyAvailable;
        private ScrollView _bountyRequirements, _bountyRewards;
        private Button _bountyAdjust, _bountyAdjustPrimary, _bountySettle;
        private ProgressBar _bountyProgress;
        private readonly Dictionary<string, ItemRow> _bountyRequirementRows = new Dictionary<string, ItemRow>(StringComparer.Ordinal);
        private readonly Dictionary<string, ItemRow> _bountyRewardRows = new Dictionary<string, ItemRow>(StringComparer.Ordinal);
        private void ClearBountyControls()
        {
            _nativeCommissionTimer = null;
            _bountyTitle = _bountyPending = _bountyEmpty = _bountyRewardsHeading = null;
            _bountyAvailable = null;
            _bountyRequirements = _bountyRewards = null;
            _bountyAdjust = _bountyAdjustPrimary = _bountySettle = null;
            _bountyProgress = null;
            _bountyRequirementRows.Clear();
            _bountyRewardRows.Clear();
        }

        // Keep the same tier definition for the whole trading session.
        private BountySpec _contract;
        private BountySpec _confirmedContract;
        private int[] _confirmedAmounts;

        private void RefreshBountyTimer()
        {
            if (_nativeCommissionTimer != null && State != null && Player.m_localPlayer != null)
            {
                string caption = FormatCooldown(State.CooldownRemainingTicks(
                    _merchant, Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks,
                    ContractCooldownMinutes.Value));
                if (_nativeCommissionTimer.text != caption) _nativeCommissionTimer.text = caption;
            }
        }

        private void BuildBountyPanel(Transform left)
        {
            _bountyTitle = NativeUI.CreateText(left, "Bounties", new Rect(13, 5, 308, 34), 26,
                NativeUI.NativeHeadingFont(), NativeHeadingColor);
            _bountyPending = NativeUI.CreateText(left, "Next bounty pending", new Rect(18, 112, 308, 42), 21, NativeUI.NativeHeadingFont());
            _nativeCommissionTimer = NativeUI.CreateText(left, "", new Rect(18, 165, 308, 35), 24, NativeUI.NativeHeadingFont());
            _bountyEmpty = NativeUI.CreateText(left, "No bounty available.", new Rect(18, 102, 308, 55), 19);
            _bountyAvailable = NativeUI.CreatePanel(left, new Rect(0, 0, 344, 549), false);
            Transform content = _bountyAvailable.transform;
            _bountyRequirements = CreateScrollView(content, new Rect(11, 63, 318, 76), 76, false, positions: _nativeScrollPositions, id: "commission_" + _merchant);
            _bountyRewardsHeading = NativeUI.CreateText(content, "Rewards", new Rect(15, 190, 308, 30), 24, NativeUI.NativeHeadingFont(), NativeHeadingColor);
            _bountyRewards = CreateScrollView(content, new Rect(11, 220, 318, 76), 76, false, positions: _nativeScrollPositions, id: "rewards_" + _merchant);
            Rect action = new Rect(15, 150, 314, NativeActionHeight);
            _bountyAdjust = NativeUI.CreateButton(content, OpenCommissionContributionPicker, "Adjust Contributions", action, false);
            _bountyAdjustPrimary = CreatePrimaryButton(content, OpenCommissionContributionPicker, "Adjust Contributions", action, false);
            Rect footer = new Rect(15, 498, 314, NativeActionHeight);
            _bountySettle = CreatePrimaryButton(content, OpenTradeConfirmation, "Settle Bounty", footer, false, pulseCaption: !_navigation.Has(MenuDialog.Settlement) && !TradeSubmitted);
            _bountyProgress = CreateProgressBar(content, 0f, footer, "0% Complete");
            RefreshBountyPanel();
        }

        private void RefreshBountyPanel()
        {
            long player = Player.m_localPlayer.GetPlayerID();
            long cooldown = State.CooldownRemainingTicks(_merchant, player, DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value);
            if (!_navigation.Has(MenuDialog.Settlement)) _contract = CurrentContract();
            BountySpec contract = _contract;
            bool pending = cooldown > 0 && !RestrictionsRemoved;
            bool available = !pending && contract?.Items != null;
            string title = available ? (contract.Grand ? "Grand Bounty" : "Bounty") : "Bounties";
            if (_bountyTitle.text != title) _bountyTitle.text = title;
            _bountyPending.gameObject.SetActive(pending);
            _nativeCommissionTimer.gameObject.SetActive(pending);
            _bountyEmpty.gameObject.SetActive(!pending && !available);
            _bountyAvailable.SetActive(available);
            if (pending) _nativeCommissionTimer.text = FormatCooldown(cooldown);
            if (!available) return;
            MarkDisplayedBountyViewed(contract, player, true);
            UpdateAvailableBounty(contract);
        }

        private void MarkDisplayedBountyViewed(BountySpec contract, long player, bool offerAvailable)
        {
            if (offerAvailable && !RestrictionsRemoved)
            {
                var assignment = CurrentAssignment();
                if (assignment != null && !assignment.MarketViewed && assignment.ContractId == contract.Id)
                {
                    if (RemoteClient)
                    {
                        SendMerchantRequest(Request.ViewBounty, _merchant, contract.Id, 0, null);
                    }
                    else if (State.MarkMarketViewed(_merchant, player, contract.Id, DateTime.UtcNow.Ticks))
                    {
                        Save();
                    }
                }
            }
        }

        private void UpdateAvailableBounty(BountySpec contract)
        {
            int count = contract.Items.Length;
            RewardItemSpec[] rewards = contract.RewardItems == null
                ? Array.Empty<RewardItemSpec>() : contract.RewardItems.Where(x => x != null && x.Amount > 0).ToArray();
            const float needsY = 63f, rewardHeaderHeight = 30f, gap = 8f, actionHeight = NativeActionHeight;
            const float listBudget = 488f - needsY - rewardHeaderHeight - actionHeight - 2f * gap;
            float rewardContent = (rewards.Length + 1) * NativeRowPitch + NativeRowGap;
            float needsContent = count * NativeRowPitch + NativeRowGap;
            float needsHeight = Mathf.Min(needsContent, listBudget - Mathf.Min(rewardContent, 76f));
            float rewardViewport = Mathf.Min(rewardContent, listBudget - needsHeight);
            float contributeY = needsY + needsHeight + gap, rewardsY = contributeY + actionHeight + gap;
            ResizeScroll(_bountyRequirements, new Rect(11, needsY, 318, needsHeight), needsContent);
            ResizeScroll(_bountyRewards, new Rect(11, rewardsY + rewardHeaderHeight, 318, rewardViewport), rewardContent);
            NativeUI.SetRect(_bountyRewardsHeading.gameObject, new Rect(15, rewardsY, 308, rewardHeaderHeight));
            var action = new Rect(15, contributeY, 314, actionHeight);
            NativeUI.SetRect(_bountyAdjust.gameObject, action);
            NativeUI.SetRect(_bountyAdjustPrimary.gameObject, action);
            AssignedContract assignment = CurrentAssignment();
            float fraction = 0f;
            bool complete = contract.Items.All(item => item != null);
            var needs = Enumerable.Range(0, count).Where(i => contract.Items[i] != null).ToArray();
            Rect Bounds(int index) => new Rect(4, 2 + index * NativeRowPitch, 301, NativeRowHeight);
            ReconcileRows(_bountyRequirementRows, needs, i => contract.Items[i].Prefab + ":" + i,
                (i, index) => CreateItemRowHandle(_bountyRequirements.content, contract.Items[i].Prefab,
                    ItemLabel(contract.Items[i].Prefab), "0", Bounds(i)), (row, i, index) =>
                {
                    BountyItem item = contract.Items[i];
                    int have = assignment?.Deposited(item.Prefab) ?? 0;
                    bool fulfilled = have >= item.Amount;
                    complete &= fulfilled;
                    fraction += item.Amount <= 0 ? 1f : Mathf.Clamp01((float)have / item.Amount);
                    bool preferred = contract.Grand && item.Prefab == contract.PreferredPrefab;
                    NativeUI.SetRect(row.Root, Bounds(i));
                    row.Set(preferred ? have.ToString("N0") + " / " + item.Amount.ToString("N0") : NativeRequirementQuantity(have, item.Amount),
                        fulfilled, preferred ? NativeProgressColor : fulfilled ? NativeDisabledText : Color.white);
                }, row => row.Root);
            var payout = new[] { new RewardItemSpec { Prefab = Prefabs.Coins, Amount = contract.RewardCoins } }.Concat(rewards).ToArray();
            var rewardRows = Enumerable.Range(0, payout.Length).ToArray();
            ReconcileRows(_bountyRewardRows, rewardRows, i => i == 0 ? "coins" : payout[i].Prefab + ":" + (i - 1),
                (i, index) => CreateItemRowHandle(_bountyRewards.content, payout[i].Prefab,
                    i == 0 ? "Coins" : ItemLabel(payout[i].Prefab), "0", Bounds(i)), (row, i, index) =>
                {
                    NativeUI.SetRect(row.Root, Bounds(i));
                    row.SetQuantity(payout[i].Amount.ToString("N0"));
                }, row => row.Root);
            _bountyAdjust.gameObject.SetActive(complete);
            _bountyAdjustPrimary.gameObject.SetActive(!complete);
            bool canAdjust = _commissionDepositToken == 0 && !SettlementBusy;
            SetButtonEnabled(_bountyAdjust, canAdjust);
            SetButtonEnabled(_bountyAdjustPrimary, canAdjust);
            _bountyProgress.SetCompletion(count == 0 ? 0f : fraction / count, complete, _bountySettle,
                complete && _commissionDepositToken == 0 && CheckTrade().Ready);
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

        private void BuildNativeStaleOffer(Transform root)
        {
            string message = _staleOfferRefundFailed
                ? "Your trade has been cancelled. Some materials could not be returned. Contact the server admin."
                : "Your trade has been cancelled and inventory contents returned";
            if (_staleOfferText != null)
            {
                _staleOfferText.text = message;
                return;
            }
            Transform modal = CreateWindowDialog(root, "Bounty Updated", new Rect(205, 0, 450, 142 + NativeDialogButtonHeight + NativeDialogBottomPadding), !IsMailbox);
            _staleOfferText = NativeUI.CreateText(modal, message, new Rect(26, 57, 398, 78),
                17, null, Color.white, TextAnchor.MiddleCenter);
            Button view = CreateDialogAction(modal, () =>
            {
                _navigation.Set(MenuDialog.StaleOffer, false);
                _contract = CurrentContract();
                _tradeMessage = null;
            }, "Confirm", 450, 142 + NativeDialogButtonHeight + NativeDialogBottomPadding);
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

        private BountySpec _commissionDepositContract;
        private int[] _commissionDepositAmounts = System.Array.Empty<int>();
        private long _commissionDepositToken;

        private int CommissionDepositLimit(BountyItem item, AssignedContract assignment)
        {
            int remaining = BountyValidation.Outstanding(item, assignment);
            return RestrictionsRemoved ? remaining : Math.Min(remaining, InventoryAmount(item.Prefab));
        }

        private void OpenCommissionContributionPicker()
        {
            if (_commissionDepositToken != 0 || SettlementBusy || CurrentAssignment() == null)
            {
                return;
            }

            _commissionDepositContract = BountyOffer.Copy(CurrentContract());
            if (_commissionDepositContract == null)
            {
                return;
            }

            _commissionDepositAmounts = new int[_commissionDepositContract.Items.Length];
            _navigation.Set(MenuDialog.DepositReview, false);
            _tradeMessage = _buyFeedback = null;
            _navigation.Set(MenuDialog.Contributions, true);
        }

        private void BuildBountyContributionPicker(Transform root)
        {
            BountySpec contract = null;
            AssignedContract assignment = null;
            bool Prepare()
            {
                if (State == null || Player.m_localPlayer == null)
                {
                    _navigation.Set(MenuDialog.Contributions, false);
                    return false;
                }
                contract = CurrentContract();
                if (!BountyOffer.SameContract(contract, _commissionDepositContract))
                {
                    _navigation.Set(MenuDialog.Contributions, false);
                    _staleOfferRefundFailed = false;
                    _navigation.Set(MenuDialog.StaleOffer, true);
                    _menuUpdatePending = true;
                    return false;
                }
                assignment = CurrentAssignment();
                return true;
            }
            if (!Prepare()) return;
            if (_navigation.Has(MenuDialog.DepositReview) && MailMode)
            {
                BuildNativeCommissionDepositConfirmation(root, contract);
                return;
            }
            BuildContributionPicker(root, _commissionDepositAmounts,
                contract.Items.Select(item => (item.Prefab, ItemLabel(item.Prefab), contract.Grand && item.Prefab == contract.PreferredPrefab)).ToArray(),
                Enumerable.Range(0, _commissionDepositAmounts.Length).ToArray(), "commission_contributions", Prepare, i =>
                {
                    var item = contract.Items[i];
                    return (-(assignment?.WithdrawableDeposit(item.Prefab, RestrictionsRemoved) ?? 0),
                        CommissionDepositLimit(item, assignment), assignment?.Deposited(item.Prefab) ?? 0, item.Amount);
                }, () =>
                {
                    if (MailMode) _navigation.Set(MenuDialog.DepositReview, true);
                    else SubmitCommissionDeposit();
                });
        }

        private void BuildNativeCommissionDepositConfirmation(Transform root, BountySpec contract)
        {
            var changes = contract.Items.Select((item, i) =>
                new KeyValuePair<string, long>(item.Prefab, -((long)_commissionDepositAmounts[i])));
            NativeAccountingConfirmation(root, "Confirm Contributions", changes,
                () => _navigation.Set(MenuDialog.DepositReview, false), SubmitCommissionDeposit,
                _commissionDepositAmounts.Any(n => n != 0) && _commissionDepositToken == 0,
                includePostage: false);
        }
    }


}