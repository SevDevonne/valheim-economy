using System;
using System.Collections.Generic;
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
                Request action = Protocol.ReadRequest(pkg.ReadString());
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
                if (length < 0 || length > (action == Request.MailAck || action == Request.MailDiscard ? MaximumParcels * TransferLimits.MaximumItemTypes : action == Request.MailCart ? 2 * TransferLimits.MaximumItemTypes : TransferLimits.MaximumItemTypes))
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
                    Reject(sender, token, "Economy change could not be saved. No change committed.");
                    return;
                }
                bool sync = action == Request.Sync || action == Request.Check;
                bool wasAdmin = ServerAllowsAdminTest(peer);
                // Refresh the admin opt-in for each transaction, not just during sync.
                if (pkg.ReadBool())
                {
                    bool newlyRequested = _serverAdminRequested.Add(sender);
                    if (newlyRequested && !ServerAllowsAdminTest(peer))
                    {
                        Log.LogWarning("RemoveRestrictions requested by a peer not on the server admin list. Normal mail delivery applies.");
                    }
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
                        Reject(sender, token, "Economy change could not be saved. No change committed.");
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
                if (!MerchantIdentity.TryParse(merchant, out _) && action != Request.Commit && action != Request.Abort && action != Request.ResetUpgrades)
                {
                    Reject(sender, token, "Unknown merchant.");
                    return;
                }
                if (action == Request.ViewBounty)
                {
                    // A bounty may be viewed either at its trader or through an unlocked mailbox.
                    if (!MerchantAccess.CanInteract(peer, merchant, Request.ViewBounty) &&
                        !(Tuning.Progression.HasRemoteTrading(State.Tier(merchant)) && MailLocations.TryPeerPosition(peer, out var mailboxOrigin) &&
                          MailLocations.NearMailbox(mailboxOrigin, out _)))
                    {
                        return;
                    }

                    if (!isAdmin && State.MarkMarketViewed(merchant, player, prefab, DateTime.UtcNow.Ticks))
                    {
                        Save();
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
                if (action == Request.MailQuote)
                {
                    if (!MailLocations.TryPeerPosition(peer, out var origin))
                    {
                        Reject(sender, token, "Economy: waiting for player character initialization.", ErrorCode.WaitingForCharacter);
                        return;
                    }
                    string failure = QuotePostage(merchant, origin, out float km, out int fee, isAdmin);
                    if (failure != null)
                    {
                        Reject(sender, token, failure);
                        return;
                    }
                    Respond(sender, Reply.MailQuote, token, p => { p.Write(merchant); p.Write(km.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); p.Write(fee); });
                    return;
                }
                if (action == Request.MailDiscard)
                {
                    if (!MailLocations.TryPeerPosition(peer, out var origin) || !MailLocations.NearMailbox(origin, out _) || !TryDiscardMail(player, prefab.Split('|'), amounts))
                    {
                        Reject(sender, token, "Mail changed or collection is pending. Review the mailbox.");
                        return;
                    }
                    SendState(sender, token);
                    Respond(sender, Reply.MailDiscarded, token);
                    return;
                }
                if (action == Request.MailClaim)
                {
                    if (!MailLocations.TryPeerPosition(peer, out var origin) || !MailLocations.NearMailbox(origin, out _) || !TryBeginMailClaim(player, prefab, out var claim))
                    {
                        Reject(sender, token, "No collectible mail. Retry the previous selection or Select All; missing mods may also block collection.");
                        return;
                    }
                    Respond(sender, Reply.MailOffer, token, p =>
                    {
                        p.Write(claim.Id);
                        Packet.WriteAmounts(p, claim.Items.Select(x => x.Prefab).ToArray(), claim.Items.Select(x => x.Amount).ToArray());
                    });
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
                    if (!MailLocations.TryPeerPosition(peer, out var position))
                    {
                        Reject(sender, token, "Economy: waiting for player character initialization.", ErrorCode.WaitingForCharacter);
                        return;
                    }
                    string failure = MailLocations.CheckAccess(State, merchant, position, out _, out _, isAdmin);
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
                    Reject(sender, token, "Economy change could not be saved. No change committed.");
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
                if (action == Request.MailCart)
                {
                    if (!TryMailCart(merchant, player, prefab.Split('|'), amounts, postage, isAdmin, out var orders, out int total))
                    {
                        Reject(sender, token, "Cart or stock changed. Review purchase.");
                        return;
                    }
                    tx.Coins = total;
                    tx.Cart = orders;
                    tx.StockEpoch = State.NextGlobalOfferRefreshUtcTicks;
                    ReserveMailCart(orders);
                }
                else if (action == Request.Buy)
                {
                    int tier = State.Tier(merchant);
                    BuyListing listing = MerchantBuyCatalog.Find(merchant, prefab);
                    if (listing == null || count <= 0 || count > TransferLimits.MaximumCartQuantity || !MerchantBuyCatalog.IsRegistered(listing) || listing.BaseStock <= 0 ||
                        !MerchantBuyCatalog.IsUnlocked(listing, tier, State))
                    {
                        Reject(sender, token, "Item unavailable.");
                        return;
                    }
                    if (ItemRequestedByActiveCommission(merchant, player, prefab, isAdmin))
                    {
                        Reject(sender, token, "Requested by your current bounty. Temporarily unavailable.");
                        return;
                    }
                    int stock = State.Stock(merchant, prefab, listing.BaseStock);
                    if (count > stock)
                    {
                        Reject(sender, token, "OUT OF STOCK.");
                        return;
                    }
                    int unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, tier, State);
                    if (amounts.Length != 1 || amounts[0] != unit)
                    {
                        Reject(sender, token, "Prices changed. Review your cart.");
                        return;
                    }
                    long price = (long)unit * count;
                    if (price <= 0 || price > int.MaxValue)
                    {
                        Reject(sender, token, "Invalid price.");
                        return;
                    }
                    tx.Prefab = prefab;
                    tx.Quantity = count;
                    tx.Coins = (int)price;
                    tx.StockEpoch = State.NextGlobalOfferRefreshUtcTicks;
                    tx.Items = new[] { Prefabs.Coins };
                    tx.Amounts = new[] { (int)price };
                    State.SetStock(merchant, prefab, stock - count);
                }
                else if (action == Request.DepositCommission || action == Request.Trade)
                {
                    var assignment = ActivePurchaseCommission(merchant, player, DateTime.UtcNow.Ticks, isAdmin);
                    var contract = BountyCatalog.FromAssignment(assignment);
                    if (!BountyOffer.Matches(contract, prefab) || (action == Request.DepositCommission
                        ? !BountyValidation.CanAdjustDeposit(assignment, contract, amounts, isAdmin)
                        : !BountyValidation.HasExactPayment(assignment, contract, amounts) || amounts.Any(n => n != 0)))
                    {
                        RejectChangedCommission(sender, token, merchant);
                        return;
                    }
                    tx.ContractFingerprint = prefab;
                    tx.Items = contract.Items.Select(i => i.Prefab).ToArray();
                    tx.Amounts = amounts;
                    tx.Free = isAdmin;
                }
                else if (action == Request.AdjustUpgrade)
                {
                    var m = State.FindMerchant(merchant);
                    string[] names = prefab.Split('|');
                    if (!UpgradeContributions.Validate(State, m, player, count, names, amounts, isAdmin))
                    {
                        Reject(sender, token, "Invalid or stale contribution selection.");
                        return;
                    }
                    tx.Tier = count;
                    tx.Items = names;
                    tx.Amounts = amounts;
                    tx.Free = isAdmin;
                }
                else if (action == Request.Upgrade)
                {
                    MerchantState state = State.FindMerchant(merchant);
                    if (count != state.Level + 1 || state.ConstructionEndsUtcTicks > 0)
                    {
                        Reject(sender, token, "Merchant development changed. Review the current upgrade.");
                        return;
                    }
                    if (state.Level >= Progression.MaximumTier || state.Level + 1 > HighestUnlockedTier(isAdmin) ||
                        !MerchantUpgradeCatalog.HasRequiredMaterials(State, state))
                    {
                        Reject(sender, token, "Upgrade prerequisites not met.");
                        return;
                    }
                    if (!TryPersist(() => State.StartUpgrade(state, count, player, peer.m_playerName,
                        isAdmin, BuildMinutes.Value, DateTime.UtcNow.Ticks)))
                    {
                        Reject(sender, token, "Economy change could not be saved. No change committed.");
                        return;
                    }
                    Respond(sender, Reply.Upgraded, token, p => p.Write(merchant));
                    return;
                }
                else
                {
                    Reject(sender, token, "Unknown request.");
                    return;
                }
                tx.Postage = postage;
                tx.ViaMailbox = viaMailbox;
                tx.Expires = DateTime.UtcNow.AddSeconds(30).Ticks;
                if (tx.Kind == Request.Buy || tx.Kind == Request.MailCart)
                {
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
                    p.Write(Protocol.Name(tx.Kind));
                    if (tx.Postage > 0 || tx.Kind == Request.MailCart)
                    {
                        TransactionPayment(tx, out var names, out var payment);
                        Packet.WriteAmounts(p, names, payment);
                    }
                    else if (tx.Kind == Request.AdjustUpgrade || tx.Kind == Request.DepositCommission || tx.Kind == Request.Trade)
                    {
                        Packet.WriteAmounts(p, tx.Free ? System.Array.Empty<string>() : tx.Items.Where((name, i) => tx.Amounts[i] > 0).ToArray(),
                            tx.Free ? System.Array.Empty<int>() : tx.Amounts.Where(n => n > 0).ToArray());
                    }
                    else
                    {
                        Packet.WriteAmounts(p, tx.Free ? System.Array.Empty<string>() : tx.Items, tx.Free ? System.Array.Empty<int>() : tx.Amounts);
                    }
                });
            }
            catch (Exception ex) { Log.LogError(string.Format("[ECON-NET] Merchant request failed: {0}", ex)); }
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
                status = Protocol.ReadReply(pkg.ReadString());
                long token = pkg.ReadLong();
                if (status == Reply.State)
                {
                    long world = pkg.ReadLong();
                    int version = pkg.ReadInt();
                    bool adminTestAllowed = pkg.ReadBool();
                    if (world != WorldUid)
                    {
                        Log.LogWarning(string.Format("[ECON-NET] State world mismatch: server={0}, local={1}", world, WorldUid));
                        return;
                    }
                    if (State != null && RevisionOrder.IsNewer(_clientRevision, version))
                    {
                        return;
                    }

                    // Parse every section before replacing the current client data.

                    string xml = System.Text.Encoding.UTF8.GetString(Utils.Decompress(pkg.ReadByteArray()));
                    EconomyState snapshot = WorldStorage.DeserializeSnapshot(xml);
                    if (snapshot.MarketTuning == null)
                    {

                        throw new System.FormatException("Server market settings are missing.");
                    }

                    snapshot.MarketTuning.Validate();
                    var listings = MerchantBuyCatalog.ReadSnapshot(pkg);
                    pkg.ReadBool(); // Legacy world-key setting field.
                    var parcels = ReadMailDeadlines(pkg);

                    int previousReset = State == null ? -1 : State.MerchantResetSerial;
                    MerchantBuyCatalog.ApplySnapshot(listings);
                    snapshot.Normalize();
                    ApplyMailSnapshot(parcels);
                    World.Accept(snapshot);
                    _clientRevision = version;
                    _nativeStatePending = true;
                    _forceSnapshot = false;
                    if (!RevisionOrder.IsNewer(_highestAnnouncedRevision, version))
                    {
                        _highestAnnouncedRevision = version;
                    }

                    _nextNetworkSync = RevisionOrder.IsNewer(_highestAnnouncedRevision, version) ? 0f :
                        Time.unscaledTime + (RestrictionsRequested && !adminTestAllowed ? SyncRetrySeconds : SyncCheckSeconds);
                    if (_remoteAdminTestAllowed != adminTestAllowed)
                    {
                        _nativeDirty = true;
                    }

                    _remoteAdminTestAllowed = adminTestAllowed;
                    if (previousReset >= 0 && previousReset != State.MerchantResetSerial)
                    {
                        RefreshAfterMerchantReset();
                    }

                    if (!GalleryActive && _navigation.IsTrading && !_navigation.Has(MenuDialog.Settlement))
                    {
                        _contract = CurrentContract();
                    }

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
                        {
                            EnterMailMerchant(merchant, km, fee);
                        }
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
                    {
                        return;
                    }

                    _mailDispatches.Remove(token);
                    bool refunded = RefundPayment(token);
                    FinishSettlement(token, false);
                    if (token == _commissionDepositToken)
                    {
                        _commissionDepositToken = 0;
                    }

                    CancelMailCheckout(token);
                    CartPurchaseError(token);
                    BuyFeedback(refunded ? "Uncommitted transaction recovered; payment returned." : "Recovery incomplete. Contact the server admin.", !refunded);
                    _nativeDirty = true;
                    return;
                }
                if (status == Reply.MailSent)
                {
                    if (!BeginPaymentOutcome(token))
                    {
                        return;
                    }

                    CompletePaymentOutcome(token, true);
                    CompleteMailDispatch(token);
                    if (token == _mailCartToken)
                    {
                        FinishMailCheckout();
                    }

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
                    {
                        return;
                    }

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
                {
                    return;
                }

                if (status == Reply.Revision)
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
                if (status == Reply.StockRefreshNotice)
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
                if (status == Reply.MerchantNotice)
                {
                    string merchant = pkg.ReadString();
                    int tier = pkg.ReadInt();
                    PushNotice(Notice.MerchantUpgraded, merchant + " has reached Tier " + ToRoman(tier), 6f);
                    _nextNetworkSync = 0f;
                    return;
                }
                if (status == Reply.ContractChanged)
                {
                    _mailDispatches.Remove(token);
                    if (token == _commissionDepositToken)
                    {
                        _commissionDepositToken = 0;
                    }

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
                    {
                        Log.LogError("Bounty refund failed; contact the server admin.");
                    }

                    _nextNetworkSync = 0f;
                    return;
                }
                if (status == Reply.Error)
                {
                    if (token == _commissionDepositToken)
                    {
                        _commissionDepositToken = 0;
                    }

                    string reason = pkg.ReadString();
                    ErrorCode error = (ErrorCode)pkg.ReadInt();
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
                    _nativeDirty = true;
                    CartPurchaseError(token);
                    if (State != null || error != ErrorCode.WaitingForCharacter)
                    {
                        BuyFeedback(reason);
                    }
                    else if (token <= 3L || token % 12L == 0L)
                    {
                        Log.LogWarning(string.Format("[ECON-NET] {0}", reason));
                    }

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
                            CancelMailCheckout(_mailCartToken);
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
                        {
                            FinishSettlement(token, false);
                        }

                        CancelMailCheckout(token);
                        if (token == _commissionDepositToken)
                        {
                            _commissionDepositToken = 0;
                        }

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
                    {
                        return;
                    }

                    bool payoutSucceeded = true;
                    if (kind == Request.Buy)
                    {
                        bool delivered = DeliverReward(Player.m_localPlayer, prefab, count);
                        if (!delivered)
                        {
                            Log.LogError(string.Format("PURCHASE AWARD FAILURE: {0}; admin intervention required.", prefab));
                        }
                        else
                        {
                            BuyFeedback("Purchased " + count + " x " + ItemLabel(prefab) + " for " + coins + " Coins.", false);
                        }

                        payoutSucceeded = delivered;
                        CompletePaymentOutcome(token, delivered);
                        CartPurchaseComplete(token, prefab, delivered);
                    }
                    else if (kind == Request.Trade)
                    {
                        FinishSettlement(token, true);
                        _confirmedContract = null;
                        _nativeDirty = true;
                        payoutSucceeded = DeliverTransactionRewards(Player.m_localPlayer,
                            new[] { new RewardItemSpec { Prefab = Prefabs.Coins, Amount = coins } }
                                .Concat(items.Select((name, i) => new RewardItemSpec { Prefab = name, Amount = amounts[i] })),
                            "BOUNTY AWARD FAILURE: {0}");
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
                            bounty ? "BOUNTY WITHDRAWAL DELIVERY FAILURE: {0}" : "WITHDRAWAL DELIVERY FAILURE: {0}");
                        if (bounty)
                        {
                            _buyFeedback = null;
                        }

                        _tradeMessage = null;
                        _nativeDirty = true;
                    }
                    if (kind != Request.Buy)
                    {
                        CompletePaymentOutcome(token, payoutSucceeded);
                    }

                    if (payoutSucceeded)
                    {
                        CompleteMailDispatch(token);
                    }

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
                Log.LogError(string.Format("Merchant reply error: {0}", ex));
            }
        }
        private static bool DeliverTransactionRewards(Player player, IEnumerable<RewardItemSpec> rewards, string failure)
        {
            bool delivered = true;
            foreach (var reward in rewards)
            {

                if (reward.Amount > 0 && !DeliverReward(player, reward))
                {
                    delivered = false;
                    Log.LogError(string.Format(failure, reward.Prefab));
                }
            }

            return delivered;
        }

        private void CancelMailCheckout(long token)
        {
            if (token != _mailCartToken)
            {
                return;
            }

            _mailCartToken = 0;
            StopCartCheckout();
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
            var amounts = _contract.Items.Select(i => BountyValidation.Outstanding(i, assignment)).ToArray();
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
