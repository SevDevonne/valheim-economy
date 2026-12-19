using System;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private static string TradeMessage(BountyCheck check)
        {
            switch (check.Status)
            {
                case BountyStatus.Settling:
                    return "Waiting for bounty settlement";
                case BountyStatus.Waiting:
                    return "Waiting for the server";
                case BountyStatus.Cooldown:
                    return "Next trade in " + FormatCooldown(check.RemainingCooldownTicks);
                case BountyStatus.MissingItem:
                    return "Missing item prefab: " + check.Prefab;
                case BountyStatus.MissingReward:
                    return "Missing reward prefab: " + check.Prefab;
                case BountyStatus.Postage:
                    return "Not enough coins for postage.";
                case BountyStatus.InventoryFull:
                    return InventorySpaceMessage;
                case BountyStatus.Ready:
                    return "Ready to submit";
                default:
                    return "Bounty requirements not met";
            }
        }

        private bool TryPrepareBounty(PendingMerchantTransaction tx, string prefab, int[] amounts)
        {
            var assignment = ActivePurchaseCommission(tx.Merchant, tx.Player, DateTime.UtcNow.Ticks, tx.Free);
            var contract = BountyCatalog.FromAssignment(assignment);
            if (!BountyValidation.CanSubmit(assignment, contract, prefab, amounts, tx.Kind == Request.DepositCommission, tx.Free))
            {
                RejectChangedCommission(tx.Peer, tx.Token, tx.Merchant);
                return false;
            }
            tx.ContractFingerprint = prefab;
            tx.Items = contract.Items.Select(i => i.Prefab).ToArray();
            tx.Amounts = amounts;
            return true;
        }

        private void BeginRemoteTrade()
        {
            if (!RemoteClient || !NetworkReady || _contract == null)
            {
                return;
            }

            if (!BountyOffer.SameContract(CurrentContract(), _confirmedContract))
            {
                _navigation.Set(MenuDialog.StaleOffer, true);
                _menuUpdatePending = true;
                return;
            }
            BountyCheck check = CheckTrade();
            if (!check.Ready)
            {
                _tradeMessage = "Trade cancelled. " + TradeMessage(check);
                _menuUpdatePending = true;
                return;
            }
            AssignedContract assignment = CurrentAssignment();
            var amounts = _contract.Items.Select(i => BountyValidation.Outstanding(i, assignment)).ToArray();
            if (_confirmedAmounts == null || !_confirmedAmounts.SequenceEqual(amounts))
            {
                _navigation.Set(MenuDialog.StaleOffer, true);
                _menuUpdatePending = true;
                return;
            }
            _settlementToken = _requestSequence + 1;
            _settlementExpires = Time.unscaledTime + 35f;
            SendMerchantRequest(MailMode ? Request.MailTrade : Request.Trade, _merchant, BountyOffer.Fingerprint(_confirmedContract), Postage, amounts);
            _tradeMessage = MailMode ? null : "Sending bounty to server...";
        }

        private void SubmitCommissionDeposit()
        {
            if (_commissionDepositToken != 0 || SettlementBusy || State == null || Player.m_localPlayer == null)
            {
                return;
            }

            var contract = CurrentContract();
            var assignment = CurrentAssignment();
            var amounts = (int[])_commissionDepositAmounts.Clone();
            if (!BountyOffer.SameContract(contract, _commissionDepositContract) || !BountyValidation.CanAdjustDeposit(assignment, contract, amounts, RestrictionsRemoved))
            {
                _navigation.Set(MenuDialog.Contributions, false);
                _staleOfferRefundFailed = false;
                _navigation.Set(MenuDialog.StaleOffer, true);
                return;
            }
            if (Enumerable.Range(0, amounts.Length).Any(i => amounts[i] > CommissionDepositLimit(contract.Items[i], assignment)))
            {
                _tradeMessage = "Materials changed. Review your contribution.";
                return;
            }
            if (!CanFitContributionChanges(contract.Items.Select(item => item.Prefab).ToArray(), amounts))
            { _tradeMessage = InventorySpaceMessage; _menuUpdatePending = true; return; }
            _navigation.Set(MenuDialog.DepositReview, false);
            _navigation.Set(MenuDialog.Contributions, false);
            if (RemoteClient)
            {
                if (!NetworkReady)
                {
                    return;
                }

                SendMerchantRequest(MailMode ? Request.MailDepositCommission : Request.DepositCommission, _merchant, BountyOffer.Fingerprint(_commissionDepositContract), 0, amounts);
                _commissionDepositToken = _requestSequence;
                return;
            }
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            if (MailMode)
            {
                string failure = MailboxLocations.CheckAccess(State, _merchant, Player.m_localPlayer.transform.position, out _, out _, RestrictionsRemoved);
                if (failure != null)
                {
                    _tradeMessage = failure;
                    _menuUpdatePending = true;
                    return;
                }
            }
            var tx = new PendingMerchantTransaction { Kind = Request.DepositCommission, Items = contract.Items.Select(x => x.Prefab).ToArray(), Amounts = amounts, Free = RestrictionsRemoved };
            TransactionPayment(tx, out var paymentNames, out var paymentAmounts);
            PaymentResult payment = TakePayment(paymentNames, paymentAmounts);
            _tradeMessage = PaymentMessage(payment);
            if (payment != PaymentResult.Paid)
            {
                return;
            }

            int[] refunds = null;
            if (!TryPersist(() => refunds = State.AdjustDeposit(assignment, contract, amounts, Player.m_localPlayer.GetPlayerName(), RestrictionsRemoved)))
            {
                _tradeMessage = ReturnPayment(paymentNames, paymentAmounts);
                return;
            }
            DeliverTransactionRewards(Player.m_localPlayer, refunds.Select((amount, i) => new RewardItemSpec { Prefab = contract.Items[i].Prefab, Amount = amount }),
                "Could not return bounty item {0}.");
            _tradeMessage = _buyFeedback = null;
            _menuUpdatePending = true;
        }

        private long _settlementToken;
        private float _settlementExpires;
        private string _submittedMerchant;
        private BountySpec _submittedBounty;
        private bool _settlementCompleted;

        private bool TradeSubmitted => _submittedBounty != null && _contract != null &&
            _submittedMerchant == _merchant && _submittedBounty.Id == _contract.Id &&
            _submittedBounty.AssignedUtcTicks == _contract.AssignedUtcTicks;

        private bool SettlementBusy => (_settlementToken != 0 || (_settlementCompleted && TradeSubmitted));

        private void CancelTradeConfirmation()
        {
            _navigation.Set(MenuDialog.Settlement, false);
            if (TradeSubmitted && !_settlementCompleted && _settlementToken == 0)
            {
                _submittedBounty = null;
            }
        }

        private void ResetSettlement()
        {
            _settlementToken = 0;
            _settlementExpires = 0f;
            _submittedBounty = null;
            _submittedMerchant = null;
            _settlementCompleted = false;
        }

        private void FinishSettlement(long token, bool completed)
        {
            if (token == 0 || token != _settlementToken)
            {
                return;
            }

            _settlementToken = 0;
            _settlementCompleted = completed;
            _menuUpdatePending = true;
        }

        private void OpenTradeConfirmation()
        {
            BountyCheck check = CheckTrade();
            if (!check.Ready)
            {
                _tradeMessage = "Trade unavailable " + TradeMessage(check);
                return;
            }
            _staleOfferRefundFailed = false;
            _confirmedContract = BountyOffer.Copy(_contract);
            _navigation.Set(MenuDialog.Settlement, _confirmedContract != null);
            if (_navigation.Has(MenuDialog.Settlement))
            {
                AssignedContract assignment = CurrentAssignment();
                _confirmedAmounts = _confirmedContract.Items.Select(x =>
                    BountyValidation.Outstanding(x, assignment)).ToArray();
            }
        }

        private AssignedContract CurrentAssignment() =>
            State == null || Player.m_localPlayer == null ? null :
            State.Assigned(_merchant, Player.m_localPlayer.GetPlayerID());
        private BountySpec CurrentContract()
        {
            if (State == null || Player.m_localPlayer == null || ZNet.instance == null)
            {

                return null;
            }

            long player = Player.m_localPlayer.GetPlayerID();
            long now = DateTime.UtcNow.Ticks;
            if (!RemoteClient && BountyOffers.RefreshOffer(State, _merchant, player, ContractCooldownMinutes.Value, now, requireRefreshSchedule: true, restrictionsRemoved: RestrictionsRemoved))
            {
                Save();
            }

            return BountyCatalog.FromAssignment(ActivePurchaseCommission(_merchant, player, now, RestrictionsRemoved));
        }
        private BountyCheck CheckTrade()
        {
            if (SettlementBusy)
            {

                return new BountyCheck(BountyStatus.Settling);
            }

            if (_commissionDepositToken != 0 || IsDevelopment || _contract == null || State == null || ZNet.instance == null)
            {

                return new BountyCheck(BountyStatus.Waiting);
            }

            Player player = Player.m_localPlayer;
            AssignedContract assignment = player == null ? null : CurrentAssignment();
            if (assignment == null)
            {

                return new BountyCheck(BountyStatus.Incomplete);
            }

            long remaining = State.CooldownRemainingTicks(_merchant, player.GetPlayerID(),
                DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value);
            if (!RestrictionsRemoved && remaining > 0L)
            {

                return new BountyCheck(BountyStatus.Cooldown, remaining);
            }

            foreach (BountyItem item in _contract.Items)
            {
                if (!Compatibility.Registered(item.Prefab))
                {

                    return new BountyCheck(BountyStatus.MissingItem, prefab: item.Prefab);
                }

                if (assignment.Deposited(item.Prefab) < item.Amount)
                {

                    return new BountyCheck(BountyStatus.Incomplete);
                }
            }
            if (!Compatibility.Registered(Prefabs.Coins))
            {

                return new BountyCheck(BountyStatus.MissingReward, prefab: Prefabs.Coins);
            }

            if (_contract.RewardItems != null)
            {

                foreach (RewardItemSpec reward in _contract.RewardItems)
                {

                    if (!Compatibility.Registered(reward.Prefab))
                    {

                        return new BountyCheck(BountyStatus.MissingReward, prefab: reward.Prefab);
                    }
                }
            }

            if (!MailMode && !CanFitRewards(BountyOffer.AllRewards(_contract))) return new BountyCheck(BountyStatus.InventoryFull);
            return new BountyCheck(CanPayPostage ? BountyStatus.Ready : BountyStatus.Postage);
        }

        private void ExecuteTrade()
        {
            if (!_navigation.Has(MenuDialog.Settlement) || _settlementToken != 0)
            {
                return;
            }

            _navigation.Set(MenuDialog.Settlement, false);
            _submittedMerchant = _merchant;
            _submittedBounty = _confirmedContract;
            _settlementCompleted = false;
            _tradeMessage = _buyFeedback = null;
            if (RemoteClient)
            {
                BeginRemoteTrade();
                return;
            }
            BountySpec currentOffer = State == null ? null : CurrentContract();
            if (State == null || !BountyOffer.SameContract(currentOffer, _confirmedContract))
            {
                _confirmedContract = null;
                _contract = currentOffer;
                _tradeMessage = "Bounty changed. No items consumed.";
                _navigation.Set(MenuDialog.StaleOffer, true);
                return;
            }
            BountyCheck check = CheckTrade();
            if (!check.Ready)
            {
                _tradeMessage = "Submission cancelled: " + TradeMessage(check);
                return;
            }
            Player player = Player.m_localPlayer;
            AssignedContract assignment = CurrentAssignment();
            if (assignment == null)
            {
                return;
            }

            var amounts = _contract.Items.Select(item => BountyValidation.Outstanding(item, assignment)).ToArray();
            if (_confirmedAmounts == null || !_confirmedAmounts.SequenceEqual(amounts))
            {
                _tradeMessage = "Inventory or progress changed. Review and confirm again.";
                _confirmedContract = null;
                _confirmedAmounts = null;
                _navigation.Set(MenuDialog.StaleOffer, true);
                return;
            }
            if (amounts.Any(amount => amount != 0) || !BountyValidation.HasExactPayment(assignment, _contract, amounts))
            {
                _tradeMessage = TradeMessage(new BountyCheck(BountyStatus.Incomplete));
                return;
            }
            BountySpec payout = BountyOffer.Copy(_contract);
            int fee = 0;
            if (MailMode)
            {
                if (!ValidateLocalPostage(out fee) || !CanQueueMail(player.GetPlayerID()))
                {
                    _tradeMessage = "Postage unavailable or mailbox full.";
                    return;
                }
                PaymentResult payment = RestrictionsRemoved ? PaymentResult.Paid : TakePayment(new[] { Prefabs.Coins }, new[] { fee });
                _tradeMessage = PaymentMessage(payment);
                if (payment != PaymentResult.Paid)
                {
                    return;
                }
            }
            if (!TryPersist(() =>
            {
                if (MailMode)
                {
                    QueueMail(player.GetPlayerID(), BountyOffer.AllRewards(payout), RestrictionsRemoved);
                }
                State.SettleBounty(assignment, payout, player.GetPlayerName(), RestrictionsRemoved, DateTime.UtcNow.Ticks);
            }))
            {
                _tradeMessage = fee > 0 && !RestrictionsRemoved ? ReturnPayment(new[] { Prefabs.Coins }, new[] { fee }) : SaveRejected;
                return;
            }
            _settlementCompleted = true;
            if (MailMode)
            {
                MailboxTerminal.Dispatch();
            }
            else
            {

                foreach (RewardItemSpec reward in BountyOffer.AllRewards(payout))
                {
                    try
                    {
                        if (DeliverReward(player, reward))
                        {
                            continue;
                        }

                        Log.LogError(string.Format("Could not deliver reward {0}. The bounty has been kept for recovery.", reward.Prefab));
                    }
                    catch (Exception ex)
                    {
                        Log.LogError(string.Format("Reward delivery interrupted: {0}", ex));
                    }
                    _tradeMessage = "REWARD ERROR: Contact admin; do not resubmit.";
                    return;
                }
            }

            _confirmedContract = null;
            _contract = CurrentContract();
            _tradeMessage = null;
            _menuUpdatePending = true;
        }

        private static string FormatCooldown(long ticks)
        {
            TimeSpan span = TimeSpan.FromTicks(Math.Max(0L, ticks));
            return string.Format("{0:00}:{1:00}:{2:00}", (int)span.TotalHours, span.Minutes, span.Seconds);
        }
    }
}
