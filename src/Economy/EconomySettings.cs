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
        private static ConfigEntry<bool> AdminTestMode;
        private static ConfigEntry<bool> RequireWorldKeyForUpgrade;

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

            AdminTestMode = Config.Bind(GeneralSection, "AdminMode", false,
                "Admin-only test mode: server verifies admin identity before honoring client requests. Never enable on production servers.");
            AdminTestMode.SettingChanged += (_, __) => { _nextNetworkSync = 0f; _nativeDirty = true; };
            RequireWorldKeyForUpgrade = Config.Bind(GeneralSection, "RequireWorldKeyForUpgrade", true, new ConfigDescription("Require boss world keys for merchant upgrades and bounty tiers. When false, boss requirements are treated as completed; material and coin requirements still apply.", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            RequireWorldKeyForUpgrade.SettingChanged += (_, __) =>
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                _nativeDirty = true;
                World.AdvanceRevision();
                NotifyEconomyChanged();
            };

        }

        private void InitializeCatalogs()
        {
            BountyCatalog.GrandChance = Config.Bind(GeneralSection, "GrandCommissionChancePercent", 25,
                new ConfigDescription("Chance of a Grand Bounty when assigning a new offer at merchant tier " + Tuning.Progression.GrandTier + " or higher.",
                    new AcceptableValueRange<int>(0, 100), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            BountyCatalog.RefreshMinutes = Config.Bind(GeneralSection, "OfferRefreshMinutes", 60,
                new ConfigDescription("Minutes between global offer refreshes.", new AcceptableValueRange<int>(1, 1440), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            MerchantBuyCatalog.Initialize();
            BountyCatalog.RefreshMinutes.SettingChanged += (_, __) =>
            {
                if (State == null || ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                State.NextGlobalOfferRefreshUtcTicks = DateTime.UtcNow.AddMinutes(BountyCatalog.RefreshMinutes.Value).Ticks;
                State.DropUnstarted();
                State.RefillBuyStock();
                Save();
                PushNotice(Notice.OrdersRefreshed, "Bounty refresh interval updated.", 5f);
                BroadcastStockRefresh();
            };
        }
#pragma warning restore S2696
    }
}
