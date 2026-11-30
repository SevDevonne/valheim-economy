using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    [BepInPlugin(ModIdentity.Guid, ModIdentity.Name, ModIdentity.Version)]
    public partial class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;
        private void Awake()
        {
            Instance = this;
            Log = Logger;
            BindSettings();
            RegisterEconomyAdminCommands();
            InitializeNativeMenu();
            InitializeCatalogs();
            new Harmony(ModIdentity.Guid).PatchAll();
        }

        private void Update()
        {
            UpdateMerchantNetwork();
            UpdateGallery();
            CheckInteractionDistance();
            if (_show && Player.m_localPlayer != null)
                PlayerController.SetTakeInputDelay(0.12f);
            RefreshNativeMenu();
            UpdateWorld();
        }
    }
}
