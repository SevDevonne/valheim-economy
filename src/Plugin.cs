using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Utils;

namespace ValeriusEconomy
{
    [BepInDependency(Jotunn.Main.ModGuid)]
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
        /// <summary>
        /// Initializes tuning, configuration, registrations and Harmony patches in dependency order.
        /// </summary>
        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Tuning.Check(Progression.MaximumTier);
            MigrateSettings();
            BindSettings();
            ValeriusLocationGenerator.Generator.Initialize(Logger, Config);
            MerchantGeneration.Initialize();
            Handshake.Initialize();
            RegisterEconomyAdminCommands();
            InitializeNativeMenu();
            InitializeCatalogs();
            new Harmony(ModIdentity.Guid).PatchAll();
        }

        /// <summary>
        /// Coordinates local recovery, menu input and authoritative world updates.
        /// </summary>
        private void Update()
        {
            UpdateMail();
            UpdateMerchantNetwork();
            UpdateGallery();
            StallHeight.Update(IsMenuOpen || GalleryActive);
            CheckInteractionDistance();
            if (IsMenuOpen && Player.m_localPlayer != null)
                PlayerController.SetTakeInputDelay(0.12f);
            RefreshNativeMenu();
            UpdateWorld();
            MailboxUnlock.Update();
        }
    }
}
