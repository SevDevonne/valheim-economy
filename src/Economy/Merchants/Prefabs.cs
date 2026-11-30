using System;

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
        internal const string LegacyTestStall = "ValeriusStall_Beastmaster_Test";
        internal const string MerchantGroup = "ValeriusMerchant";
        internal const string TrophyPrefix = "Trophy";

        internal static string Merchant(string name, bool development = false) =>
            MerchantPrefix + name + (development ? DevelopmentSuffix : string.Empty);
        internal static string Stall(string name, bool legacy = false) => StallPrefix + name + (legacy ? "_Test" : string.Empty);
        internal static string Location(string name) => LocationPrefix + name;
        internal static bool IsMerchant(string prefab) => prefab != null && prefab.StartsWith(MerchantPrefix, StringComparison.OrdinalIgnoreCase);
        internal static bool RequiresAdmin(string prefab) => IsMerchant(prefab) ||
            (prefab != null && prefab.StartsWith(StallPrefix, StringComparison.OrdinalIgnoreCase));
        internal static bool IsTrophy(string prefab) => prefab != null && prefab.StartsWith(TrophyPrefix, StringComparison.OrdinalIgnoreCase);
    }
}
