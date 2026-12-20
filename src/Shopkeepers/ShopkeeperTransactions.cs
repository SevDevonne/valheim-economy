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
        public bool Packed { get; set; }
        public string PackedName { get; set; }
        public string PackedAppearance { get; set; }
        public long PackedAt { get; set; }
        public ShopkeeperSale[] Sales { get; set; } = Array.Empty<ShopkeeperSale>();
        public int SaleReceiptStart { get; set; }
        public long SalesPreviouslyCollected { get; set; }

        internal ShopkeeperLedgerRecord Copy() => new ShopkeeperLedgerRecord
        { Key = Key, Ledger = Ledger, Owner = Owner, LegacyKey = LegacyKey,
            Packed = Packed, PackedName = PackedName, PackedAppearance = PackedAppearance, PackedAt = PackedAt,
            Sales = Sales, SaleReceiptStart = SaleReceiptStart, SalesPreviouslyCollected = SalesPreviouslyCollected };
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
        internal void SetMerchantLedger(string key, string ledger, ShopkeeperSale sale = null,
            int collected = 0, int remaining = 0)
        {
            var updated = _shopkeeperLedgers[key].Copy();
            updated.Ledger = ledger;
            if (sale != null)
                updated.Sales = (updated.Sales ?? Array.Empty<ShopkeeperSale>()).Concat(new[] { sale }).ToArray();
            if (collected > 0)
            {
                if (remaining == 0)
                {
                    updated.SaleReceiptStart = updated.Sales?.Length ?? 0;
                    updated.SalesPreviouslyCollected = 0;
                }
                else updated.SalesPreviouslyCollected += collected;
            }
            _shopkeeperLedgers[key] = updated;
        }

        internal void CreateMerchantLedger(string id, long owner, string ledger, string legacy)
        {
            var record = MerchantRecord(legacy)?.Copy() ?? new ShopkeeperLedgerRecord();
            record.Key = id;
            record.Owner = owner;
            record.Ledger = ledger;
            record.LegacyKey = legacy;
            _shopkeeperLedgers.Add(id, record);
            if (!string.IsNullOrEmpty(legacy)) _shopkeeperLedgers.Remove(legacy);
        }

        internal ShopkeeperLedgerRecord[] PackedMerchants(long owner) =>
            _shopkeeperLedgers.Values.Where(record => record.Owner == owner && record.Packed)
                .OrderBy(record => record.PackedAt).ThenBy(record => record.Key, StringComparer.Ordinal).ToArray();

        internal bool PackedNameTaken(string name) =>
            _shopkeeperLedgers.Values.Any(record => record.Packed &&
                ShopkeeperNames.Same(record.PackedName, name));

        internal void SetPackedMerchant(string key, bool packed, string name, string appearance)
        {
            var updated = _shopkeeperLedgers[key].Copy();
            updated.Packed = packed;
            updated.PackedAt = packed ? DateTime.UtcNow.Ticks : 0L;
            updated.PackedName = name;
            updated.PackedAppearance = appearance;
            _shopkeeperLedgers[key] = updated;
        }

        internal ShopkeeperLedgerRecord[] MigratedMerchants(string legacy) =>
            _shopkeeperLedgers.Values.Where(record => record.LegacyKey == legacy).Take(2).ToArray();

    }

    internal enum ShopkeeperOperation
    {
        Read, Prices, Remove, DepositStock, WithdrawStock, LegacyDepositCoins, WithdrawCoins, Buy, LegacySell, BuyCart, StockBatch, History
    }

    public partial class Plugin
    {
        private long _shopkeeperToken;
        private float _shopkeeperDeadline, _nextPlayerLedgerRead;
        private bool _shopkeeperDeposit;
        private string[] _shopkeeperPaymentItems = Array.Empty<string>();
        private int[] _shopkeeperPaymentAmounts = Array.Empty<int>();
        private string[] _shopkeeperPendingOutputs = Array.Empty<string>();
        private int[] _shopkeeperPendingOutputAmounts = Array.Empty<int>();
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

        private bool ShopkeeperMailboxAccess(ZDO zdo, long player, Vector3 position, ZNetPeer peer)
        {
            bool admin = peer == null ? RestrictionsRemoved : ServerAllowsAdminTest(peer);
            return State != null && (admin || (State.MailboxUnlocked && State.ShopkeeperUnlocked)) &&
                zdo != null && player > 0 && zdo.GetLong(ZDOVars.s_creator, 0L) == player &&
                MailboxLocations.NearMailbox(position, out _);
        }

        private bool ShopkeeperAccess(ZDO zdo, long player, Vector3 position, ShopkeeperOperation op, bool viaMailbox, ZNetPeer peer)
        {
            if (viaMailbox)
                return op != ShopkeeperOperation.Buy && op != ShopkeeperOperation.BuyCart &&
                    ShopkeeperMailboxAccess(zdo, player, position, peer);
            if (zdo == null || player <= 0 || !((position - zdo.GetPosition()).sqrMagnitude <= MerchantAccess.InteractionRangeSquared)) return false;
            bool owner = player == zdo.GetLong(ZDOVars.s_creator, 0L);
            return op == ShopkeeperOperation.Read || owner == (op != ShopkeeperOperation.Buy && op != ShopkeeperOperation.BuyCart);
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
                if (record.Packed || record.Owner != owner ||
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
                    if (migrated.Length != 1 || State.MerchantRecord(legacy) != null || migrated[0].Packed || migrated[0].Owner != owner ||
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
                if (oldRecord.Packed || !ShopkeeperState.TryDecode(oldRecord.Ledger, out ledger)) return false;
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
            catch (Exception ex) { LogWarningOnce("Could not send the updated shopkeeper stock and earnings: " + ex.Message); }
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
            bool cart = operation == (int)ShopkeeperOperation.BuyCart;
            bool stockBatch = operation == (int)ShopkeeperOperation.StockBatch;
            if (operation < 0 || operation > (int)ShopkeeperOperation.History ||
                (cart || stockBatch ? args.Length != 0 || prefab.Length > 8192 :
                    args.Length != 2 || prefab.Length > 128 || !ShopkeeperState.Bounded(args[0]) || !ShopkeeperState.Bounded(args[1])))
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
            bool viaMailbox = id.StartsWith(MailShopkeeperPrefix, StringComparison.Ordinal);
            if (viaMailbox) id = id.Substring(MailShopkeeperPrefix.Length);
            if (!ResolveShopkeeper(id, out var zdo) || !ShopkeeperAccess(zdo, player, position, op, viaMailbox, peer) ||
                !LoadShopkeeperLedger(zdo, out var key, out var ledger))
            { RejectShopkeeper(peerId, token, "Merchant unavailable."); return; }
            if (op == ShopkeeperOperation.Read)
            {
                SendShopkeeperLedger(peerId, token, zdo, ledger.Encode());
                return;
            }

            if (op == ShopkeeperOperation.History)
            {
                SendShopkeeperHistory(peerId, token, id, State.MerchantRecord(key));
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
            if (cart)
            {
                PrepareShopkeeperCart(peerId, player, token, peer, id, zdo, key, ledger, prefab);
                return;
            }
            if (stockBatch)
            {
                PrepareShopkeeperStockBatch(peerId, player, token, peer, id, zdo, key, ledger, prefab, viaMailbox);
                return;
            }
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
                if (updated != State.MerchantRecord(key).Ledger && !TryPersist(() => State.SetMerchantLedger(key, updated)))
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
                ViaMailbox = viaMailbox,
                ShopkeeperKey = key, ShopkeeperLedger = ledger.Encode(), ShopkeeperId = zdo.m_uid,
                ShopkeeperCreator = zdo.GetLong(ZDOVars.s_creator, 0L),
                Items = take > 0 ? new[] { input } : Array.Empty<string>(),
                Amounts = take > 0 ? new[] { take } : Array.Empty<int>(),
                ShopkeeperSaleLines = op == ShopkeeperOperation.Buy
                    ? new[] { new ShopkeeperSaleLine { Prefab = prefab, Quantity = n, UnitPrice = quote } } : null,
                ShopkeeperCollectedCoins = coins ? n : 0,
                ShopkeeperRemainingCoins = coins ? ledger.Coins : 0,
                ShopkeeperOutput = give > 0 ? new[] { output } : Array.Empty<string>(),
                ShopkeeperOutputAmounts = give > 0 ? new[] { give } : Array.Empty<int>(),
                Expires = DateTime.UtcNow.AddSeconds(30).Ticks
            };
            PrepareShopkeeperTransaction(tx, peer, zdo);
        }

        private void PrepareShopkeeperTransaction(PendingMerchantTransaction tx, ZNetPeer peer, ZDO zdo)
        {
            if (peer == null) { ExecuteHostShopkeeper(tx, zdo); return; }
            // Reserve the entire ledger while settlement is pending; no stock mutation before commit.
            _pending[tx.Peer] = tx;
            Respond(tx.Peer, Reply.Prepared, tx.Token, p =>
            {
                p.Write((int)Request.Shopkeeper);
                Packet.WriteAmounts(p, tx.Items, tx.Amounts);
            });
        }

        private static int StockEditPhase(StockEdit edit) =>
            edit.Operation == ShopkeeperOperation.DepositStock ? 0 :
            edit.Operation == ShopkeeperOperation.WithdrawStock ? 1 : 2;

        // Batches are homogeneous for transfers; metadata-only edits can mix price changes
        // and empty listing removals. This keeps existing payment/receipt recovery intact.
        private void PrepareShopkeeperStockBatch(long peerId, long player, long token, ZNetPeer peer,
            string id, ZDO zdo, string key, ShopkeeperState ledger, string encoded, bool viaMailbox)
        {
            var edits = new List<StockEdit>();
            try
            {
                var packet = new ZPackage(encoded);
                int count = packet.ReadInt();
                if (count <= 0 || count > TransferLimits.MaximumItemTypes) throw new InvalidOperationException();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < count; ++i)
                {
                    var edit = new StockEdit
                    {
                        Prefab = packet.ReadString(), Operation = (ShopkeeperOperation)packet.ReadInt(),
                        Quantity = packet.ReadInt(), Price = packet.ReadInt()
                    };
                    if (string.IsNullOrEmpty(edit.Prefab) || edit.Prefab.Length > 100 ||
                        edit.Prefab == Prefabs.Coins || !seen.Add(edit.Prefab) || !ShopkeeperState.Supported(edit.Prefab) ||
                        !ShopkeeperState.Bounded(edit.Quantity) || !ShopkeeperState.Bounded(edit.Price) ||
                        (edit.Operation != ShopkeeperOperation.DepositStock && edit.Operation != ShopkeeperOperation.WithdrawStock &&
                         edit.Operation != ShopkeeperOperation.Prices && edit.Operation != ShopkeeperOperation.Remove))
                        throw new InvalidOperationException();
                    if (edits.Count > 0 && StockEditPhase(edit) != StockEditPhase(edits[0])) throw new InvalidOperationException();
                    if (StockEditPhase(edit) < 2 && edit.Quantity == 0) throw new InvalidOperationException();
                    edits.Add(edit);
                }
                if (packet.GetPos() != packet.Size()) throw new InvalidOperationException();
            }
            catch (Exception) { RejectShopkeeper(peerId, token, "Invalid stock adjustment."); return; }

            int phase = StockEditPhase(edits[0]);
            foreach (var edit in edits)
            {
                var row = ledger.Find(edit.Prefab);
                if (row == null && (edit.Operation == ShopkeeperOperation.DepositStock || edit.Operation == ShopkeeperOperation.Prices)
                    && ledger.Listings.Count < ShopkeeperState.MaxListings)
                {
                    row = new ShopkeeperListing { Prefab = edit.Prefab };
                    ledger.Listings.Add(row);
                }
                if (row == null) { RejectShopkeeper(peerId, token, "Listing unavailable or merchant limit reached."); return; }
                switch (edit.Operation)
                {
                    case ShopkeeperOperation.DepositStock:
                        if (edit.Quantity > ShopkeeperState.DepositCapacity(edit.Prefab, row.Stock))
                        { RejectShopkeeper(peerId, token, "Merchant stock limit reached."); return; }
                        row.Stock += edit.Quantity;
                        break;
                    case ShopkeeperOperation.WithdrawStock:
                        if (edit.Quantity > row.Stock)
                        { RejectShopkeeper(peerId, token, "Not enough merchant stock."); return; }
                        row.Stock -= edit.Quantity;
                        break;
                    case ShopkeeperOperation.Prices:
                        row.SellPrice = edit.Price;
                        break;
                    case ShopkeeperOperation.Remove:
                        if (row.Stock != 0)
                        { RejectShopkeeper(peerId, token, "Withdraw stock first."); return; }
                        ledger.Listings.Remove(row);
                        break;
                }
            }

            string updated = ledger.Encode();
            if (phase == 2)
            {
                if (updated != State.MerchantRecord(key).Ledger && !TryPersist(() => State.SetMerchantLedger(key, updated)))
                { RejectShopkeeper(peerId, token, SaveRejected); return; }
                SendShopkeeperLedger(peerId, token, zdo, updated);
                return;
            }

            var names = edits.Select(edit => edit.Prefab).ToArray();
            var amounts = edits.Select(edit => edit.Quantity).ToArray();
            var tx = new PendingMerchantTransaction
            {
                Kind = Request.Shopkeeper, Peer = peerId, Player = player, Token = token, Merchant = id,
                ViaMailbox = viaMailbox,
                ShopkeeperKey = key, ShopkeeperLedger = updated, ShopkeeperId = zdo.m_uid,
                ShopkeeperCreator = zdo.GetLong(ZDOVars.s_creator, 0L),
                Items = phase == 0 ? names : Array.Empty<string>(),
                Amounts = phase == 0 ? amounts : Array.Empty<int>(),
                ShopkeeperOutput = phase == 1 ? names : Array.Empty<string>(),
                ShopkeeperOutputAmounts = phase == 1 ? amounts : Array.Empty<int>(),
                Expires = DateTime.UtcNow.AddSeconds(30).Ticks
            };
            PrepareShopkeeperTransaction(tx, peer, zdo);
        }

        private void PrepareShopkeeperCart(long peerId, long player, long token, ZNetPeer peer,
            string id, ZDO zdo, string key, ShopkeeperState ledger, string encoded)
        {
            var orders = new List<ShopkeeperOrder>();
            try
            {
                var packet = new ZPackage(encoded);
                int count = packet.ReadInt();
                if (count <= 0 || count > TransferLimits.MaximumItemTypes) throw new InvalidOperationException();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    var order = new ShopkeeperOrder { Prefab = packet.ReadString(), Quantity = packet.ReadInt(), Price = packet.ReadInt() };
                    if (string.IsNullOrEmpty(order.Prefab) || order.Prefab.Length > 100 || order.Prefab == Prefabs.Coins ||
                        !seen.Add(order.Prefab) || !ShopkeeperState.Bounded(order.Quantity) || order.Quantity == 0 ||
                        !ShopkeeperState.Bounded(order.Price) || order.Price == 0) throw new InvalidOperationException();
                    orders.Add(order);
                }
                if (packet.GetPos() != packet.Size()) throw new InvalidOperationException();
            }
            catch (Exception) { RejectShopkeeper(peerId, token, "Invalid purchase cart."); return; }

            long total = ShopkeeperCartTotal(orders);
            if (total <= 0 || total > ShopkeeperState.MaxAmount - ledger.Coins)
            { RejectShopkeeper(peerId, token, "Merchant earnings are full or total too large."); return; }
            foreach (var order in orders)
            {
                var row = ledger.Find(order.Prefab);
                if (row == null || !ShopkeeperState.Supported(order.Prefab) ||
                    row.SellPrice != order.Price || row.Stock < order.Quantity)
                { RejectShopkeeper(peerId, token, "Stock or price changed. Review the cart."); return; }
                row.Stock -= order.Quantity;
            }
            ledger.Coins += (int)total;
            var tx = new PendingMerchantTransaction
            {
                Kind = Request.Shopkeeper, Peer = peerId, Player = player, Token = token, Merchant = id,
                ShopkeeperKey = key, ShopkeeperLedger = ledger.Encode(), ShopkeeperId = zdo.m_uid,
                ShopkeeperCreator = zdo.GetLong(ZDOVars.s_creator, 0L),
                Items = new[] { Prefabs.Coins }, Amounts = new[] { (int)total },
                ShopkeeperSaleLines = orders.Select(order => new ShopkeeperSaleLine
                { Prefab = order.Prefab, Quantity = order.Quantity, UnitPrice = order.Price }).ToArray(),
                ShopkeeperOutput = orders.Select(order => order.Prefab).ToArray(),
                ShopkeeperOutputAmounts = orders.Select(order => order.Quantity).ToArray(),
                Expires = DateTime.UtcNow.AddSeconds(30).Ticks
            };
            PrepareShopkeeperTransaction(tx, peer, zdo);
        }

        private bool PersistShopkeeper(PendingMerchantTransaction tx, ZDO zdo, out TransactionReceipt receipt)
        {
            TransactionReceipt result = null;
            bool saved = TryPersist(() =>
            {
                var previous = State.MerchantRecord(tx.ShopkeeperKey);
                var sale = tx.ShopkeeperSaleLines == null ? null : new ShopkeeperSale
                { UtcTicks = DateTime.UtcNow.Ticks, Lines = tx.ShopkeeperSaleLines };
                var sales = tx.ShopkeeperCollectedCoins > 0
                    ? (previous.Sales ?? Array.Empty<ShopkeeperSale>()).Skip(previous.SaleReceiptStart).ToArray() : null;
                State.SetMerchantLedger(tx.ShopkeeperKey, tx.ShopkeeperLedger, sale,
                    tx.ShopkeeperCollectedCoins, tx.ShopkeeperRemainingCoins);
                result = RecordReceipt(tx, coins: tx.ShopkeeperCollectedCoins,
                    items: tx.ShopkeeperOutput, amounts: tx.ShopkeeperOutputAmounts, shopkeeperSales: sales,
                    previouslyCollected: previous.SalesPreviouslyCollected, remainingCoins: tx.ShopkeeperRemainingCoins);
            });
            receipt = result;
            if (saved) ProjectShopkeeperLedger(zdo, tx.ShopkeeperLedger);
            return saved;
        }

        private void CommitShopkeeper(PendingMerchantTransaction tx, ZNetPeer peer)
        {
            var record = State.MerchantRecord(tx.ShopkeeperKey);
            if (record == null || record.Packed || record.Owner != tx.ShopkeeperCreator ||
                !ResolveShopkeeper(tx.Merchant, out var zdo) || zdo.m_uid != tx.ShopkeeperId ||
                zdo.GetLong(ZDOVars.s_creator, 0L) != tx.ShopkeeperCreator ||
                ShopkeeperKey(zdo) != tx.ShopkeeperKey ||
                !ShopkeeperOwnership.IsUnique(zdo, tx.ShopkeeperKey, record.LegacyKey) ||
                !TryShopkeeperPeer(peer, tx.Player, out var pos) ||
                !(tx.ViaMailbox ? ShopkeeperMailboxAccess(zdo, tx.Player, pos, peer) :
                    (pos - zdo.GetPosition()).sqrMagnitude <= MerchantAccess.InteractionRangeSquared))
            { Reject(tx.Peer, tx.Token, "Merchant moved or unavailable. Payment will be recovered."); return; }
            if (!PersistShopkeeper(tx, zdo, out var receipt))
            { Reject(tx.Peer, tx.Token, SaveRejected); return; }
            SendTransactionReceipt(tx.Peer, receipt);
            SendShopkeeperLedger(tx.Peer, 0, zdo, tx.ShopkeeperLedger);
        }

        // The quantity-only ledger accepts only the same ordinary items as the original menu.
        private PaymentResult TakeShopkeeperPayment(string[] items, int[] amounts, out bool inventoryChanged)
        {
            inventoryChanged = false;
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
            catch (Exception ex) { Log.LogWarning("Could not check the items required for the shopkeeper payment: " + ex.Message); return PaymentResult.Changed; }
            try
            {
                foreach (var entry in plan)
                {
                    var source = entry.Stack.Source;
                    if (!source.Inventory.RemoveItem(entry.Stack.Item, entry.Amount))
                        throw new InvalidOperationException("Merchant payment interrupted.");
                    source.Sync();
                    inventoryChanged |= source.Container == null;
                }
                return PaymentResult.Paid;
            }
            catch (Exception ex) { Log.LogError("Could not complete the shopkeeper payment: " + ex); return PaymentResult.Interrupted; }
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
            PaymentResult paid = TakeShopkeeperPayment(tx.Items, tx.Amounts, out bool inventoryChanged);
            if (paid != PaymentResult.Paid)
            {
                if (paid == PaymentResult.Changed) DeletePayment(HostPurchasePath, ref _hostPurchase, ref _hostPurchaseBlocked);
                else BlockHostPurchase();
                FinishShopkeeperRequest(PaymentMessage(paid)); return;
            }
            if (inventoryChanged && !SaveShopkeeperProfile()) { BlockHostPurchase(); FinishShopkeeperRequest("Character save failed; recovery required."); return; }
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
                if (!DeliverShopkeeperItems(items, amounts) || (items.Length > 0 && !SaveShopkeeperProfile())) { BlockHostPurchase(); return HostPurchaseStatus.Blocked; }
            }
            catch (Exception ex) { Log.LogError("Could not deliver the shopkeeper items or refund: " + ex); BlockHostPurchase(); return HostPurchaseStatus.Blocked; }
            _hostPurchase.Status = PaymentStage.Applied;
            if (!SavePayment(HostPurchasePath, _hostPurchase, ref _hostPurchaseBlocked)) return HostPurchaseStatus.Blocked;
            AcknowledgeHostPurchase();
            if (receipt?.ShopkeeperSales != null)
                ShowShopkeeperCollectionReceipt(receipt.Merchant, receipt.ShopkeeperSales, receipt.Coins,
                    receipt.ShopkeeperPreviouslyCollected, receipt.ShopkeeperRemainingCoins);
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
            catch (Exception ex) { Log.LogError("Could not save the player character after a shopkeeper trade: " + ex); return false; }
        }

        private static bool CanReceiveShopkeeper(string[] items, int[] amounts)
        {
            var inventory = Player.m_localPlayer?.GetInventory();
            if (inventory == null || items == null || amounts == null || items.Length != amounts.Length || items.Length > TransferLimits.MaximumItemTypes ||
                items.Distinct(StringComparer.Ordinal).Count() != items.Length) return false;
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
            return CanFitInventoryChanges(items.Select((prefab, i) => new KeyValuePair<string, long>(prefab, amounts[i])));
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

        private bool ShopkeeperAssetsReady => NetworkReady && ShopkeeperSessionValid && _shopkeeperToken == 0 &&
            (RemoteClient ? _paymentLoaded && !_paymentBlocked && _paymentJournal == null : HasHostContext && !_hostPurchaseBlocked && _hostPurchase == null);

        private void RequestShopkeeper(ShopkeeperOperation op, string prefab = "", int n = 0, int quote = 0)
        {
            if (!ShopkeeperSessionValid || !NetworkReady || State == null) return;
            long token = 0;
            if (op != ShopkeeperOperation.Read)
            {
                if (op == ShopkeeperOperation.LegacyDepositCoins || op == ShopkeeperOperation.LegacySell) return;
                if (!ShopkeeperAssetsReady) { RedrawShopkeeper("Previous transaction pending or recovery required."); return; }
                token = ++_requestSequence;
                _shopkeeperToken = token;
                _shopkeeperDeadline = Time.unscaledTime + 35f;
                _shopkeeperDeposit = op == ShopkeeperOperation.DepositStock;
                string paymentItem = _shopkeeperDeposit ? prefab :
                    op == ShopkeeperOperation.Buy ? Prefabs.Coins : "";
                long payment = op == ShopkeeperOperation.Buy ? (long)n * quote : string.IsNullOrEmpty(paymentItem) ? 0 : n;
                if (payment > ShopkeeperState.MaxAmount) { FinishShopkeeperRequest("Total too large."); return; }
                _shopkeeperPaymentItems = payment > 0 ? new[] { paymentItem } : Array.Empty<string>();
                _shopkeeperPaymentAmounts = payment > 0 ? new[] { (int)payment } : Array.Empty<int>();
                if (payment > 0 && (_shopkeeperDeposit ? ShopkeeperStockSources.Count(Player.m_localPlayer, paymentItem) :
                    ShopkeeperState.Count(Player.m_localPlayer.GetInventory(), paymentItem)) < payment)
                { FinishShopkeeperRequest("Insufficient items or coins."); return; }
                string output = op == ShopkeeperOperation.WithdrawStock || op == ShopkeeperOperation.Buy ? prefab :
                    op == ShopkeeperOperation.WithdrawCoins ? Prefabs.Coins : "";
                long give = string.IsNullOrEmpty(output) ? 0 : n;
                _shopkeeperPendingOutputs = give > 0 ? new[] { output } : Array.Empty<string>();
                _shopkeeperPendingOutputAmounts = give > 0 ? new[] { (int)give } : Array.Empty<int>();
                if (give > ShopkeeperState.MaxAmount || (give > 0 && !CanReceiveShopkeeper(new[] { output }, new[] { (int)give })))
                { FinishShopkeeperRequest("Insufficient inventory space or total too large."); return; }
                RedrawShopkeeper("Processing...");
            }
            string id = ShopkeeperRequestId;
            if (RemoteClient) SendRequestPacket(Request.Shopkeeper, token, id, prefab, (int)op, new[] { n, quote });
            else HandleShopkeeperRequest(0, Player.m_localPlayer.GetPlayerID(), token, null, id, prefab, (int)op, new[] { n, quote });
        }

        private void RequestShopkeeperStockBatch(StockEdit[] edits)
        {
            if (!ShopkeeperAssetsReady || State == null || !ShopkeeperOwner ||
                edits == null || edits.Length == 0 || edits.Length > TransferLimits.MaximumItemTypes)
            { FinishShopkeeperRequest("Stock adjustment unavailable."); return; }

            int phase = StockEditPhase(edits[0]);
            var names = edits.Select(edit => edit.Prefab).ToArray();
            var amounts = edits.Select(edit => edit.Quantity).ToArray();
            if (phase == 0)
            {
                var counts = ShopkeeperStockSources.Counts(Player.m_localPlayer);
                if (edits.Any(edit => !counts.TryGetValue(edit.Prefab, out int count) || count < edit.Quantity))
                { FinishShopkeeperRequest("Insufficient items."); return; }
            }
            if (phase == 1 && !CanReceiveShopkeeper(names, amounts))
            { FinishShopkeeperRequest(InventorySpaceMessage); return; }

            var packet = new ZPackage();
            packet.Write(edits.Length);
            foreach (var edit in edits)
            {
                packet.Write(edit.Prefab);
                packet.Write((int)edit.Operation);
                packet.Write(edit.Quantity);
                packet.Write(edit.Price);
            }
            long token = ++_requestSequence;
            _shopkeeperToken = token;
            _shopkeeperDeadline = Time.unscaledTime + 35f;
            _shopkeeperDeposit = phase == 0;
            _shopkeeperPaymentItems = phase == 0 ? names : Array.Empty<string>();
            _shopkeeperPaymentAmounts = phase == 0 ? amounts : Array.Empty<int>();
            _shopkeeperPendingOutputs = phase == 1 ? names : Array.Empty<string>();
            _shopkeeperPendingOutputAmounts = phase == 1 ? amounts : Array.Empty<int>();
            RedrawShopkeeper("Applying changes...");
            string id = ShopkeeperRequestId, encoded = packet.GetBase64();
            if (RemoteClient) SendRequestPacket(Request.Shopkeeper, token, id, encoded, (int)ShopkeeperOperation.StockBatch, Array.Empty<int>());
            else HandleShopkeeperRequest(0, Player.m_localPlayer.GetPlayerID(), token, null, id, encoded,
                (int)ShopkeeperOperation.StockBatch, Array.Empty<int>());
        }

        private void RequestShopkeeperCart(ShopkeeperOrder[] orders)
        {
            if (!ShopkeeperAssetsReady || State == null || !ReadShopkeeperForMenu(out var state) ||
                !ValidateShopkeeperCart(state, orders, out _))
            { RedrawShopkeeper("Stock, price, or inventory changed."); return; }
            var packet = new ZPackage();
            packet.Write(orders.Length);
            foreach (var order in orders)
            {
                packet.Write(order.Prefab);
                packet.Write(order.Quantity);
                packet.Write(order.Price);
            }
            long token = ++_requestSequence;
            _shopkeeperToken = token;
            _shopkeeperDeadline = Time.unscaledTime + 35f;
            _shopkeeperDeposit = false;
            _shopkeeperPaymentItems = new[] { Prefabs.Coins };
            _shopkeeperPaymentAmounts = new[] { (int)ShopkeeperCartTotal(orders) };
            _shopkeeperPendingOutputs = orders.Select(order => order.Prefab).ToArray();
            _shopkeeperPendingOutputAmounts = orders.Select(order => order.Quantity).ToArray();
            RedrawShopkeeper("Processing...");
            string id = ShopkeeperRequestId, encoded = packet.GetBase64();
            if (RemoteClient) SendRequestPacket(Request.Shopkeeper, token, id, encoded, (int)ShopkeeperOperation.BuyCart, Array.Empty<int>());
            else HandleShopkeeperRequest(0, Player.m_localPlayer.GetPlayerID(), token, null, id, encoded,
                (int)ShopkeeperOperation.BuyCart, Array.Empty<int>());
        }

        private bool CanReceivePendingShopkeeperOutput() => _shopkeeperPendingOutputs.Length == 0 ||
            CanReceiveShopkeeper(_shopkeeperPendingOutputs, _shopkeeperPendingOutputAmounts);

        private bool MatchesShopkeeperPayment(string[] items, int[] amounts) =>
            _shopkeeperPaymentItems.SequenceEqual(items) && _shopkeeperPaymentAmounts.SequenceEqual(amounts);

        private void ReceiveShopkeeperLedger(long token, ZPackage pkg)
        {
            string id = pkg.ReadString(), ledger = pkg.ReadString();
            AcceptShopkeeperLedger(id, ledger);
            if (token != 0 && token == _shopkeeperToken) FinishShopkeeperRequest("");
        }

        private void AcceptShopkeeperLedger(string id, string ledger)
        {
            if (ShopkeeperTargetId != id || !ShopkeeperSessionValid ||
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
            return ShopkeeperSessionValid &&
                _shopkeeperServerId == ShopkeeperTargetId &&
                ShopkeeperState.TryDecode(_shopkeeperServerLedger, out state);
        }

        private void FinishShopkeeperRequest(string status)
        {
            _shopkeeperToken = 0;
            _shopkeeperPaymentItems = Array.Empty<string>();
            _shopkeeperPaymentAmounts = Array.Empty<int>();
            _shopkeeperPendingOutputs = Array.Empty<string>();
            _shopkeeperPendingOutputAmounts = Array.Empty<int>();
            _shopkeeperDeposit = false;
            _nextPlayerLedgerRead = 0;
            status = CompletePlayerStockEdit(status);
            if (IsMenuOpen && IsShopkeeperPage) RedrawShopkeeper(status);
        }

        internal bool ShopkeeperRemovalAllowed(ShopkeeperInteraction merchant)
        {
            if (merchant == null || !merchant.Valid) return false;
            if ((_shopkeeperToken != 0 || _shopkeeperNameToken != 0) && _shopkeeper == merchant) return false;
            if (RemoteClient || !World.IsHost(WorldUid)) return true;
            return CanPackShopkeeper(merchant.Data, out _, out _);
        }

        private void ResetShopkeeperNetwork()
        {
            ResetShopkeeperNameRequest();
            ClearShopkeeperSalesDialog();
            _mailShopkeeperId = null;
            ResetPlayerStockEditor();
            ResetPlayerCart();
            ResetShopkeeperPlacement();
            _shopkeeperToken = 0;
            _shopkeeperPaymentItems = Array.Empty<string>();
            _shopkeeperPaymentAmounts = Array.Empty<int>();
            _shopkeeperPendingOutputs = Array.Empty<string>();
            _shopkeeperPendingOutputAmounts = Array.Empty<int>();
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
