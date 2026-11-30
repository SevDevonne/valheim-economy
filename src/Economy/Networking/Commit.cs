using System;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private void CommitOutcome(PendingMerchantTransaction tx, Func<TransactionReceipt> apply)
        {
            TransactionReceipt receipt = null;
            Action rollback = null;
            if (tx.Kind == Request.Buy)
            {
                // Stock was already reserved. Only spending, receipts and reservations change at commit.
                EconomyState state = State;
                double spent = state.IntervalCoinsSpent;
                Action restore = state.ReceiptCheckpoint();
                rollback = () =>
                {
                    restore();
                    state.IntervalCoinsSpent = spent;
                };
            }
            if (!TryPersist(() => receipt = apply(), rollback))
            {
                CancelReservation(tx);
                Reject(tx.Peer, tx.Token, Rejection.SaveFailed);
                return;
            }
            SendTransactionReceipt(tx.Peer, receipt);
            if (tx.Postage > 0)
                SendState(tx.Peer, tx.Token);
        }

        private void CommitMerchantRequest(long sender, long token, ZNetPeer peer)
        {
            var existing = State.Receipt(peer.m_playerID, token);
            if (existing != null)
            {
                SendTransactionReceipt(sender, existing);
                return;
            }
            if (!_pending.TryGetValue(sender, out var tx) || tx.Token != token || tx.Player != peer.m_playerID)
            {
                Reject(sender, token, Rejection.TransactionExpired);
                return;
            }
            if (tx.Expires < DateTime.UtcNow.Ticks)
            {
                CancelReservation(tx);
                _pending.Remove(sender);
                Reject(sender, token, Rejection.TransactionExpired);
                return;
            }
            _pending.Remove(sender); // at-most-once server commit
            if (tx.ViaMailbox && MailLocations.CheckAccess(State, tx.Merchant, peer).HasValue)
            {
                Reject(sender, token, Rejection.MailAccessChangedRefunded);
                return;
            }
            if (!tx.ViaMailbox && tx.Postage == 0 && MerchantAccess.IsDirect(tx.Kind) && !MerchantAccess.CanInteract(peer, tx.Merchant, tx.Kind))
            {
                CancelReservation(tx);
                Reject(sender, token, Rejection.MerchantTooFarRefunded);
                return;
            }
            if (tx.Postage > 0 && (!ValidatePostalRequest(peer, tx.Merchant, tx.Postage, out _) || !CanQueueMail(tx.Player)))
            {
                CancelReservation(tx);
                Reject(sender, token, Rejection.PostageChangedRefunded);
                return;
            }
            if (tx.Kind == Request.MailCart)
            {
                CommitOutcome(tx, () =>
                {
                    CompleteMailCart(tx.Player, tx.Cart, tx.Coins, ServerAllowsAdminTest(peer));
                    return RecordReceipt(tx, "", 0, 0, Array.Empty<string>(), Array.Empty<int>());
                });
            }
            else if (tx.Kind == Request.Buy)
            {
                CommitOutcome(tx, () =>
                {
                    if (!ServerAllowsAdminTest(peer))
                        State.RecordCoinSpend(tx.Coins);
                    return RecordReceipt(tx, tx.Prefab, tx.Quantity, tx.Coins, new[] { tx.Prefab }, new[] { tx.Quantity });
                });
            }
            else if (tx.Kind == Request.Contribute)
            {
                MerchantState m = State.Get(tx.Merchant);
                var requirements = MerchantUpgradeCatalog.ForLevel(m.Level);
                if (tx.Free != ServerAllowsAdminTest(peer) || m.Level != tx.Tier || m.ConstructionEndsUtcTicks > 0 ||
                    tx.Amounts.Length != requirements.Length || tx.Items.Length != requirements.Length ||
                    requirements.Where((resource, i) => resource.Prefab != tx.Items[i] ||
                        tx.Amounts[i] > resource.Amount - State.Contributed(m, resource.Prefab)).Any())
                {
                    Reject(sender, token, Rejection.ProgressionChangedRefunded);
                    return;
                }
                CommitOutcome(tx, () =>
                {
                    for (int i = 0; i < tx.Amounts.Length; ++i)
                    {
                        State.AddContribution(m, tx.Items[i], tx.Amounts[i]);
                        // Free admin test deposits cannot be withdrawn as physical items.
                        if (!tx.Free)
                            State.RecordOwnedContribution(tx.Merchant, tx.Player,
                            tx.Tier, tx.Items[i], tx.Amounts[i]);
                    }
                    return RecordReceipt(tx, "", 0, 0, Array.Empty<string>(), Array.Empty<int>());
                });
            }
            else if (tx.Kind == Request.AdjustUpgrade || tx.Kind == Request.Withdraw)
            {
                MerchantState m = State.Get(tx.Merchant);
                bool valid = tx.Kind == Request.Withdraw
                    ? UpgradeContributions.ValidateWithdrawal(State, m, tx.Player, tx.Tier, tx.Items, tx.Amounts, tx.Free)
                    : UpgradeContributions.Validate(State, m, tx.Player, tx.Tier, tx.Items, tx.Amounts, tx.Free);
                if ((tx.Free && !ServerAllowsAdminTest(peer)) || !valid)
                {
                    Reject(sender, token, Rejection.ContributionsChangedRefunded);
                    return;
                }
                CommitOutcome(tx, () =>
                {
                    int[] refunds = UpgradeContributions.Apply(State, m, tx.Player, tx.Items, tx.Amounts, tx.Free);
                    return RecordReceipt(tx, "", 0, 0, tx.Items, refunds);
                });
            }
            else if (tx.Kind == Request.DepositCommission)
            {
                bool adminTest = ServerAllowsAdminTest(peer);
                var assignment = ActivePurchaseCommission(tx.Merchant, tx.Player, DateTime.UtcNow.Ticks, adminTest);
                var contract = BountyCatalog.FromAssignment(assignment);
                if (tx.Free != adminTest || !BountyOffer.Matches(contract, tx.ContractFingerprint) ||
                    !BountyValidation.CanAdjustDeposit(assignment, contract, tx.Amounts, tx.Free) || !contract.Items.Select(i => i.Prefab).SequenceEqual(tx.Items))
                {
                    RejectChangedCommission(sender, token, tx.Merchant);
                    return;
                }
                CommitOutcome(tx, () =>
                {
                    int[] refunds = State.AdjustDeposit(assignment, contract, tx.Amounts, peer.m_playerName, tx.Free);
                    return RecordReceipt(tx, "", 0, 0, tx.Items, refunds);
                });
            }
            else if (tx.Kind == Request.Trade)
            {
                bool adminTest = ServerAllowsAdminTest(peer);
                AssignedContract assignment = ActivePurchaseCommission(tx.Merchant, tx.Player, DateTime.UtcNow.Ticks, adminTest);
                BountySpec contract = BountyCatalog.FromAssignment(assignment);
                if (!BountyOffer.Matches(contract, tx.ContractFingerprint) ||
                    !BountyValidation.HasExactPayment(assignment, contract, tx.Amounts) || tx.Amounts.Any(n => n != 0) ||
                    !contract.Items.Select(i => i.Prefab).SequenceEqual(tx.Items))
                {
                    RejectChangedCommission(sender, token, tx.Merchant);
                    return;
                }
                if (tx.Free != adminTest)
                {
                    Reject(sender, token, Rejection.AdminAuthorizationChanged);
                    return;
                }
                CommitOutcome(tx, () =>
                {
                    BountySpec payout = BountyOffer.Copy(contract);
                    State.SettleBounty(assignment, payout, peer.m_playerName, tx.Free, DateTime.UtcNow.Ticks);
                    if (tx.Postage > 0)
                    {
                        if (!adminTest)
                            State.RecordCoinSpend(tx.Postage);
                        QueueMail(tx.Player, BountyOffer.AllRewards(payout), adminTest);
                    }
                    return RecordReceipt(tx, "", payout.Grand ? 1 : 0, tx.Postage > 0 ? 0 : payout.RewardCoins,
                        tx.Postage > 0 ? Array.Empty<string>() : payout.RewardItems.Select(r => r.Prefab).ToArray(),
                        tx.Postage > 0 ? Array.Empty<int>() : payout.RewardItems.Select(r => r.Amount).ToArray());
                });
            }
        }
    }
}
