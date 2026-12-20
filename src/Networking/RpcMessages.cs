using System;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    public partial class Plugin
    {
        private void ReceiveMerchantRequest(long sender, ZPackage pkg)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || pkg == null ||
                pkg.Size() > TransferLimits.MaximumRequestBytes)
            {
                return;
            }

            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            // A dropped request is not a payment rejection.
            if (peer == null || !_requestLimiter.Allow(sender, DateTime.UtcNow.Ticks))
            {
                return;
            }

            try
            {
                Request action = Protocol.ReadRequest(pkg.ReadInt());
                long token = pkg.ReadLong();
                if (action == Request.Unknown)
                {
                    Reject(sender, token, "Unknown request.");
                    return;
                }
                if (!World.IsHost(WorldUid))
                {
                    if (action == Request.Sync || action == Request.ResetUpgrades)
                    {

                        Reject(sender, token, "World economy is still loading; retrying.");
                    }

                    return;
                }
                string merchant = pkg.ReadString();
                string prefab = pkg.ReadString();
                int count = pkg.ReadInt();
                int length = pkg.ReadInt();
                if (length < 0 || length > (action == Request.MailAck || action == Request.MailDiscard ? MaximumParcels * TransferLimits.MaximumItemTypes : action == Request.BuyCart ? 2 * TransferLimits.MaximumMerchantCartTypes : action == Request.MailCart ? 2 * TransferLimits.MaximumItemTypes : TransferLimits.MaximumItemTypes))
                {

                    throw new System.IO.InvalidDataException("Invalid submission size");
                }

                var amounts = new int[length];
                for (int i = 0; i < length; i++)
                {
                    amounts[i] = pkg.ReadInt();
                }

                long player = ResolvePeerPlayerID(peer);
                if (player <= 0L)
                {
                    // The character may not be ready; avoid logging every retry.
                    Reject(sender, token, "Economy: waiting for player character initialization.", ErrorCode.WaitingForCharacter);
                    return;
                }
                peer.m_playerID = player;
                if (World.SavePending && !Save())
                {
                    Reject(sender, token, SaveRejected);
                    return;
                }
                bool sync = action == Request.Sync || action == Request.Check;
                bool wasAdmin = ServerAllowsAdminTest(peer);
                // Refresh the admin opt-in for each transaction, not just during sync.
                if (pkg.ReadBool())
                {
                    _serverAdminRequested.Add(sender);
                }
                else
                {
                    _serverAdminRequested.Remove(sender);
                }

                bool isAdmin = ServerAllowsAdminTest(peer);
                bool adminChanged = wasAdmin != isAdmin;
                if (sync)
                {
                    if (BountyOffers.RefreshOffers(State, player, ContractCooldownMinutes.Value, restrictionsRemoved: isAdmin) && !Save())
                    {
                        Reject(sender, token, SaveRejected);
                        return;
                    }
                    if (action == Request.Check && count == World.Revision && !adminChanged)
                    {
                        Respond(sender, Reply.Unchanged, token);
                    }
                    else
                    {
                        SendState(sender, token);
                    }

                    return;
                }
                if (adminChanged)
                {
                    SendState(sender, token);
                }

                if (action == Request.TxRecover)
                {
                    RecoverTransaction(sender, player, token);
                    return;
                }
                if (action == Request.TxAck)
                {
                    AcknowledgeTransaction(sender, player, token);
                    return;
                }
                if (action == Request.ShopkeeperName)
                {
                    HandleShopkeeperName(peer, player, token, merchant, prefab);
                    return;
                }
                if (action == Request.ShopkeeperPlacement)
                {
                    HandleShopkeeperPlacement(peer, player, token, merchant, count, isAdmin);
                    return;
                }
                if (action == Request.Shopkeeper)
                {
                    HandleShopkeeperRequest(sender, player, token, peer, merchant, prefab, count, amounts);
                    return;
                }
                if (!MerchantIdentity.TryParse(merchant, out _) && action != Request.Commit && action != Request.Abort && action != Request.ResetUpgrades)
                {
                    Reject(sender, token, "Unknown merchant.");
                    return;
                }
                if (action == Request.ViewBounty)
                {
                    // A bounty may be viewed either at its trader or through an unlocked mailbox.
                    if (!MerchantAccess.CanInteract(peer, merchant, Request.ViewBounty) &&
                        !(DevelopmentTuning.HasRemoteTrading(State.Tier(merchant)) && MailboxLocations.TryPeerPosition(peer, out var mailboxOrigin) &&
                          MailboxLocations.NearMailbox(mailboxOrigin, out _)))
                    {
                        return;
                    }

                    if (!isAdmin && State.MarkMarketViewed(merchant, player, prefab, DateTime.UtcNow.Ticks))
                    {
                        ScheduleMarketViewSave();
                    }

                    return;
                }
                if (action == Request.Abort)
                {
                    if (_pending.TryGetValue(sender, out var abort) && abort.Token == token)
                    {
                        CancelReservation(abort);
                        _pending.Remove(sender);
                    }
                    return;
                }
                if (action == Request.Commit)
                {
                    CommitMerchantRequest(sender, token, peer);
                    return;
                }
                if (action == Request.MailAck)
                {
                    if (!TryCompleteClaim(player, prefab, amounts))
                    {
                        Reject(sender, token, "Mail acknowledgement could not be saved. Collection remains pending.");
                        return;
                    }
                    Respond(sender, Reply.MailAcked, token, p => p.Write(prefab));
                    SendState(sender, token);
                    return;
                }
                var receipt = State.Receipt(player, token);
                if (receipt != null)
                {
                    SendTransactionReceipt(sender, receipt);
                    return;
                }
                if (_pending.ContainsKey(sender) || _pending.Values.Any(transaction => transaction.Player == player))
                {
                    Reject(sender, token, "Finish the previous transaction first.");
                    return;
                }
                if (action == Request.ResetUpgrades)
                {
                    if (!isAdmin)
                    {
                        Reject(sender, token, "Not authorized.");
                        return;
                    }
                    if (_pending.Count > 0)
                    {
                        Reject(sender, token, "Finish pending transactions before resetting.");
                        return;
                    }
                    if (!TryPersist(State.ResetMerchantUpgrades))
                    {
                        Reject(sender, token, "Reset could not be saved. No changes committed. Check server log.");
                        return;
                    }
                    if (BountyOffers.RefreshOffers(State, player, ContractCooldownMinutes.Value, restrictionsRemoved: isAdmin))
                    {
                        Save();
                    }

                    Respond(sender, Reply.UpgradesReset, token);
                    SendState(sender, token);
                    return;
                }
                if (action is Request.MailQuote or Request.MailDiscard or Request.MailClaim)
                {
                    HandleMailRequest(action, sender, token, peer, merchant, player, prefab, amounts, isAdmin);
                    return;
                }
                if (MerchantAccess.IsDirect(action) && !MerchantAccess.CanInteract(peer, merchant, action))
                {
                    Reject(sender, token, "Move closer to the merchant before continuing.");
                    return;
                }
                bool postal = Protocol.IsPostal(action);
                bool viaMailbox = action == Request.MailDepositCommission;
                if (viaMailbox)
                {
                    if (!MailboxLocations.TryPeerPosition(peer, out var position))
                    {
                        Reject(sender, token, "Economy: waiting for player character initialization.", ErrorCode.WaitingForCharacter);
                        return;
                    }
                    string failure = MailboxLocations.CheckAccess(State, merchant, position, out _, out _, isAdmin);
                    if (failure != null)
                    {
                        Reject(sender, token, failure);
                        return;
                    }
                }
                int postage = 0;
                if (postal && (!ValidatePostalRequest(peer, merchant, count, out postage) || !CanQueueMail(player)))
                {
                    Reject(sender, token, "Postage changed, merchant unavailable or mailbox full. Reopen mailbox.");
                    return;
                }
                if (action == Request.MailDepositCommission)
                {
                    action = Request.DepositCommission;
                }

                if (action == Request.MailTrade)
                {
                    action = Request.Trade;
                }

                if (BountyOffers.RefreshOffers(State, player, ContractCooldownMinutes.Value, restrictionsRemoved: isAdmin) && !Save())
                {
                    Reject(sender, token, SaveRejected);
                    return;
                }
                var tx = new PendingMerchantTransaction
                {
                    Kind = action,
                    Peer = sender,
                    Player = player,
                    Token = token,
                    Merchant = merchant,
                    Free = isAdmin
                };
                if (action == Request.Upgrade)
                {
                    RequestUpgrade(sender, token, peer, merchant, player, count, isAdmin);
                    return;
                }
                bool prepared;
                switch (action)
                {
                    case Request.MailCart:
                    case Request.BuyCart:
                        prepared = TryPrepareCart(tx, postage, prefab, amounts);
                        break;
                    case Request.Buy:
                        prepared = TryPreparePurchase(tx, prefab, count, amounts);
                        break;
                    case Request.DepositCommission:
                    case Request.Trade:
                        prepared = TryPrepareBounty(tx, prefab, amounts);
                        break;
                    case Request.AdjustUpgrade:
                        prepared = TryPrepareContribution(tx, prefab, count, amounts);
                        break;
                    default:
                        Reject(sender, token, "Unknown request.");
                        return;
                }
                if (!prepared)
                {
                    return;
                }
                tx.Postage = postage;
                tx.ViaMailbox = viaMailbox;
                tx.Expires = DateTime.UtcNow.AddSeconds(30).Ticks;
                if (tx.Kind == Request.BuyCart)
                {
                    if (!TryPersist(() =>
                    {
                        ReserveCartStock(tx.Cart);
                        RecordStockReservation(tx);
                    }))
                    {
                        Reject(sender, token, "Stock reservation could not be saved.");
                        return;
                    }
                }
                else if (tx.Kind == Request.Buy || tx.Kind == Request.MailCart)
                {
                    if (tx.Kind == Request.MailCart) ReserveCartStock(tx.Cart);
                    RecordStockReservation(tx);
                    if (!Save())
                    {
                        CancelReservation(tx);
                        Reject(sender, token, "Stock reservation could not be saved.");
                        return;
                    }
                }
                _pending[sender] = tx;
                Respond(sender, Reply.Prepared, token, p =>
                {
                    p.Write((int)tx.Kind);
                    TransactionPayment(tx, out var names, out var payment);
                    Packet.WriteAmounts(p, names, payment);
                });
            }
            catch (Exception ex) { Log.LogError(string.Format("Could not process the merchant request: {0}", ex)); }
        }

        private void ReceiveMerchantReply(long sender, ZPackage pkg)
        {
            if (!RemoteClient || WorldUid == 0L || ZNet.instance?.GetServerPeer()?.m_uid != sender)
            {
                return;
            }

            Reply status = Reply.Unknown;
            try
            {
                status = Protocol.ReadReply(pkg.ReadInt());
                long token = pkg.ReadLong();
                switch (status)
                {
                    case Reply.ShopkeeperName:
                        ReceiveShopkeeperName(token, pkg);
                        return;
                    case Reply.ShopkeeperPlacement:
                        ReceiveShopkeeperPlacement(token, pkg);
                        return;
                    case Reply.ShopkeeperHistory:
                        ReceiveShopkeeperHistory(token, pkg);
                        return;
                    case Reply.ShopkeeperLedger:
                        ReceiveShopkeeperLedger(token, pkg);
                        return;
                    case Reply.MailQuote:
                    case Reply.MailSent:
                    case Reply.MailDiscarded:
                    case Reply.MailOffer:
                    case Reply.MailAcked:
                        HandleMailReply(status, token, pkg);
                        return;
                    case Reply.State:
                        ReceiveStateSnapshot(pkg);
                        return;
                    case Reply.TxAcked:
                        FinishPaymentRecovery(token);
                        return;
                    case Reply.TxNotCommitted:
                        {
                            if (_paymentJournal == null || _paymentJournal.Token != token)
                            {
                                return;
                            }

                            _mailDispatches.Remove(token);
                            bool refunded = RefundPayment(token);
                            if (token == _shopkeeperToken) FinishShopkeeperRequest(refunded ? "Payment returned." : "Recovery incomplete.");
                            FinishSettlement(token, false);
                            if (token == _commissionDepositToken)
                            {
                                _commissionDepositToken = 0;
                            }

                            CancelMailCheckout(token);
                            CartPurchaseError(token);
                            BuyFeedback(refunded ? "Uncommitted transaction recovered; payment returned." : "Recovery incomplete. Contact the server admin.", !refunded);
                            _menuUpdatePending = true;
                            return;
                        }
                    case Reply.Unchanged:
                        return;

                    case Reply.Revision:
                        {
                            int announced = pkg.ReadInt();
                            if (RevisionOrder.IsNewer(announced, _clientRevision) &&
                                RevisionOrder.IsNewer(announced, _highestAnnouncedRevision))
                            {
                                _highestAnnouncedRevision = announced;
                                _nextNetworkSync = 0f;
                            }
                            return;
                        }
                    case Reply.StockRefreshNotice:
                        {
                            long nextRefresh = pkg.ReadLong();
                            if (nextRefresh > _lastStockNoticeEpoch)
                            {
                                _lastStockNoticeEpoch = nextRefresh;
                                PushNotice(Notice.OrdersRefreshed,
                                    "New bounties are available from all merchants.", 5f);
                            }
                            // Save() already tells clients to request fresh data.
                            return;
                        }
                    case Reply.MerchantNotice:
                        {
                            string merchant = pkg.ReadString();
                            int tier = pkg.ReadInt();
                            PushNotice(Notice.MerchantUpgraded, merchant + " has reached Tier " + ToRoman(tier), 6f);
                            _nextNetworkSync = 0f;
                            return;
                        }
                    case Reply.ContractChanged:
                        {
                            _mailDispatches.Remove(token);
                            if (token == _commissionDepositToken)
                            {
                                _commissionDepositToken = 0;
                            }

                            string merchant = pkg.ReadString();
                            bool refunded = RefundPayment(token);
                            FinishSettlement(token, false);
                            if (_navigation.IsCommerce && _merchant == merchant)
                            {
                                _navigation.Set(MenuDialog.Settlement, false);
                                _confirmedContract = null;
                                _confirmedAmounts = null;
                                _staleOfferRefundFailed = !refunded;
                                _navigation.Set(MenuDialog.StaleOffer, true);
                                _tradeMessage = null;
                                _menuUpdatePending = true;
                            }
                            else if (!refunded)
                            {
                                Log.LogError("Bounty refund failed; contact the server admin.");
                            }

                            _nextNetworkSync = 0f;
                            return;
                        }
                    case Reply.Error:
                        {
                            if (token == _commissionDepositToken)
                            {
                                _commissionDepositToken = 0;
                            }

                            string reason = pkg.ReadString();
                            ErrorCode error = (ErrorCode)pkg.ReadInt();
                            if (token != 0 && token == _placementToken)
                            {
                                RejectShopkeeperPlacement(reason);
                                return;
                            }
                            if (token == _shopkeeperToken && (_paymentJournal == null || _paymentJournal.Token != token))
                            {
                                FinishShopkeeperRequest(reason);
                                return;
                            }
                            if (token == _mailQuoteToken || token == _mailClaimToken)
                            {
                                _mailQuoteToken = _mailClaimToken = 0;
                                _mailDiscardPending = false;
                                _mailMessage = reason;
                            }
                            CancelMailCheckout(token);
                            if (token == _resetRequestToken && token != 0L)
                            {
                                _resetRequestToken = 0L;
                                ReportAdminReset("Merchant reset rejected: " + reason);
                                return;
                            }
                            if (_paymentJournal != null && _paymentJournal.Token == token && _paymentJournal.Status == PaymentStage.Paid)
                            {
                                _nextPaymentRecovery = 0f; // A generic connection error does not prove that payment was uncommitted.
                            }

                            else if (_paymentJournal == null || _paymentJournal.Token != token)
                            {
                                _mailDispatches.Remove(token);
                                FinishSettlement(token, false);
                            }
                            _tradeMessage = reason;
                            _nextNetworkSync = 0f;
                            _menuUpdatePending = true;
                            if (_paymentJournal == null || _paymentJournal.Token != token || _paymentJournal.Status != PaymentStage.Paid)
                                CartPurchaseError(token);
                            if (State != null || error != ErrorCode.WaitingForCharacter)
                            {
                                BuyFeedback(reason);
                            }

                            return;
                        }
                    case Reply.Prepared:
                        {
                            Request kind = Protocol.ReadRequest(pkg.ReadInt());
                            Packet.ReadAmounts(pkg, out var items, out var amounts, TransferLimits.MaximumItemTypes, int.MaxValue);
                            if (kind == Request.Shopkeeper)
                            {
                                if (token != _shopkeeperToken || !MatchesShopkeeperPayment(items, amounts))
                                {
                                    SendCommit(Request.Abort, token);
                                    if (token == _shopkeeperToken) FinishShopkeeperRequest("Merchant quote changed.");
                                    return;
                                }
                                if ((_paymentJournal == null || _paymentJournal.Token != token) && !CanReceivePendingShopkeeperOutput())
                                {
                                    SendCommit(Request.Abort, token);
                                    FinishShopkeeperRequest(InventorySpaceMessage);
                                    return;
                                }
                                if (!PreparePayment(token, items, amounts, true))
                                {
                                    if (_paymentBlocked) FinishShopkeeperRequest("Payment recovery requires attention.");
                                    else if (_paymentJournal == null || _paymentJournal.Token != token) FinishShopkeeperRequest("Payment unavailable.");
                                }
                                return;
                            }
                            if (kind == Request.Trade && token != _settlementToken && (_paymentJournal == null || _paymentJournal.Token != token))
                            {
                                SendCommit(Request.Abort, token);
                                return;
                            }
                            if (kind == Request.MailCart)
                            {
                                if (token != _mailCartToken || !MatchesPurchasePayment(items, amounts, (long)_cartTotal + _mailFee))
                                {
                                    SendCommit(Request.Abort, token);
                                    CancelMailCheckout(_mailCartToken);
                                    BuyFeedback("Postal price changed. Review purchase.");
                                    return;
                                }
                            }
                            if (kind == Request.BuyCart)
                            {
                                bool quoted = _cartAwaiting && token == _cartRequestToken && _cartOrders.Count > 0;
                                if (!quoted || !MatchesCartPayment(items, amounts))
                                {
                                    SendCommit(Request.Abort, token);
                                    BuyFeedback("Server price changed. Review purchase.");
                                    CartPurchaseError(token);
                                    _nextNetworkSync = 0f;
                                    return;
                                }
                            }
                            // Old single-item receipts can still be recovered, but new checkout uses BuyCart.
                            if (kind == Request.Buy)
                            {
                                SendCommit(Request.Abort, token);
                                return;
                            }
                            if ((_paymentJournal == null || _paymentJournal.Token != token) &&
                                ((kind == Request.BuyCart && !CanFitDirectCart(_cartOrders, items.Length == 0)) ||
                                 (kind == Request.Trade && _submittedBounty != null && !CanFitRewards(BountyOffer.AllRewards(_submittedBounty)))))
                            {
                                SendCommit(Request.Abort, token);
                                BuyFeedback(InventorySpaceMessage);
                                CartPurchaseError(token);
                                FinishSettlement(token, false);
                                _menuUpdatePending = true;
                                return;
                            }
                            if (!PreparePayment(token, items, amounts, merchantCart: kind == Request.BuyCart))
                            {
                                if (_paymentJournal == null || _paymentJournal.Token != token)
                                {
                                    FinishSettlement(token, false);
                                }

                                CancelMailCheckout(token);
                                if (token == _commissionDepositToken)
                                {
                                    _commissionDepositToken = 0;
                                }

                                _menuUpdatePending = true;
                                CartPurchaseError(token);
                            }
                            return;
                        }
                    case Reply.UpgradesReset:
                        if (token == _resetRequestToken && token != 0L)
                        {
                            _resetRequestToken = 0L;
                            RefreshAfterMerchantReset();
                            ReportAdminReset("All merchant upgrades reset to Tier I.");
                        }
                        _menuUpdatePending = true;
                        _nextNetworkSync = 0f;
                        return;
                    case Reply.Upgraded:
                        pkg.ReadString();
                        _tradeMessage = null;
                        _nextNetworkSync = 0f;
                        _menuUpdatePending = true;
                        return;
                    case Reply.Completed:
                        {
                            Request kind = Protocol.ReadRequest(pkg.ReadInt());
                            string merchant = pkg.ReadString();
                            string prefab = pkg.ReadString();
                            int count = pkg.ReadInt(), coins = pkg.ReadInt();
                            Packet.ReadAmounts(pkg, out var items, out var amounts,
                                kind == Request.BuyCart ? TransferLimits.MaximumMerchantCartTypes : TransferLimits.MaximumItemTypes);
                            ShopkeeperSale[] sales = null;
                            long previouslyCollected = 0;
                            int remainingCoins = 0;
                            if (kind == Request.Shopkeeper && pkg.GetPos() < pkg.Size())
                            {
                                previouslyCollected = pkg.ReadLong();
                                remainingCoins = pkg.ReadInt();
                                sales = ReadShopkeeperSales(pkg);
                            }
                            if (kind == Request.Shopkeeper && _paymentJournal != null &&
                                _paymentJournal.Token == token && _paymentJournal.Status == PaymentStage.Paid &&
                                !CanReceiveShopkeeper(items, amounts))
                            {
                                if (token == _shopkeeperToken) FinishShopkeeperRequest("Free inventory space to receive your items.");
                                return;
                            }
                            if (kind == Request.BuyCart && _paymentJournal != null &&
                                _paymentJournal.Token == token && _paymentJournal.Status == PaymentStage.Paid)
                            {
                                int paid = _paymentJournal.Amounts.Length == 0 ? 0 : _paymentJournal.Amounts[0];
                                if (!_paymentJournal.MerchantCart || coins != paid || !ValidCartOutcome(items, amounts) ||
                                    (_cartAwaiting && token == _cartRequestToken &&
                                    (!items.SequenceEqual(_cartOrders.Select(o => o.Listing.Prefab)) ||
                                     !amounts.SequenceEqual(_cartOrders.Select(o => o.Quantity)) ||
                                     _cartOrders.Any(o => o.Listing.Merchant != merchant))))
                                {
                                    _paymentBlocked = true;
                                    BuyFeedback("Cart receipt mismatch. Recovery requires attention.");
                                    CartPurchaseError(token);
                                    return;
                                }
                                if (!CanDeliverCart(items)) return;
                            }
                            if (_paymentJournal?.Token == token && _paymentJournal.MerchantCart && kind != Request.BuyCart)
                            {
                                _paymentBlocked = true;
                                CartPurchaseError(token);
                                return;
                            }
                            if (!BeginPaymentOutcome(token))
                            {
                                return;
                            }

                            bool payoutSucceeded = true;
                            if (kind == Request.Shopkeeper)
                            {
                                payoutSucceeded = DeliverShopkeeperItems(items, amounts);
                                CompletePaymentOutcome(token, payoutSucceeded, items.Length > 0);
                                if (token == _shopkeeperToken)
                                    FinishShopkeeperRequest(payoutSucceeded && !_paymentBlocked ? "" : "Delivery recovery requires attention.");
                                if (sales != null && payoutSucceeded && !_paymentBlocked)
                                    ShowShopkeeperCollectionReceipt(merchant, sales, coins, previouslyCollected, remainingCoins);
                                _nextNetworkSync = 0f;
                                return;
                            }
                            else if (kind == Request.BuyCart)
                            {
                                try { payoutSucceeded = DeliverCart(items, amounts); }
                                catch (Exception ex)
                                {
                                    payoutSucceeded = false;
                                    Log.LogError("Cart delivery interrupted: " + ex);
                                }
                                CompletePaymentOutcome(token, payoutSucceeded);
                                if (payoutSucceeded && !_paymentBlocked)
                                {
                                    if (_cartAwaiting && token == _cartRequestToken) FinishCartPurchase();
                                    else BuyFeedback("Cart purchase complete.", false);
                                }
                                else
                                {
                                    CartPurchaseError(token);
                                    BuyFeedback("Cart delivery recovery requires attention. Do not retry.");
                                }
                            }
                            else if (kind == Request.Buy)
                            {
                                bool delivered = DeliverReward(Player.m_localPlayer, prefab, count);
                                if (!delivered)
                                {
                                    Log.LogError(string.Format("Could not deliver purchased item {0}. Contact the server admin.", prefab));
                                }
                                else
                                {
                                    BuyFeedback("Purchased " + count + " x " + ItemLabel(prefab) + " for " + coins + " Coins.", false);
                                }

                                payoutSucceeded = delivered;
                                CompletePaymentOutcome(token, delivered);
                            }
                            else if (kind == Request.Trade)
                            {
                                FinishSettlement(token, true);
                                _confirmedContract = null;
                                _menuUpdatePending = true;
                                payoutSucceeded = DeliverTransactionRewards(Player.m_localPlayer,
                                    new[] { new RewardItemSpec { Prefab = Prefabs.Coins, Amount = coins } }
                                        .Concat(items.Select((name, i) => new RewardItemSpec { Prefab = name, Amount = amounts[i] })),
                                    "Could not deliver bounty reward {0}.");
                                _tradeMessage = null;
                            }
                            else if (kind == Request.DepositCommission || kind == Request.AdjustUpgrade)
                            {
                                bool bounty = kind == Request.DepositCommission;
                                if (bounty)
                                {
                                    _commissionDepositToken = 0;
                                }

                                payoutSucceeded = DeliverTransactionRewards(Player.m_localPlayer,
                                    items.Select((name, i) => new RewardItemSpec { Prefab = name, Amount = amounts[i] }),
                                    bounty ? "Could not return bounty item {0}." : "Could not return merchant contribution {0}.");
                                if (bounty)
                                {
                                    _buyFeedback = null;
                                }

                                _tradeMessage = null;
                                _menuUpdatePending = true;
                            }
                            if (kind != Request.Buy && kind != Request.BuyCart)
                            {
                                CompletePaymentOutcome(token, payoutSucceeded);
                            }

                            if (payoutSucceeded)
                            {
                                CompleteMailDispatch(token);
                            }

                            _nextNetworkSync = 0f;
                            return;
                        }
                }
            }
            catch (Exception ex)
            {
                if (status == Reply.State)
                {
                    _forceSnapshot = true;
                    _nextNetworkSync = Time.unscaledTime + SyncRetrySeconds;
                }
                Log.LogError(string.Format("Could not process the merchant response: {0}", ex));
            }
        }
    }
}
