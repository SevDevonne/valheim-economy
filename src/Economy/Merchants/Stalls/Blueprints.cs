using System.Collections.Generic;
using System;
using UnityEngine;

namespace ValeriusYAMM
{
    using global::BepInEx;
    using global::System.Globalization;
    using global::System.IO;
    using global::System.Security.Cryptography;
    using global::System.Text;

    internal static class StallBlueprints
    {
        internal static string ForState(string merchant, int state) => state == 0
            ? "merchant_under_construction.blueprint"
            : merchant.ToLowerInvariant()
                + "_tier" + state + ".blueprint";

        private static readonly Dictionary<string, string> PathsByName = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, BlueprintSource> Sources = new Dictionary<string, BlueprintSource>(StringComparer.Ordinal);

        private sealed class BlueprintSource
        {
            internal byte[] Contents
            {
                get;
            }
            internal byte[] Hash
            {
                get;
            }

            internal BlueprintSource(string path)
            {
                Contents = File.ReadAllBytes(path);
                using (var sha = SHA256.Create())
                {
                    Hash = sha.ComputeHash(Contents);
                }
            }
        }

        internal static string Resolve(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {

                return null;
            }

            if (!PathsByName.TryGetValue(name, out string path))
            {
                path = FindPath(name);
                PathsByName.Add(name, path);
            }
            return path;
        }

        private static BlueprintSource Source(string path)
        {
            if (!Sources.TryGetValue(path, out BlueprintSource source))
            {
                source = new BlueprintSource(path);
                Sources.Add(path, source);
            }
            return source;
        }

        internal static byte[] Hash(string path) => (byte[])Source(path).Hash.Clone();

        private static IEnumerable<string> Lines(string path)
        {
            using (var stream = new MemoryStream(Source(path).Contents, writable: false))
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {

                    yield return line;
                }
            }
        }

        private static string FindPath(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            if (!name.EndsWith(".blueprint", StringComparison.OrdinalIgnoreCase))
            {
                name += ".blueprint";
            }

            if (Path.IsPathRooted(name))
            {
                return File.Exists(name) ? name : null;
            }

            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.Contains(".."))
            {
                return null;
            }

            string[] roots = {
                Path.Combine(Paths.ConfigPath, "ValeriusYAMM", "Stalls"),
                Path.Combine(Paths.ConfigPath, "PlanBuild", "blueprints"),
                Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "assets", "Stalls")
            };
            foreach (string root in roots)
            {
                string path = Path.Combine(root, name);
                if (File.Exists(path))
                {

                    return path;
                }
            }
            return null;
        }

        internal sealed class BlueprintPiece
        {
            public string Prefab;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public string Record;
            public BlueprintData Data;
        }

        internal static BlueprintPiece FindMarker(List<BlueprintPiece> pieces, string merchant, bool development)
        {
            string name = Prefabs.Merchant(merchant, development);
            // All construction blueprints use Industrial markers.
            return pieces.Find(piece => piece.Prefab.Equals(name, StringComparison.OrdinalIgnoreCase)) ??
                pieces.Find(piece => Prefabs.IsMerchant(piece.Prefab) &&
                    piece.Prefab.EndsWith(Prefabs.DevelopmentSuffix, StringComparison.OrdinalIgnoreCase) == development);
        }

        internal static Vector3 CenterFootprint(List<BlueprintPiece> pieces)
        {
            if (pieces.Count == 0)
            {

                return Vector3.zero;
            }

            Vector3 min = pieces[0].Position;
            Vector3 max = min;
            foreach (BlueprintPiece piece in pieces)
            {
                min = Vector3.Min(min, piece.Position);
                max = Vector3.Max(max, piece.Position);
            }
            Vector3 center = (min + max) * 0.5f;
            center.y = 0f;
            foreach (BlueprintPiece piece in pieces)
            {
                piece.Position -= center;
            }

            return center;
        }

        internal static PaintSnapshot ReadPaint(string path) => PaintSnapshot.Read(Lines(path));

        internal static List<BlueprintPiece> Parse(string path)
        {
            var result = new List<BlueprintPiece>();
            bool inPieces = false;
            int lineNumber = 0;
            using (var sha = SHA256.Create())
            {

                foreach (string raw in Lines(path))
                {
                    lineNumber++;
                    string line = raw.Trim();
                    if (line.StartsWith("#", StringComparison.Ordinal))
                    {
                        inPieces = line.Equals("#Pieces", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inPieces || line.Length == 0)
                    {
                        continue;
                    }

                    string[] parts = line.Split(';');
                    if (parts.Length < 10)
                    {
                        throw new System.FormatException(string.Format("piece record at line {0} has fewer than 10 fields", lineNumber));
                    }

                    string prefab = parts[0].Trim();
                    // Skip runtime effects and generation proxies; the generator handles terrain.
                    if (prefab.StartsWith("terrain_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.StartsWith("raise_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.StartsWith("sfx_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.StartsWith("vfx_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.Equals("LocationProxy", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    float Read(int i) => float.Parse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture);
                    result.Add(new BlueprintPiece
                    {
                        Prefab = prefab,
                        Position = new Vector3(Read(2), Read(3), Read(4)),
                        Rotation = new Quaternion(Read(5), Read(6), Read(7), Read(8)),
                        Scale = parts.Length >= 13 && !string.IsNullOrEmpty(parts[10]) ? new Vector3(Read(10), Read(11), Read(12)) : Vector3.one,
                        Record = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(line))),
                        Data = BlueprintData.Read(parts.Length >= 14 ? parts[13] : null)
                    });
                }
            }

            return result;
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.IO;

    // Infinity Hammer stores typed ZDO values in its extended blueprint field.
    internal sealed class BlueprintData
    {
        private readonly List<KeyValuePair<int, object>> _fields = new List<KeyValuePair<int, object>>();

        internal static BlueprintData Read(string encoded)
        {
            var data = new BlueprintData();
            if (string.IsNullOrWhiteSpace(encoded))
            {
                return data;
            }

            using (var stream = new MemoryStream(Convert.FromBase64String(encoded)))
            using (var reader = new BinaryReader(stream))
            {
                int flags = reader.ReadInt32();
                if ((flags & ~0xDF) != 0)
                {

                    throw new System.FormatException(string.Format("Unsupported blueprint ZDO flags: {0}", flags));
                }

                void Group(int flag, Func<object> read)
                {
                    if ((flags & flag) == 0)
                    {
                        return;
                    }

                    int count = reader.ReadByte();
                    for (int i = 0; i < count; i++)
                    {
                        int hash = reader.ReadInt32();
                        data._fields.Add(new KeyValuePair<int, object>(hash, read()));
                    }
                }
                Group(1, () => reader.ReadSingle());
                Group(2, () => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                Group(4, () => new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                Group(8, () => reader.ReadInt32());
                Group(64, () => reader.ReadInt64());
                Group(16, () => reader.ReadString());
                Group(128, () =>
                {
                    int length = reader.ReadInt32();
                    if (length < 0 || length > stream.Length - stream.Position)
                    {

                        throw new System.FormatException("Invalid blueprint byte array length");
                    }

                    return reader.ReadBytes(length);
                });
                if (stream.Position != stream.Length)
                {

                    throw new System.FormatException("Unexpected trailing blueprint ZDO data");
                }
            }
            return data;
        }

        internal void Apply(ZDO zdo)
        {
            foreach (var field in _fields)
            {
                int key = field.Key;
                switch (field.Value)
                {
                    case float f:
                        zdo.Set(key, f);
                        break;
                    case Vector3 v:
                        zdo.Set(key, v);
                        break;
                    case Quaternion q:
                        zdo.Set(key, q);
                        break;
                    case int i:
                        zdo.Set(key, i);
                        break;
                    case long l:
                        zdo.Set(key, l);
                        break;
                    case string s:
                        zdo.Set(key, s);
                        break;
                    case byte[] b:
                        zdo.Set(key, b);
                        break;
                }
            }
        }
    }
}

namespace ValeriusYAMM
{
    using BlueprintPiece = global::ValeriusYAMM.StallBlueprints.BlueprintPiece;

    internal static class TerminalLayout
    {
        private static readonly Dictionary<(string Merchant, int Tier), Layout> Layouts =
            new Dictionary<(string Merchant, int Tier), Layout>();

        private sealed class Layout
        {
            internal Vector3? Trader;
            internal Vector3? Development;
        }

        internal static bool TryPosition(MerchantState merchant, bool development, out Vector3 position)
        {
            position = Vector3.zero;
            if (merchant.ConstructionEndsUtcTicks > 0 && merchant.ConstructionTargetLevel > merchant.Level &&
                StallBlueprints.Resolve(StallBlueprints.ForState(merchant.Id, merchant.ConstructionTargetLevel)) != null &&
                TryMarker(merchant.Id, 0, development, out position))
            {

                return true;
            }

            for (int tier = merchant.Level; tier >= 1; tier--)
            {

                if (TryMarker(merchant.Id, tier, development, out position))
                {

                    return true;
                }
            }

            return false;
        }

        private static bool TryMarker(string merchant, int tier, bool development, out Vector3 position)
        {
            var key = (merchant, tier);
            if (!Layouts.TryGetValue(key, out Layout layout))
            {
                string file = StallBlueprints.ForState(merchant, tier);
                layout = Read(merchant, tier, file, StallBlueprints.Resolve(file));
                Layouts.Add(key, layout);
            }
            Vector3? marker = development ? layout.Development : layout.Trader;
            position = marker ?? Vector3.zero;
            return marker.HasValue;
        }

        private static Layout Read(string merchant, int tier, string file, string path)
        {
            var layout = new Layout();
            if (path == null)
            {
                return layout;
            }

            try
            {
                var blueprint = new BlueprintLayout(StallBlueprints.Parse(path), merchant, tier);
                float correction = Elevation.Offset(file);
                layout.Trader = blueprint.Position(false, correction);
                layout.Development = blueprint.Position(true, correction);
            }
            catch (Exception ex)
            {
                // Reject access if the server cannot locate the actual terminal.
                Plugin.Log.LogWarning(string.Format("Invalid stall blueprint '{0}': {1}", path, ex.Message));
            }
            return layout;
        }
    }

    internal sealed class BlueprintLayout
    {
        internal BlueprintPiece Trader
        {
            get;
        }
        internal BlueprintPiece Development
        {
            get;
        }
        internal float AutomaticElevation
        {
            get;
        }
        internal Vector3 CenterOffset
        {
            get;
        }

        internal BlueprintLayout(List<BlueprintPiece> pieces, string merchant, int tier)
        {
            if (tier == 0)
            {
                CenterOffset = StallBlueprints.CenterFootprint(pieces);
            }

            Trader = StallBlueprints.FindMarker(pieces, merchant, false);
            Development = StallBlueprints.FindMarker(pieces, merchant, true);
            BlueprintPiece reference = Development ?? Trader;
            AutomaticElevation = reference == null ? 0f : -reference.Position.y;
        }

        internal BlueprintPiece Marker(bool development) => development ? Development : Trader;

        internal Vector3? Position(bool development, float correction)
        {
            BlueprintPiece marker = Marker(development);
            if (marker == null)
            {

                return null;
            }

            return marker.Position + Vector3.up * (AutomaticElevation + correction);
        }
    }
}
