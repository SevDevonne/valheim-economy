using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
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
        // Legacy XML fields remain readable even though rotation and cost overrides are retired.
        public float UpgradeCoinCostMultiplier { get; set; } = 1f;
        public int ConstructionMinutes
        {
            get; set;
        }
        // Group by the shared material pool; player ownership is filtered within that pool.
        private RecordIndex<(string Merchant, int Tier, string Prefab), OwnedMerchantContribution> _contributions =
            new RecordIndex<(string Merchant, int Tier, string Prefab), OwnedMerchantContribution>(ContributionKey);
        private static (string Merchant, int Tier, string Prefab) ContributionKey(OwnedMerchantContribution entry) =>
            (entry.Merchant, entry.Tier, entry.Prefab);
        // Collection properties preserve the XML schema and export detached records.
        public OwnedMerchantContribution[] OwnedContributions
        {
            get => _contributions.Export(entry => entry.Copy());
            set => _contributions = RecordIndex<(string Merchant, int Tier, string Prefab), OwnedMerchantContribution>
                .Import(value, ContributionKey, entry => entry.Copy());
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
        private List<MerchantLeaderboardEntry> _leaders = new List<MerchantLeaderboardEntry>();
        public MerchantLeaderboardEntry[] Leaderboard
        {
            get => _leaders.Select(entry => entry?.Copy()).ToArray();
            set => _leaders = value?.Select(entry => entry?.Copy()).ToList() ?? new List<MerchantLeaderboardEntry>();
        }
        // Legacy rotation fields.
        public string ActiveMerchant
        {
            get; set;
        }
        public string NextMerchant
        {
            get; set;
        }
        public long NextRotationUtcTicks
        {
            get; set;
        }
        public long RotationSerial
        {
            get; set;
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
        private List<MerchantState> _merchants = new List<MerchantState>();
        public MerchantState[] Merchants
        {
            get => _merchants.Select(entry => entry?.Copy()).ToArray();
            set => _merchants = value?.Select(entry => entry?.Copy()).ToList() ?? new List<MerchantState>();
        }

        /// <summary>
        /// Permanently unlocks mail once a merchant reaches the required tier.
        /// </summary>
        internal bool UnlockMailbox()
        {
            if (MailboxUnlocked || !_merchants.Any(m => m != null && Tuning.Progression.HasRemoteTrading(m.Level)))
                return false;
            MailboxUnlocked = true;
            return true;
        }
        /// <summary>
        /// Resets development without revoking unlocked mail or discarding deposited bounties.
        /// </summary>
        public void ResetMerchantUpgrades()
        {
            Normalize();
            UnlockMailbox();
            foreach (MerchantState merchant in _merchants.Where(x => x != null))
            {
                merchant.Level = 1;
                merchant.ConstructionEndsUtcTicks = 0L;
                merchant.ConstructionStartedUtcTicks = 0L;
                merchant.ConstructionTargetLevel = 0;
                merchant.GuaranteeNextGrandCommission = false;
                merchant.Contributions.Clear();
            }
            _contributions.Clear();
            foreach (var entry in _leaders.Where(x => x != null))
                entry.UpgradesStarted = 0;
            MerchantResetSerial = MerchantResetSerial == int.MaxValue ? 1 : MerchantResetSerial + 1;
            RotatePremiumOffers();
            // Keep deposited contracts recoverable; unstarted ones can be generated at Tier I.
            DropUnstarted();
        }
        public static readonly string[] Types = MerchantIdentity.Names();
        /// <summary>
        /// Repairs legacy or incomplete save records before use.
        /// </summary>
        public void Normalize()
        {
            NormalizeMarket();
            _assignments.RemoveAll(x => x == null || string.IsNullOrEmpty(x.ContractId));
            _completed.RemoveAll(x => x == null || x.CompletedUtcTicks <= 0L);
            foreach (string id in Types)
                if (!_merchants.Any(m => m != null && m.Id == id))
                    _merchants.Add(new MerchantState { Id = id });
            foreach (var m in _merchants.Where(m => m != null))
            {
                m.Level = Math.Max(1, Math.Min(Progression.MaximumTier, m.Level));
                if (m.Contributions == null)
                    m.Contributions = new List<Contribution>();
            }
        }
        private MerchantState FindMerchant(string id) => _merchants.First(m => m != null && m.Id == id);
        /// <summary>
        /// Returns a detached merchant record, not a mutable reference to live state.
        /// </summary>
        public MerchantState Get(string id) => FindMerchant(id).Copy();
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
        // Preserve the old public signature for external callers.
        public bool Advance(long now, int rotationMinutes, int buildMinutes, bool rotationEnabled) => Advance(now);

        public bool Advance(long now)
        {
            Normalize();
            return AdvanceLoaded(now);
        }

        // World loading and snapshot acceptance normalize once before scheduled updates.
        private bool AdvanceLoaded(long now)
        {
            bool changed = false;
            foreach (var m in _merchants)
            {
                if (m != null && m.ConstructionEndsUtcTicks > 0 && m.ConstructionEndsUtcTicks <= now)
                {
                    int oldLevel = m.Level;
                    m.Level = Math.Max(m.Level, Math.Min(Progression.MaximumTier, m.ConstructionTargetLevel));
                    if (!Tuning.Progression.HasGrandBounties(oldLevel) && Tuning.Progression.HasGrandBounties(m.Level))
                    {
                        // An existing Grand Bounty satisfies the unlock; avoid forcing a second one.
                        m.GuaranteeNextGrandCommission = !_assignments.Records.Any(a => a != null &&
                            a.Merchant == m.Id && a.Grand && a.ExpiresUtcTicks > now);
                    }
                    m.ConstructionEndsUtcTicks = 0;
                    m.ConstructionStartedUtcTicks = 0;
                    m.ConstructionTargetLevel = 0;
                    m.Contributions.Clear();
                    _contributions.RemoveAll(x => x != null && x.Merchant == m.Id);
                    changed = true;
                }
            }
            return UnlockMailbox() || changed;
        }

        // Transactions may change several systems; keep an independent checkpoint without XML parsing.
        /// <summary>
        /// Copies all mutable economy records for transaction rollback.
        /// </summary>
        internal EconomyState Checkpoint()
        {
            var copy = (EconomyState)MemberwiseClone();
            copy._contributions = _contributions.Copy(entry => entry.Copy());
            copy._stocks = _stocks.Copy(entry => entry.Copy());
            copy._leaders = _leaders.Select(entry => entry?.Copy()).ToList();
            copy._completed = _completed.Copy(entry => entry.Copy());
            copy._assignments = _assignments.Copy(entry => entry.Copy());
            copy._market = _market.Copy(entry => entry.Copy());
            copy._merchants = _merchants.Select(entry => entry?.Copy()).ToList();
            copy._mail = _mail.Select(entry => entry?.Copy()).ToList();
            copy._claims = _claims.Select(entry => entry?.Copy()).ToList();
            copy._acknowledgements = _acknowledgements.Select(entry => entry?.Copy()).ToList();
            copy._receipts = _receipts.Select(entry => entry?.Copy()).ToList();
            copy._reservations = _reservations.Select(entry => entry?.Copy()).ToList();
            return copy;
        }

        /// <summary>
        /// Records upgrade spending and schedules construction.
        /// </summary>
        internal void StartUpgrade(MerchantState merchant, int target,
            long player, string playerName, bool test, int minutes, long now)
        {
            RecordUpgradeSpend(merchant, test);
            long end = test ? now : now + TimeSpan.FromMinutes(Math.Max(1, minutes)).Ticks;
            SetConstruction(merchant.Id, target, now, end);
            if (!test && player > 0)
                RecordUpgrade(merchant.Id, player, playerName);
        }

        /// <summary>
        /// Completes construction and performs due offer, market and stock refreshes.
        /// </summary>
        internal bool AdvanceSchedule(long now, int refreshMinutes, out bool refreshed)
        {
            bool changed = AdvanceLoaded(now);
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
