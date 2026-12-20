using BepInEx;
using BepInEx.Logging;
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Utils;

namespace ValeriusYAMM
{
    [BepInDependency(Jotunn.Main.ModGuid)]
    [BepInDependency("Azumatt.AzuCraftyBoxes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ValeriusUI.UIComponentsPlugin.Guid, "1.0.0")]
    [BepInDependency(ValeriusLocationGenerator.LocationGeneratorPlugin.Guid, "1.0.0")]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Patch)]
    [BepInPlugin(ModIdentity.Guid, ModIdentity.Name, ModIdentity.Version)]
    public partial class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance
        {
            get; private set;
        }
        internal static ManualLogSource Log
        {
            get; private set;
        }
        private static readonly HashSet<string> ReportedWarnings = new HashSet<string>();

        internal static void LogWarningOnce(string message)
        {
            if (Log != null && ReportedWarnings.Add(message))
                Log.LogWarning(message);
        }

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            ValeriusLocationGenerator.Structures.RegisterLegacyPrefix(StallBehaviour.StructureKey, protect: true);
            // Decorative attachments belong to the blueprint, not to a player's inventory.
            ValeriusLocationGenerator.Structures.SetContentRecoveryFilter(StallBehaviour.StructureKey,
                type => type != typeof(Container) && type != typeof(ItemStand) && type != typeof(ArmorStand));
            BindSettings();
            RegisterSnapshotRpc();
            MerchantGeneration.Initialize();
            RegisterEconomyAdminCommands();
#if DEBUG
            RegisterPurchaseTests();
#endif
            RegisterCommercePages();
            RegisterDevelopmentPage();
            RegisterLeaderboardPage();
            RegisterMailboxPage();
            RegisterShopkeeperPages();
            InitializeNativeMenu();
            InitializeCatalogs();
            new Harmony(ModIdentity.Guid).PatchAll();
        }

        private void LateUpdate() => RenderShopkeeperPreview();

        private void Update()
        {
            UpdateMail();
            UpdateMerchantNetwork();
            CheckInteractionDistance();
            if (IsMenuOpen && Player.m_localPlayer != null)
            {
                PlayerController.SetTakeInputDelay(0.12f);
            }

            RefreshNativeMenu();
            UpdateWorld();
            MailboxUnlock.Update();
            ShopkeeperUnlock.Update();
            MerchantPlacement.Update();
        }
    }
}
