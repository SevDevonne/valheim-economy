using System;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private long _settlementToken;
        private float _settlementExpires;
        private string _submittedMerchant;
        private BountySpec _submittedBounty;
        private bool _settlementCompleted;

        private bool TradeSubmitted => !GalleryActive && _submittedBounty != null && _contract != null &&
            _submittedMerchant == _merchant && _submittedBounty.Id == _contract.Id &&
            _submittedBounty.AssignedUtcTicks == _contract.AssignedUtcTicks;

        private bool SettlementBusy => !GalleryActive && (_settlementToken != 0 || (_settlementCompleted && TradeSubmitted));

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
            _nativeDirty = true;
        }

        private void OpenTradeConfirmation()
        {
            TradeCheck check = CheckTrade();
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
                AssignedContract assignment = MenuAssignment();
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
        private TradeCheck CheckTrade()
        {
            if (SettlementBusy)
            {

                return new TradeCheck(TradeStatus.Settling);
            }

            if (_commissionDepositToken != 0 || IsDevelopment || _contract == null || MenuState == null || ZNet.instance == null)
            {

                return new TradeCheck(TradeStatus.Waiting);
            }

            Player player = Player.m_localPlayer;
            AssignedContract assignment = player == null ? null : MenuAssignment();
            if (assignment == null)
            {

                return new TradeCheck(TradeStatus.Incomplete);
            }

            long remaining = MenuState.CooldownRemainingTicks(_merchant, player.GetPlayerID(),
                DateTime.UtcNow.Ticks, ContractCooldownMinutes.Value);
            if (!MenuRestrictionsRemoved && remaining > 0L)
            {

                return new TradeCheck(TradeStatus.Cooldown, remaining);
            }

            foreach (BountyItem item in _contract.Items)
            {
                if (!Compatibility.Registered(item.Prefab))
                {

                    return new TradeCheck(TradeStatus.MissingItem, prefab: item.Prefab);
                }

                if (assignment.Deposited(item.Prefab) < item.Amount)
                {

                    return new TradeCheck(TradeStatus.Incomplete);
                }
            }
            if (!Compatibility.Registered(Prefabs.Coins))
            {

                return new TradeCheck(TradeStatus.MissingReward, prefab: Prefabs.Coins);
            }

            if (_contract.RewardItems != null)
            {

                foreach (RewardItemSpec reward in _contract.RewardItems)
                {

                    if (!Compatibility.Registered(reward.Prefab))
                    {

                        return new TradeCheck(TradeStatus.MissingReward, prefab: reward.Prefab);
                    }
                }
            }

            return new TradeCheck(CanPayPostage ? TradeStatus.Ready : TradeStatus.Postage);
        }

        private void ExecuteTrade()
        {
            if (GalleryActive || !_navigation.Has(MenuDialog.Settlement) || _settlementToken != 0)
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
            TradeCheck check = CheckTrade();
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
                _tradeMessage = TradeMessage(new TradeCheck(TradeStatus.Incomplete));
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

                        Log.LogError(string.Format("Cannot deliver reward {0}. Contract retained for recovery.", reward.Prefab));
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
            _nativeDirty = true;
        }

        private static string FormatCooldown(long ticks)
        {
            TimeSpan span = TimeSpan.FromTicks(Math.Max(0L, ticks));
            return string.Format("{0:00}:{1:00}:{2:00}", (int)span.TotalHours, span.Minutes, span.Seconds);
        }
    }
}
