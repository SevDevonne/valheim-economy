using System.Linq;
using System;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;

    public partial class Plugin
    {
        private bool TryDiscardMail(long player, string[] names, int[] amounts)
        {
            if (names == null || amounts == null || names.Length == 0 || names.Length != amounts.Length ||
                names.Length > MaximumParcels * TransferLimits.MaximumItemTypes || State == null ||
                names.Any(name => string.IsNullOrEmpty(name) || name.Length > 100) || amounts.Any(amount => amount <= 0) ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
                State.HasClaim(player))
            {
                return false;
            }

            var requested = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++)
            {
                requested.Add(names[i], amounts[i]);
            }

            long now = DateTime.UtcNow.Ticks;
            var available = ReadyMailGroups(PlayerMail(player), now)
                .Where(group => requested.ContainsKey(group.Key))
                .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Amount), StringComparer.Ordinal);
            if (requested.Any(entry => !available.TryGetValue(entry.Key, out long amount) || entry.Value != Math.Min(int.MaxValue, amount)))
            {

                return false;
            }

            return State.RemoveParcelItems(player, now, requested, Save);
        }

        private bool TryBeginMailClaim(long player, string selected, out MailClaim claim)
        {
            claim = null;
            bool all = string.IsNullOrEmpty(selected); // Retain support for the previous Collect All request.
            string[] names = all ? Array.Empty<string>() : selected.Split('|');
            if (names.Length > MaximumParcels * TransferLimits.MaximumItemTypes || names.Any(name => string.IsNullOrEmpty(name) || name.Length > 100))
            {
                return false;
            }

            var selection = new HashSet<string>(names, StringComparer.Ordinal);
            claim = State.Claim(player);
            if (claim != null)
            {
                return all || claim.Items.All(item => selection.Contains(item.Prefab)); // Resume an existing offer without expanding it.
            }

            var items = ReadyItems(PlayerMail(player)).Where(i => Compatibility.Registered(i.Prefab) &&
                (all || selection.Contains(i.Prefab))).Take(MaximumParcels * TransferLimits.MaximumItemTypes).ToList();
            if (items.Count == 0)
            {
                return false;
            }

            claim = new MailClaim { Player = player, Id = Guid.NewGuid().ToString("N"), Selected = selected, Items = items };
            State.AddClaim(claim);
            if (Save())
            {
                return true;
            }

            State.RemoveClaim(claim.Player, claim.Id);
            claim = null;
            return false;
        }

        private bool TryCompleteClaim(long player, string id, int[] delivered)
        {
            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            if (State.HasAcknowledgement(player, id))
            {
                return true;
            }

            var claim = State.Claim(player, id);
            if (claim == null || delivered == null || delivered.Length != claim.Items.Count)
            {

                return false;
            }

            long now = DateTime.UtcNow.Ticks;
            var available = ReadyMailGroups(PlayerMail(player), now)
                .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Amount), StringComparer.Ordinal);
            var requested = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < delivered.Length; i++)
            {
                MailItem item = claim.Items[i];
                if (item == null || string.IsNullOrEmpty(item.Prefab) || delivered[i] < 0 ||
                    delivered[i] > item.Amount || requested.ContainsKey(item.Prefab))
                {
                    return false;
                }

                available.TryGetValue(item.Prefab, out long quantity);
                if (delivered[i] > quantity)
                {

                    return false;
                }

                requested.Add(item.Prefab, delivered[i]);
            }
            return State.RemoveParcelItems(player, now, requested, Save, id);
        }

        private static readonly int MinimumPostage = Tuning.Mail.MinimumPostage;
        private static readonly int PostagePerKilometre = Tuning.Mail.PostagePerKilometre;

        private bool TryMailCart(string merchant, long player, string[] names, int[] input, int fee,
            bool test, out CartOrder[] orders, out int total)
        {
            orders = null;
            total = 0;
            if (!CanQueueMail(player) || names.Length == 0 || names.Length > TransferLimits.MaximumItemTypes ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length || input.Length != names.Length * 2)
            {

                return false;
            }

            var cart = new List<CartOrder>();
            long price = fee;
            int tier = State.Tier(merchant);
            for (int i = 0; i < names.Length; i++)
            {
                BuyListing listing = MerchantBuyCatalog.Find(merchant, names[i]);
                int quantity = input[i * 2], expected = input[i * 2 + 1];
                if (listing == null || !MerchantBuyCatalog.IsRegistered(listing) || listing.BaseStock <= 0 ||
                    !MerchantBuyCatalog.IsUnlocked(listing, tier, State) ||
                    ItemRequestedByActiveCommission(merchant, player, names[i], test) || quantity <= 0 || quantity > TransferLimits.MaximumCartQuantity ||
                    State.AvailableStock(merchant, names[i], listing.BaseStock) < quantity)
                {
                    return false;
                }

                int unit = MerchantBuyCatalog.DiscountedUnitPrice(listing, tier, State);
                if (expected != unit)
                {
                    return false;
                }

                price += (long)quantity * unit;
                if (price > TransferLimits.MaximumItemAmount)
                {

                    return false; // Existing inventory RPC amount limit.
                }

                cart.Add(new CartOrder { Listing = listing, Quantity = quantity, UnitPrice = unit });
            }
            orders = cart.ToArray();
            total = (int)price;
            return true;
        }

        private void ReserveMailCart(IEnumerable<CartOrder> orders)
        {
            foreach (var order in orders)
            {
                State.SetStock(order.Listing.Merchant, order.Listing.Prefab,
                    State.Stock(order.Listing.Merchant, order.Listing.Prefab, order.Listing.BaseStock) - order.Quantity);
            }
        }

        private void CompleteMailCart(long player, IEnumerable<CartOrder> orders, int total, bool instant)
        {
            QueueMail(player, orders.Select(o => new RewardItemSpec { Prefab = o.Listing.Prefab, Amount = o.Quantity }), instant);
            if (!instant)
            {
                foreach (var order in orders)
                {
                    State.RecordShopSale(order.Listing.Merchant, order.Listing.Prefab, order.Quantity);
                }
            }
        }

        private void StartMailCheckout()
        {
            if (_mailCartToken != 0 || _cartOrders.Count == 0 || (!MenuRestrictionsRemoved && _cartTotal + Postage > MenuInventoryAmount(Prefabs.Coins)))
            {
                return;
            }

            string[] names = _cartOrders.Select(o => o.Listing.Prefab).ToArray();
            int[] amounts = _cartOrders.SelectMany(o => new[] { o.Quantity, o.UnitPrice }).ToArray();
            if (names.Length > TransferLimits.MaximumItemTypes || _cartTotal + Postage > TransferLimits.MaximumItemAmount)
            {
                BuyFeedback("Postal cart is too large. Split your order.");
                return;
            }
            if (RemoteClient)
            {
                if (!NetworkReady)
                {
                    return;
                }

                SendMerchantRequest(Request.MailCart, _merchant, string.Join("|", names), Postage, amounts);
                _mailCartToken = _requestSequence;
                _cartActive = true;
                return;
            }
            if (!ValidateLocalPostage(out int fee))
            {
                return;
            }

            long player = Player.m_localPlayer.GetPlayerID();
            if (!TryMailCart(_merchant, player, names, amounts, fee, RestrictionsRemoved, out var orders, out int total))
            {
                BuyFeedback("Cart or stock changed. Review purchase.");
                return;
            }
            PaymentResult payment = RestrictionsRemoved ? PaymentResult.Paid : TakePayment(new[] { Prefabs.Coins }, new[] { total });
            if (payment != PaymentResult.Paid)
            {
                BuyFeedback(PaymentMessage(payment));
                return;
            }
            if (!TryPersist(() =>
            {
                ReserveMailCart(orders);
                CompleteMailCart(player, orders, total, RestrictionsRemoved);
            }))
            {
                BuyFeedback(RestrictionsRemoved ? SaveRejected : ReturnPayment(new[] { Prefabs.Coins }, new[] { total }));
                return;
            }
            MailboxTerminal.Dispatch();
            FinishMailCheckout();
        }

        private void FinishMailCheckout()
        {
            _mailCartToken = 0;
            foreach (CartOrder order in _cartOrders)
            {
                _shopAmounts[order.Listing.Key] = 0;
            }

            StopCartCheckout();
            _buyFeedback = _tradeMessage = null;
            _nativeDirty = true;
        }

        private static string QuotePostage(string merchant, Vector3 position, out float km, out int coins, bool restrictionsRemoved = false) =>
            MailLocations.QuotePostage(State, merchant, position, MinimumPostage, PostagePerKilometre, out km, out coins, restrictionsRemoved);

        private bool ValidateLocalPostage(out int fee)
        {
            fee = 0;
            if (!MailMode)
            {
                return true;
            }

            if (Player.m_localPlayer == null || QuotePostage(_merchant, Player.m_localPlayer.transform.position, out _, out fee, RestrictionsRemoved) != null || fee != _mailFee)
            {
                BuyFeedback("Postage changed or merchant unavailable. Reopen mailbox.");
                return false;
            }
            return true;
        }

        private bool ValidatePostalRequest(ZNetPeer peer, string merchant, int quoted, out int fee)
        {
            fee = 0;
            return MailLocations.TryPeerPosition(peer, out var point) && QuotePostage(merchant, point, out _, out fee, ServerAllowsAdminTest(peer)) == null && fee == quoted;
        }

        private static void TransactionPayment(PendingMerchantTransaction tx, out string[] names, out int[] amounts)
        {
            var payment = new Dictionary<string, int>(StringComparer.Ordinal);
            if (!tx.Free && tx.Kind != Request.MailCart)
            {

                for (int i = 0; i < tx.Items.Length; i++)
                {

                    if (tx.Amounts[i] > 0)
                    {
                        payment[tx.Items[i]] = tx.Amounts[i];
                    }
                }
            }

            int fee = tx.Free ? 0 : tx.Kind == Request.MailCart ? tx.Coins : tx.Postage;
            if (fee > 0)
            {
                payment[Prefabs.Coins] = (payment.TryGetValue(Prefabs.Coins, out int old) ? old : 0) + fee;
            }

            names = payment.Keys.ToArray();
            amounts = names.Select(n => payment[n]).ToArray();
        }
    }

    public partial class Plugin
    {
        private const int MaximumParcels = 100;
        private static readonly int DeliveryMinutes = Tuning.Mail.DeliveryMinutes;
        private readonly List<MailParcel> _remoteMail = new List<MailParcel>();
        private long _mailWorld;
        private long _mailPlayer;
        internal MailPresence MailPresence { get; } = new MailPresence();
        private readonly HashSet<long> _mailDispatches = new HashSet<long>();

        private IEnumerable<MailParcel> PlayerMail(long player) => State == null
            ? Enumerable.Empty<MailParcel>() : State.Parcels(player);
        private bool CanQueueMail(long player) => State != null && State.CountParcels(player) < MaximumParcels;
        private void QueueMail(long player, IEnumerable<RewardItemSpec> rewards, bool instant)
        {
            var items = rewards.Where(r => r != null && r.Amount > 0)
                .Select(r => new MailItem { Prefab = r.Prefab, Amount = r.Amount }).ToList();
            if (items.Count == 0)
            {
                return;
            }

            State.AddParcel(new MailParcel { Player = player, Arrives = instant ? 0L : DateTime.UtcNow.AddMinutes(DeliveryMinutes).Ticks, Items = items });
        }

        private void UpdateAdminMail()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || !World.IsHost(WorldUid))
            {
                return;
            }

            long now = DateTime.UtcNow.Ticks;
            if (!State.HasPendingMail(now))
            {
                return;
            }

            var players = new HashSet<long>();
            if (Player.m_localPlayer != null && RestrictionsRequested)
            {
                long local = Player.m_localPlayer.GetPlayerID();
                if (local != 0L)
                {
                    players.Add(local);
                }
            }
            var peers = new List<ZNetPeer>();
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                if (peer == null || !peer.IsReady() || !ServerAllowsAdminTest(peer))
                {
                    continue;
                }

                long player = ResolvePeerPlayerID(peer);
                if (player <= 0L)
                {
                    continue;
                }

                peer.m_playerID = player;
                players.Add(player);
                peers.Add(peer);
            }
            if (players.Count == 0)
            {
                return;
            }

            if (!State.ExpediteMail(players, now, Save, out var notified))
            {
                return;
            }

            if (NetworkReady)
            {

                foreach (ZNetPeer peer in peers)
                {

                    if (notified.Contains(peer.m_playerID))
                    {
                        SendState(peer.m_uid, 0L);
                    }
                }
            }
        }

        private int MailCount => Player.m_localPlayer == null || State == null ? 0 : RemoteClient
            ? _remoteMail.Count : State.CountParcels(Player.m_localPlayer.GetPlayerID());
        internal int ReadyMail => Player.m_localPlayer == null || State == null ? 0 : RemoteClient
            ? _remoteMail.Count(p => p.Arrives <= DateTime.UtcNow.Ticks)
            : State.CountParcels(Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks);

        private void TrackMailDispatch(Request action, long token)
        {
            if (!Protocol.IsPostal(action))
            {
                return;
            }

            if (_mailDispatches.Count >= 32)
            {
                _mailDispatches.Remove(_mailDispatches.Min());
            }

            _mailDispatches.Add(token);
        }

        private void CompleteMailDispatch(long token)
        {
            if (_mailDispatches.Remove(token))
            {
                MailboxTerminal.Dispatch();
            }
        }

        private void UpdateMail()
        {
            long world = WorldUid;
            long player = world == 0L || Player.m_localPlayer == null ? 0L : Player.m_localPlayer.GetPlayerID();
            if (world != _mailWorld || player != _mailPlayer)
            {
                _mailWorld = world;
                _mailPlayer = player;
                _remoteMail.Clear();
                _mailReceipt.Clear();
                if (IsMailbox || _navigation.Page == MenuPage.PostalTrade)
                {
                    CloseMerchantWindow();
                }

                _mailInbox = false;
                _mailDiscard = null;
                _mailSelected.Clear();
                _mailDiscardPending = false;
                ResetMailRecovery();
                ResetPaymentRecovery();
                _mailCartToken = _mailClaimToken = _mailQuoteToken = 0;
                MailPresence.Reset();
                _mailDispatches.Clear();
                _nextMailUpdate = 0f;
                _nextNetworkSync = 0f;
            }
            if (Time.unscaledTime < _nextMailUpdate)
            {
                return;
            }

            _nextMailUpdate = Time.unscaledTime + .5f;
            bool loaded = world != 0L && player != 0L && State != null &&
                (RemoteClient ? _clientWorld == world : World.HostUid == world);
            if (loaded && MailPresence.Ready < 0 && MailPresence.Observe(ReadyMail, MailCount) && IsMailbox)
            {
                _nativeDirty = true;
            }

            UpdateMailRecovery();
            UpdatePaymentRecovery();
            UpdateAdminMail();
            if (_mailQuoteToken != 0 && Time.unscaledTime >= _mailQuoteExpires)
            {
                _mailQuoteToken = 0;
                _mailMessage = "Merchant request timed out. Select the merchant again.";
                _nativeDirty = true;
            }
            if (_mailClaimToken != 0 && Time.unscaledTime >= _mailClaimExpires)
            {
                _mailClaimToken = 0;
                if (_mailDiscardPending)
                {
                    _mailDiscardPending = false;
                    _mailMessage = "Discard response timed out. Review the mailbox before retrying.";
                    _nextNetworkSync = 0f;
                }
                _nativeDirty = true;
            }
            if (!loaded)
            {
                return;
            }

            if (MailPresence.Observe(ReadyMail, MailCount) && IsMailbox)
            {
                _nativeDirty = true;
            }
        }
        private float _nextMailUpdate;

        private MailItem[] ReadyItems(IEnumerable<MailParcel> parcels)
        {
            long now = DateTime.UtcNow.Ticks;
            return ReadyMailGroups(parcels, now)
                .Select(group => new MailItem { Prefab = group.Key, Amount = (int)Math.Min(int.MaxValue, group.Sum(item => (long)item.Amount)) })
                .OrderBy(i => i.Prefab == Prefabs.Coins ? 0 : 1).ThenBy(i => ItemLabel(i.Prefab)).ToArray();
        }

        private static IEnumerable<IGrouping<string, MailItem>> ReadyMailGroups(IEnumerable<MailParcel> parcels, long now) =>
            parcels.Where(parcel => parcel.Arrives <= now && parcel.Items != null)
                .SelectMany(parcel => parcel.Items)
                .Where(item => item != null && !string.IsNullOrEmpty(item.Prefab) && item.Amount > 0)
                .GroupBy(item => item.Prefab, StringComparer.Ordinal);

        private MailItem[] VisibleMail() => ReadyItems(RemoteClient ? _remoteMail : PlayerMail(_mailPlayer));

        private void WriteMailDeadlines(ZPackage package, long player)
        {
            var parcels = PlayerMail(player).ToArray();
            package.Write(parcels.Length);
            foreach (var parcel in parcels)
            {
                package.Write(parcel.Arrives);
                var items = parcel.Items.Where(i => i != null && i.Amount > 0).ToArray();
                Packet.WriteAmounts(package, items.Select(i => i.Prefab).ToArray(), items.Select(i => i.Amount).ToArray());
            }
        }

        private static List<MailParcel> ReadMailDeadlines(ZPackage package)
        {
            int count = package.ReadInt();
            if (count < 0 || count > MaximumParcels)
            {

                throw new System.IO.InvalidDataException("Invalid mail count");
            }

            var parcels = new List<MailParcel>();
            for (int i = 0; i < count; i++)
            {
                long arrives = package.ReadLong();
                Packet.ReadAmounts(package, out var names, out var amounts, 256, int.MaxValue);
                parcels.Add(new MailParcel
                {
                    Arrives = arrives,
                    Items = names.Select((n, index) =>
                    new MailItem { Prefab = n, Amount = amounts[index] }).ToList()
                });
            }
            return parcels;
        }

        private void ApplyMailSnapshot(IEnumerable<MailParcel> parcels)
        {
            _remoteMail.Clear();
            _remoteMail.AddRange(parcels);
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.IO;
    using global::System.Xml.Serialization;

    public sealed class MailRecovery
    {
        public string Id
        {
            get; set;
        }
        public MailItem[] Items
        {
            get; set;
        }
        public int[] Delivered
        {
            get; set;
        }
        public bool Applied
        {
            get; set;
        }
    }

    public partial class Plugin
    {
        private static readonly XmlSerializer MailRecoveryXml = new XmlSerializer(typeof(MailRecovery));
        private MailRecovery _mailRecovery;
        private bool _mailRecoveryLoaded, _mailRecoveryBlocked;
        private float _nextMailRecovery;
        private string MailRecoveryPath => Path.Combine(WorldStorage.Root, "mail_" + _mailWorld + "_" + _mailPlayer + ".xml");

        private void ResetMailRecovery()
        {
            _mailRecovery = null;
            _mailRecoveryLoaded = _mailRecoveryBlocked = false;
            _nextMailRecovery = 0;
        }

        private bool PersistMailRecovery()
        {
            try
            {
                XmlFiles.Write(MailRecoveryPath, MailRecoveryXml, _mailRecovery);
                return true;
            }
            catch (Exception ex)
            {
                Log.LogError(string.Format("Mail recovery journal could not be saved: {0}", ex));
                _mailRecoveryBlocked = true;
                return false;
            }
        }

        private void UpdateMailRecovery()
        {
            if (_mailWorld == 0 || _mailPlayer == 0 || State == null ||
                (RemoteClient ? _clientWorld != _mailWorld : World.HostUid != _mailWorld))
            {
                return;
            }

            if (!_mailRecoveryLoaded)
            {
                _mailRecoveryLoaded = true;
                try
                {
                    if (File.Exists(MailRecoveryPath))
                    {

                        using (var stream = File.OpenRead(MailRecoveryPath))
                        {
                            _mailRecovery = (MailRecovery)MailRecoveryXml.Deserialize(stream);
                        }
                    }

                    _mailRecoveryBlocked = _mailRecovery != null && !_mailRecovery.Applied;
                }
                catch (Exception ex) { _mailRecoveryBlocked = true; Log.LogError(string.Format("Mail recovery journal unreadable: {0}", ex)); }
            }
            if (_mailRecoveryBlocked || _mailRecovery == null || !_mailRecovery.Applied || Time.unscaledTime < _nextMailRecovery)
            {
                return;
            }

            _nextMailRecovery = Time.unscaledTime + 5f;
            AcknowledgeMail();
        }

        private void AcceptMailOffer(string id, MailItem[] items)
        {
            if (!_mailRecoveryLoaded)
            {
                UpdateMailRecovery();
            }

            if (_mailRecoveryBlocked || !_mailRecoveryLoaded || _mailWorld == 0 || _mailPlayer == 0)
            {
                return;
            }

            if (_mailRecovery != null)
            {
                if (_mailRecovery.Id == id && _mailRecovery.Applied)
                {
                    AcknowledgeMail();
                }

                return;
            }
            _mailRecovery = new MailRecovery { Id = id, Items = items, Delivered = new int[items.Length] };
            if (!PersistMailRecovery())
            {
                return;
            }

            try
            {
                for (int i = 0; i < items.Length; i++)
                {
                    _mailRecovery.Delivered[i] = StoreMailItem(items[i]);
                }

                _mailRecovery.Applied = true;
                if (!PersistMailRecovery())
                {
                    return;
                }

                AcknowledgeMail();
            }
            catch (Exception ex)
            {
                _mailRecoveryBlocked = true;
                Log.LogError(string.Format("Mail collection interrupted. Reconcile journal {0}: {1}", MailRecoveryPath, ex));
            }
        }

        private static int StoreMailItem(MailItem item) =>
            item == null ? 0 : DeliverItems(Player.m_localPlayer, item.Prefab, item.Amount);

        private void AcknowledgeMail()
        {
            if (_mailRecovery == null || !_mailRecovery.Applied || _mailRecoveryBlocked)
            {
                return;
            }

            if (RemoteClient)
            {
                if (NetworkReady)
                {
                    SendMerchantRequest(Request.MailAck, EconomyState.Types.First(), _mailRecovery.Id, 0, _mailRecovery.Delivered);
                }
            }
            else if (TryCompleteClaim(_mailPlayer, _mailRecovery.Id, _mailRecovery.Delivered))
            {
                CompleteMailReceipt(_mailRecovery.Id);
            }
        }

        private void CompleteMailReceipt(string id)
        {
            if (_mailRecovery == null || _mailRecovery.Id != id || !_mailRecovery.Applied)
            {
                return;
            }

            try
            {
                File.Delete(MailRecoveryPath);
            }
            catch (Exception ex) { _mailRecoveryBlocked = true; Log.LogError(string.Format("Mail journal cleanup failed: {0}", ex)); return; }
            for (int i = 0; i < _mailRecovery.Items.Length; i++)
            {
                int amount = _mailRecovery.Delivered[i];
                if (amount <= 0)
                {
                    continue;
                }

                string prefab = _mailRecovery.Items[i].Prefab;
                _mailReceipt.TryGetValue(prefab, out long previous);
                _mailReceipt[prefab] = previous + amount;
            }
            _mailRecovery = null;
            _mailSelected.Clear();
            _nativeScrollPositions.Remove("accounting_Mail Received");
            _mailMessage = _mailReceipt.Count > 0 ? null : "No selected items could be delivered.";
            _nativeDirty = true;
        }
    }
}
