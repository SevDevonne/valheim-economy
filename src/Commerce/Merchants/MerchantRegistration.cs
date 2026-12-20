using ValeriusLocationGenerator;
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
                Plugin.Log.LogError("Could not create merchants because the original game sign is missing.");
                return;
            }
            foreach (string merchant in EconomyState.Types)
            {
                RegisterStallPiece(__instance, source, merchant);
            }

            ShopkeeperRegistration.Register(__instance, source);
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

        // One networked stall owns two local terminals and changing visuals.
        private static void RegisterStallPiece(ZNetScene scene, GameObject source, string merchant)
        {
            string name = Prefabs.Merchant(merchant);
            GameObject root = CreateMerchantPiece(scene, source, name, out Piece piece);
            if (root == null) return;
            Sign sign = root.GetComponent<Sign>();
            if (sign != null)
            {
                UnityEngine.Object.DestroyImmediate(sign);
            }
            StripTerrainComponents(root);
            piece.m_resources = Array.Empty<Piece.Requirement>();
            ConfigurePiecePlacement(piece);

            StripWear(root);
            // Disable sign collision so both child terminals have their own raycast target.
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            {
                c.enabled = false;
            }
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = false;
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
            var cfg = MerchantPieceConfig(piece, MerchantIdentity.DisplayName(merchant),
                "Build the " + merchant.ToLowerInvariant() + " merchant settlement at its current tier.");
            if (!PieceManager.Instance.AddPiece(new CustomPiece(root, false, cfg)))
            {
                Plugin.Log.LogError(string.Format("Could not add {0} to the hammer menu.", name));
            }
        }

        internal static GameObject CreateMerchantPiece(ZNetScene scene, GameObject source, string name, out Piece piece)
        {
            piece = null;
            if (scene.m_prefabs.Any(p => p != null && p.name == name)) return null;
            GameObject root = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (root == null)
            {
                Plugin.Log.LogError("Could not create " + name + ".");
                return null;
            }
            root.SetActive(false);
            piece = root.GetComponent<Piece>();
            if (piece != null && root.GetComponent<ZNetView>() != null) return root;
            Plugin.Log.LogError(name + " is missing required building or multiplayer components.");
            UnityEngine.Object.DestroyImmediate(root);
            piece = null;
            return null;
        }

        internal static PieceConfig MerchantPieceConfig(Piece piece, string name, string description) => new PieceConfig
        {
            Name = name,
            Description = description,
            PieceTable = Prefabs.Hammer,
            Category = "Misc",
            Icon = piece.m_icon
        };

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

            StripWear(child);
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

        internal static void StripWear(GameObject prefab)
        {
            foreach (WearNTear wear in prefab.GetComponentsInChildren<WearNTear>(true))
            {
                if (wear.m_new != null)
                {
                    foreach (GameObject damaged in new[] { wear.m_worn, wear.m_broken })
                        if (damaged != null && damaged != wear.m_new && damaged != wear.gameObject &&
                            damaged.transform.IsChildOf(wear.transform) && !wear.m_new.transform.IsChildOf(damaged.transform))
                            damaged.SetActive(false);
                    if (wear.m_new != wear.gameObject && wear.m_new.transform.IsChildOf(wear.transform))
                        wear.m_new.SetActive(true);
                }
                UnityEngine.Object.DestroyImmediate(wear);
            }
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
            var terminal = prefab.AddComponent<EconomyTerminal>();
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
                string prefab = Prefabs.Merchant(merchant);
                GameObject stall = PrefabManager.Instance.GetPrefab(prefab);
                if (stall == null)
                {
                    continue;
                }
                try
                {
                    var config = new LocationOptions
                    {
                        Biome = MerchantDefinitions.Biome(merchant),
                        Quantity = Plugin.GenerateMerchantLocations ? MerchantTuning.Generation.Quantity : 0,
                        MinDistance = MerchantTuning.Generation.MinimumDistance,
                        MaxDistance = MerchantTuning.Generation.MaximumDistance,
                        MinDistanceFromSimilar = MerchantTuning.Generation.MinimumSpacing,
                        Group = Prefabs.MerchantGroup,
                        MaxTerrainDelta = MerchantTuning.Generation.MaximumTerrainDelta,
                        MinAltitude = MerchantTuning.Generation.MinimumAltitude,
                        RandomRotation = true,
                        IconPlaced = true,
                        IconAlways = false,
                        IconLOD = true,
                    };
                    float platformRadius = MerchantTuning.Generation.PlatformRadius;
                    bool smoothTerrain = MerchantTuning.Generation.SmoothTerrain;
                    float protectionRadius = platformRadius +
                        (smoothTerrain ? MerchantTuning.Generation.BlendPadding : 0f);

                    config.ExteriorRadius = protectionRadius;

                    config.PlatformRadius = platformRadius;
                    config.ProtectionRadius = protectionRadius;
                    config.VegetationRadius = platformRadius;
                    config.ClutterRadius = platformRadius;
                    config.SmoothTerrain = smoothTerrain;
                    config.ProtectPieces = true;
                    config.IsAnchor = obj => obj.GetComponent<MerchantStallController>()?.MerchantId == merchant;

                    // Register a non-networked template; the persistent stall remains its only anchor.
                    var template = new GameObject(name);
                    template.SetActive(false);
                    try
                    {
                        GameObject child = UnityEngine.Object.Instantiate(stall, template.transform, false);
                        child.name = prefab;
                        child.transform.localPosition = Vector3.zero;
                        child.transform.localRotation = Quaternion.identity;
                        child.GetComponent<ZNetView>().m_persistent = true;
                        RegisterMerchantPrefabs.StripWear(child);
                        foreach (SnapToGround snap in child.GetComponentsInChildren<SnapToGround>(true))
                        {
                            UnityEngine.Object.DestroyImmediate(snap);
                        }
                        child.SetActive(true);
                        if (!Generator.Register(template, config))
                        {
                            Plugin.Log.LogError(string.Format("The game rejected merchant location {0}.", name));
                        }
                    }
                    finally
                    {
                        UnityEngine.Object.Destroy(template);
                    }
                }
                catch (Exception ex) { Plugin.Log.LogError(string.Format("Could not add merchant location {0}: {1}", name, ex)); }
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

namespace ValeriusYAMM
{
    using global::Jotunn.Configs;
    using global::Jotunn.Entities;
    using global::Jotunn.Managers;
    using global::System.Linq;
    using global::System;

    internal static class Signs
    {
        internal static void Register(ZNetScene scene, GameObject source)
        {
            RegisterSignPiece(scene, source, true);
            RegisterSignPiece(scene, source, false);
        }

        private static void RegisterSignPiece(ZNetScene scene, GameObject source, bool mailbox)
        {
            string name = mailbox ? MailboxUnlock.PrefabName : Prefabs.Leaderboard;
            string label = mailbox ? "Munin Mailbox" : "Economy Leaderboard";
            if (scene.m_prefabs.Any(p => p != null && p.name == name))
            {
                return;
            }

            GameObject prefab = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (prefab == null)
            {
                return;
            }

            prefab.SetActive(false);
            RegisterMerchantPrefabs.RemoveSign(prefab);
            Piece piece = prefab.GetComponent<Piece>();
            if (piece == null || prefab.GetComponent<ZNetView>() == null)
            {
                Plugin.Log.LogError(string.Format("{0} is missing required building or multiplayer components.", label));
                UnityEngine.Object.DestroyImmediate(prefab);
                return;
            }
            piece.m_name = label;
            if (!mailbox)
            {
                piece.m_resources = Array.Empty<Piece.Requirement>();
            }

            RegisterMerchantPrefabs.ConfigurePiecePlacement(piece);
            RegisterMerchantPrefabs.StripTerrainComponents(prefab);
            if (mailbox)
            {
                if (!MailboxModel.Build(scene, prefab))
                {
                    UnityEngine.Object.DestroyImmediate(prefab);
                    return;
                }
                prefab.AddComponent<MailboxTerminal>();
            }
            else
            {
                RegisterMerchantPrefabs.StripWear(prefab);
                RegisterMerchantPrefabs.ConfigureInteractionCollider(prefab, false);
                prefab.AddComponent<EconomyTerminal>().IsLeaderboard = true;
            }
            prefab.SetActive(true);
            if (!mailbox)
            {
                RegisterMerchantPrefabs.SetFallbackIcon(scene, piece);
                var leaderboardConfig = new PieceConfig
                {
                    Name = label,
                    Description = "View server-wide merchant trading and contributions.",
                    PieceTable = Prefabs.Hammer,
                    Category = "Misc",
                    Icon = piece.m_icon
                };
                if (!PieceManager.Instance.AddPiece(new CustomPiece(prefab, false, leaderboardConfig)))
                    Plugin.Log.LogError("Could not add the leaderboard to the hammer menu.");
                return;
            }
            if (!GUIManager.IsHeadless())
            {
                string iconPath = System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location),
                    "assets", "Mailbox.png");
                try
                {
                    Sprite icon = Jotunn.Utils.AssetUtils.LoadSpriteFromFile(iconPath, new Vector2(0.5f, 0.5f));
                    if (icon != null)
                    {
                        piece.m_icon = icon;
                    }
                    else
                    {
                        Plugin.Log.LogWarning("Could not find the mailbox icon: " + iconPath);
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("Could not load mailbox icon: " + ex.Message);
                }
            }
            RegisterMerchantPrefabs.SetFallbackIcon(scene, piece);
            PieceConfig config = new PieceConfig
            {
                Name = label,
                Description = "Send mail to merchants and collect deliveries",
                PieceTable = Prefabs.Hammer,
                Category = "Misc",
                Icon = piece.m_icon
            };
            foreach (var material in MailboxTuning.Materials)
            {
                config.AddRequirement(material.Prefab, material.Amount, material.Recover);
            }
            var custom = new CustomPiece(prefab, false, config);
            piece.m_enabled = false;

            if (!PieceManager.Instance.AddPiece(custom))
            {

                Plugin.Log.LogError(string.Format("Could not add {0} to the hammer menu.", label));
            }
        }
    }
    public class EconomyTerminal : MonoBehaviour, Hoverable, Interactable
    {
        public string MerchantId;
        public bool Upgrade;
        public bool IsLeaderboard;

        public string GetHoverName() => IsLeaderboard ? "Economy Leaderboard" : (Upgrade ? MerchantId + " Development" : NpcMerchantNames.Read(this));
        public float GetHoverOffset() => 0f;
        internal bool CanEditAppearance => !Upgrade && !IsLeaderboard && Player.m_debugMode &&
            ZNet.instance != null && ZNet.instance.LocalPlayerIsAdminOrHost();

        internal static bool AlternateInteraction(bool alt) =>
            alt || ZInput.GetKey(KeyCode.LeftShift) || ZInput.GetKey(KeyCode.RightShift);

        public string GetHoverText() => GetHoverName() + "\n[<color=yellow><b>E</b></color>] to " + (IsLeaderboard ? "view" : "interact") +
            (CanEditAppearance ? "\n[<color=yellow><b>Shift + E</b></color>] Appearance" : "");
        public bool Interact(Humanoid character, bool hold, bool alt)
        {
            if (hold || !(character is Player))
                return false;
            if (CanEditAppearance && character == Player.m_localPlayer &&
                AlternateInteraction(alt))
                return Plugin.Instance != null && Plugin.Instance.OpenMerchantAppearance(this);
            if (IsLeaderboard)
                Plugin.OpenLeaderboard(transform);
            else
                Plugin.OpenInfo(MerchantId, Upgrade, transform);
            return true;
        }
        public bool UseItem(Humanoid character, ItemDrop.ItemData item) => false;
    }
}
