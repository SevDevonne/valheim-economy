using System;
using System.Linq;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    [Serializable]
    public class TradedCommodityCounter
    {
        internal TradedCommodityCounter Copy() => (TradedCommodityCounter)MemberwiseClone();
        public string Prefab
        {
            get; set;
        }
        public long Amount
        {
            get; set;
        }
    }

    [Serializable]
    public class MerchantLeaderboardEntry
    {
        internal MerchantLeaderboardEntry Copy()
        {
            var copy = (MerchantLeaderboardEntry)MemberwiseClone();
            copy.TradedCommodities = StateRecords.CopyList(TradedCommodities, entry => entry.Copy());
            return copy;
        }
        public string Merchant
        {
            get; set;
        }
        public long Player
        {
            get; set;
        }
        public string PlayerName
        {
            get; set;
        }
        public long CoinsEarned
        {
            get; set;
        }
        public int Trades
        {
            get; set;
        }
        public int UpgradesStarted
        {
            get; set;
        }
        public long TradedItems
        {
            get; set;
        }
        public List<TradedCommodityCounter> TradedCommodities { get; set; } = new List<TradedCommodityCounter>();
        public long TradedCommodityAmount(string prefab)
        {
            long total = 0L;
            foreach (var entry in TradedCommodities)
            {

                if (entry.Prefab == prefab)
                {
                    total = checked(total + entry.Amount);
                }
            }

            return total;
        }
        public void RecordTradedCommodity(string prefab, int amount)
        {
            if (amount <= 0 || string.IsNullOrEmpty(prefab))
            {
                return;
            }

            var item = TradedCommodities.FirstOrDefault(x => x.Prefab == prefab);
            if (item == null)
            {
                item = new TradedCommodityCounter { Prefab = prefab };
                TradedCommodities.Add(item);
            }
            item.Amount += amount;
            TradedItems += amount;
        }
        public void RemoveTradedCommodity(string prefab, int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            long removed = 0;
            foreach (var item in TradedCommodities.Where(x => x.Prefab == prefab))
            {
                long n = Math.Min(Math.Max(0L, item.Amount), amount - removed);
                item.Amount -= n;
                removed += n;
                if (removed >= amount)
                {
                    break;
                }
            }
            TradedItems = Math.Max(0L, TradedItems - removed);
            TradedCommodities.RemoveAll(x => x.Amount <= 0);
        }
    }

    public partial class EconomyState
    {
        private RecordIndex<(string Merchant, long Player), MerchantLeaderboardEntry> _leaders =
            new RecordIndex<(string Merchant, long Player), MerchantLeaderboardEntry>(entry => (entry.Merchant, entry.Player));
        public MerchantLeaderboardEntry[] Leaderboard
        {
            get => _leaders.Export(entry => entry.Copy());
            set => _leaders = RecordIndex<(string Merchant, long Player), MerchantLeaderboardEntry>.Import(value,
                entry => (entry.Merchant, entry.Player), entry => entry.Copy());
        }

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
