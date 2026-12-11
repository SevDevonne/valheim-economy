using System;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    internal static class Compatibility
    {
        internal static bool Registered(string name)
        {
            GameObject prefab = ObjectDB.instance == null ? null : ObjectDB.instance.GetItemPrefab(name);
            return prefab != null && prefab.GetComponent<ItemDrop>() != null;
        }

        internal static RewardItemSpec[] Roll(int tier, bool grand, int units, System.Random random)
        {
            var enchanting = EpicLoot.Rewards(tier, grand, units, random);
            if (enchanting.Length > 0 || EpicLoot.Present)
            {

                return enchanting;
            }

            return Jewelcrafting.Rewards(tier, grand, random);
        }

        internal static RewardItemSpec[] Available(RewardItemSpec[] rewards) => rewards == null
            ? System.Array.Empty<RewardItemSpec>() : rewards.Where(r => r != null && r.Amount > 0 && Registered(r.Prefab)).ToArray();
    }
}
