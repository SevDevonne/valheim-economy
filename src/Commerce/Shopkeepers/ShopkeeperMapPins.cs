using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ValeriusLocationGenerator;
using UnityEngine;

namespace ValeriusYAMM
{
    // Regenerated from the server's persistent Shopkeeper ZDOs, never stored as
    // ordinary saved pins (which vanilla would export to cartography tables).
    internal static class ShopkeeperMapPins
    {
        internal sealed class Entry
        {
            internal string Id, Name;
            internal Vector3 Position;
        }

        private static readonly FieldInfo PinsField = AccessTools.Field(typeof(Minimap), "m_pins");
        private static readonly FieldInfo FiltersField = AccessTools.Field(typeof(Minimap), "m_visibleIconTypes");
        private static readonly Dictionary<string, Minimap.PinData> Pins =
            new Dictionary<string, Minimap.PinData>(StringComparer.Ordinal);
        private static Minimap _map;

        internal static void Write(ZPackage packet, Entry[] entries)
        {
            packet.Write(entries != null);
            if (entries == null) return; // Index unavailable, not an empty ownership result.
            packet.Write(entries.Length);
            foreach (var entry in entries)
            {
                packet.Write(entry.Id);
                packet.Write(entry.Name);
                packet.Write(entry.Position);
            }
        }

        internal static Entry[] Read(ZPackage packet)
        {
            if (!packet.ReadBool()) return null;
            int count = packet.ReadInt();
            // Each entry consumes at least two string-length bytes and three floats.
            // Bound allocation by the packet itself, not an arbitrary shop count.
            if (count < 0 || count > (packet.Size() - packet.GetPos()) / 14)
                throw new InvalidDataException("Invalid Shopkeeper map pin count.");
            var entries = new Entry[count];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                string id = packet.ReadString(), name = packet.ReadString();
                Vector3 position = packet.ReadVector3();
                if (string.IsNullOrEmpty(id) || id.Length > 128 || name.Length > 40 || !seen.Add(id) ||
                    !Finite(position.x) || !Finite(position.y) || !Finite(position.z))
                    throw new InvalidDataException("Invalid Shopkeeper map pin.");
                entries[i] = new Entry { Id = id, Name = name, Position = position };
            }
            return entries;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static void Reset()
        {
            if (_map != null)
                foreach (var pin in Pins.Values)
                    _map.RemovePin(pin);
            Pins.Clear();
            _map = null;
        }

        internal static void Apply(Entry[] snapshot)
        {
            // Keep the ownership snapshot in Plugin for placement and mailbox
            // checks. Only remove the temporary map markers.
            if (!Plugin.ShopkeeperPinsVisible)
            {
                Reset();
                return;
            }
            if (snapshot == null) return;
            var map = Minimap.instance;
            if (_map != map)
            {
                Reset();
                _map = map;
            }
            if (map == null || !(PinsField?.GetValue(map) is List<Minimap.PinData> live) ||
                !(FiltersField?.GetValue(map) is bool[] filters) || filters.Length <= (int)Minimap.PinType.None) return;
            var icon = MapPins.FindTraderIcon(map);
            if (icon == null) return;

            var wanted = snapshot.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
            foreach (var id in Pins.Keys.ToArray())
            {
                var pin = Pins[id];
                if (wanted.TryGetValue(id, out var entry) && live.Contains(pin) &&
                    pin.m_name == entry.Name && pin.m_pos == entry.Position && pin.m_icon == icon)
                    continue;
                if (live.Contains(pin)) map.RemovePin(pin);
                Pins.Remove(id);
            }

            foreach (var entry in snapshot)
            {
                if (Pins.ContainsKey(entry.Id)) continue;
                var pin = map.AddPin(entry.Position, Minimap.PinType.None, entry.Name, false, false);
                pin.m_icon = icon;
                pin.m_doubleSize = true;
                MapPinLOD.SetEnabled(pin, true);
                Pins.Add(entry.Id, pin);
            }
        }
    }
}
