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
                    Plugin.Log.LogError(_prefab + " discovery methods unavailable in this Valheim assembly.");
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
                Plugin.Log.LogError(_prefab + " recipe refresh failed: " + ex);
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
            private static bool Prefix(Piece piece, ref bool __result)
            {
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
        internal static bool Available => Plugin.Instance != null && Plugin.Instance.ShopkeeperAvailable && Plugin.Instance.ShopkeeperPlacementAvailable;
        private static readonly DevelopmentPieceUnlock Unlock =
            new DevelopmentPieceUnlock(ShopkeeperRegistration.PrefabName, () => Available);
        internal static void Update()
        {
            Plugin.Instance?.UpdateShopkeeperPlacement();
            Unlock.Update();
        }

        // Vanilla no-cost mode can bypass Piece.m_enabled. Remove only this
        // unavailable piece from the generated menu, not the underlying piece table.
        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class HideUnavailable
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(PieceTable __instance, List<List<Piece>> ___m_availablePiecesByCategory)
            {
                if (Available) return;
                __instance.m_availablePieces.RemoveWhere(ShopkeeperRegistration.IsShopkeeper);
                __instance.m_enabledPieces.RemoveWhere(ShopkeeperRegistration.IsShopkeeper);
                foreach (var category in ___m_availablePiecesByCategory)
                    category.RemoveAll(piece => ShopkeeperRegistration.IsShopkeeper(piece));
            }
        }
    }
}
