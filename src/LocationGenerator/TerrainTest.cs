using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace ValeriusLocationGenerator
{
    public static partial class Generator
    {
        private static GameObject _terrainTest;

        private static void RegisterTerrainTest()
        {
            new Terminal.ConsoleCommand("valerius_test_terrain", "valerius_test_terrain <platform radius> | clear. Temporary local terrain test.",
                (Terminal.ConsoleEvent)TestTerrain, isCheat: true);
        }

        private static void TestTerrain(Terminal.ConsoleEventArgs args)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZNet.instance.IsDedicated() ||
                ZNet.instance.GetPeers().Count != 0 || Player.m_localPlayer == null || WorldGenerator.instance == null)
            {
                args.Context.AddString("Use this temporary test only in a single-player test world.");
                return;
            }
            if (args.Length == 2 && args[1].Equals("clear", System.StringComparison.OrdinalIgnoreCase))
            {
                ClearTerrainTest();
                args.Context.AddString("Temporary terrain test removed. Native heightmaps rebuild automatically.");
                return;
            }
            if (args.Length != 2 || !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float radius) ||
                !(radius >= 5f && radius <= 250f))
            {
                args.Context.AddString("Usage: valerius_test_terrain <platform radius 5-250> | clear");
                return;
            }
            ClearTerrainTest();
            Vector3 center = Player.m_localPlayer.transform.position;
            var natural = new NaturalTerrain(WorldGenerator.instance);
            natural.PlatformRange(center, radius, out float minimum, out float maximum);
            center.y = (minimum + maximum) * .5f;
            _terrainTest = new GameObject("LocationTerrainTest");
            _terrainTest.transform.position = center;
            GameObject ground = AddTerrainModifier(_terrainTest, radius);
            BlendProfile profile = ground.GetComponent<Terrain>().Profile(ground.GetComponent<TerrainModifier>());
            Heightmap.ForceGenerateAll();
            args.Context.AddString($"Temporary platform radius={radius:0.0}m, adaptive blend={profile.Minimum:0.0} to {profile.Maximum:0.0}m, Y={center.y:0.00}, center X={center.x:0.00} Z={center.z:0.00}. No vegetation clearing. Not saved to world.");
            if (profile.UnresolvedDirections > 0)
                args.Context.AddString($"Slope checks unresolved in {profile.UnresolvedDirections} sampled directions. See the terrain log.");
        }

        [HarmonyPatch(typeof(ZoneSystem), "OnDestroy")]
        private static class TerrainTestCleanup
        {
            private static void Prefix(ZoneSystem __instance)
            {
                if (__instance != ZoneSystem.instance || _terrainTest == null)
                    return;
                Object.Destroy(_terrainTest);
                _terrainTest = null;
            }
        }

        private static void ClearTerrainTest()
        {
            if (_terrainTest == null)
                return;
            Object.DestroyImmediate(_terrainTest);
            _terrainTest = null;
            Heightmap.ForceGenerateAll();
        }
    }
}
