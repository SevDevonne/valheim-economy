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

            VanillaBounties.Bind(Config);
            Jewelcrafting.Bind(Config);
            Monstrum.Bind(Config);
            EpicLoot.Bind(Config);

        }

#pragma warning restore S2696
    }
}
