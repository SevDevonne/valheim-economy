using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    internal static class PlayerRecords
    {
        internal static List<OwnedMerchantContribution> Contributions(
            IEnumerable<OwnedMerchantContribution> records, long player)
        {
            var entries = records.Where(record => record != null).ToArray();
            var visible = entries.Where(record => record.Player == player).ToList();
            // The client needs pooled ownership totals, not the identity of other contributors.
            visible.AddRange(entries.Where(record => record.Player != player)
                .GroupBy(record => new { record.Merchant, record.Tier, record.Prefab })
                .Select(group => new OwnedMerchantContribution
                {
                    Merchant = group.Key.Merchant,
                    Tier = group.Key.Tier,
                    Prefab = group.Key.Prefab,
                    Player = 0L,
                    Amount = group.Sum(record => record.Amount)
                }));
            return visible;
        }
    }
}
