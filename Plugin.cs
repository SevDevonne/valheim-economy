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
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ConfigEntry<int> RotationMinutes;
        internal static ConfigEntry<int> BuildMinutes;
        internal static ConfigEntry<bool> EnableRotation;
        internal static EconomyState State;
        private long _worldUid;
        private float _nextSave;
        private static string SaveRoot => Path.Combine(Paths.ConfigPath, "ValeriusEconomy");

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            RotationMinutes = Config.Bind("Scheduling", "RotationMinutes", 60, "Length of a merchant appearance in minutes.");
            BuildMinutes = Config.Bind("Scheduling", "ConstructionMinutes", 15, "Merchant construction duration in minutes.");
            EnableRotation = Config.Bind("Scheduling", "EnableRotation", true, "Automatically rotate active merchants.");
            new Harmony(ModIdentity.Guid).PatchAll();
            Log.LogInfo($"{ModIdentity.Name} {ModIdentity.Version} loaded; gameplay deposits are disabled in this prototype.");
        }

        private void Update()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer()) { State = null; _worldUid = 0; return; }
            long uid = ZNet.instance.GetWorldUID();
            if (State == null || _worldUid != uid)
            {
                _worldUid = uid;
                Load(uid);
            }
            long now = DateTime.UtcNow.Ticks;
            bool changed = State.Advance(now, Math.Max(1, RotationMinutes.Value), Math.Max(1, BuildMinutes.Value), EnableRotation.Value);
            if (changed) Save();
            if (Time.unscaledTime >= _nextSave) { _nextSave = Time.unscaledTime + 60f; Save(); }
            // Local host diagnostics only. Dedicated-server administration will use authenticated RPCs in a later build.
            if (Player.m_localPlayer != null && Input.GetKeyDown(KeyCode.F7))
            {
                State.Skip(now, Math.Max(1, RotationMinutes.Value));
                Save();
                Log.LogInfo("Host debug: skipped active merchant; no inventory operations performed.");
            }
        }

        private void Load(long uid)
        {
            Directory.CreateDirectory(SaveRoot);
            string file = Path.Combine(SaveRoot, $"world_{uid}.xml");
            try
            {
                if (File.Exists(file))
                {
                    var serializer = new System.Xml.Serialization.XmlSerializer(typeof(EconomyState));
                    using (var stream = File.OpenRead(file)) State = (EconomyState)serializer.Deserialize(stream);
                }
                else State = new EconomyState();
                State.Normalize();
                Log.LogInfo($"Economy state loaded for world {uid}");
            }
            catch (Exception ex)
            {
                // Never silently overwrite an unreadable state file.
                Log.LogError($"Failed to load {file}. Economy DISABLED to avoid overwriting saved progress: {ex}");
                enabled = false;
            }
        }

        internal void Save()
        {
            if (State == null || _worldUid == 0) return;
            string final = Path.Combine(SaveRoot, $"world_{_worldUid}.xml");
            string temp = final + ".tmp";
            try
            {
                Directory.CreateDirectory(SaveRoot);
                var serializer = new System.Xml.Serialization.XmlSerializer(typeof(EconomyState));
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None)) serializer.Serialize(stream, State);
                if (File.Exists(final)) File.Replace(temp, final, final + ".bak");
                else File.Move(temp, final);
            }
            catch (Exception ex) { Log.LogError($"Economy save failed: {ex}"); }
        }

        private void OnDestroy() => Save();
        private void OnApplicationQuit() => Save();

        internal static void OpenInfo(string merchant, bool upgrade)
        {
            if (Instance != null) Instance.ShowInfo(merchant, upgrade);
        }
        private bool _show;
        private string _merchant;
        private bool _upgrade;
        private Rect _window = new Rect(150, 100, 430, 310);
        private void ShowInfo(string merchant, bool upgrade) { _merchant = merchant; _upgrade = upgrade; _show = true; }
        private void OnGUI()
        {
            if (!_show) return;
            _window = GUI.Window(913174, _window, DrawWindow, "Valerius Economy — prototype (read only)");
        }
        private void DrawWindow(int id)
        {
            GUILayout.Label(_merchant + (_upgrade ? " — Development" : " — Contracts"));
            if (State == null) GUILayout.Label("State is server-owned. Remote UI synchronization is not implemented yet.");
            else
            {
                var merchant = State.Get(_merchant);
                GUILayout.Label($"Merchant level: {merchant.Level}/5");
                GUILayout.Label($"Under construction: {merchant.ConstructionEndsUtcTicks > DateTime.UtcNow.Ticks}");
                GUILayout.Label($"Active merchant: {State.ActiveMerchant ?? "none"}");
                GUILayout.Label($"Next merchant: {State.NextMerchant ?? "not scheduled"}");
                if (State.NextRotationUtcTicks > 0)
                    GUILayout.Label($"Next rotation in: {TimeSpan.FromTicks(Math.Max(0, State.NextRotationUtcTicks - DateTime.UtcNow.Ticks)):mm\\:ss}");
                GUILayout.Label(_upgrade ? "Upgrade deposits are not enabled in this prototype." : "Order deposits/rewards are not enabled in this prototype.");
            }
            if (GUILayout.Button("Close")) _show = false;
            GUI.DragWindow();
        }
    }
}
