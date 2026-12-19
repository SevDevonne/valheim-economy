using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    public sealed class ShopkeeperLedgerRecord
    {
        public string Key { get; set; }
        public string Ledger { get; set; }
        public long Owner { get; set; }
        // Retained only to recover an interrupted legacy migration.
        public string LegacyKey { get; set; }

        internal ShopkeeperLedgerRecord Copy() => new ShopkeeperLedgerRecord
        { Key = Key, Ledger = Ledger, Owner = Owner, LegacyKey = LegacyKey };
    }

    public partial class EconomyState
    {
        private Dictionary<string, ShopkeeperLedgerRecord> _shopkeeperLedgers =
            new Dictionary<string, ShopkeeperLedgerRecord>(StringComparer.Ordinal);

        [System.Xml.Serialization.XmlArray("ShopkeeperLedgers")]
        [System.Xml.Serialization.XmlArrayItem("ShopkeeperLedgerRecord")]
        public ShopkeeperLedgerRecord[] ShopkeeperLedgers
        {
            get => _shopkeeperLedgers.Values.Select(record => record.Copy()).ToArray();
            set => _shopkeeperLedgers = (value ?? Array.Empty<ShopkeeperLedgerRecord>())
                .ToDictionary(p => p.Key, p => p.Copy(), StringComparer.Ordinal);
        }

        internal ShopkeeperLedgerRecord MerchantRecord(string key) =>
            !string.IsNullOrEmpty(key) && _shopkeeperLedgers.TryGetValue(key, out var record) ? record : null;

        // Replace records rather than editing them, so economy checkpoints remain immutable.
        internal void SetMerchantLedger(string key, string ledger)
        {
            var previous = _shopkeeperLedgers[key];
            _shopkeeperLedgers[key] = new ShopkeeperLedgerRecord
            { Key = key, Owner = previous.Owner, LegacyKey = previous.LegacyKey, Ledger = ledger };
        }

        internal void CreateMerchantLedger(string id, long owner, string ledger, string legacy)
        {
            _shopkeeperLedgers.Add(id, new ShopkeeperLedgerRecord
            { Key = id, Owner = owner, Ledger = ledger, LegacyKey = legacy });
            if (!string.IsNullOrEmpty(legacy)) _shopkeeperLedgers.Remove(legacy);
        }

        internal ShopkeeperLedgerRecord[] MigratedMerchants(string legacy) =>
            _shopkeeperLedgers.Values.Where(record => record.LegacyKey == legacy).Take(2).ToArray();

    }

    internal enum ShopkeeperOperation
    {
        Read, Prices, Remove, DepositStock, WithdrawStock, LegacyDepositCoins, WithdrawCoins, Buy, LegacySell
    }

    public partial class Plugin
    {
        private long _shopkeeperToken;
        private float _shopkeeperDeadline, _nextPlayerLedgerRead;
        private string _shopkeeperPayment;
        private bool _shopkeeperDeposit;
        private int _shopkeeperPaymentAmount;
        private string _shopkeeperPendingOutput;
        private int _shopkeeperPendingOutputAmount;
        private string _shopkeeperServerLedger, _shopkeeperServerId;
        private static string ShopkeeperKey(ZDO zdo) => ShopkeeperIdentity.Read(zdo);

        private static bool ResolveShopkeeper(string id, out ZDO zdo)
        {
            zdo = null;
            string[] parts = (id ?? "").Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[0], out long user) || !uint.TryParse(parts[1], out uint number)) return false;
            zdo = ZDOMan.instance?.GetZDO(new ZDOID(user, number));
            return zdo != null && zdo.IsValid() && zdo.GetPrefab() == ShopkeeperRegistration.PrefabName.GetStableHashCode() &&
                zdo.GetLong(ZDOVars.s_creator, 0L) != 0;
        }

        private static bool TryShopkeeperPeer(ZNetPeer peer, long player, out Vector3 position)
        {
            position = Vector3.zero;
            if (peer == null || peer.m_characterID.IsNone() || ZDOMan.instance == null) return false;
            ZDO character = ZDOMan.instance.GetZDO(peer.m_characterID);
            if (character == null || character.GetOwner() != peer.m_uid ||
                character.GetLong(ZDOVars.s_playerID, 0L) != player) return false;
            position = character.GetPosition();
            return true;
        }

        private bool ShopkeeperAccess(ZDO zdo, long player, Vector3 position, ShopkeeperOperation op)
        {
            if (zdo == null || player <= 0 || !((position - zdo.GetPosition()).sqrMagnitude <= MerchantAccess.InteractionRangeSquared)) return false;
            bool owner = player == zdo.GetLong(ZDOVars.s_creator, 0L);
            return op == ShopkeeperOperation.Read || owner == (op != ShopkeeperOperation.Buy);
        }

        private bool LoadShopkeeperLedger(ZDO zdo, out string key, out ShopkeeperState ledger)
        {
            key = ShopkeeperKey(zdo);
            ledger = null;
            long owner = zdo.GetLong(ZDOVars.s_creator, 0L);
            string authority = zdo.GetString(ShopkeeperIdentity.AuthorityKey);
            if (owner <= 0 || (!string.IsNullOrEmpty(key) && !ShopkeeperIdentity.ValidId(key))) return false;

            // A current GUID is authoritative. The old projection is only a migration hint.
            if (string.IsNullOrEmpty(key) && ShopkeeperIdentity.ValidId(authority))
                key = authority;
            var record = State.MerchantRecord(key);
            if (record != null)
            {
                if (record.Owner != owner ||
                    (!string.IsNullOrEmpty(authority) && authority != key && authority != record.LegacyKey) ||
                    !ShopkeeperOwnership.IsUnique(zdo, key, record.LegacyKey) ||
                    !ShopkeeperState.TryDecode(record.Ledger, out ledger)) return false;
                BindShopkeeperIdentity(zdo, key, record.Ledger);
                return true;
            }
            if (ShopkeeperIdentity.ValidId(authority)) return false; // Never recreate a missing funded record.

            string legacy = null;
            if (string.IsNullOrEmpty(key))
            {
                legacy = string.IsNullOrEmpty(authority) ? ShopkeeperIdentity.LegacyKey(zdo) : authority;
                if (!ShopkeeperIdentity.IsLegacyOwner(legacy, owner)) return false;
                var migrated = State.MigratedMerchants(legacy);
                if (migrated.Length > 0)
                {
                    if (migrated.Length != 1 || State.MerchantRecord(legacy) != null || migrated[0].Owner != owner ||
                        !ShopkeeperOwnership.IsUnique(zdo, migrated[0].Key, legacy) ||
                        !ShopkeeperState.TryDecode(migrated[0].Ledger, out ledger)) return false;
                    key = migrated[0].Key;
                    BindShopkeeperIdentity(zdo, key, migrated[0].Ledger);
                    return true;
                }
                key = ShopkeeperIdentity.NewId();
            }
            else if (!string.IsNullOrEmpty(authority))
            {
                // A fresh ID never adopts a different merchant's old ledger.
                return false;
            }

            if (!ShopkeeperOwnership.IsUnique(zdo, key, legacy)) return false;
            var oldRecord = State.MerchantRecord(legacy);
            if (oldRecord != null)
            {
                if (!ShopkeeperState.TryDecode(oldRecord.Ledger, out ledger)) return false;
            }
            else
            {
                if (!string.IsNullOrEmpty(authority)) return false;
                string projected = zdo.GetString(ShopkeeperState.LedgerKey);
                if (!ShopkeeperState.TryDecode(projected, out ledger)) return false;
                // Never import funded client-owned legacy projections on a multiplayer server.
                if (!ZNet.IsSinglePlayer && (ledger.Coins != 0 || ledger.Listings.Any(row => row.Stock != 0)))
                    return false;
            }

            string id = key;
            string encoded = ledger.Encode();
            // Persist the migrated record and its legacy alias atomically before updating
            // the ZDO. If the world save lags, its old authority can recover the new ID.
            if (!TryPersist(() => State.CreateMerchantLedger(id, owner, encoded, legacy))) return false;
            BindShopkeeperIdentity(zdo, id, encoded);
            return true;
        }

        private static void BindShopkeeperIdentity(ZDO zdo, string id, string encoded)
        {
            if (ShopkeeperKey(zdo) != id)
            {
                zdo.SetOwner(ZDOMan.GetSessionID());
                zdo.Set(ShopkeeperIdentity.IdKey, id);
            }
            ProjectShopkeeperLedger(zdo, encoded);
        }

        private static void ProjectShopkeeperLedger(ZDO zdo, string encoded)
        {
            if (zdo == null) return;
            string key = ShopkeeperKey(zdo);
            if (zdo.GetString(ShopkeeperState.LedgerKey) == encoded && zdo.GetString(ShopkeeperIdentity.AuthorityKey) == key) return;
            try
            {
                zdo.Set(ShopkeeperIdentity.AuthorityKey, key);
                zdo.Set(ShopkeeperState.LedgerKey, encoded);
                ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
            }
            catch (Exception ex) { Log.LogWarning("Merchant ledger projection failed: " + ex.Message); }
        }

        private void SendShopkeeperLedger(long peer, long token, ZDO zdo, string encoded)
        {
            ProjectShopkeeperLedger(zdo, encoded);
            if (peer == 0)
            {
                AcceptShopkeeperLedger(zdo.m_uid.ToString(), encoded);
                if (token != 0) FinishShopkeeperRequest("");
                return;
            }
            Respond(peer, Reply.ShopkeeperLedger, token, p => { p.Write(zdo.m_uid.ToString()); p.Write(encoded); });
        }

        private void RejectShopkeeper(long peer, long token, string message)
        {
            if (token == 0) return; // Background reads are retried without notifications.
            if (peer == 0) FinishShopkeeperRequest(message);
            else Reject(peer, token, message);
        }

        private void HandleShopkeeperRequest(long peerId, long player, long token, ZNetPeer peer,
            string id, string prefab, int operation, int[] args)
        {
            if (operation < 0 || operation > (int)ShopkeeperOperation.LegacySell || args.Length != 2 ||
                prefab.Length > 128 || !ShopkeeperState.Bounded(args[0]) || !ShopkeeperState.Bounded(args[1]))
            { RejectShopkeeper(peerId, token, "Invalid merchant request."); return; }
            var op = (ShopkeeperOperation)operation;
            // Preserve wire IDs, but never accept old two-way trade requests.
            if (op == ShopkeeperOperation.LegacyDepositCoins || op == ShopkeeperOperation.LegacySell)
            { RejectShopkeeper(peerId, token, "Shopkeepers only sell items."); return; }
            Vector3 position;
            if (peer == null)
            {
                if (Player.m_localPlayer == null || Player.m_localPlayer.IsDead()) return;
                position = Player.m_localPlayer.transform.position;
            }
            else if (!TryShopkeeperPeer(peer, player, out position))
            { RejectShopkeeper(peerId, token, "Character unavailable."); return; }
            if (!ResolveShopkeeper(id, out var zdo) || !ShopkeeperAccess(zdo, player, position, op) ||
                !LoadShopkeeperLedger(zdo, out var key, out var ledger))
            { RejectShopkeeper(peerId, token, "Merchant unavailable."); return; }
            if (op == ShopkeeperOperation.Read)
            {
                SendShopkeeperLedger(peerId, token, zdo, ledger.Encode());
                return;
            }

            var receipt = State.Receipt(player, token);
            if (receipt != null)
            {
                if (peer != null) SendTransactionReceipt(peerId, receipt);
                return;
            }
            if (token <= 0 || _pending.ContainsKey(peerId) || _pending.Values.Any(p => p.Player == player || p.ShopkeeperKey == key))
            { RejectShopkeeper(peerId, token, "Merchant busy. Try again."); return; }
            int n = args[0], quote = args[1];
            bool coins = op == ShopkeeperOperation.WithdrawCoins;
            if (!coins && (prefab == Prefabs.Coins || !ShopkeeperState.Supported(prefab)))
            { RejectShopkeeper(peerId, token, "Item not supported."); return; }
            var row = ledger.Find(prefab);
            if (op == ShopkeeperOperation.Prices || op == ShopkeeperOperation.DepositStock)
            {
                if (row == null && ledger.Listings.Count < ShopkeeperState.MaxListings)
                {
                    row = new ShopkeeperListing { Prefab = prefab };
                    ledger.Listings.Add(row);
                }
            }
            if (!coins && row == null)
            { RejectShopkeeper(peerId, token, "Listing unavailable."); return; }

            if (op == ShopkeeperOperation.Prices || op == ShopkeeperOperation.Remove)
            {
                if (op == ShopkeeperOperation.Prices) { row.SellPrice = quote; }
                else if (row.Stock == 0) ledger.Listings.Remove(row);
                else { RejectShopkeeper(peerId, token, "Withdraw stock first."); return; }
                string updated = ledger.Encode();
                if (!TryPersist(() => State.SetMerchantLedger(key, updated)))
                { RejectShopkeeper(peerId, token, SaveRejected); return; }
                SendShopkeeperLedger(peerId, token, zdo, updated);
                return;
            }

            if (n <= 0) { RejectShopkeeper(peerId, token, "Invalid quantity."); return; }
            string input = "", output = "";
            int take = 0, give = 0;
            switch (op)
            {
                case ShopkeeperOperation.DepositStock:
                    if (n > ShopkeeperState.DepositCapacity(prefab, row.Stock))
                    { RejectShopkeeper(peerId, token, "Merchant stock limit reached."); return; }
                    row.Stock += n; input = prefab; take = n; break;
                case ShopkeeperOperation.WithdrawStock: row.Stock -= n; output = prefab; give = n; break;
                case ShopkeeperOperation.WithdrawCoins: ledger.Coins -= n; output = Prefabs.Coins; give = n; break;
                case ShopkeeperOperation.Buy:
                    long total = (long)n * quote;
                    if (quote <= 0 || quote != row.SellPrice)
                    { RejectShopkeeper(peerId, token, "Price changed. Review the listing."); return; }
                    if (total > ShopkeeperState.MaxAmount)
                    { RejectShopkeeper(peerId, token, "Purchase total too large."); return; }
                    row.Stock -= n;
                    ledger.Coins += (int)total;
                    input = Prefabs.Coins;
                    output = prefab;
                    take = (int)total;
                    give = n;
                    break;
                default: return;
            }
            if (ledger.Coins < 0)
            { RejectShopkeeper(peerId, token, "Not enough earnings to collect."); return; }
            if (ledger.Coins > ShopkeeperState.MaxAmount)
            { RejectShopkeeper(peerId, token, "Merchant earnings are full."); return; }
            if (row != null && row.Stock < 0)
            { RejectShopkeeper(peerId, token, "Not enough merchant stock."); return; }
            if (row != null && row.Stock > ShopkeeperState.MaxAmount)
            { RejectShopkeeper(peerId, token, "Merchant stock limit reached."); return; }

            var tx = new PendingMerchantTransaction
            {
                Kind = Request.Shopkeeper, Peer = peerId, Player = player, Token = token, Merchant = id,
                ShopkeeperKey = key, ShopkeeperLedger = ledger.Encode(), ShopkeeperId = zdo.m_uid,
                ShopkeeperCreator = zdo.GetLong(ZDOVars.s_creator, 0L),
                Items = take > 0 ? new[] { input } : Array.Empty<string>(),
                Amounts = take > 0 ? new[] { take } : Array.Empty<int>(),
                ShopkeeperOutput = give > 0 ? new[] { output } : Array.Empty<string>(),
                ShopkeeperOutputAmounts = give > 0 ? new[] { give } : Array.Empty<int>(),
                Expires = DateTime.UtcNow.AddSeconds(30).Ticks
            };
            if (peer == null) { ExecuteHostShopkeeper(tx, zdo); return; }
            // Reserve the entire ledger while settlement is pending; no stock mutation before commit.
            _pending[peerId] = tx;
            Respond(peerId, Reply.Prepared, token, p =>
            {
                p.Write((int)Request.Shopkeeper);
                Packet.WriteAmounts(p, tx.Items, tx.Amounts);
            });
        }

        private bool PersistShopkeeper(PendingMerchantTransaction tx, ZDO zdo, out TransactionReceipt receipt)
        {
            TransactionReceipt result = null;
            bool saved = TryPersist(() =>
            {
                State.SetMerchantLedger(tx.ShopkeeperKey, tx.ShopkeeperLedger);
                result = RecordReceipt(tx, items: tx.ShopkeeperOutput, amounts: tx.ShopkeeperOutputAmounts);
            });
            receipt = result;
            if (saved) ProjectShopkeeperLedger(zdo, tx.ShopkeeperLedger);
            return saved;
        }

        private void CommitShopkeeper(PendingMerchantTransaction tx, ZNetPeer peer)
        {
            var record = State.MerchantRecord(tx.ShopkeeperKey);
            if (record == null || record.Owner != tx.ShopkeeperCreator ||
                !ResolveShopkeeper(tx.Merchant, out var zdo) || zdo.m_uid != tx.ShopkeeperId ||
                zdo.GetLong(ZDOVars.s_creator, 0L) != tx.ShopkeeperCreator ||
                ShopkeeperKey(zdo) != tx.ShopkeeperKey ||
                !ShopkeeperOwnership.IsUnique(zdo, tx.ShopkeeperKey, record.LegacyKey) ||
                !TryShopkeeperPeer(peer, tx.Player, out var pos) ||
                !((pos - zdo.GetPosition()).sqrMagnitude <= MerchantAccess.InteractionRangeSquared))
            { Reject(tx.Peer, tx.Token, "Merchant moved or unavailable. Payment will be recovered."); return; }
            if (!PersistShopkeeper(tx, zdo, out var receipt))
            { Reject(tx.Peer, tx.Token, SaveRejected); return; }
            SendTransactionReceipt(tx.Peer, receipt);
            SendShopkeeperLedger(tx.Peer, 0, zdo, tx.ShopkeeperLedger);
        }

        // The quantity-only ledger accepts only the same ordinary items as the original menu.
        private PaymentResult TakeShopkeeperPayment(string[] items, int[] amounts)
        {
            var player = Player.m_localPlayer;
            if (player == null || items.Length != amounts.Length) return PaymentResult.Changed;
            var stacks = ShopkeeperStockSources.Stacks(player, _shopkeeperDeposit);
            var plan = new List<(ShopkeeperStockSources.Stack Stack, int Amount)>();
            for (int i = 0; i < items.Length; i++)
            {
                int left = amounts[i];
                foreach (var stack in stacks.Where(s => ShopkeeperState.Eligible(s.Item, items[i])))
                {
                    int n = Math.Min(left, stack.Available);
                    if (n > 0) plan.Add((stack, n));
                    left -= n;
                    if (left == 0) break;
                }
                if (left != 0) return PaymentResult.Changed;
            }
            try
            {
                // Check all real inventories before removing anything.
                foreach (var entry in plan)
                {
                    var stack = entry.Stack;
                    if (!stack.Source.Valid(player) || !stack.Source.Allows(ShopkeeperState.PrefabOf(stack.Item)) ||
                        !stack.Source.Inventory.GetAllItems().Contains(stack.Item) || stack.Item.m_stack < entry.Amount)
                        return PaymentResult.Changed;
                }
            }
            catch (Exception ex) { Log.LogWarning(ex); return PaymentResult.Changed; }
            try
            {
                foreach (var entry in plan)
                {
                    var source = entry.Stack.Source;
                    if (!source.Inventory.RemoveItem(entry.Stack.Item, entry.Amount))
                        throw new InvalidOperationException("Merchant payment interrupted.");
                    source.Sync();
                }
                return PaymentResult.Paid;
            }
            catch (Exception ex) { Log.LogError(ex); return PaymentResult.Interrupted; }
        }

        private void ExecuteHostShopkeeper(PendingMerchantTransaction tx, ZDO zdo)
        {
            if (!CanReceiveShopkeeper(tx.ShopkeeperOutput, tx.ShopkeeperOutputAmounts))
            { FinishShopkeeperRequest("Insufficient inventory space."); return; }
            if (!LoadHostPurchase() || _hostPurchase != null || World.SavePending)
            { FinishShopkeeperRequest("Previous payment requires recovery."); return; }
            _hostPurchase = new PaymentJournal { Token = tx.Token, Shopkeeper = true, Status = PaymentStage.TakingPayment, Prefabs = tx.Items, Amounts = tx.Amounts };
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
            { FinishShopkeeperRequest("Payment journal unavailable."); return; }
            PaymentResult paid = TakeShopkeeperPayment(tx.Items, tx.Amounts);
            if (paid != PaymentResult.Paid)
            {
                if (paid == PaymentResult.Changed) DeletePayment(HostPurchasePath, ref _hostPurchase, ref _hostPurchaseBlocked);
                else BlockHostPurchase();
                FinishShopkeeperRequest(PaymentMessage(paid)); return;
            }
            if (!SaveShopkeeperProfile()) { BlockHostPurchase(); FinishShopkeeperRequest("Character save failed; recovery required."); return; }
            _hostPurchase.Status = PaymentStage.Paid;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked))
            { FinishShopkeeperRequest("Payment recovery required."); return; }
            bool saved = PersistShopkeeper(tx, zdo, out _);
            if (saved) AcceptShopkeeperLedger(tx.Merchant, tx.ShopkeeperLedger);
            var result = FinishHostPurchase();
            FinishShopkeeperRequest(result == HostPurchaseStatus.Delivered ? "" : HostPurchaseMessage(result));
        }

        // Called by the existing host purchase recovery only for shopkeeper receipts.
        private HostPurchaseStatus FinishHostShopkeeper(TransactionReceipt receipt)
        {
            if (receipt != null && Protocol.ReadRequest(receipt.Kind) != Request.Shopkeeper)
            { BlockHostPurchase(); return HostPurchaseStatus.Blocked; }
            string[] items = receipt == null ? _hostPurchase.Prefabs : receipt.Items;
            int[] amounts = receipt == null ? _hostPurchase.Amounts : receipt.Amounts;
            if (items == null || amounts == null || items.Length != amounts.Length)
            { BlockHostPurchase(); return HostPurchaseStatus.Blocked; }
            if (!CanReceiveShopkeeper(items, amounts)) return HostPurchaseStatus.Pending;
            _hostPurchase.Status = PaymentStage.ApplyingOutcome;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked)) return HostPurchaseStatus.Blocked;
            try
            {
                if (!DeliverShopkeeperItems(items, amounts) || !SaveShopkeeperProfile()) { BlockHostPurchase(); return HostPurchaseStatus.Blocked; }
            }
            catch (Exception ex) { Log.LogError(ex); BlockHostPurchase(); return HostPurchaseStatus.Blocked; }
            _hostPurchase.Status = PaymentStage.Applied;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked)) return HostPurchaseStatus.Blocked;
            AcknowledgeHostPurchase();
            return receipt == null ? HostPurchaseStatus.Refunded : HostPurchaseStatus.Delivered;
        }

        // A paid/applied journal is only durable once the corresponding character
        // inventory has been saved. Interrupted stages remain blocked for reconciliation.
        private static bool SaveShopkeeperProfile()
        {
            try
            {
                if (Player.m_localPlayer == null || Game.instance == null ||
                    SaveSystem.HasSessionFlag(SaveSystemSessionFlags.DontSaveCharacter)) return false;
                var profile = Game.instance.GetPlayerProfile();
                if (profile == null) return false;
                profile.SavePlayerData(Player.m_localPlayer);
                return profile.Save();
            }
            catch (Exception ex) { Log.LogError("Shopkeeper character save failed: " + ex); return false; }
        }

        private static bool CanReceiveShopkeeper(string[] items, int[] amounts)
        {
            var inventory = Player.m_localPlayer?.GetInventory();
            if (inventory == null || items == null || amounts == null || items.Length != amounts.Length || items.Length > 1) return false;
            for (int i = 0; i < items.Length; i++)
            {
                var drop = ShopkeeperState.Item(items[i]);
                if (drop == null || !ShopkeeperState.Supported(items[i]) || amounts[i] <= 0) return false;
                var template = drop.m_itemData.Clone();
                template.m_dropPrefab = ObjectDB.instance.GetItemPrefab(items[i]);
                template.m_worldLevel = (byte)Game.m_worldLevel;
                if (GetInventoryCapacity(inventory, template, template.m_shared.m_maxStackSize) < amounts[i] ||
                    !inventory.CanAddItem(template, amounts[i])) return false;
            }
            return true;
        }

        private static bool DeliverShopkeeperItems(string[] items, int[] amounts)
        {
            if (!CanReceiveShopkeeper(items, amounts)) return false;
            var inventory = Player.m_localPlayer.GetInventory();
            for (int i = 0; i < items.Length; i++)
            {
                var template = ShopkeeperState.Item(items[i]).m_itemData.Clone();
                template.m_dropPrefab = ObjectDB.instance.GetItemPrefab(items[i]);
                template.m_worldLevel = (byte)Game.m_worldLevel;
                for (int left = amounts[i]; left > 0;)
                {
                    var stack = template.Clone();
                    int n = Math.Min(left, stack.m_shared.m_maxStackSize);
                    stack.m_stack = n;
                    if (!inventory.AddItem(stack)) throw new InvalidOperationException("Merchant delivery interrupted.");
                    left -= n;
                }
            }
            return true;
        }

        private bool ShopkeeperAssetsReady => NetworkReady && _shopkeeper != null &&
            _shopkeeper.InRange(Player.m_localPlayer) && _shopkeeperToken == 0 &&
            (RemoteClient ? _paymentLoaded && !_paymentBlocked && _paymentJournal == null : HasHostContext && !_hostPurchaseBlocked && _hostPurchase == null);

        private void RequestShopkeeper(ShopkeeperOperation op, string prefab = "", int n = 0, int quote = 0)
        {
            if (_shopkeeper == null || !_shopkeeper.InRange(Player.m_localPlayer) || !NetworkReady || State == null) return;
            long token = 0;
            if (op != ShopkeeperOperation.Read)
            {
                if (op == ShopkeeperOperation.LegacyDepositCoins || op == ShopkeeperOperation.LegacySell) return;
                if (!ShopkeeperAssetsReady) { RedrawShopkeeper("Previous transaction pending or recovery required."); return; }
                token = ++_requestSequence;
                _shopkeeperToken = token;
                _shopkeeperDeadline = Time.unscaledTime + 35f;
                _shopkeeperDeposit = op == ShopkeeperOperation.DepositStock;
                _shopkeeperPayment = _shopkeeperDeposit ? prefab :
                    op == ShopkeeperOperation.Buy ? Prefabs.Coins : "";
                long payment = op == ShopkeeperOperation.Buy ? (long)n * quote : string.IsNullOrEmpty(_shopkeeperPayment) ? 0 : n;
                if (payment > ShopkeeperState.MaxAmount) { FinishShopkeeperRequest("Total too large."); return; }
                _shopkeeperPaymentAmount = (int)payment;
                if (payment > 0 && (_shopkeeperDeposit ? ShopkeeperStockSources.Count(Player.m_localPlayer, _shopkeeperPayment) :
                    ShopkeeperState.Count(Player.m_localPlayer.GetInventory(), _shopkeeperPayment)) < payment)
                { FinishShopkeeperRequest("Insufficient items or coins."); return; }
                string output = op == ShopkeeperOperation.WithdrawStock || op == ShopkeeperOperation.Buy ? prefab :
                    op == ShopkeeperOperation.WithdrawCoins ? Prefabs.Coins : "";
                long give = string.IsNullOrEmpty(output) ? 0 : n;
                _shopkeeperPendingOutput = output;
                _shopkeeperPendingOutputAmount = give > ShopkeeperState.MaxAmount ? 0 : (int)give;
                if (give > ShopkeeperState.MaxAmount || (give > 0 && !CanReceiveShopkeeper(new[] { output }, new[] { (int)give })))
                { FinishShopkeeperRequest("Insufficient inventory space or total too large."); return; }
                RedrawShopkeeper("Processing...");
            }
            string id = _shopkeeper.Data.m_uid.ToString();
            if (RemoteClient) SendRequestPacket(Request.Shopkeeper, token, id, prefab, (int)op, new[] { n, quote });
            else HandleShopkeeperRequest(0, Player.m_localPlayer.GetPlayerID(), token, null, id, prefab, (int)op, new[] { n, quote });
        }

        private bool CanReceivePendingShopkeeperOutput() => _shopkeeperPendingOutputAmount == 0 ||
            CanReceiveShopkeeper(new[] { _shopkeeperPendingOutput }, new[] { _shopkeeperPendingOutputAmount });

        private bool MatchesShopkeeperPayment(string[] items, int[] amounts) =>
            _shopkeeperPaymentAmount == 0 ? items.Length == 0 :
            items.Length == 1 && items[0] == _shopkeeperPayment && amounts[0] == _shopkeeperPaymentAmount;

        private void ReceiveShopkeeperLedger(long token, ZPackage pkg)
        {
            string id = pkg.ReadString(), ledger = pkg.ReadString();
            AcceptShopkeeperLedger(id, ledger);
            if (token != 0 && token == _shopkeeperToken) FinishShopkeeperRequest("");
        }

        private void AcceptShopkeeperLedger(string id, string ledger)
        {
            if (_shopkeeper == null || !_shopkeeper.Valid || _shopkeeper.Data.m_uid.ToString() != id ||
                !ShopkeeperState.TryDecode(ledger, out _)) return;
            bool changed = _shopkeeperServerLedger != ledger || _shopkeeperServerId != id;
            _shopkeeperServerId = id;
            _shopkeeperServerLedger = ledger;
            if (changed && IsMenuOpen && IsShopkeeperPage && _window.Root != null &&
                !ValeriusUI.UI.IsInteracting(_window.Root)) RedrawShopkeeper();
        }

        private bool ReadShopkeeperForMenu(out ShopkeeperState state)
        {
            state = null;
            return _shopkeeper != null && _shopkeeper.Valid &&
                _shopkeeperServerId == _shopkeeper.Data.m_uid.ToString() &&
                ShopkeeperState.TryDecode(_shopkeeperServerLedger, out state);
        }

        private void FinishShopkeeperRequest(string status)
        {
            _shopkeeperToken = 0;
            _shopkeeperPendingOutputAmount = 0;
            _shopkeeperPendingOutput = null;
            _shopkeeperDeposit = false;
            _nextPlayerLedgerRead = 0;
            status = CompletePlayerStockEdit(status);
            if (IsMenuOpen && IsShopkeeperPage) RedrawShopkeeper(status);
        }

        internal bool ShopkeeperRemovalAllowed(ShopkeeperInteraction merchant)
        {
            if (merchant == null || !merchant.Valid) return false;
            if (_shopkeeperToken != 0 && _shopkeeper == merchant) return false;
            if (RemoteClient || !World.IsHost(WorldUid)) return true;
            if (!LoadShopkeeperLedger(merchant.Data, out string key, out var ledger) ||
                _pending.Values.Any(tx => tx.ShopkeeperKey == key)) return false;
            return ledger.Coins == 0 && ledger.Listings.All(row => row.Stock == 0);
        }

        private void ResetShopkeeperNetwork()
        {
            ResetShopkeeperNameRequest();
            ResetPlayerStockEditor();
            ResetShopkeeperPlacement();
            _shopkeeperToken = 0;
            _shopkeeperPendingOutputAmount = 0;
            _shopkeeperPendingOutput = null;
            _shopkeeperDeposit = false;
            _shopkeeperServerId = _shopkeeperServerLedger = null;
            _nextPlayerLedgerRead = 0;
        }

        private void UpdateShopkeeperRequest()
        {
            UpdateShopkeeperNameRequest();
            if (_shopkeeperToken != 0 && Time.unscaledTime >= _shopkeeperDeadline &&
                (_paymentJournal == null || _paymentJournal.Token != _shopkeeperToken))
            {
                if (RemoteClient) SendCommit(Request.Abort, _shopkeeperToken);
                FinishShopkeeperRequest("Request timed out.");
            }
            TickPlayerStockEdits();
            if (!IsMenuOpen || !IsShopkeeperPage || _navigation.Page == MenuPage.PlayerAppearance ||
                Time.unscaledTime < _nextPlayerLedgerRead) return;
            _nextPlayerLedgerRead = Time.unscaledTime + 2f;
            RequestShopkeeper(ShopkeeperOperation.Read);
        }
    }
}
