using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValeriusYAMM
{
    // The recipe is character-local, but the unlock belongs to the current world.
    // The same lifecycle is used by the mailbox and the Shopkeeper.
    internal sealed class DevelopmentPieceUnlock
    {
        private static readonly MethodInfo Discover = AccessTools.Method(typeof(Player), "AddKnownPiece", new[] { typeof(Piece) });
        private static readonly MethodInfo Refresh = AccessTools.Method(typeof(Player), "UpdateAvailablePiecesList", Type.EmptyTypes);
        private readonly string _prefab;
        private readonly Func<bool> _available;
        private ZNetScene _scene;
        private Piece _piece;
        private Player _player;
        private bool _applied, _refreshed, _warned;

        internal DevelopmentPieceUnlock(string prefab, Func<bool> available)
        {
            _prefab = prefab;
            _available = available;
        }

        internal void Update()
        {
            if (_scene != ZNetScene.instance || _scene == null)
            {
                _scene = ZNetScene.instance;
                _piece = null;
                _player = null;
                _refreshed = false;
            }
            if (_scene == null) return;
            if (_piece == null)
            {
                GameObject prefab = _scene.GetPrefab(_prefab);
                if (prefab == null) return;
                _piece = prefab.GetComponent<Piece>();
                if (_piece == null) return;
                _refreshed = false;
            }

            bool unlocked = _available();
            if (_applied != unlocked || _piece.m_enabled != unlocked)
            {
                _piece.m_enabled = unlocked;
                _applied = unlocked;
                _refreshed = false;
            }
            Player player = Player.m_localPlayer;
            if (_player != player)
            {
                _player = player;
                _refreshed = false;
            }
            if (_refreshed || player == null || Game.instance == null || Hud.instance == null ||
                Hud.instance.m_buildUi == null || MessageHud.instance == null) return;
            if (Discover == null || Refresh == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogError(_prefab + " cannot be unlocked with this version of Valheim.");
                }
                _refreshed = true;
                return;
            }

            try
            {
                if (unlocked && !player.IsRecipeKnown(_piece.m_name))
                    Discover.Invoke(player, new object[] { _piece });
                Refresh.Invoke(player, null);
                _refreshed = true;
            }
            catch (Exception ex)
            {
                _refreshed = true;
                Plugin.Log.LogError(_prefab + " could not be updated in the building menu: " + ex);
            }
        }

        private static bool Locked(Piece piece)
        {
            if (piece == null) return false;
            string prefab = Utils.GetPrefabName(piece.gameObject);
            return (prefab == MailboxUnlock.PrefabName && !MailboxUnlock.Available) ||
                (ShopkeeperRegistration.IsShopkeeper(piece) && !ShopkeeperUnlock.Available);
        }

        [HarmonyPatch(typeof(Player), nameof(Player.HaveRequirements), typeof(Piece), typeof(Player.RequirementMode))]
        private static class Requirements
        {
            private static bool Prefix(Piece piece, Player.RequirementMode mode, ref bool __result)
            {
                // Discovery and visibility follow the development unlock, not ownership.
                // Actual build requirements still fail when a Shopkeeper already exists.
                if (ShopkeeperRegistration.IsShopkeeper(piece) && mode != Player.RequirementMode.CanBuild &&
                    ShopkeeperUnlock.Unlocked) return true;
                if (!Locked(piece)) return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece), typeof(Piece))]
        private static class Placement
        {
            private static bool Prefix(Piece piece, ref bool __result)
            {
                if (!Locked(piece)) return true;
                __result = false;
                return false;
            }
        }

        // Cover direct placement as well as the normal hammer path for the new piece.
        [HarmonyPatch(typeof(Player), nameof(Player.PlacePiece), typeof(Piece), typeof(Vector3), typeof(Quaternion), typeof(bool), typeof(bool))]
        private static class DirectShopkeeperPlacement
        {
            private static bool Prefix(Player __instance, Piece piece, Vector3 pos, Quaternion rot)
            {
                if (!ShopkeeperRegistration.IsShopkeeper(piece))
                    return true;
                return Plugin.Instance != null && Plugin.Instance.TryPlaceShopkeeper(__instance, pos, rot);
            }
        }
    }

    internal static class ShopkeeperUnlock
    {
        internal static bool Unlocked => Plugin.Instance != null && Plugin.Instance.ShopkeeperAvailable;
        internal static bool Available => Unlocked && Plugin.Instance.ShopkeeperPlacementAvailable;
        private static readonly DevelopmentPieceUnlock Unlock =
            new DevelopmentPieceUnlock(ShopkeeperRegistration.PrefabName, () => Unlocked);
        private static bool _lastAvailable;
        private static Player _lastPlayer;

        internal static void Update()
        {
            Plugin.Instance?.UpdateShopkeeperPlacement();
            Unlock.Update();
            RefreshPlacementUI();
        }

        internal static void RefreshPlacementUI()
        {
            var piece = ZNetScene.instance?.GetPrefab(ShopkeeperRegistration.PrefabName)?.GetComponent<Piece>();
            if (piece != null)
            {
                string description = Unlocked ? Plugin.Instance.ShopkeeperPlacementDescription : ShopkeeperRegistration.Description;
                if (piece.m_description != description) piece.m_description = description;
            }

            // The native build button checks HaveRequirements when mounted, but
            // ownership can change while the hammer menu is already open.
            bool available = Available;
            var player = Player.m_localPlayer;
            if (_lastAvailable == available && _lastPlayer == player) return;
            _lastAvailable = available;
            _lastPlayer = player;
            var buildUi = Hud.instance?.m_buildUi;
            if (buildUi == null) return;
            foreach (var button in buildUi.GetComponentsInChildren<BuildUiPieceButton>(true))
                if (ShopkeeperRegistration.IsShopkeeper(button.Piece)) button.UpdateRequirements();
        }

        // The HUD reads the hovered or selected piece each frame. Use the
        // current ownership state even if another build tool supplies the piece.
        [HarmonyPatch(typeof(Hud), "SetupPieceInfo", typeof(Piece))]
        private static class PlacementDescription
        {
            private static void Prefix(Piece piece)
            {
                if (Unlocked && ShopkeeperRegistration.IsShopkeeper(piece))
                    piece.m_description = Plugin.Instance.ShopkeeperPlacementDescription;
            }
        }

        private static bool HideLockedPreview(Player player, GameObject ghost, GameObject marker)
        {
            if (player != Player.m_localPlayer || Available ||
                !ShopkeeperRegistration.IsShopkeeper(player.GetSelectedPiece())) return false;
            if (ghost != null) ghost.SetActive(false);
            if (marker != null) marker.SetActive(false);
            return true;
        }

        [HarmonyPatch(typeof(Player), "SetupPlacementGhost")]
        private static class NewLockedGhost
        {
            private static void Postfix(Player __instance, GameObject ___m_placementGhost, GameObject ___m_placementMarkerInstance)
                => HideLockedPreview(__instance, ___m_placementGhost, ___m_placementMarkerInstance);
        }

        [HarmonyPatch(typeof(Player), "UpdatePlacementGhost", typeof(bool))]
        private static class LockedGhost
        {
            // Keep the ghost inactive rather than destroying it, so the native
            // preview can return automatically if placement becomes available again.
            private static bool Prefix(Player __instance, GameObject ___m_placementGhost, GameObject ___m_placementMarkerInstance)
                => !HideLockedPreview(__instance, ___m_placementGhost, ___m_placementMarkerInstance);
        }

        // No-cost mode can bypass Piece.m_enabled. Hide only before the
        // development unlock; owned or pending Shopkeepers remain visible.
        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class HideUnavailable
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(PieceTable __instance, List<List<Piece>> ___m_availablePiecesByCategory)
            {
                if (Unlocked) return;
                __instance.m_availablePieces.RemoveWhere(ShopkeeperRegistration.IsShopkeeper);
                __instance.m_enabledPieces.RemoveWhere(ShopkeeperRegistration.IsShopkeeper);
                foreach (var category in ___m_availablePiecesByCategory)
                    category.RemoveAll(piece => ShopkeeperRegistration.IsShopkeeper(piece));
            }
        }
    }
}
