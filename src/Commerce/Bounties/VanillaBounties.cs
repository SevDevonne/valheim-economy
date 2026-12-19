using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace ValeriusYAMM
{
    internal static class VanillaBounties
    {
        private static readonly Dictionary<string, CompatibilitySettings> Settings =
            new Dictionary<string, CompatibilitySettings>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> Categories = new Dictionary<string, string>(StringComparer.Ordinal);
        private static Dictionary<string, int> _selected = new Dictionary<string, int>(StringComparer.Ordinal);
        private static Dictionary<string, int> _remote = new Dictionary<string, int>(StringComparer.Ordinal);

        private static void Category(string category, string prefabs)
        {
            foreach (string prefab in prefabs.Split(' ')) Categories.Add(prefab, category);
        }

        internal static void Bind(ConfigFile config)
        {
            Category("Crops and Seeds", "Dandelion Thistle BirchSeeds TimberwoodCone BeechSeeds Acorn Carrot CarrotSeeds PineCone Turnip TurnipSeeds Onion OnionSeeds Barley Flax Fiddleheadfern Kale KaleSeeds Poteitr PoteitrSeeds Oat OatSeeds");
            Category("Berries and Mushrooms", "Raspberry Blueberries Mushroom MushroomYellow Cloudberry MushroomMagecap MushroomJotunPuffs MushroomSmokePuff Vineberry Lingonberry");
            Category("Wood and Stone", "Wood Stone Flint RoundLog FineWood ElderBark Ashwood Grausten Timberwood");
            Category("Ores and Metals", "CopperOre TinOre IronScrap Copper Tin Bronze Iron SilverOre Silver BlackMetalScrap BlackMetal FlametalOreNew FlametalNew BloodGold");
            Category("Meat", "NeckTail HareMeat DeerMeat RawMeat BjornMeat WolfMeat LoxMeat VoltureMeat MooseMeat");
            Category("Hides and Pelts", "WolfPelt LeatherScraps DeerHide BjornHide LoxPelt ScaleHide AskHide SealHide MooseHide");
            Category("Processed Materials", "LinenThread BarleyFlour OatFlour Coal BronzeNails IronNails Chain JuteRed JuteBlue");
            Category("Other Materials", "Resin Honey Feathers GreydwarfEye Guck Ooze FreezeGland Crystal RoyalJelly CharcoalResin DeadPulp Ice LuminousLarva Obsidian Carapace SurtlingCore Sulfur Tar PetrifiedTissue LiquidFrost FrostCore BoneFragments Entrails Needle MorgenHeart MorgenSinew CharredBone SealBlubber ElakingHairBundle BjornPaw Bloodbag WolfFang SerpentScale Mandible BonemawSerpentTooth MooseSinew");
            foreach (string category in Categories.Values.Concat(new[] { "Trophies" }).Distinct())
                Settings[category] = new CompatibilitySettings(config, "Bounties - Vanilla", category, 1);

            // One setting per item category, shared by every merchant. Maintain original
            // merchant-specific progression and use stable catalogue order for reductions.
            _selected = BountyTuning.Commodities.GroupBy(x => new { x.Merchant, Category = CategoryOf(x.Prefab) })
                .SelectMany(group =>
                {
                    var setting = Settings[group.Key.Category];
                    int count = setting.Tier == 0 ? 0 : CompatibilitySettings.Scale(group.Count(), setting.Count, group.Count());
                    return group.OrderBy(x => x.UnlockTier).Take(count);
                }).ToDictionary(x => Key(MerchantIdentity.Name(x.Merchant), x.Prefab),
                    x => Math.Max(x.UnlockTier, Settings[CategoryOf(x.Prefab)].Tier), StringComparer.Ordinal);
        }

        private static string CategoryOf(string prefab) => prefab.StartsWith("Trophy", StringComparison.Ordinal)
            ? "Trophies" : Categories.TryGetValue(prefab, out string category) ? category : "Other Materials";
        private static string Key(string merchant, string prefab) => merchant + ":" + prefab;
        internal static bool Available(string merchant, string prefab, int tier)
        {
            var rows = ZNet.instance != null && !ZNet.instance.IsServer() ? _remote : _selected;
            return rows.TryGetValue(Key(merchant, prefab), out int minimum) && minimum <= tier;
        }
        internal static double Quantity(string prefab) => Settings[CategoryOf(prefab)].Quantity;
        internal static double Weight(string prefab) => Settings[CategoryOf(prefab)].Weight;

        internal static void WriteSnapshot(ZPackage packet)
        {
            packet.Write(_selected.Count);
            foreach (var row in _selected) { packet.Write(row.Key); packet.Write(row.Value); }
        }

        internal static Dictionary<string, int> ReadSnapshot(ZPackage packet)
        {
            int count = packet.ReadInt();
            var valid = BountyTuning.Commodities.ToDictionary(x => Key(MerchantIdentity.Name(x.Merchant), x.Prefab),
                x => x.UnlockTier, StringComparer.Ordinal);
            if (count < 0 || count > valid.Count) throw new System.IO.InvalidDataException("Invalid vanilla bounty catalogue.");
            var rows = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                string key = packet.ReadString();
                int tier = packet.ReadInt();
                if (!valid.TryGetValue(key, out int minimum) || tier < minimum || tier > Progression.MaximumTier || rows.ContainsKey(key))
                    throw new System.IO.InvalidDataException("Invalid vanilla bounty entry.");
                rows.Add(key, tier);
            }
            return rows;
        }
        internal static void ApplySnapshot(Dictionary<string, int> rows) => _remote = rows;
        internal static void ResetSnapshot() => _remote.Clear();
    }
}
