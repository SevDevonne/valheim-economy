using System.Collections.ObjectModel;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusYAMM
{
    internal static class Jewelcrafting
    {
        internal static RewardItemSpec[] Rewards(int tier, bool grand, Random random)
        {
            string[] available = Gems.Where(Compatibility.Registered).ToArray();
            if (available.Length == 0)
            {

                return System.Array.Empty<RewardItemSpec>();
            }

            var settings = ByTier[Math.Max(1, Math.Min(Progression.MaximumTier, tier))];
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

        private static IReadOnlyDictionary<int, GemTier> ByTier { get; } = new ReadOnlyDictionary<int, GemTier>(new GemTier[]
            {
                // tier, standard reward, grand reward
                new GemTier(1, 2, 2),
                new GemTier(2, 4, 4),
                new GemTier(3, 8, 8),
                new GemTier(4, 16, 32),
                new GemTier(5, 24, 48),
                new GemTier(6, 40, 80),
                new GemTier(7, 64, 128),
            }.ToDictionary(x => x.Tier));
        private static IReadOnlyList<string> Gems { get; } = Array.AsReadOnly(new string[]
            {
                "Uncut_Blue_Stone",
                "Uncut_Red_Stone",
                "Uncut_Yellow_Stone",
                "Uncut_Green_Stone",
                "Uncut_Purple_Stone",
                "Uncut_Orange_Stone",
                "Uncut_Cyan_Stone",
            });
        internal sealed class GemTier
        {
            internal int Tier { get; }
            internal int Standard { get; }
            internal int Grand { get; }

            internal GemTier(int tier, int standard, int grand)
            {
                Tier = tier;
                Standard = standard;
                Grand = grand;
            }
        }
    }
}
