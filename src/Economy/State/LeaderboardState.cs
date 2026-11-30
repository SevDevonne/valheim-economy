using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class EconomyState
    {
        internal IEnumerable<MerchantLeaderboardEntry> LeaderEntries => _leaders.Select(entry => entry?.Copy());

        private MerchantLeaderboardEntry GetLeader(string merchant, long player, string name)
        {
            var entry = _leaders.Find(record => record != null && record.Merchant == merchant && record.Player == player);
            if (entry == null)
            {
                entry = new MerchantLeaderboardEntry { Merchant = merchant, Player = player };
                _leaders.Add(entry);
            }
            if (!string.IsNullOrEmpty(name))
                entry.PlayerName = name;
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
