using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusYAMM
{
    internal static class Jewelcrafting
    {
        internal static RewardItemSpec[] Rewards(int tier, bool grand, Random random)
        {
            string[] available = Tuning.Jewelcrafting.Gems.Where(Compatibility.Registered).ToArray();
            if (available.Length == 0)
            {

                return System.Array.Empty<RewardItemSpec>();
            }

            var settings = Tuning.Jewelcrafting.ByTier[Math.Max(1, Math.Min(Progression.MaximumTier, tier))];
            int amount = grand ? settings.Grand : settings.Standard;
            var rewards = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < amount; i++)
            {
                string gem = available[random.Next(available.Length)];
                rewards.TryGetValue(gem, out int count);
                rewards[gem] = count + 1;
            }
            return rewards.Select(x => new RewardItemSpec { Prefab = x.Key, Amount = x.Value }).ToArray();
        }
    }
}
