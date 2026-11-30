using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        /// <summary>
        /// Validates and dispatches requests on the authoritative server.
        /// </summary>
        private void ReceiveMerchantRequest(long sender, ZPackage pkg)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || pkg == null ||
                pkg.Size() > TransferLimits.MaximumRequestBytes)
                return;
            ZNetPeer peer = ZNet.instance.GetPeer(sender);
            // Dropped requests must not be mistaken for an authoritative payment rejection.
            if (peer == null || !_requestLimiter.Allow(sender, DateTime.UtcNow.Ticks))
                return;
            try
            {
                Request action = Protocol.ReadRequest(pkg.ReadString());
                long token = pkg.ReadLong();
                if (action == Request.Unknown)
                {
                    Reject(sender, token, Rejection.UnknownRequest);
                    return;
                }
                if (!World.IsHost(WorldUid))
                {
                    if (action == Request.Sync || action == Request.ResetUpgrades)
                        Reject(sender, token, Rejection.EconomyLoading);
                    return;
                }
                string merchant = pkg.ReadString();
                string prefab = pkg.ReadString();
                int count = pkg.ReadInt();
                int length = pkg.ReadInt();
                if (length < 0 || length > (action == Request.MailAck || action == Request.MailDiscard ? MaximumParcels * TransferLimits.MaximumItemTypes : action == Request.MailCart ? 2 * TransferLimits.MaximumItemTypes : TransferLimits.MaximumItemTypes))
                    throw Errors.Data(Failure.InvalidSubmissionSize);
                var amounts = new int[length];
                for (int i = 0; i < length; i++)
                    amounts[i] = pkg.ReadInt();
                long player = ResolvePeerPlayerID(peer);
                if (player <= 0L)
                {
                    // Character initialization can legitimately lag the connection. Reply to the client, but do not flood the server log for every retry.
                    Reject(sender, token, Rejection.WaitingForCharacter);
                    return;
                }
                // Cache the verified player ID for subsequent requests in this session.
                peer.m_playerID = player;
                if (World.SavePending && !Save())
                {
                    Reject(sender, token, Rejection.SaveFailed);
                    return;
                }
                bool sync = action == Request.Sync || action == Request.Check;
                bool wasAdmin = ServerAllowsAdminTest(peer);
                // Refresh the opt-in at the transaction boundary, not just on periodic sync.
                bool? requested = pkg.GetPos() < pkg.Size() ? (bool?)pkg.ReadBool() :
                    sync ? (bool?)(Protocol.ReadAdminPreference(merchant)) : null;
                if (requested == true)
                {
                    bool newlyRequested = _serverAdminRequested.Add(sender);
                    if (newlyRequested && !ServerAllowsAdminTest(peer))
                        Log.LogWarning(Diagnostics.Message(Diagnostic.AdminModeUnauthorized));
                }
                else if (requested == false)
                    _serverAdminRequested.Remove(sender);
                bool isAdmin = ServerAllowsAdminTest(peer);
                bool adminChanged = wasAdmin != isAdmin;
                if (sync)
                {
                    if (BountyOffers.Ensure(State, player, ContractCooldownMinutes.Value) && !Save())
                    {
                        Reject(sender, token, Rejection.SaveFailed);
                        return;
                    }
                    if (action == Request.Check && count == World.Revision && !adminChanged)
                        Respond(sender, Reply.Unchanged, token);
                    else
                        SendState(sender, token);
                    return;
                }
                if (adminChanged)
                    SendState(sender, token);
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
                    Reject(sender, token, Rejection.UnknownMerchant);
                    return;
                }
                if (action == Request.ViewBounty)
                {
                    // A bounty may be viewed either at its trader or through an unlocked mailbox.
                    if (!MerchantAccess.CanInteract(peer, merchant, Request.ViewBounty) &&
                        !(Tuning.Progression.HasRemoteTrading(State.Tier(merchant)) && MailLocations.TryPeerPosition(peer, out var mailboxOrigin) &&
                          MailLocations.NearMailbox(mailboxOrigin, out _)))
                        return;
                    if (!isAdmin && State.MarkMarketViewed(merchant, player, prefab, DateTime.UtcNow.Ticks))
                        Save();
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
                        Reject(sender, token, Rejection.MailAcknowledgementFailed);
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
                    Reject(sender, token, Rejection.TransactionPending);
                    return;
                }
                if (action == Request.ResetUpgrades)
                {
                    if (!ServerAllowsAdminTest(peer))
                    {
                        Reject(sender, token, Rejection.Unauthorized);
                        return;
                    }
                    if (_pending.Count > 0)
                    {
                        Reject(sender, token, Rejection.ResetTransactionsPending);
                        return;
                    }
                    if (!TryPersist(State.ResetMerchantUpgrades))
                    {
                        Reject(sender, token, Rejection.ResetSaveFailed);
                        return;
                    }
                    if (BountyOffers.Ensure(State, player, ContractCooldownMinutes.Value))
                        Save();
                    Respond(sender, Reply.UpgradesReset, token);
                    SendState(sender, token);
                    return;
                }
                if (action == Request.MailQuote)
                {
                    if (!MailLocations.TryPeerPosition(peer, out var origin))
                    {
                        Reject(sender, token, Rejection.WaitingForCharacter);
                        return;
                    }
                    Rejection? failure = QuotePostage(merchant, origin, out float km, out int fee);
                    if (failure.HasValue)
                    {
                        Reject(sender, token, failure.Value);
                        return;
                    }
                    Respond(sender, Reply.MailQuote, token, p => { p.Write(merchant); p.Write(km.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); p.Write(fee); });
                    return;
                }
                if (action == Request.MailDiscard)
                {
                    if (!MailLocations.TryPeerPosition(peer, out var origin) || !MailLocations.NearMailbox(origin, out _) || !TryDiscardMail(player, prefab.Split('|'), amounts))
                    {
                        Reject(sender, token, Rejection.MailChanged);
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
                        Reject(sender, token, Rejection.NoCollectibleMail);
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
                    Reject(sender, token, Rejection.MerchantTooFar);
                    return;
                }
                bool postal = Protocol.IsPostal(action);
                bool viaMailbox = action == Request.MailDepositCommission;
                if (viaMailbox)
                {
                    Rejection? failure = MailLocations.CheckAccess(State, merchant, peer);
                    if (failure.HasValue)
                    {
                        Reject(sender, token, failure.Value);
                        return;
                    }
                }
                int postage = 0;
                if (postal && (!ValidatePostalRequest(peer, merchant, count, out postage) || !CanQueueMail(player)))
                {
                    Reject(sender, token, Rejection.MailQuoteChanged);
                    return;
                }
                if (action == Request.MailDepositCommission)
                    action = Request.DepositCommission;
                if (action == Request.MailTrade)
                    action = Request.Trade;
                if (BountyOffers.Ensure(State, player, ContractCooldownMinutes.Value) && !Save())
                {
                    Reject(sender, token, Rejection.SaveFailed);
                    return;
                }
                PendingMerchantTransaction tx = null;
                if (action == Request.MailCart)
                {
                    if (!TryMailCart(merchant, player, prefab.Split('|'), amounts, postage, ServerAllowsAdminTest(peer), out var orders, out int total))
                    {
                        Reject(sender, token, Rejection.CartChanged);
                        return;
                    }
                    tx = new PendingMerchantTransaction
                    {
                        Kind = action,
                        Peer = sender,
                        Player = player,
                        Token = token,
                        Merchant = merchant,
                        Coins = total,
                        Cart = orders,
                        StockEpoch = State.NextGlobalOfferRefreshUtcTicks
                    };
                    ReserveMailCart(orders);
                }
                else if (action == Request.Buy)
                {
                    BuyListing listing = MerchantBuyCatalog.Find(merchant, prefab);
                    if (listing == null || count <= 0 || count > TransferLimits.MaximumCartQuantity || !MerchantBuyCatalog.IsRegistered(listing) || listing.BaseStock <= 0 ||
                        !MerchantBuyCatalog.IsUnlocked(listing, State.Tier(merchant), State))
                    {
                        Reject(sender, token, Rejection.ItemUnavailable);
                        return;
                    }
                    if (ItemRequestedByActiveCommission(merchant, player, prefab, ServerAllowsAdminTest(peer)))
                    {
                        Reject(sender, token, Rejection.BountyReserved);
                        return;
                    }
                    int stock = State.Stock(merchant, prefab, listing.BaseStock);
                    if (count > stock)
                    {
                        Reject(sender, token, Rejection.OutOfStock);
                        return;
                    }
                    int unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, State.Tier(merchant), State);
                    if (amounts.Length != 1 || amounts[0] != unit)
                    {
                        Reject(sender, token, Rejection.PricesChanged);
                        return;
                    }
                    long price = (long)unit * count;
                    if (price <= 0 || price > int.MaxValue)
                    {
                        Reject(sender, token, Rejection.InvalidPrice);
                        return;
                    }
                    tx = new PendingMerchantTransaction
                    {
                        Kind = Request.Buy,
                        Peer = sender,
                        Player = player,
                        Token = token,
                        Merchant = merchant,
                        Prefab = prefab,
                        Quantity = count,
                        Coins = (int)price,
                        StockEpoch = State.NextGlobalOfferRefreshUtcTicks,
                        Items = new[] { Prefabs.Coins },
                        Amounts = new[] { (int)price }
                    };
                    State.SetStock(merchant, prefab, stock - count);
                }
                else if (action == Request.DepositCommission)
                {
                    bool adminTest = ServerAllowsAdminTest(peer);
                    var assignment = ActivePurchaseCommission(merchant, player, DateTime.UtcNow.Ticks, adminTest);
                    var contract = BountyCatalog.FromAssignment(assignment);
                    if (!BountyOffer.Matches(contract, prefab) || !BountyValidation.CanAdjustDeposit(assignment, contract, amounts, adminTest))
                    {
                        RejectChangedCommission(sender, token, merchant);
                        return;
                    }
                    tx = new PendingMerchantTransaction
                    {
                        Kind = action,
                        Peer = sender,
                        Player = player,
                        Token = token,
                        Merchant = merchant,
                        ContractFingerprint = prefab,
                        Items = contract.Items.Select(i => i.Prefab).ToArray(),
                        Amounts = amounts,
                        Free = adminTest
                    };
                }
                else if (action == Request.Trade)
                {
                    bool adminTest = ServerAllowsAdminTest(peer);
                    AssignedContract assignment = ActivePurchaseCommission(merchant, player, DateTime.UtcNow.Ticks, adminTest);
                    BountySpec contract = BountyCatalog.FromAssignment(assignment);
                    if (!BountyOffer.Matches(contract, prefab) || !BountyValidation.HasExactPayment(assignment, contract, amounts) || amounts.Any(n => n != 0))
                    {
                        RejectChangedCommission(sender, token, merchant);
                        return;
                    }
                    tx = new PendingMerchantTransaction
                    {
                        Kind = Request.Trade,
                        Peer = sender,
                        Player = player,
                        Token = token,
                        Merchant = merchant,
                        ContractFingerprint = prefab,
                        Items = contract.Items.Select(i => i.Prefab).ToArray(),
                        Amounts = amounts,
                        Free = adminTest
                    };
                }
                else if (action == Request.Contribute)
                {
                    MerchantState state = State.Get(merchant);
                    var required = MerchantUpgradeCatalog.ForLevel(state.Level);
                    if (state.Level >= Progression.MaximumTier || state.ConstructionEndsUtcTicks > 0 || amounts.Length != required.Length)
                    {
                        Reject(sender, token, Rejection.ContributionsUnavailable);
                        return;
                    }
                    int total = 0;
                    for (int i = 0; i < amounts.Length; i++)
                    {
                        int remaining = required[i].Amount - State.Contributed(state, required[i].Prefab);
                        if (amounts[i] < 0 || amounts[i] > remaining)
                        {
                            Reject(sender, token, Rejection.InvalidContribution);
                            return;
                        }
                        total += amounts[i];
                    }
                    if (total == 0)
                    {
                        Reject(sender, token, Rejection.NoMaterialsSupplied);
                        return;
                    }
                    tx = new PendingMerchantTransaction
                    {
                        Kind = Request.Contribute,
                        Peer = sender,
                        Player = player,
                        Token = token,
                        Merchant = merchant,
                        Tier = state.Level,
                        Items = required.Select(x => x.Prefab).ToArray(),
                        Amounts = amounts,
                        Free = ServerAllowsAdminTest(peer)
                    };
                }
                else if (action == Request.AdjustUpgrade)
                {
                    var m = State.Get(merchant);
                    bool adminTest = ServerAllowsAdminTest(peer);
                    string[] names = prefab.Split('|');
                    if (!UpgradeContributions.Validate(State, m, player, count, names, amounts, adminTest))
                    {
                        Reject(sender, token, Rejection.ContributionSelectionChanged);
                        return;
                    }
                    tx = new PendingMerchantTransaction
                    {
                        Kind = Request.AdjustUpgrade,
                        Peer = sender,
                        Player = player,
                        Token = token,
                        Merchant = merchant,
                        Tier = count,
                        Items = names,
                        Amounts = amounts,
                        Free = adminTest
                    };
                }
                else if (action == Request.Withdraw)
                {
                    MerchantState m = State.Get(merchant);
                    bool adminTest = ServerAllowsAdminTest(peer);
                    var owned = MerchantUpgradeCatalog.WithdrawalItems(State, merchant, player, m.Level, adminTest);
                    if (m.Level >= Progression.MaximumTier || m.ConstructionEndsUtcTicks > 0 || amounts.Length != owned.Length ||
                        count != m.Level || prefab != string.Join("|", owned.Select(x => x.Prefab)))
                    {
                        Reject(sender, token, Rejection.MaterialsCommitted);
                        return;
                    }
                    for (int i = 0; i < amounts.Length; i++)
                        if (amounts[i] < 0 || amounts[i] > State.WithdrawableAmount(m, player, owned[i].Prefab, adminTest))
                        {
                            Reject(sender, token, Rejection.WithdrawalExceedsContribution);
                            return;
                        }
                    if (!amounts.Any(a => a > 0))
                    {
                        Reject(sender, token, Rejection.NoMaterialsSelected);
                        return;
                    }
                    tx = new PendingMerchantTransaction
                    {
                        Kind = action,
                        Peer = sender,
                        Player = player,
                        Token = token,
                        Merchant = merchant,
                        Tier = count,
                        Free = adminTest,
                        Items = owned.Select(item => item.Prefab).ToArray(),
                        Amounts = amounts.Select(amount => -amount).ToArray()
                    };
                }
                else if (action == Request.Upgrade)
                {
                    MerchantState state = State.Get(merchant);
                    if (count != state.Level + 1 || state.ConstructionEndsUtcTicks > 0)
                    {
                        Reject(sender, token, Rejection.DevelopmentChanged);
                        return;
                    }
                    if (state.Level >= Progression.MaximumTier || state.Level + 1 > MaxUnlockedTier() ||
                        !MerchantUpgradeCatalog.HasRequiredMaterials(State, state))
                    {
                        Reject(sender, token, Rejection.UpgradeRequirementsNotMet);
                        return;
                    }
                    if (!TryPersist(() => State.StartUpgrade(state, count, player, peer.m_playerName,
                        isAdmin, BuildMinutes.Value, DateTime.UtcNow.Ticks)))
                    {
                        Reject(sender, token, Rejection.SaveFailed);
                        return;
                    }
                    Respond(sender, Reply.Upgraded, token, p => p.Write(merchant));
                    return;
                }
                else
                {
                    Reject(sender, token, Rejection.UnknownRequest);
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
                        Reject(sender, token, Rejection.StockReservationSaveFailed);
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
                    else if (tx.Kind == Request.AdjustUpgrade || tx.Kind == Request.Withdraw || tx.Kind == Request.DepositCommission || tx.Kind == Request.Trade)
                        Packet.WriteAmounts(p, tx.Free ? new string[0] : tx.Items.Where((name, i) => tx.Amounts[i] > 0).ToArray(),
                            tx.Free ? new int[0] : tx.Amounts.Where(n => n > 0).ToArray());
                    else
                        Packet.WriteAmounts(p, tx.Free ? new string[0] : tx.Items, tx.Free ? new int[0] : tx.Amounts);
                });
            }
            catch (Exception ex) { Log.LogError(Diagnostics.Message(Diagnostic.MerchantRequestFailed, ex)); }
        }
    }
}
