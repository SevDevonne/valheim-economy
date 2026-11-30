using System.Collections.Generic;

namespace ValeriusEconomy
{
    // Remember only outstanding cooldowns, not players whose notices have already been shown.
    internal sealed class WorldNotices
    {
        private readonly HashSet<(string Merchant, long Player)> _cooldowns = new HashSet<(string Merchant, long Player)>();
        private readonly Dictionary<string, int> _tiers = new Dictionary<string, int>();

        internal bool BountyReady(string merchant, long player, bool ready)
        {
            var key = (merchant, player);
            if (ready)
                return _cooldowns.Remove(key);
            _cooldowns.Add(key);
            return false;
        }

        internal bool TierIncreased(string merchant, int tier)
        {
            bool increased = _tiers.TryGetValue(merchant, out int previous) && tier > previous;
            _tiers[merchant] = tier;
            return increased;
        }

        internal void ClearTiers() => _tiers.Clear();

        internal void Clear()
        {
            _cooldowns.Clear();
            ClearTiers();
        }
    }
}
