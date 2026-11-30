using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    // Server owns economy state; the two-phase protocol authorizes client-owned inventory changes but is not anti-cheat attestation.
    public partial class Plugin
    {
        /// <summary>
        /// Processes economy snapshots and transaction replies from the server.
        /// </summary>
        private void ReceiveMerchantReply(long sender, ZPackage pkg)
        {
            if (!RemoteClient || WorldUid == 0L || ZNet.instance?.GetServerPeer()?.m_uid != sender)
                return;
            Reply status = Reply.Unknown;
            try
            {
                status = Protocol.ReadReply(pkg.ReadString());
                long token = pkg.ReadLong();
                if (status == Reply.State)
                {
                    long world = pkg.ReadLong();
                    int version = pkg.ReadInt();
                    bool adminTestAllowed = pkg.ReadBool();
                    if (world != WorldUid)
                    {
                        Log.LogWarning(Diagnostics.Message(Diagnostic.StateWorldMismatch, world, WorldUid));
                        return;
                    }
                    if (State != null && RevisionOrder.IsNewer(_clientRevision, version))
                        return;

                    // Parse every section before replacing the live client state.
                    string xml = System.Text.Encoding.UTF8.GetString(Utils.Decompress(pkg.ReadByteArray()));
                    EconomyState snapshot = WorldStorage.DeserializeSnapshot(xml);
                    snapshot.Normalize();
                    var listings = MerchantBuyCatalog.ReadSnapshot(pkg);
                    bool requireWorldKey = pkg.GetPos() >= pkg.Size() || pkg.ReadBool();
                    var parcels = pkg.GetPos() < pkg.Size() ? ReadMailDeadlines(pkg) : new List<MailParcel>();

                    int previousReset = State == null ? -1 : State.MerchantResetSerial;
                    MerchantBuyCatalog.ApplySnapshot(listings);
                    ApplyMailSnapshot(parcels);
                    World.Accept(snapshot);
                    _clientRevision = version;
                    _nativeStatePending = true;
                    _forceSnapshot = false;
                    if (!RevisionOrder.IsNewer(_highestAnnouncedRevision, version))
                        _highestAnnouncedRevision = version;
                    _nextNetworkSync = RevisionOrder.IsNewer(_highestAnnouncedRevision, version) ? 0f :
                        Time.unscaledTime + (AdminTestMode.Value && !adminTestAllowed ? SyncRetrySeconds : SyncCheckSeconds);
                    if (_remoteAdminTestAllowed != adminTestAllowed)
                        _nativeDirty = true;
                    _remoteAdminTestAllowed = adminTestAllowed;
                    _remoteRequireWorldKey = requireWorldKey;
                    if (previousReset >= 0 && previousReset != State.MerchantResetSerial)
                        RefreshAfterMerchantReset();
                    if (!GalleryActive && _navigation.IsTrading && !_navigation.Has(MenuDialog.Settlement))
                        _contract = CurrentContract();
                    return;
                }
                if (status == Reply.MailQuote)
                {
                    string merchant = pkg.ReadString();
                    float km = float.Parse(pkg.ReadString(), System.Globalization.CultureInfo.InvariantCulture);
                    int fee = pkg.ReadInt();
                    if (token == _mailQuoteToken)
                    {
                        _mailQuoteToken = 0;
                        if (IsMenuOpen && IsMailbox)
                            EnterMailMerchant(merchant, km, fee);
                    }
                    return;
                }
                if (status == Reply.TxAcked)
                {
                    FinishPaymentRecovery(token);
                    return;
                }
                if (status == Reply.TxNotCommitted)
                {
                    if (_paymentJournal == null || _paymentJournal.Token != token)
                        return;
                    _mailDispatches.Remove(token);
                    bool refunded = RefundPayment(token);
                    FinishSettlement(token, false);
                    if (token == _commissionDepositToken)
                        _commissionDepositToken = 0;
                    if (token == _mailCartToken)
                    {
                        _mailCartToken = 0;
                        StopCartCheckout();
                    }
                    CartPurchaseError(token);
                    BuyFeedback(refunded ? "Uncommitted transaction recovered; payment returned." : "Recovery incomplete. Contact the server admin.", !refunded);
                    _nativeDirty = true;
                    return;
                }
                if (status == Reply.MailSent)
                {
                    if (!BeginPaymentOutcome(token))
                        return;
                    CompletePaymentOutcome(token, true);
                    CompleteMailDispatch(token);
                    if (token == _mailCartToken)
                        FinishMailCheckout();
                    _nextNetworkSync = 0f;
                    return;
                }
                if (status == Reply.MailDiscarded)
                {
                    if (token == _mailClaimToken && _mailDiscardPending)
                    {
                        _mailClaimToken = 0;
                        _mailDiscardPending = false;
                        _mailSelected.Clear();
                        _mailMessage = null;
                        _nativeDirty = true;
                    }
                    return;
                }
                if (status == Reply.MailOffer)
                {
                    string id = pkg.ReadString();
                    Packet.ReadAmounts(pkg, out var names, out var quantities, MaximumParcels * TransferLimits.MaximumItemTypes, int.MaxValue);
                    if (token != _mailClaimToken || _mailDiscardPending)
                        return;
                    _mailClaimToken = 0;
                    AcceptMailOffer(id, names.Select((name, i) => new MailItem { Prefab = name, Amount = quantities[i] }).ToArray());
                    return;
                }
                if (status == Reply.MailAcked)
                {
                    CompleteMailReceipt(pkg.ReadString());
                    _nextNetworkSync = 0f;
                    return;
                }
                if (status == Reply.Unchanged)
                    return;
                if (status == Reply.Revision)
                {
                    int announced = pkg.ReadInt();
                    if (RevisionOrder.IsNewer(announced, _clientRevision) &&
                        RevisionOrder.IsNewer(announced, _highestAnnouncedRevision))
                    {
                        _highestAnnouncedRevision = announced;
                        // Multiple notices before the next update need only one state request.
                        _nextNetworkSync = 0f;
                    }
                    return;
                }
                if (status == Reply.StockRefreshNotice)
                {
                    long nextRefresh = pkg.ReadLong();
                    if (nextRefresh > _lastStockNoticeEpoch)
                    {
                        _lastStockNoticeEpoch = nextRefresh;
                        PushNotice(Notice.OrdersRefreshed,
                            "New bounties are available from all merchants.", 5f);
                    }
                    // REVISION is already broadcast by Save() and will request a snapshot; no extra RPC is needed for this notice.
                    return;
                }
                if (status == Reply.MerchantNotice)
                {
                    string merchant = pkg.ReadString();
                    int tier = pkg.ReadInt();
                    PushNotice(Notice.MerchantUpgraded, MerchantIdentity.DisplayName(merchant) + " has reached Tier " + ToRoman(tier), 6f);
                    _nextNetworkSync = 0f;
                    return;
                }
                if (status == Reply.ContractChanged)
                {
                    _mailDispatches.Remove(token);
                    if (token == _commissionDepositToken)
                        _commissionDepositToken = 0;
                    string merchant = pkg.ReadString();
                    bool refunded = RefundPayment(token);
                    FinishSettlement(token, false);
                    if (!GalleryActive && _navigation.IsTrading && _merchant == merchant)
                    {
                        _navigation.Set(MenuDialog.Settlement, false);
                        _confirmedContract = null;
                        _confirmedAmounts = null;
                        _staleOfferRefundFailed = !refunded;
                        _navigation.Set(MenuDialog.StaleOffer, true);
                        _tradeMessage = null;
                        _nativeDirty = true;
                    }
                    else if (!refunded)
                        Log.LogError(Diagnostics.Message(Diagnostic.BountyRefundFailed));
                    _nextNetworkSync = 0f;
                    return;
                }
                if (status == Reply.Error)
                {
                    if (token == _commissionDepositToken)
                        _commissionDepositToken = 0;
                    string reason = pkg.ReadString();
                    ErrorCode error = pkg.GetPos() < pkg.Size() ? (ErrorCode)pkg.ReadInt() : ErrorCode.General;
                    if (token == _mailQuoteToken || token == _mailClaimToken)
                    {
                        _mailQuoteToken = _mailClaimToken = 0;
                        _mailDiscardPending = false;
                        _mailMessage = reason;
                    }
                    if (token == _mailCartToken)
                    {
                        _mailCartToken = 0;
                        StopCartCheckout();
                    }
                    if (token == _resetRequestToken && token != 0L)
                    {
                        _resetRequestToken = 0L;
                        ReportAdminReset("Merchant reset rejected: " + reason);
                        return;
                    }
                    if (_paymentJournal != null && _paymentJournal.Token == token && _paymentJournal.Status == PaymentStage.Paid)
                        _nextPaymentRecovery = 0f; // A generic connection error does not prove that payment was uncommitted.
                    else if (_paymentJournal == null || _paymentJournal.Token != token)
                    {
                        _mailDispatches.Remove(token);
                        FinishSettlement(token, false);
                    }
                    _tradeMessage = reason;
                    _nextNetworkSync = 0f;
                    _nativeDirty = true;
                    CartPurchaseError(token);
                    if (State != null || error != ErrorCode.WaitingForCharacter)
                        BuyFeedback(reason);
                    else if (token <= 3L || token % 12L == 0L)
                        Log.LogWarning(Diagnostics.Message(Diagnostic.ServerRejection, reason));
                    return;
                }
                if (status == Reply.Prepared)
                {
                    Request kind = Protocol.ReadRequest(pkg.ReadString());
                    Packet.ReadAmounts(pkg, out var items, out var amounts, TransferLimits.MaximumItemTypes, int.MaxValue);
                    if (kind == Request.Trade && token != _settlementToken && (_paymentJournal == null || _paymentJournal.Token != token))
                    {
                        SendCommit(Request.Abort, token);
                        return;
                    }
                    if (kind == Request.MailCart)
                    {
                        if (token != _mailCartToken || items.Length != 1 || items[0] != Prefabs.Coins || amounts[0] != _cartTotal + _mailFee)
                        {
                            SendCommit(Request.Abort, token);
                            _mailCartToken = 0;
                            StopCartCheckout();
                            BuyFeedback("Postal price changed. Review purchase.");
                            return;
                        }
                    }
                    if (kind == Request.Buy)
                    {
                        bool quoted = _cartAwaiting && token == _cartRequestToken && _cartIndex < _cartOrders.Count;
                        long expected = quoted ? (long)_cartOrders[_cartIndex].UnitPrice * _cartOrders[_cartIndex].Quantity : 0;
                        if (!quoted || items.Length != 1 || items[0] != Prefabs.Coins || amounts[0] != expected)
                        {
                            SendCommit(Request.Abort, token);
                            BuyFeedback("Server price changed. Review purchase.");
                            CartPurchaseError(token);
                            _nextNetworkSync = 0f;
                            return;
                        }
                    }
                    if (!PreparePayment(token, items, amounts))
                    {
                        if (_paymentJournal == null || _paymentJournal.Token != token)
                            FinishSettlement(token, false);
                        if (token == _mailCartToken)
                        {
                            _mailCartToken = 0;
                            StopCartCheckout();
                        }
                        if (token == _commissionDepositToken)
                            _commissionDepositToken = 0;
                        _nativeDirty = true;
                        CartPurchaseError(token);
                    }
                    return;
                }
                if (status == Reply.UpgradesReset)
                {
                    if (token == _resetRequestToken && token != 0L)
                    {
                        _resetRequestToken = 0L;
                        RefreshAfterMerchantReset();
                        ReportAdminReset("All merchant upgrades reset to Tier I.");
                    }
                    _nativeDirty = true;
                    _nextNetworkSync = 0f;
                    return;
                }
                if (status == Reply.Upgraded)
                {
                    pkg.ReadString();
                    _tradeMessage = null;
                    _nextNetworkSync = 0f;
                    _nativeDirty = true;
                    return;
                }
                if (status == Reply.Completed)
                {
                    Request kind = Protocol.ReadRequest(pkg.ReadString());
                    string merchant = pkg.ReadString(), prefab = pkg.ReadString();
                    int count = pkg.ReadInt(), coins = pkg.ReadInt();
                    Packet.ReadAmounts(pkg, out var items, out var amounts);
                    if (!BeginPaymentOutcome(token))
                        return;
                    bool payoutSucceeded = true;
                    if (kind == Request.Buy)
                    {
                        bool delivered = DeliverReward(Player.m_localPlayer,
                            new RewardItemSpec { Prefab = prefab, Amount = count });
                        if (!delivered)
                            Log.LogError(Diagnostics.Message(Diagnostic.PurchaseAwardFailed, prefab));
                        else
                            BuyFeedback("Purchased " + count + " x " + ItemLabel(prefab) + " for " + coins + " Coins.", false);
                        payoutSucceeded = delivered;
                        CompletePaymentOutcome(token, delivered);
                        CartPurchaseComplete(token, prefab, delivered);
                    }
                    else if (kind == Request.Trade)
                    {
                        FinishSettlement(token, true);
                        _confirmedContract = null;
                        _nativeDirty = true;
                        foreach (var reward in new[] { new RewardItemSpec { Prefab = Prefabs.Coins, Amount = coins } }
                            .Concat(items.Select((n, i) => new RewardItemSpec { Prefab = n, Amount = amounts[i] })).Where(r => r.Amount > 0))
                            if (!DeliverReward(Player.m_localPlayer, reward))
                            {
                                payoutSucceeded = false;
                                Log.LogError(Diagnostics.Message(Diagnostic.BountyAwardFailed, reward.Prefab));
                            }
                        _tradeMessage = null;
                    }
                    else if (kind == Request.DepositCommission || kind == Request.Withdraw || kind == Request.AdjustUpgrade)
                    {
                        bool bounty = kind == Request.DepositCommission;
                        if (bounty)
                            _commissionDepositToken = 0;
                        for (int i = 0; i < items.Length; i++)
                        {
                            if (amounts[i] <= 0 || DeliverReward(Player.m_localPlayer,
                                new RewardItemSpec { Prefab = items[i], Amount = amounts[i] }))
                                continue;
                            payoutSucceeded = false;
                            Log.LogError(Diagnostics.Message(bounty ? Diagnostic.BountyWithdrawalDeliveryFailed : Diagnostic.WithdrawalDeliveryFailed, items[i]));
                        }
                        if (bounty)
                            _buyFeedback = null;
                        _tradeMessage = null;
                        _nativeDirty = true;
                    }
                    else if (kind == Request.Contribute)
                    {
                        _tradeMessage = null;
                        _nativeDirty = true;
                    }
                    if (kind != Request.Buy)
                        CompletePaymentOutcome(token, payoutSucceeded);
                    if (payoutSucceeded)
                        CompleteMailDispatch(token);
                    _nextNetworkSync = 0f;
                }
            }
            catch (Exception ex)
            {
                if (status == Reply.State)
                {
                    _forceSnapshot = true;
                    _nextNetworkSync = Time.unscaledTime + SyncRetrySeconds;
                }
                Log.LogError(Diagnostics.Message(Diagnostic.MerchantReplyFailed, ex));
            }
        }
        private void BeginRemoteTrade()
        {
            if (!RemoteClient || !NetworkReady || _contract == null)
                return;
            if (!BountyOffer.Matches(CurrentContract(), BountyOffer.Fingerprint(_confirmedContract)))
            {
                _navigation.Set(MenuDialog.StaleOffer, true);
                _nativeDirty = true;
                return;
            }
            TradeCheck check = CheckTrade();
            if (!check.Ready)
            {
                _tradeMessage = "Trade cancelled. " + TradeMessage(check);
                _nativeDirty = true;
                return;
            }
            AssignedContract assignment = CurrentAssignment();
            var amounts = _contract.Items.Select(i => Math.Max(0, i.Amount - (assignment?.Deposited(i.Prefab) ?? 0))).ToArray();
            if (_confirmedAmounts == null || !_confirmedAmounts.SequenceEqual(amounts))
            {
                _navigation.Set(MenuDialog.StaleOffer, true);
                _nativeDirty = true;
                return;
            }
            _settlementToken = _requestSequence + 1;
            _settlementExpires = Time.unscaledTime + 35f;
            SendMerchantRequest(MailMode ? Request.MailTrade : Request.Trade, _merchant, BountyOffer.Fingerprint(_confirmedContract), Postage, amounts);
            _tradeMessage = MailMode ? null : "Sending bounty to server...";
        }
    }
}
