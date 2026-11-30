using System;
using System.IO;
using System.Linq;

namespace ValeriusEconomy
{
    internal sealed class BountyItem
    {
        public string Prefab;
        public int Amount;
    }
    internal sealed class RewardItemSpec
    {
        public string Prefab;
        public int Amount;
    }
    internal sealed class BountySpec
    {
        public string Id;
        public long AssignedUtcTicks;
        public int Tier;
        public bool Grand;
        public BountyItem[] Items;
        public int RewardCoins;
        public RewardItemSpec[] RewardItems = new RewardItemSpec[0];
        public string PreferredPrefab;
    }
    internal static class BountyOffer
    {
        internal static BountySpec Copy(BountySpec spec)
        {
            if (spec == null || spec.Items == null)
                return null;
            var copy = new BountySpec
            {
                Id = spec.Id,
                AssignedUtcTicks = spec.AssignedUtcTicks,
                Tier = spec.Tier,
                Grand = spec.Grand,
                RewardCoins = spec.RewardCoins,
                PreferredPrefab = spec.PreferredPrefab,
                Items = new BountyItem[spec.Items.Length],
                RewardItems = spec.RewardItems == null ? Array.Empty<RewardItemSpec>() : spec.RewardItems
                    .Select(reward => new RewardItemSpec { Prefab = reward.Prefab, Amount = reward.Amount }).ToArray()
            };
            for (int i = 0; i < spec.Items.Length; i++)
            {
                if (spec.Items[i] == null)
                    return null;
                copy.Items[i] = new BountyItem
                {
                    Prefab = spec.Items[i].Prefab,
                    Amount = spec.Items[i].Amount
                };
            }
            return copy;
        }

        // Frame fields in order so the same offer has the same fingerprint.
        /// <summary>
        /// Creates a stable offer identity for stale-request detection.
        /// </summary>
        internal static string Fingerprint(BountySpec spec)
        {
            if (spec == null || spec.Items == null || spec.RewardItems == null || string.IsNullOrEmpty(spec.Id))
                return "";
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(spec.Id);
                writer.Write(spec.AssignedUtcTicks);
                writer.Write(spec.Tier);
                writer.Write(spec.Grand);
                writer.Write(spec.PreferredPrefab ?? "");
                writer.Write(spec.RewardCoins);
                writer.Write(spec.Items.Length);
                foreach (var item in spec.Items)
                {
                    if (item == null)
                        return "";
                    writer.Write(item.Prefab ?? "");
                    writer.Write(item.Amount);
                }
                writer.Write(spec.RewardItems.Length);
                foreach (var reward in spec.RewardItems)
                {
                    if (reward == null)
                        return "";
                    writer.Write(reward.Prefab ?? "");
                    writer.Write(reward.Amount);
                }
                writer.Flush();
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    return Convert.ToBase64String(sha.ComputeHash(stream.ToArray()));
            }
        }

        /// <summary>
        /// Checks whether an offer still matches the submitted fingerprint.
        /// </summary>
        internal static bool Matches(BountySpec contract, string expected)
        {
            return !string.IsNullOrEmpty(expected) &&
                string.Equals(Fingerprint(contract), expected, StringComparison.Ordinal);
        }

        internal static RewardItemSpec[] AllRewards(BountySpec spec)
        {
            if (spec == null)
                return new RewardItemSpec[0];
            var list = new System.Collections.Generic.List<RewardItemSpec> {
                new RewardItemSpec { Prefab = Prefabs.Coins, Amount = spec.RewardCoins } };
            if (spec.RewardItems != null)
                list.AddRange(spec.RewardItems);
            return list.ToArray();
        }

    }
}
