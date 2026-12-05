namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;
    using global::System;

    [Serializable]
    public partial class EconomyState
    {
        public long NextGlobalOfferRefreshUtcTicks
        {
            get; set;
        }
        public bool MailboxUnlocked
        {
            get; set;
        }
        public int ConstructionMinutes
        {
            get; set;
        }
        // Group by the shared material pool; player ownership is filtered within that pool.
        private GroupedRecordIndex<(string Merchant, int Tier, string Prefab), OwnedMerchantContribution> _contributions =
            new GroupedRecordIndex<(string Merchant, int Tier, string Prefab), OwnedMerchantContribution>(ContributionKey);
        private static (string Merchant, int Tier, string Prefab) ContributionKey(OwnedMerchantContribution entry) =>
            (entry.Merchant, entry.Tier, entry.Prefab);
        // Preserve the XML format and return independent records.
        public OwnedMerchantContribution[] OwnedContributions
        {
            get => _contributions.Export(entry => entry.Copy());
            set
            {
                var index = GroupedRecordIndex<(string Merchant, int Tier, string Prefab), OwnedMerchantContribution>
                    .Import(value, ContributionKey, entry => entry.Copy());
                if (index.Records.GroupBy(entry => (entry.Merchant, entry.Tier, entry.Prefab, entry.Player)).Any(group => group.Count() > 1))
                {

                    throw new FormatException("Duplicate owned contribution.");
                }

                _contributions = index;
            }
        }
        public int MerchantResetSerial
        {
            get; set;
        }
        private RecordIndex<(string Merchant, string Prefab), MerchantStockEntry> _stocks =
            new RecordIndex<(string Merchant, string Prefab), MerchantStockEntry>(entry => (entry.Merchant, entry.Prefab));
        public MerchantStockEntry[] MerchantStocks
        {
            get => _stocks.Export(entry => entry.Copy());
            set => _stocks = RecordIndex<(string Merchant, string Prefab), MerchantStockEntry>.Import(value,
                entry => (entry.Merchant, entry.Prefab), entry => entry.Copy());
        }
        public int PremiumOfferSerial
        {
            get; set;
        }
        private RecordIndex<(string Merchant, long Player), MerchantLeaderboardEntry> _leaders =
            new RecordIndex<(string Merchant, long Player), MerchantLeaderboardEntry>(entry => (entry.Merchant, entry.Player));
        public MerchantLeaderboardEntry[] Leaderboard
        {
            get => _leaders.Export(entry => entry.Copy());
            set => _leaders = RecordIndex<(string Merchant, long Player), MerchantLeaderboardEntry>.Import(value,
                entry => (entry.Merchant, entry.Player), entry => entry.Copy());
        }
        private RecordIndex<(string Merchant, long Player), CompletedTrade> _completed =
            new RecordIndex<(string Merchant, long Player), CompletedTrade>(entry => (entry.Merchant, entry.Player));
        public CompletedTrade[] CompletedTrades
        {
            get => _completed.Export(entry => entry.Copy());
            set => _completed = RecordIndex<(string Merchant, long Player), CompletedTrade>.Import(value,
                entry => (entry.Merchant, entry.Player), entry => entry.Copy());
        }
        private RecordIndex<(string Merchant, long Player), AssignedContract> _assignments =
            new RecordIndex<(string Merchant, long Player), AssignedContract>(entry => (entry.Merchant, entry.Player));
        public AssignedContract[] AssignedContracts
        {
            get => _assignments.Export(entry => entry.Copy());
            set => _assignments = RecordIndex<(string Merchant, long Player), AssignedContract>.Import(value,
                entry => (entry.Merchant, entry.Player), entry => entry.Copy());
        }
        public int ContractCooldownConfigMinutes { get; set; } = -1;
        private Dictionary<string, MerchantState> _merchants = new Dictionary<string, MerchantState>(StringComparer.Ordinal);
        public MerchantState[] Merchants
        {
            get => _merchants.Values.Select(entry => entry.Copy()).ToArray();
            set
            {
                var merchants = value?.Where(entry => entry != null).ToDictionary(entry => entry.Id, entry => entry.Copy(), StringComparer.Ordinal)
                    ?? new Dictionary<string, MerchantState>(StringComparer.Ordinal);
                if (merchants.Values.Any(merchant => merchant.Contributions.GroupBy(entry => entry.Prefab).Any(group => group.Count() > 1)))
                {

                    throw new FormatException("Duplicate merchant contribution.");
                }

                _merchants = merchants;
            }
        }

        // Permanently unlocks mail once a merchant reaches the required tier.
        internal bool UnlockMailbox()
        {
            if (MailboxUnlocked || !_merchants.Values.Any(m => Tuning.Progression.HasRemoteTrading(m.Level)))
            {

                return false;
            }

            MailboxUnlocked = true;
            return true;
        }
        // Resets development without revoking unlocked mail or discarding deposited bounties.
        internal void ResetMerchantUpgrades()
        {
            UnlockMailbox();
            foreach (MerchantState merchant in _merchants.Values)
            {
                merchant.Level = 1;
                merchant.ConstructionEndsUtcTicks = 0L;
                merchant.ConstructionStartedUtcTicks = 0L;
                merchant.ConstructionTargetLevel = 0;
                merchant.GuaranteeNextGrandCommission = false;
                merchant.Contributions.Clear();
            }
            _contributions.Clear();
            foreach (var entry in _leaders.Records)
            {
                entry.UpgradesStarted = 0;
            }

            MerchantResetSerial = MerchantResetSerial == int.MaxValue ? 1 : MerchantResetSerial + 1;
            RotatePremiumOffers();
            // Keep deposited bounties recoverable; regenerate unstarted ones at Tier I.
            DropUnstarted();
        }
        public static readonly string[] Types = MerchantIdentity.Names();
        public void Normalize()
        {
            NormalizeMarket();
            _assignments.RemoveAll(x => string.IsNullOrEmpty(x.ContractId));
            _completed.RemoveAll(x => x.CompletedUtcTicks <= 0L);
            foreach (string id in Types)
            {

                if (!_merchants.ContainsKey(id))
                {
                    _merchants.Add(id, new MerchantState { Id = id });
                }
            }

            foreach (var m in _merchants.Values)
            {
                m.Level = Math.Max(1, Math.Min(Progression.MaximumTier, m.Level));
            }
        }
        internal MerchantState FindMerchant(string id) => _merchants[id];
        internal int Tier(string merchant) => FindMerchant(merchant).Level;

        internal void ConsumeGrandGuarantee(string merchant) => FindMerchant(merchant).GuaranteeNextGrandCommission = false;

        internal void SetPreviewTier(string merchant, int tier) => FindMerchant(merchant).Level = tier;

        internal void SetConstruction(string merchant, int target, long start, long end)
        {
            MerchantState record = FindMerchant(merchant);
            record.ConstructionTargetLevel = target;
            record.ConstructionStartedUtcTicks = start;
            record.ConstructionEndsUtcTicks = end;
        }
        private bool Advance(long now)
        {
            bool changed = false;
            foreach (var m in _merchants.Values)
            {
                if (m.ConstructionEndsUtcTicks > 0 && m.ConstructionEndsUtcTicks <= now)
                {
                    int oldLevel = m.Level;
                    m.Level = Math.Max(m.Level, Math.Min(Progression.MaximumTier, m.ConstructionTargetLevel));
                    if (!Tuning.Progression.HasGrandBounties(oldLevel) && Tuning.Progression.HasGrandBounties(m.Level))
                    {
                        // Do not force a second Grand Bounty if one already exists.
                        m.GuaranteeNextGrandCommission = !_assignments.Records.Any(a => a.Merchant == m.Id && a.Grand && a.ExpiresUtcTicks > now);
                    }
                    m.ConstructionEndsUtcTicks = 0;
                    m.ConstructionStartedUtcTicks = 0;
                    m.ConstructionTargetLevel = 0;
                    m.Contributions.Clear();
                    _contributions.RemoveAll(x => x.Merchant == m.Id);
                    changed = true;
                }
            }
            return UnlockMailbox() || changed;
        }

        internal EconomyState Checkpoint()
        {
            var copy = (EconomyState)MemberwiseClone();
            copy._contributions = _contributions.Copy(entry => entry.Copy());
            copy._stocks = _stocks.Copy(entry => entry.Copy());
            copy._leaders = _leaders.Copy(entry => entry.Copy());
            copy._completed = _completed.Copy(entry => entry);
            copy._assignments = _assignments.Copy(entry => entry.Copy());
            copy._market = _market.Copy(entry => entry.Copy());
            copy._merchants = _merchants.ToDictionary(entry => entry.Key, entry => entry.Value.Copy(), StringComparer.Ordinal);
            copy._mail = _mail.Select(entry => entry.Copy()).ToList();
            copy._claims = _claims.Copy(entry => entry);
            copy._acknowledgements = _acknowledgements.Copy(entry => entry);
            copy._receipts = _receipts.Copy(entry => entry);
            copy._reservations = _reservations.Copy(entry => entry);
            return copy;
        }

        internal void StartUpgrade(MerchantState merchant, int target,
            long player, string playerName, bool test, int minutes, long now)
        {
            long end = test ? now : now + TimeSpan.FromMinutes(Math.Max(1, minutes)).Ticks;
            SetConstruction(merchant.Id, target, now, end);
            if (!test && player > 0)
            {
                RecordUpgrade(merchant.Id, player, playerName);
            }
        }

        internal bool AdvanceSchedule(long now, int refreshMinutes, out bool refreshed)
        {
            bool changed = Advance(now);
            if (MarketUpdatedUtcTicks <= 0 || MarketUpdatedUtcTicks > now)
            {
                InitializeMarketClock(now, refreshMinutes);
                changed = true;
            }
            refreshed = NextGlobalOfferRefreshUtcTicks > 0L && now >= NextGlobalOfferRefreshUtcTicks;
            if (refreshed)
            {
                ExpireAssignments(now);
                RefreshMarket(now);
                RefillBuyStock();
            }
            if (refreshed || NextGlobalOfferRefreshUtcTicks <= 0L)
            {
                NextGlobalOfferRefreshUtcTicks = now + TimeSpan.FromMinutes(refreshMinutes).Ticks;
                changed = true;
            }
            return changed;
        }
    }
}

namespace ValeriusYAMM
{
    using global::System;

    internal enum PaymentResult
    {
        Paid, Changed, Interrupted
    }

    public partial class Plugin
    {
        private const string SaveRejected = "Economy change could not be saved. No change committed.";
        private const string PaymentReturned = "Economy change could not be saved. Payment returned.";
        private const string RefundInterrupted = "Payment return interrupted. Contact admin; do not retry.";
        private const string PaymentInterrupted = "Inventory payment interrupted. Contact admin; do not retry.";

        // Applies a host-side change and rolls it back if saving fails.
        private bool TryPersist(Action change, Action rollback = null)
        {
            if (ZNet.instance == null || RemoteClient || !World.IsHost(WorldUid))
            {

                return false;
            }

            try
            {
                if (rollback == null)
                {
                    EconomyState checkpoint = State.Checkpoint();
                    rollback = () => World.Restore(checkpoint);
                }
                return XmlFiles.Commit(change, Save, () =>
                {
                    rollback();
                    _nativeDirty = true;
                });
            }
            catch (Exception ex)
            {
                Log.LogError(string.Format("Economy change could not be committed: {0}", ex));
                return false;
            }
        }

        // Commits stock, spending and the purchase receipt together.
        private bool PersistPurchase(BuyListing listing, TransactionReceipt receipt)
        {
            if (ZNet.instance == null || RemoteClient || !World.IsHost(WorldUid))
            {

                return false;
            }

            Action restore = State.PurchaseCheckpoint(listing.Merchant, listing.Prefab);
            return XmlFiles.Commit(() =>
            {
                int remaining = State.Stock(listing.Merchant, listing.Prefab, listing.BaseStock);
                State.SetStock(listing.Merchant, listing.Prefab, remaining - receipt.Count);
                if (!RestrictionsRemoved)
                {
                    State.RecordShopSale(listing.Merchant, listing.Prefab, receipt.Count);
                }

                State.AddReceipt(receipt);
            }, Save, () =>
            {
                State.RemoveReceipt(receipt.Player, receipt.Token);
                restore();
                _nativeDirty = true;
            });
        }

        private const string PaymentChanged = "Inventory changed; transaction cancelled.";

        private PaymentResult TakePayment(string[] prefabs, int[] amounts)
        {
            try
            {
                return ConsumeNetworkItems(prefabs, amounts) ? PaymentResult.Paid : PaymentResult.Changed;
            }
            catch (Exception ex)
            {
                Log.LogError(string.Format("Economy change could not be committed: {0}", ex));
                return PaymentResult.Interrupted;
            }
        }

        private static string PaymentMessage(PaymentResult result)
        {
            switch (result)
            {
                case PaymentResult.Paid:
                    return null;
                case PaymentResult.Changed:
                    return PaymentChanged;
                case PaymentResult.Interrupted:
                    return PaymentInterrupted;
                default:
                    throw new ArgumentOutOfRangeException(nameof(result));
            }
        }

        // Tries to restore payment and reports whether manual recovery is needed.
        private string ReturnPayment(string[] prefabs, int[] amounts)
        {
            try
            {
                return ReturnNetworkItems(prefabs, amounts)
                    ? PaymentReturned : RefundInterrupted;
            }
            catch (Exception ex)
            {
                Log.LogError(string.Format("Payment return interrupted after an unsuccessful economy change: {0}", ex));
                return RefundInterrupted;
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;

    internal static class PlayerRecords
    {
        internal static IEnumerable<OwnedMerchantContribution> Contributions(
            IEnumerable<OwnedMerchantContribution> records, long player)
        {
            // Send shared totals without revealing other contributors.
            return records.Where(record => record.Player == player).Concat(records.Where(record => record.Player != player)
                .GroupBy(record => new { record.Merchant, record.Tier, record.Prefab })
                .Select(group => new OwnedMerchantContribution
                {
                    Merchant = group.Key.Merchant,
                    Tier = group.Key.Tier,
                    Prefab = group.Key.Prefab,
                    Player = 0L,
                    Amount = group.Sum(record => record.Amount)
                }));
        }
    }

    public partial class EconomyState
    {
        internal IEnumerable<MerchantLeaderboardEntry> LeaderEntries => _leaders.Records;

        private MerchantLeaderboardEntry GetLeader(string merchant, long player, string name)
        {
            var entry = _leaders.Find((merchant, player));
            if (entry == null)
            {
                entry = new MerchantLeaderboardEntry { Merchant = merchant, Player = player };
                _leaders.Add(entry);
            }
            if (!string.IsNullOrEmpty(name))
            {
                entry.PlayerName = name;
            }

            return entry;
        }

        private void RecordSettlement(string merchant, long player, string name, int coins)
        {
            var entry = GetLeader(merchant, player, name);
            entry.Trades++;
            entry.CoinsEarned += coins;
        }

        private void RecordUpgrade(string merchant, long player, string name) => GetLeader(merchant, player, name).UpgradesStarted++;

        internal void AddLeader(MerchantLeaderboardEntry entry) => _leaders.Add(entry.Copy());
    }
}
