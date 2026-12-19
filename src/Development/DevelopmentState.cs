using System;
using System.Linq;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    [Serializable]
    public class MerchantState
    {
        internal MerchantState Copy()
        {
            var copy = (MerchantState)MemberwiseClone();
            copy.Contributions = StateRecords.CopyList(Contributions, entry => entry.Copy());
            return copy;
        }

        public string Id
        {
            get; set;
        }
        public int Level { get; set; } = 1;
        public long ConstructionEndsUtcTicks
        {
            get; set;
        }
        public long ConstructionStartedUtcTicks
        {
            get; set;
        }
        public int ConstructionTargetLevel
        {
            get; set;
        }
        public bool GuaranteeNextGrandCommission
        {
            get; set;
        }
        public List<Contribution> Contributions { get; set; } = new List<Contribution>();
    }

    public partial class EconomyState
    {
        private Dictionary<string, MerchantState> _merchants = new Dictionary<string, MerchantState>(StringComparer.Ordinal);
        public static readonly string[] Types = MerchantIdentity.Names();
        internal MerchantState FindMerchant(string id) => _merchants[id];
        internal int Tier(string merchant) => FindMerchant(merchant).Level;

        private void NormalizeMerchants()
        {
            foreach (string id in Types)
                if (!_merchants.ContainsKey(id))
                    _merchants.Add(id, new MerchantState { Id = id });
            foreach (var merchant in _merchants.Values)
                merchant.Level = Math.Max(1, Math.Min(Progression.MaximumTier, merchant.Level));
        }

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

        public bool ShopkeeperUnlocked { get; set; }

        // Like mail, this is a permanent world unlock, not a character recipe flag.
        internal bool UnlockShopkeeper()
        {
            if (ShopkeeperUnlocked || !_merchants.Values.Any(m => DevelopmentTuning.HasShopkeepers(m.Level)))
                return false;
            ShopkeeperUnlocked = true;
            return true;
        }

        // Resets development without revoking unlocked mail or discarding deposited bounties.
        internal void ResetMerchantUpgrades()
        {
            UnlockMailbox();
            UnlockShopkeeper();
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
                    if (!DevelopmentTuning.HasGrandBounties(oldLevel) && DevelopmentTuning.HasGrandBounties(m.Level))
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
            // Evaluate both unlocks, even if the first one changes state.
            bool mailUnlocked = UnlockMailbox();
            bool shopkeeperUnlocked = UnlockShopkeeper();
            return mailUnlocked || shopkeeperUnlocked || changed;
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

        public void RecordOwnedContribution(string merchant, long player, int tier, string prefab, int amount, bool free = false)
        {
            if (amount <= 0)
            {
                return;
            }

            var existing = _contributions.Matches((merchant, tier, prefab)).FirstOrDefault(x => x.Player == player);
            if (existing == null)
            {
                _contributions.Add(new OwnedMerchantContribution { Merchant = merchant, Player = player, Tier = tier, Prefab = prefab, Amount = amount, FreeAmount = free ? amount : 0 });
            }
            else
            {
                existing.Amount += amount;
                if (free)
                    existing.FreeAmount += amount;
            }
        }
        internal int AvailableContribution(MerchantState merchant, long player, string prefab, bool includeUnowned)
        {
            return AvailableContribution(merchant, player, prefab, includeUnowned, out _, out _);
        }

        private int AvailableContribution(MerchantState merchant, long player, string prefab, bool includeUnowned,
            out OwnedMerchantContribution owned, out Contribution stock)
        {
            owned = null;
            stock = null;
            if (merchant.Level >= Progression.MaximumTier || merchant.ConstructionEndsUtcTicks != 0L)
            {
                return 0;
            }

            stock = merchant.Contributions.FirstOrDefault(x => x.Prefab == prefab);
            if (stock == null)
            {
                return 0;
            }

            int allOwned = 0;
            foreach (var entry in _contributions.Matches((merchant.Id, merchant.Level, prefab)))
            {
                if (entry.Player == player)
                {
                    owned = entry;
                }

                if (includeUnowned)
                {
                    allOwned = checked(allOwned + entry.Amount);
                }
            }
            int personal = owned == null ? 0 : owned.Amount - (includeUnowned ? 0 : owned.FreeAmount);
            return Math.Min(stock.Amount, personal + (includeUnowned ? Math.Max(0, stock.Amount - allOwned) : 0));
        }

        internal WithdrawalResult Withdraw(MerchantState merchant, long player, string prefab, int quantity, bool includeUnowned)
        {
            int available = AvailableContribution(merchant, player, prefab, includeUnowned, out var owned, out var stock);
            if (quantity <= 0 || quantity > available)
            {

                return default;
            }

            int unowned = includeUnowned ? Math.Max(0, available - (owned?.Amount ?? 0)) : 0;
            int ownedWithdrawal = quantity - Math.Min(quantity, unowned);
            int freeWithdrawal = includeUnowned ? Math.Min(ownedWithdrawal, owned?.FreeAmount ?? 0) : 0;
            int refund = ownedWithdrawal - freeWithdrawal;
            stock.Amount -= quantity;
            if (stock.Amount == 0)
            {
                merchant.Contributions.Remove(stock);
            }

            if (ownedWithdrawal > 0)
            {
                owned.Amount -= ownedWithdrawal;
                owned.FreeAmount -= freeWithdrawal;
                if (owned.Amount == 0)
                {
                    _contributions.Remove(owned);
                }
            }
            return new WithdrawalResult(refund);
        }
        public int Contributed(MerchantState merchant, string prefab)
        {
            return ContributionTotal(merchant, prefab);
        }

        internal static int ContributionTotal(MerchantState merchant, string prefab)
        {
            int total = 0;
            foreach (var entry in merchant.Contributions)
            {

                if (entry.Prefab == prefab)
                {
                    total = checked(total + entry.Amount);
                }
            }

            return total;
        }
        public void AddContribution(MerchantState merchant, string prefab, int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            Contribution entry = merchant.Contributions.FirstOrDefault(x => x.Prefab == prefab);
            if (entry == null)
            {
                merchant.Contributions.Add(new Contribution { Prefab = prefab, Amount = amount });
            }
            else
            {

                entry.Amount += amount;
            }
        }
    }

    internal readonly struct WithdrawalResult
    {
        internal bool Success
        {
            get;
        }
        internal int RefundQuantity
        {
            get;
        }

        internal WithdrawalResult(int quantity)
        {
            Success = true;
            RefundQuantity = quantity;
        }
    }

    [Serializable]
    public class Contribution
    {
        internal Contribution Copy() => (Contribution)MemberwiseClone();
        public string Prefab
        {
            get; set;
        }
        public int Amount
        {
            get; set;
        }
    }

    [Serializable]
    public class OwnedMerchantContribution
    {
        internal OwnedMerchantContribution Copy() => (OwnedMerchantContribution)MemberwiseClone();
        public string Merchant
        {
            get; set;
        }
        public string Prefab
        {
            get; set;
        }
        public long Player
        {
            get; set;
        }
        public int Tier
        {
            get; set;
        }
        public int Amount
        {
            get; set;
        }
        // Admin-test deposits are attributed but cannot be refunded as real items.
        public int FreeAmount { get; set; }
    }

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
                    Amount = group.Sum(record => record.Amount),
                    FreeAmount = group.Sum(record => record.FreeAmount)
                }));
        }
    }
}
