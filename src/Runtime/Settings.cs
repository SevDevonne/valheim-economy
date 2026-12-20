using Jotunn.Utils;
using System;
using BepInEx.Configuration;

namespace ValeriusYAMM
{
    public partial class Plugin

    {

        private const string GeneralSection = "General";
        private static ConfigEntry<int> ContractCooldownMinutes;
        private static ConfigEntry<int> BuildMinutes;
        private static ConfigEntry<bool> RemoveRestrictions;
        private static ConfigEntry<bool> GenerateMerchants;
        private static ConfigEntry<bool> AllowMerchantPlacement;
        private static ConfigEntry<int> ShopkeeperLimit;
        private static ConfigEntry<bool> ShowMerchantPins;
        private static ConfigEntry<bool> ShowShopkeeperPins;
        internal static bool MerchantPinsVisible => ShowMerchantPins?.Value ?? true;
        internal static bool ShopkeeperPinsVisible => ShowShopkeeperPins?.Value ?? true;
        internal static bool GenerateMerchantLocations => GenerateMerchants?.Value ?? true;
        internal static bool MerchantPlacementEnabled => AllowMerchantPlacement?.Value ?? true;
        internal static int MaximumShopkeepers => ShopkeeperLimit?.Value ?? 1;
        internal static bool WithinShopkeeperLimit(int count, int limit) => count >= 0 && (limit < 0 || count < limit);
        internal bool CanBuildNpcMerchants => !RemoteClient ? MerchantPlacementEnabled : _remoteMerchantPlacementEnabled;
        private bool _remoteMerchantPlacementEnabled;

#pragma warning disable S2696 //Setting Bindings keep making warnings and I don't like warnings
        private void BindSettings()
        {
            ContractCooldownMinutes = Config.Bind(GeneralSection, "CooldownMinutes", 30,
                    new ConfigDescription("Per-player cooldown in minutes.", new AcceptableValueRange<int>(1, 1440), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            ContractCooldownMinutes.SettingChanged += (_, __) =>
            {
                if (State == null || ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                if (State.ResetCooldownsForConfig(ContractCooldownMinutes.Value))
                {
                    Save();
                }
            };

            BuildMinutes = Config.Bind(GeneralSection, "ConstructionMinutes", 15,
                new ConfigDescription("Construction duration in minutes for new upgrades.", new AcceptableValueRange<int>(1, 1440), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            BuildMinutes.SettingChanged += (_, __) =>
            {
                if (State == null || ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                State.ConstructionMinutes = Math.Max(1, BuildMinutes.Value);
                Save();
            };

            RemoveRestrictions = Config.Bind(GeneralSection, "RemoveRestrictions", false,
                "Remove gameplay restrictions for authorized administrators. Also active in Valheim Debug Mode.");
            RemoveRestrictions.SettingChanged += (_, __) => { _nextNetworkSync = 0f; _menuUpdatePending = true; };

            GenerateMerchants = Config.Bind(GeneralSection, "GenerateMerchants", true,
                new ConfigDescription("Generate NPC merchant settlements when the world generates locations. Restart required. Existing placed settlements remain.", null,
                    new ConfigurationManagerAttributes { IsAdminOnly = true }));
            AllowMerchantPlacement = Config.Bind(GeneralSection, "AllowMerchantPlacement", true,
                new ConfigDescription("Allow administrators to build NPC merchant settlements and the leaderboard in Debug Mode.", null,
                    new ConfigurationManagerAttributes { IsAdminOnly = true }));
            ShopkeeperLimit = Config.Bind(GeneralSection, "ShopkeeperLimit", 1,
                new ConfigDescription("Maximum placed Shopkeepers per character in this world. -1 = Unlimited; 0 = Disabled.",
                    new AcceptableValueRange<int>(-1, 100), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            ShopkeeperLimit.SettingChanged += (_, __) => InvalidateShopkeeperPlacement();

            ShowMerchantPins = Config.Bind(GeneralSection, "ShowMerchantPins", true,
                "Show discovered NPC merchant locations on your map.");
            ShowShopkeeperPins = Config.Bind(GeneralSection, "ShowShopkeeperPins", true,
                "Show your own placed Shopkeepers on your map.");
            ShowMerchantPins.SettingChanged += (_, __) => MapPins.RefreshVisibility();
            ShowShopkeeperPins.SettingChanged += (_, __) => ShopkeeperMapPins.Apply(_ownedShopkeepers);

            VanillaBounties.Bind(Config);
            Jewelcrafting.Bind(Config);
            Monstrum.Bind(Config);
            EpicLoot.Bind(Config);

        }

#pragma warning restore S2696
    }
}
