using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using BepInEx;

namespace ValeriusEconomy
{
    internal static class StallBlueprints
    {
        internal static string ForState(string merchant, int state) => state == 0
            ? "merchant_under_construction.blueprint"
            : (merchant.Equals(MerchantIdentity.MountaineerKey, StringComparison.OrdinalIgnoreCase) ? "mountaineer" : merchant.ToLowerInvariant())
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
                    Hash = sha.ComputeHash(Contents);
            }
        }

        // Cache paths and contents for consistent placement throughout the session.
        internal static string Resolve(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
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
                    yield return line;
            }
        }

        private static string FindPath(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
            if (!name.EndsWith(".blueprint", StringComparison.OrdinalIgnoreCase))
                name += ".blueprint";
            if (Path.IsPathRooted(name))
                return File.Exists(name) ? name : null;
            // Relative names must stay in the supported directories.
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.Contains(".."))
                return null;
            string[] roots = {
                Path.Combine(Paths.ConfigPath, "ValeriusEconomy", "Stalls"),
                Path.Combine(Paths.ConfigPath, "PlanBuild", "blueprints"),
                Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "assets", "Stalls")
            };
            // Keep older Mountain filenames usable, including local overrides of bundled stalls.
            string legacy = name.StartsWith("mountaineer_tier", StringComparison.OrdinalIgnoreCase)
                ? "mountain_tier" + name.Substring("mountaineer_tier".Length)
                : null;
            foreach (string root in roots)
            {
                string path = Path.Combine(root, name);
                if (File.Exists(path))
                    return path;
                if (legacy != null)
                {
                    path = Path.Combine(root, legacy);
                    if (File.Exists(path))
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

        /// <summary>
        /// Finds the appropriate interaction marker in the blueprint.
        /// </summary>
        internal static BlueprintPiece FindMarker(List<BlueprintPiece> pieces, string merchant, bool development)
        {
            string name = Prefabs.Merchant(merchant, development);
            // The shared construction blueprint uses Industrial markers for every merchant.
            return pieces.Find(piece => piece.Prefab.Equals(name, StringComparison.OrdinalIgnoreCase)) ??
                pieces.Find(piece => Prefabs.IsMerchant(piece.Prefab) &&
                    piece.Prefab.EndsWith(Prefabs.DevelopmentSuffix, StringComparison.OrdinalIgnoreCase) == development);
        }

        /// <summary>
        /// Centers blueprint pieces on the construction footprint.
        /// </summary>
        internal static Vector3 CenterFootprint(List<BlueprintPiece> pieces)
        {
            if (pieces.Count == 0)
                return Vector3.zero;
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
                piece.Position -= center;
            return center;
        }

        internal static PaintSnapshot ReadPaint(string path) => PaintSnapshot.Read(Lines(path));

        internal static List<BlueprintPiece> Parse(string path)
        {
            var result = new List<BlueprintPiece>();
            bool inPieces = false;
            int lineNumber = 0;
            using (var sha = SHA256.Create())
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
                        continue;
                    string[] parts = line.Split(';');
                    if (parts.Length < 10)
                        throw Errors.Format(Failure.IncompleteBlueprintRecord, lineNumber);
                    string prefab = parts[0].Trim();
                    // Exclude captured runtime effects and world-generation proxies; terrain belongs to the generator.
                    if (prefab.StartsWith("terrain_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.StartsWith("raise_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.StartsWith("sfx_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.StartsWith("vfx_", StringComparison.OrdinalIgnoreCase) ||
                        prefab.Equals("LocationProxy", StringComparison.OrdinalIgnoreCase))
                        continue;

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
            return result;
        }
    }
}
