using Jotunn.Utils;
using ValeriusLocationGenerator;
using System;
using System.Collections.Generic;
using HarmonyLib;
using BepInEx.Configuration;

namespace ValeriusEconomy
{
    internal static class SettingNames
    {
        internal const string Cooldown = "CooldownMinutes";
        internal const string Construction = "ConstructionMinutes";
        internal const string Admin = "AdminMode";
        internal const string RequireWorldKey = "RequireWorldKeyForUpgrade";
        internal const string GrandChance = "GrandCommissionChancePercent";
        internal const string Refresh = "OfferRefreshMinutes";
    }


    public partial class Plugin
    {
        private static ConfigEntry<int> ContractCooldownMinutes;
        private static ConfigEntry<int> BuildMinutes;
        private static ConfigEntry<bool> AdminTestMode;
        private static ConfigEntry<bool> RequireWorldKeyForUpgrade;

        private void MigrateSettings()
        {
            // BepInEx retains unbound values when saving, so migrate before binding the new section.
            var property = AccessTools.Property(typeof(ConfigFile), "OrphanedEntries");
            if (property == null || !(property.GetValue(Config, null) is Dictionary<ConfigDefinition, string> values))
            {
                Log.LogWarning(Diagnostics.Message(Diagnostic.ConfigurationMigrationFailed));
                return;
            }
            foreach (ConfigDefinition old in new List<ConfigDefinition>(values.Keys))
            {
                bool retained = (old.Section == "Contracts" && (old.Key == SettingNames.Cooldown || old.Key == SettingNames.GrandChance || old.Key == SettingNames.Refresh)) ||
                    (old.Section == "Scheduling" && old.Key == SettingNames.Construction) ||
                    (old.Section == "Testing" && old.Key == SettingNames.Admin) ||
                    (old.Section == "Progression" && old.Key == SettingNames.RequireWorldKey) ||
                    (old.Section == "Location Generator" && (old.Key == LocationSettings.Gradient || old.Key == LocationSettings.BlendExtent || old.Key == LocationSettings.SuitabilityMargin));
                if (retained)
                {
                    var current = new ConfigDefinition(LocationSettings.General, old.Key);
                    if (!values.ContainsKey(current))
                        values[current] = values[old];
                    values.Remove(old);
                }
                else if (old.Section == "Merchant Generation" || old.Section == "Postage")
                    values.Remove(old);
            }
        }

        private void BindSettings()
        {
            ContractCooldownMinutes = Config.Bind(LocationSettings.General, SettingNames.Cooldown, 30,
                new ConfigDescription("Per-player cooldown in minutes.", new AcceptableValueRange<int>(1, 1440), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            ContractCooldownMinutes.SettingChanged += (_, __) =>
            {
                if (State == null || ZNet.instance == null || !ZNet.instance.IsServer())
                    return;
                if (State.ResetCooldownsForConfig(ContractCooldownMinutes.Value))
                    Save();
            };
            BuildMinutes = Config.Bind(LocationSettings.General, SettingNames.Construction, 15,
                new ConfigDescription("Construction duration in minutes for new upgrades.", new AcceptableValueRange<int>(1, 1440), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            BuildMinutes.SettingChanged += (_, __) =>
            {
                if (State == null || ZNet.instance == null || !ZNet.instance.IsServer())
                    return;
                State.ConstructionMinutes = Math.Max(1, BuildMinutes.Value);
                Save();
            };
            AdminTestMode = Config.Bind(LocationSettings.General, SettingNames.Admin, false,
                "Admin-only test mode: server verifies admin identity before honoring client requests. Never enable on production servers.");
            AdminTestMode.SettingChanged += (_, __) => { _nextNetworkSync = 0f; _nativeDirty = true; };
            RequireWorldKeyForUpgrade = Config.Bind(LocationSettings.General, SettingNames.RequireWorldKey, true, new ConfigDescription("Require boss world keys for merchant upgrades and bounty tiers. When false, boss requirements are treated as completed; material and coin requirements still apply.", null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            RequireWorldKeyForUpgrade.SettingChanged += (_, __) =>
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer())
                    return;
                _nativeDirty = true;
                World.AdvanceRevision();
                NotifyEconomyChanged();
            };
        }

        private void InitializeCatalogs()
        {
            BountyCatalog.GrandChance = Config.Bind(LocationSettings.General, SettingNames.GrandChance, 25,
                new ConfigDescription("Chance of a Grand Bounty when assigning a new offer at merchant tier " + Tuning.Progression.GrandTier + " or higher.",
                    new AcceptableValueRange<int>(0, 100), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            BountyCatalog.RefreshMinutes = Config.Bind(LocationSettings.General, SettingNames.Refresh, 60,
                new ConfigDescription("Minutes between global offer refreshes.", new AcceptableValueRange<int>(1, 1440), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            MerchantBuyCatalog.Initialize();
            BountyCatalog.RefreshMinutes.SettingChanged += (_, __) =>
            {
                if (State == null || ZNet.instance == null || !ZNet.instance.IsServer())
                    return;
                State.NextGlobalOfferRefreshUtcTicks = DateTime.UtcNow.AddMinutes(BountyCatalog.RefreshMinutes.Value).Ticks;
                State.DropUnstarted();
                State.RefillBuyStock();
                Save();
                PushNotice(Notice.OrdersRefreshed, "Bounty refresh interval updated.", 5f);
                BroadcastStockRefresh();
            };
        }
    }
}
