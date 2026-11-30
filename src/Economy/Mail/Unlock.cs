using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    internal static class MailboxUnlock
    {
        internal const string PrefabName = "ValeriusMailbox";
        private static readonly MethodInfo Discover = AccessTools.Method(typeof(Player), "AddKnownPiece", new[] { typeof(Piece) });
        private static readonly MethodInfo Refresh = AccessTools.Method(typeof(Player), "UpdateAvailablePiecesList", Type.EmptyTypes);
        private static ZNetScene _scene;
        private static Piece _piece;
        private static Player _player;
        private static bool _applied;
        private static bool _refreshed;
        private static bool _warned;

        internal static bool Available => Plugin.Instance != null && Plugin.Instance.MailboxAvailable;

        internal static void Update()
        {
            if (_scene != ZNetScene.instance || _scene == null)
            {
                _scene = ZNetScene.instance;
                _piece = null;
                _player = null;
                _refreshed = false;
            }
            if (_scene == null)
                return;
            if (_piece == null)
            {
                GameObject prefab = _scene.GetPrefab(PrefabName);
                if (prefab == null)
                    return;
                _piece = prefab.GetComponent<Piece>();
                if (_piece == null)
                    return;
                _refreshed = false;
            }
            bool unlocked = Available;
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
                Hud.instance.m_buildUi == null || MessageHud.instance == null)
                return;
            if (Discover == null || Refresh == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MailboxDiscoveryUnavailable));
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
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MailboxRecipeRefreshFailed, ex));
            }
        }

        private static bool Locked(Piece piece) => piece != null &&
            Utils.GetPrefabName(piece.gameObject.name) == PrefabName && !Available;

        // Known recipes belong to characters, so a different world must still enforce its own unlock.
        [HarmonyPatch(typeof(Player), nameof(Player.HaveRequirements), new Type[] { typeof(Piece), typeof(Player.RequirementMode) })]
        private static class Requirements
        {
            private static bool Prefix(Piece piece, ref bool __result)
            {
                if (!Locked(piece))
                    return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece), new Type[] { typeof(Piece) })]
        private static class Placement
        {
            private static bool Prefix(Piece piece, ref bool __result)
            {
                if (!Locked(piece))
                    return true;
                __result = false;
                return false;
            }
        }
    }
}
