using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValeriusYAMM
{
    internal static class MerchantPlacement
    {
        private static bool Allowed => Player.m_debugMode && ZNet.instance != null &&
            ZNet.instance.LocalPlayerIsAdminOrHost() && Plugin.Instance != null && Plugin.Instance.CanBuildNpcMerchants;

        private static readonly System.Reflection.MethodInfo Refresh = AccessTools.Method(typeof(Player), "UpdateAvailablePiecesList", Type.EmptyTypes);
        private static Player _player;
        private static bool _allowed;
        internal static void Update()
        {
            var player = Player.m_localPlayer;
            bool allowed = Allowed;
            if (_player == player && _allowed == allowed) return;
            _player = player;
            _allowed = allowed;
            if (player != null) Refresh?.Invoke(player, null);
        }

        private static bool Restricted(Piece piece) => piece != null &&
            (Prefabs.RequiresAdmin(Utils.GetPrefabName(piece.gameObject)) ||
             Utils.GetPrefabName(piece.gameObject) == Prefabs.Leaderboard);

        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class BuildMenu
        {
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(PieceTable __instance, List<List<Piece>> ___m_availablePiecesByCategory)
            {
                if (Allowed)
                {
                    // Debug mode does not necessarily enable no-cost building.
                    // Expose these free admin pieces without requiring discovery.
                    foreach (var prefab in __instance.m_pieces)
                    {
                        var piece = prefab.GetComponent<Piece>();
                        if (!Restricted(piece)) continue;
                        __instance.m_enabledPieces.Add(piece);
                        if (!__instance.m_availablePieces.Add(piece)) continue;
                        int category = (int)piece.m_category;
                        if (category >= 0 && category < ___m_availablePiecesByCategory.Count)
                            ___m_availablePiecesByCategory[category].Add(piece);
                    }
                    return;
                }

                __instance.m_enabledPieces.RemoveWhere(Restricted);
                __instance.m_availablePieces.RemoveWhere(Restricted);
                foreach (List<Piece> category in ___m_availablePiecesByCategory)
                {

                    category.RemoveAll(Restricted);
                }
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece), typeof(Piece))]
        private static class TryPlacement
        {
            [HarmonyPrefix]
            private static bool Prefix(Piece piece, ref bool __result)
            {
                if (!Restricted(piece) || Allowed)
                {

                    return true;
                }

                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.PlacePiece),
            typeof(Piece), typeof(Vector3), typeof(Quaternion), typeof(bool), typeof(bool))]
        private static class Place
        {
            [HarmonyPrefix]
            private static bool Prefix(Piece piece) => !Restricted(piece) || Allowed;
        }
    }

    public sealed class MerchantTerrain : MonoBehaviour

    {
        private const int RaycastCapacity = 32;
        private const float RaycastOffset = 0.35f;
        private const float GroundSearchPadding = 0.5f;
        private const float MinimumGroundNormal = 0.5f;
        private static readonly RaycastHit[] Hits = new RaycastHit[RaycastCapacity];
        private static readonly int GroundMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");

        internal static bool TryStandingHeight(Vector3 marker, out float height)
        {
            height = 0f;
            bool found = false;
            foreach (Heightmap map in Heightmap.GetAllHeightmaps())
            {
                if (map != null && !map.IsDistantLod && map.IsPointInside(marker) && map.GetWorldHeight(marker, out height))
                {
                    found = true;
                    break;
                }
            }
            if (!found)
                return false;
            // Sample near the feet to avoid roofs and allow raised floors.

            Vector3 origin = marker;
            origin.y = Mathf.Max(marker.y, height) + RaycastOffset;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits,
                origin.y - height + GroundSearchPadding, GroundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                Collider collider = hit.collider;
                if (collider == null || collider.attachedRigidbody != null || hit.normal.y < MinimumGroundNormal ||
                    collider.GetComponentInParent<EconomyTerminal>() is EconomyTerminal terminal && !terminal.IsLeaderboard)
                {
                    continue;
                }

                height = Mathf.Max(height, hit.point.y);
            }
            return true;
        }
    }

    internal static class MerchantAccess
    {
        internal const float InteractionRange = 5f;
        internal const float InteractionRangeSquared = InteractionRange * InteractionRange;
        // Check the root distance first, then the actual terminal distance.
        // Preserve the existing 25 m site search plus interaction range; this is an access check.
        internal const float SiteRange = 25f + InteractionRange;
        internal const float SiteRangeSquared = SiteRange * SiteRange;

        private const float GroundHeightTolerance = 2f;

        internal static bool NearUnloadedTerminal(Vector3 position, Vector3 terminal)
        {
            // A trader can be grounded on the client's terrain or floor after blueprint placement.
            Vector3 difference = position - terminal;
            return difference.x * difference.x + difference.z * difference.z <= InteractionRangeSquared &&
                Mathf.Abs(difference.y) <= InteractionRange + GroundHeightTolerance;
        }

        internal static bool IsDirect(Request action) =>
            action is Request.Buy
                or Request.BuyCart
                or Request.DepositCommission
                or Request.Trade
                or Request.AdjustUpgrade
                or Request.Upgrade;

        internal static bool IsDevelopment(Request action) => action == Request.AdjustUpgrade || action == Request.Upgrade;

        internal static bool CanInteract(ZNetPeer peer, string merchant, Request action) =>
            MailboxLocations.TryPeerPosition(peer, out var position) &&
            MailboxLocations.NearMerchantTerminal(merchant, position, IsDevelopment(action));
    }

    internal static class MapPins
    {
        private const string TraderLocation = "Vendor_BlackForest";
        private const string TraderSprite = "mapicon_trader";
        private static readonly Dictionary<string, string> Names = MerchantIdentity.Names()
            .ToDictionary(Prefabs.Location, name => name, StringComparer.Ordinal);
        internal static Sprite FindTraderIcon(Minimap minimap)
        {
            if (minimap == null) return null;
            foreach (var location in minimap.m_locationIcons)
                if (location.m_icon != null &&
                    (location.m_name == TraderLocation || location.m_icon.name == TraderSprite))
                    return location.m_icon;
            return null;
        }

        private static bool _missingIcon;
        private static readonly System.Reflection.FieldInfo LocationTimer =
            AccessTools.Field(typeof(Minimap), "m_updateLocationsTimer");

        internal static void RefreshVisibility()
        {
            if (Minimap.instance != null) LocationTimer?.SetValue(Minimap.instance, 0f);
        }

        private static bool _refreshing;
        private static Dictionary<Vector3, string> _locations;

        [HarmonyPatch(typeof(Minimap), "UpdateLocationPins")]
        private static class PinRefresh
        {
            [HarmonyPrefix]
            private static void Prefix() => _refreshing = true;

            [HarmonyFinalizer]
            private static Exception Finalizer(Exception __exception)
            {
                _locations = null;
                _refreshing = false;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(ZoneSystem), nameof(ZoneSystem.GetLocationIcons))]
        private static class LocationIcons
        {
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Dictionary<Vector3, string> icons)
            {
                // Only filter the local minimap refresh, never the server's
                // location-icon broadcast or the saved world locations.
                if (!_refreshing || _locations != null) return;
                if (!Plugin.MerchantPinsVisible)
                    foreach (var position in icons.Where(entry => entry.Value != null && Names.ContainsKey(entry.Value)).Select(entry => entry.Key).ToArray())
                        icons.Remove(position);
                _locations = icons;
            }
        }

        [HarmonyPatch(typeof(Minimap), "GetLocationIcon")]
        private static class MerchantIcon
        {
            [HarmonyPostfix]
            private static void Postfix(Minimap __instance, string name, ref Sprite __result)
            {
                if (__result != null || name == null || !Names.ContainsKey(name))
                {
                    return;
                }

                __result = FindTraderIcon(__instance);
                if (__result != null) return;

                if (_missingIcon)
                {
                    return;
                }

                _missingIcon = true;
                Plugin.Log.LogWarning("Could not find the trader map icon. Merchant map markers will not be shown.");
            }
        }

        [HarmonyPatch(typeof(Minimap), nameof(Minimap.AddPin))]
        private static class MerchantLabel
        {
            [HarmonyPrefix]
            private static void Prefix(Vector3 pos, Minimap.PinType type, ref string name, bool save)
            {
                // Label only discovered merchant locations, not other temporary pins.
                if (type != Minimap.PinType.None || save || !string.IsNullOrEmpty(name) ||
                    _locations == null)
                {
                    return;
                }

                if (_locations.TryGetValue(pos, out string location) && Names.TryGetValue(location, out string label))
                {

                    name = label;
                }
            }
        }
    }
}
