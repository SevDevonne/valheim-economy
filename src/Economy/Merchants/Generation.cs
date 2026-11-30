using System;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValeriusLocationGenerator;

namespace ValeriusEconomy
{
    internal static class MerchantGeneration
    {
        internal static void Initialize()
        {
            ZoneManager manager = ZoneManager.Instance;
            if (manager == null)
                throw Errors.Operation(Failure.ZoneManagerUnavailable);
            ZoneManager.OnVanillaLocationsAvailable += RegisterLocations;
            new Terminal.ConsoleCommand("valerius_find_merchants", "List generated merchant coordinates in the local or hosted world.",
                (Terminal.ConsoleEvent)FindMerchantLocations, isCheat: true);
        }

        /// <summary>
        /// Registers the merchant locations for native world generation.
        /// </summary>
        internal static void RegisterLocations()
        {
            foreach (string merchant in EconomyState.Types)
            {
                string name = Prefabs.Location(merchant);
                if (Generator.IsRegistered(name))
                    continue;
                string prefab = Prefabs.Stall(merchant);
                GameObject stall = PrefabManager.Instance.GetPrefab(prefab);
                if (stall == null)
                {
                    Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.MerchantStallUnavailable, prefab));
                    continue;
                }
                try
                {
                    var config = new LocationConfig
                    {
                        Biome = MerchantDefinitions.Biome(merchant),
                        Quantity = Tuning.Generation.Quantity,
                        MinDistance = Tuning.Generation.MinimumDistance,
                        MaxDistance = Tuning.Generation.MaximumDistance,
                        MinDistanceFromSimilar = Tuning.Generation.MinimumSpacing,
                        Group = Prefabs.MerchantGroup,
                        MaxTerrainDelta = Tuning.Generation.MaximumTerrainDelta,
                        MinAltitude = Tuning.Generation.MinimumAltitude,
                        RandomRotation = true,
                        IconPlaced = true,
                        IconAlways = false,
                        ClearArea = true
                    };
                    var definition = new Definition(name, config, Tuning.Generation.PlatformRadius,
                        Tuning.Generation.BlendPadding, Tuning.Generation.SmoothTerrain)
                    {
                        NoBuild = true,
                        GeneratedKey = MerchantTerrain.GeneratedKey,
                        PrepareAsset = MerchantWear.Strip,
                        IsAnchor = obj => obj.GetComponent<MerchantStallController>()?.MerchantId == merchant
                    };
                    if (!Generator.Register(definition, container =>
                    {
                        GameObject child = UnityEngine.Object.Instantiate(stall, container.transform, false);
                        child.name = prefab;
                        child.transform.localPosition = Vector3.zero;
                        child.transform.localRotation = Quaternion.identity;
                        child.GetComponent<ZNetView>().m_persistent = true;
                        MerchantWear.Strip(child);
                        foreach (SnapToGround snap in child.GetComponentsInChildren<SnapToGround>(true))
                            UnityEngine.Object.DestroyImmediate(snap);
                        child.SetActive(true);
                    }))
                        Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MerchantLocationRejected, name));
                }
                catch (Exception ex) { Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MerchantLocationRegistrationFailed, name, ex)); }
            }
        }

        private static void FindMerchantLocations(Terminal.ConsoleEventArgs args)
        {
            if (ZoneSystem.instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                args.Context.AddString("Merchant location lookup requires a locally hosted world.");
                return;
            }
            args.Context.AddString("Economy build: " + typeof(Plugin).Assembly.ManifestModule.ModuleVersionId);
            args.Context.AddString("Merchant placement diagnostics: anchor, terrain, wear and blueprint offsets");
            foreach (string merchant in EconomyState.Types)
            {
                string name = Prefabs.Location(merchant);
                var definition = ZoneSystem.instance.m_locations.Find(x => x != null && x.m_prefabName == name);
                if (definition == null)
                {
                    args.Context.AddString(name + ": not registered");
                    continue;
                }
                int count = 0;
                foreach (var location in ZoneSystem.instance.GetLocationList())
                {
                    if (location.m_location == null || location.m_location.m_prefabName != name)
                        continue;
                    count++;
                    Vector3 p = location.m_position;
                    args.Context.AddString($"{name}: X={p.x:0}, Z={p.z:0}, Y={p.y:0} (placed={location.m_placed}) | goto {p.x:0} {p.z:0}");
                    args.Context.AddString(Generator.DescribeTerrain(name, p));
                }
                if (count == 0)
                    args.Context.AddString($"{name}: registered, no generated locations (quantity={definition.m_quantity})");
            }
            foreach (MerchantStallController stall in UnityEngine.Object.FindObjectsByType<MerchantStallController>(FindObjectsSortMode.None))
                args.Context.AddString(stall.PlacementDiagnostics());
        }

        internal static void Dispose()
        {
            ZoneManager.OnVanillaLocationsAvailable -= RegisterLocations;
        }
    }
}
