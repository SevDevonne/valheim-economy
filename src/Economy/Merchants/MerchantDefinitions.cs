using System;

namespace ValeriusEconomy
{
    using global::System.Collections.Generic;
    using global::System.Linq;

    internal static class MerchantDefinitions
    {
        private static readonly Dictionary<string, Heightmap.Biome> Biomes = Tuning.Generation.Merchants
            .ToDictionary(row => MerchantIdentity.Name(row.Id), row =>
                (Heightmap.Biome)Enum.Parse(typeof(Heightmap.Biome), row.Biome), StringComparer.Ordinal);

        internal static Heightmap.Biome Biome(string merchant) => Biomes[merchant];

    }
}

namespace ValeriusEconomy
{
    internal enum MerchantId
    {
        Woodland, Agricultural, Beastmaster, Mountaineer, Industrial
    }

    internal static class MerchantIdentity
    {
        // These names are used in saves and network messages.
        internal const string Woodland = "Woodland";
        internal const string Agricultural = "Agricultural";
        internal const string Beastmaster = "Beastmaster";
        // Prefab and blueprint identifier.
        internal const string MountaineerKey = "Mountain";
        internal const string Industrial = "Industrial";
        internal const string Mountaineer = "Mountaineer";

        private static readonly string[] Keys = { Woodland, Agricultural, Beastmaster, MountaineerKey, Industrial };

        internal static bool TryParse(string name, out MerchantId id)
        {
            int index = Array.IndexOf(Keys, name);
            id = index >= 0 ? (MerchantId)index : default;
            return index >= 0;
        }

        internal static MerchantId Parse(string name) => TryParse(name, out var id)
            ? id : throw new FormatException($"Unknown merchant: {name}");

        internal static string Name(MerchantId id) => Keys[(int)id];

        internal static string DisplayName(string name) => name == MountaineerKey ? Mountaineer : name;
        internal static string[] Names() => (string[])Keys.Clone();
    }
}

namespace ValeriusEconomy
{
    internal static class Prefabs
    {
        internal const string Coins = "Coins";
        internal const string Sign = "sign";
        internal const string Workbench = "piece_workbench";
        internal const string Hammer = "Hammer";
        internal const string Leaderboard = "ValeriusLeaderboard";
        internal const string MerchantPrefix = "ValeriusMerchant_";
        internal const string StallPrefix = "ValeriusStall_";
        internal const string LocationPrefix = "ValeriusLocation_";
        internal const string DevelopmentSuffix = "_UpgradeStation";
        internal const string MerchantGroup = "ValeriusMerchant";
        internal const string TrophyPrefix = "Trophy";

        internal static string Merchant(string name, bool development = false) =>
            MerchantPrefix + name + (development ? DevelopmentSuffix : string.Empty);
        internal static string Stall(string name) => StallPrefix + name;
        internal static string Location(string name) => LocationPrefix + name;
        internal static bool IsMerchant(string prefab) => prefab != null && prefab.StartsWith(MerchantPrefix, StringComparison.OrdinalIgnoreCase);
        internal static bool RequiresAdmin(string prefab) => IsMerchant(prefab) ||
            (prefab != null && prefab.StartsWith(StallPrefix, StringComparison.OrdinalIgnoreCase));
        internal static bool IsTrophy(string prefab) => prefab != null && prefab.StartsWith(TrophyPrefix, StringComparison.OrdinalIgnoreCase);
    }
}
