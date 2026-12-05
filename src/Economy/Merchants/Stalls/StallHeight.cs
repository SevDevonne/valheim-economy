using System;

namespace ValeriusYAMM
{
    using global::System.Globalization;
    using global::UnityEngine;

    internal static class StallHeight
    {
        private const float SelectionRadius = 50f;
        private static MerchantStallController _target;
        private static string _file;
        private static float _offset;
        private static long _world;

        internal static void Register()
        {
            new Terminal.ConsoleCommand("yamm_stall_height",
                "Select the nearest loaded stall for height calibration in a disposable single-player world. Page Up/Down: 0.1m, Shift: 1m. yamm_stall_height stop restores the configured aligned height.",
                (Terminal.ConsoleEvent)Command, isCheat: true);
        }

        private static bool CanTest() => Plugin.WorldUid != 0L && ZNet.instance.IsServer() &&
            !ZNet.instance.IsDedicated() && ZNet.instance.GetPeers().Count == 0 &&
            Player.m_localPlayer != null && Plugin.State != null;

        private static void Command(Terminal.ConsoleEventArgs args)
        {
            if (args.Length == 2 && args[1].Equals("stop", StringComparison.OrdinalIgnoreCase))
            {
                Stop();
                args.Context.AddString("Height calibration stopped. Configured aligned height will be restored on reconciliation.");
                return;
            }
            if (args.Length != 1)
            {
                args.Context.AddString("Usage: yamm_stall_height | yamm_stall_height stop");
                return;
            }
            if (!CanTest())
            {
                args.Context.AddString("Height calibration requires a disposable single-player test world. Networked stall pieces may be recreated.");
                return;
            }
            Vector3 player = Player.m_localPlayer.transform.position;
            MerchantStallController nearest = null;
            string file = null;
            float distance = SelectionRadius * SelectionRadius;
            foreach (MerchantStallController stall in UnityEngine.Object.FindObjectsByType<MerchantStallController>(FindObjectsSortMode.None))
            {
                if (!stall.TryGetHeightTarget(out string candidate))
                {
                    continue;
                }

                float squared = (stall.transform.position - player).sqrMagnitude;
                if (squared > distance)
                {
                    continue;
                }

                distance = squared;
                nearest = stall;
                file = candidate;
            }
            if (nearest == null)
            {
                args.Context.AddString("No loaded merchant stall within 50m. Move closer and allow its blueprint to load.");
                return;
            }
            if (_target != nearest || _file != file || _world != Plugin.WorldUid)
            {
                Stop();
                _target = nearest;
                _file = file;
                _offset = Elevation.Offset(file);
                _world = Plugin.WorldUid;
            }
            args.Context.AddString("Close F5. Page Up/Down changes height by 0.1m; hold Shift for 1m. Use stop to restore the configured aligned height.");
            args.Context.AddString("Use a disposable world: moving the stall may recreate networked pieces and return machine contents.");
            Report();
        }

        internal static float Offset(MerchantStallController stall, string file) =>
            _target == stall && _file == file && ZNet.instance != null && Plugin.WorldUid == _world
                ? _offset : Elevation.Offset(file);

        internal static void Update(bool economyMenuOpen)
        {
            if (_file == null)
            {
                return;
            }

            if (!CanTest() || _target == null || Plugin.WorldUid != _world ||
                !_target.TryGetHeightTarget(out string file) || file != _file)
            {
                Stop();
                return;
            }
            if (economyMenuOpen || global::Console.IsVisible() || InventoryGui.IsVisible() ||
                global::Menu.IsVisible() || TextInput.IsVisible() || (Chat.instance != null && Chat.instance.HasFocus()))
            {
                return;
            }

            int direction = Input.GetKeyDown(KeyCode.PageUp) ? 1 : Input.GetKeyDown(KeyCode.PageDown) ? -1 : 0;
            if (direction == 0)
            {
                return;
            }

            float step = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 1f : .1f;
            _offset = Mathf.Round((_offset + direction * step) * 100f) / 100f;
            Report();
        }

        private static void Report()
        {
            string value = _offset.ToString("0.00", CultureInfo.InvariantCulture);
            string total = (_target.AutomaticElevation + _offset).ToString("0.000", CultureInfo.InvariantCulture);
            string message = $"Stall height: {_target.MerchantId}, {_file}, requested total offset={total}m, additional correction={value}m | <Stall blueprint=\"{_file}\" offset=\"{value}\" />";
            Plugin.Log.LogInfo(message);
            global::Console.instance?.AddString(message);
        }

        private static void Stop()
        {
            _target = null;
            _file = null;
            _offset = 0f;
            _world = 0L;
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;

    internal static class Elevation
    {
        // Extra metres after automatic development-station alignment. Positive values raise the entire stall.
        private static readonly Dictionary<string, float> Offsets = Tuning.Elevation.Stalls
            .ToDictionary(x => x.Blueprint, x => x.Offset, StringComparer.OrdinalIgnoreCase);

        internal static float Offset(string blueprint) => Offsets.TryGetValue(blueprint, out float value) ? value : 0f;
    }
}
