using System.Collections.ObjectModel;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusYAMM
{
    internal static class Jewelcrafting
    {
        private static readonly string[] Categories = { "Uncut Gems", "Simple Gems", "Advanced Gems", "Perfect Gems" };
        private static readonly Dictionary<string, CompatibilitySettings> Settings =
            new Dictionary<string, CompatibilitySettings>(StringComparer.Ordinal);

        internal static void Bind(BepInEx.Configuration.ConfigFile config)
        {
            for (int i = 0; i < Categories.Length; i++)
                Settings[Categories[i]] = new CompatibilitySettings(config, "Compatibility - Jewelcrafting",
                    Categories[i], i == 0 ? 1 : 0);
        }

        internal static RewardItemSpec[] Rewards(int tier, bool grand, Random random)
        {
            if (ObjectDB.instance == null || !Gems.Any(Compatibility.Registered)) return Array.Empty<RewardItemSpec>();
            var names = ObjectDB.instance.m_items.Where(p => p != null && p.GetComponent<ItemDrop>() != null)
                .Select(p => p.name).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            // Only documented single-colour gem families. Verify every discovered prefab in ObjectDB.
            var roots = names.Where(n => n.StartsWith("Uncut_", StringComparison.Ordinal) &&
                n.EndsWith("_Stone", StringComparison.Ordinal) && n.Length > 12)
                .Select(n => n.Substring(6, n.Length - 12))
                .Where(n => n.IndexOf('_') < 0).ToArray();
            string[][] pools = {
                roots.Select(n => "Uncut_" + n + "_Stone").Where(Compatibility.Registered).ToArray(),
                roots.Select(n => "Simple_" + n + "_Socket").Where(Compatibility.Registered).ToArray(),
                roots.Select(n => "Advanced_" + n + "_Socket").Where(Compatibility.Registered).ToArray(),
                roots.Select(n => "Perfect_" + n + "_Socket").Where(Compatibility.Registered).ToArray()
            };
            var candidates = Enumerable.Range(0, Categories.Length)
                .Where(i => Settings[Categories[i]].Available(tier) && pools[i].Length != 0).ToArray();
            if (candidates.Length == 0) return Array.Empty<RewardItemSpec>();
            double roll = random.NextDouble() * candidates.Sum(i => Settings[Categories[i]].Weight);
            int selected = candidates.Last();
            foreach (int i in candidates)
            {
                roll -= Settings[Categories[i]].Weight;
                if (roll < 0) { selected = i; break; }
            }

            var setting = Settings[Categories[selected]];
            var progression = ByTier[Math.Max(1, Math.Min(Progression.MaximumTier, tier))];
            // A cut gem replaces several uncut gems' worth of progression.
            int amount = Math.Max(1, (grand ? progression.Grand : progression.Standard) / (1 << selected));
            var available = pools[selected];
            var rewards = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < amount; i++)
            {
                string gem = available[random.Next(available.Length)];
                rewards.TryGetValue(gem, out int count);
                rewards[gem] = count + 1;
            }
            int target = CompatibilitySettings.Scale(rewards.Count, setting.Count,
                Math.Min(available.Length, TransferLimits.MaximumItemTypes - 1));
            int average = Math.Max(1, (int)Math.Round((double)amount / rewards.Count, MidpointRounding.AwayFromZero));
            return rewards.Keys.OrderBy(_ => random.Next()).Concat(available.Where(n => !rewards.ContainsKey(n))
                    .OrderBy(_ => random.Next())).Take(target)
                .Select(n => new RewardItemSpec { Prefab = n, Amount = CompatibilitySettings.Scale(
                    rewards.TryGetValue(n, out int count) ? count : average, setting.Quantity,
                    TransferLimits.MaximumItemAmount) }).ToArray();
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
