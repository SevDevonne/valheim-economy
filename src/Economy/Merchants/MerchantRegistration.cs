using Jotunn.Configs;
using Jotunn.Managers;
using System;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::HarmonyLib;
    using global::Jotunn.Entities;
    using global::System.Linq;

    [HarmonyPatch(typeof(ZNetScene), "Awake")]
    internal static class RegisterMerchantPrefabs
    {
        private static void Prefix(ZNetScene __instance)
        {
            GameObject source = __instance.m_prefabs.FirstOrDefault(p => p != null && p.name == Prefabs.Sign);
            if (source == null)
            {
                Plugin.Log.LogError("Merchant prefabs: vanilla sign prefab unavailable");
                return;
            }
            foreach (string merchant in EconomyState.Types)
            {
                Register(__instance, source, merchant, false);
                Register(__instance, source, merchant, true);
            }
            foreach (string merchant in EconomyState.Types)
            {
                RegisterStallPiece(__instance, source, merchant);
            }

            Signs.Register(__instance, source);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            // Queue locations after prefab registration but before ZoneSystem.Start.
            if (Plugin.Instance != null)
            {
                MerchantGeneration.RegisterLocations();
            }
        }

        private static void Register(ZNetScene scene, GameObject source, string id, bool upgrade)
        {
            string name = Prefabs.Merchant(id, upgrade);
            if (scene.m_prefabs.Any(p => p != null && p.name == name))
            {
                return;
            }

            GameObject prefab = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (prefab == null)
            {
                Plugin.Log.LogError(string.Format("Merchant registration failed: {0}", name));
                return;
            }
            prefab.SetActive(true); // Jotunn's containing prefab root remains inactive.

            RemoveSign(prefab);

            Piece piece = prefab.GetComponent<Piece>();
            ZNetView view = prefab.GetComponent<ZNetView>();
            if (piece == null || view == null)
            {
                Plugin.Log.LogError(string.Format("Merchant prefab missing Piece/ZNetView: {0}", name));
                UnityEngine.Object.DestroyImmediate(prefab);
                return;
            }
            piece.m_name = name;
            piece.m_resources = Array.Empty<Piece.Requirement>();
            ConfigurePiecePlacement(piece);

            StripTerrainComponents(prefab, disableFirst: true);

            MerchantWear.Strip(prefab);
            // Keep the root collider so Player.FindHoverObject finds the terminal.
            ConfigureInteractionCollider(prefab, upgrade);

            AddMerchantComponents(prefab, id, upgrade);
            PrefabManager.Instance.AddPrefab(prefab);
        }
        // One networked stall owns two local terminals and changing visuals.
        private static void RegisterStallPiece(ZNetScene scene, GameObject source, string merchant)
        {
            string name = Prefabs.Stall(merchant);
            if (scene.m_prefabs.Any(p => p != null && p.name == name))
            {
                return;
            }

            GameObject root = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (root == null)
            {
                Plugin.Log.LogError(string.Format("Unable to clone {0}", name));
                return;
            }
            root.SetActive(false);
            Sign sign = root.GetComponent<Sign>();
            if (sign != null)
            {
                UnityEngine.Object.DestroyImmediate(sign);
            }

            StripTerrainComponents(root);

            Piece piece = root.GetComponent<Piece>();
            if (piece == null || root.GetComponent<ZNetView>() == null)
            {
                Plugin.Log.LogError(string.Format("{0} missing Piece or ZNetView", name));
                UnityEngine.Object.DestroyImmediate(root);
                return;
            }
            piece.m_resources = Array.Empty<Piece.Requirement>();
            ConfigurePiecePlacement(piece);

            MerchantWear.Strip(root);
            // Disable sign collision so both child terminals have their own raycast target.
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
            }

            AddStallTerminal(root.transform, source, merchant, false,
                new Vector3(4.482952f, 0.1999969f, 9.981354f),
                new Quaternion(0f, 0.7071068f, 0f, -0.7071068f), Vector3.one);
            AddStallTerminal(root.transform, source, merchant, true,
                new Vector3(4.447853f, 0.2999973f, 3.935547f),
                new Quaternion(0f, 0.5555702f, 0f, -0.8314697f), new Vector3(0.75f, 0.75f, 0.75f));
            root.AddComponent<MerchantStallController>().MerchantId = merchant;
            root.SetActive(true);

            SetFallbackIcon(scene, piece);
            var cfg = new PieceConfig
            {
                Name = merchant + " Stall",
                Description = "Merchant, development table and tiered stall structure",
                PieceTable = Prefabs.Hammer,
                Category = "Misc",
                Icon = piece.m_icon
            };
            if (!PieceManager.Instance.AddPiece(new CustomPiece(root, false, cfg)))
            {
                Plugin.Log.LogError(string.Format("Failed to register {0} in Hammer", name));
            }
        }

        private static void AddStallTerminal(Transform root, GameObject source, string merchant, bool upgrade,
            Vector3 position, Quaternion rotation, Vector3 scale)
        {
            // Both terminals share the stall’s ZDO; neither has its own ZNetView.
            GameObject child = UnityEngine.Object.Instantiate(source, root, false);
            child.name = merchant + (upgrade ? "_Development" : "_Trader");
            child.SetActive(false);
            child.transform.localPosition = position;
            child.transform.localRotation = rotation;
            child.transform.localScale = scale;
            Sign sign = child.GetComponent<Sign>();
            if (sign != null)
            {
                UnityEngine.Object.DestroyImmediate(sign);
            }

            MerchantWear.Strip(child);
            ZNetView view = child.GetComponent<ZNetView>();
            if (view != null)
            {
                UnityEngine.Object.DestroyImmediate(view);
            }

            Piece piece = child.GetComponent<Piece>();
            if (piece != null)
            {
                UnityEngine.Object.DestroyImmediate(piece);
            }

            StripTerrainComponents(child);
            ConfigureInteractionCollider(child, upgrade);
            AddMerchantComponents(child, merchant, upgrade);
            child.SetActive(true);
        }

        internal static void SetFallbackIcon(ZNetScene scene, Piece piece)
        {
            if (piece.m_icon == null)
            {
                GameObject workbench = scene.m_prefabs.FirstOrDefault(p => p != null && p.name == Prefabs.Workbench);
                if (workbench != null)
                {
                    piece.m_icon = workbench.GetComponent<Piece>()?.m_icon;
                }
            }
        }

        internal static void RemoveSign(GameObject prefab)
        {
            Sign sign = prefab.GetComponent<Sign>();
            if (sign == null)
            {
                return;
            }
            // Disable text only; the sign hierarchy also contains visible geometry.

            if (sign.m_textWidget != null)
            {
                sign.m_textWidget.enabled = false;
            }

            UnityEngine.Object.DestroyImmediate(sign);
        }

        internal static void StripTerrainComponents(GameObject prefab, bool disableFirst = false)
        {
            foreach (TerrainModifier modifier in prefab.GetComponentsInChildren<TerrainModifier>(true))
            {
                if (disableFirst)
                {
                    modifier.enabled = false;
                }

                UnityEngine.Object.DestroyImmediate(modifier);
            }
            foreach (TerrainOp operation in prefab.GetComponentsInChildren<TerrainOp>(true))
            {
                if (disableFirst)
                {
                    operation.enabled = false;
                }

                UnityEngine.Object.DestroyImmediate(operation);
            }
        }

        internal static void ConfigurePiecePlacement(Piece piece)
        {
            piece.m_groundPiece = false;
            piece.m_groundOnly = false;
            piece.m_clipGround = false;
            piece.m_clipEverything = true;
            piece.m_allowAltGroundPlacement = false;
        }

        private static void AddMerchantComponents(GameObject prefab, string merchant, bool upgrade)
        {
            var visual = prefab.AddComponent<MerchantVisualController>();
            visual.MerchantId = merchant;
            visual.Upgrade = upgrade;
            var terminal = prefab.AddComponent<MerchantTerminal>();
            terminal.MerchantId = merchant;
            terminal.Upgrade = upgrade;
        }

        internal static void ConfigureInteractionCollider(GameObject prefab, bool upgrade)
        {
            BoxCollider hitbox = prefab.GetComponent<BoxCollider>();
            if (hitbox == null)
            {
                hitbox = prefab.AddComponent<BoxCollider>();
            }

            // Remove inherited colliders that would intercept interaction rays.

            foreach (Collider other in prefab.GetComponentsInChildren<Collider>(true))
            {
                if (other != null && other != hitbox)
                {
                    other.enabled = false;
                }
            }

            hitbox.center = upgrade ? new Vector3(0f, 0.8f, 0f) : new Vector3(0f, 1.05f, 0f);
            hitbox.size = upgrade ? new Vector3(3.2f, 1.6f, 2.2f) : new Vector3(1.2f, 2.1f, 1.2f);
            hitbox.isTrigger = false; // Player hover raycast uses the normal interact mask.
            hitbox.enabled = true;
        }
    }
}

namespace ValeriusYAMM
{
    using global::ValeriusLocationGenerator;

    internal static class MerchantGeneration
    {
        internal static void Initialize()
        {
            ZoneManager manager = ZoneManager.Instance;
            if (manager == null)
            {

                throw new System.InvalidOperationException("Jotunn ZoneManager unavailable");
            }

            ZoneManager.OnVanillaLocationsAvailable += RegisterLocations;
            new Terminal.ConsoleCommand("yamm_find_merchants", "List generated merchant coordinates in the local or hosted world.",
                (Terminal.ConsoleEvent)FindMerchantLocations, isCheat: true);
        }

        internal static void RegisterLocations()
        {
            foreach (string merchant in EconomyState.Types)
            {
                string name = Prefabs.Location(merchant);
                if (Generator.IsRegistered(name))
                {
                    continue;
                }

                string prefab = Prefabs.Stall(merchant);
                GameObject stall = PrefabManager.Instance.GetPrefab(prefab);
                if (stall == null)
                {
                    Plugin.Log.LogWarning(string.Format("Merchant location cannot register before its stall prefab: {0}", prefab));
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
                    };
                    float platformRadius = Tuning.Generation.PlatformRadius;
                    bool smoothTerrain = Tuning.Generation.SmoothTerrain;
                    float protectionRadius = platformRadius +
                        (smoothTerrain ? Tuning.Generation.BlendPadding : 0f);

                    config.ExteriorRadius = protectionRadius;

                    var definition = new Definition(name, config)
                    {
                        PlatformRadius = platformRadius,
                        ProtectionRadius = protectionRadius,
                        VegetationRadius = platformRadius,
                        SmoothTerrain = smoothTerrain,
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
                        {
                            UnityEngine.Object.DestroyImmediate(snap);
                        }

                        child.SetActive(true);
                    }))
                    {
                        Plugin.Log.LogError(string.Format("Merchant location registration rejected: {0}", name));
                    }
                }
                catch (Exception ex) { Plugin.Log.LogError(string.Format("Merchant location registration failed: {0}: {1}", name, ex)); }
            }
        }

        private static void FindMerchantLocations(Terminal.ConsoleEventArgs args)
        {
            if (ZoneSystem.instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                args.Context.AddString("Merchant location lookup requires a locally hosted world.");
                return;
            }
            var locations = ZoneSystem.instance.GetLocationList();
            foreach (string merchant in EconomyState.Types)
            {
                string name = Prefabs.Location(merchant);
                bool found = false;
                foreach (var location in locations)
                {
                    if (location.m_location == null || location.m_location.m_prefabName != name)
                    {
                        continue;
                    }

                    Vector3 p = location.m_position;
                    args.Context.AddString($"{merchant} Merchant: goto {p.x:0} {p.z:0}");
                    found = true;
                }
                if (!found)
                {
                    args.Context.AddString($"{merchant} Merchant: Not found");
                }
            }
        }

        internal static void Dispose()
        {
            ZoneManager.OnVanillaLocationsAvailable -= RegisterLocations;
        }
    }
}
