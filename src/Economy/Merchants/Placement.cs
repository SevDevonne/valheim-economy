using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValeriusEconomy
{
    internal static class MerchantPlacement
    {
        private static bool IsAdmin => ZNet.instance != null && ZNet.instance.LocalPlayerIsAdminOrHost();

        /// <summary>
        /// Identifies pieces that require native administrator placement permission.
        /// </summary>
        private static bool Restricted(Piece piece) => piece != null &&
            Prefabs.RequiresAdmin(Utils.GetPrefabName(piece.gameObject));

        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class BuildMenu
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(PieceTable __instance, List<List<Piece>> ___m_availablePiecesByCategory)
            {
                if (IsAdmin)
                    return;

                // Filter the menu results without changing registered prefabs or known recipes.
                __instance.m_enabledPieces.RemoveWhere(Restricted);
                __instance.m_availablePieces.RemoveWhere(Restricted);
                foreach (List<Piece> category in ___m_availablePiecesByCategory)
                    category.RemoveAll(Restricted);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece), new System.Type[] { typeof(Piece) })]
        private static class TryPlacement
        {
            private static bool Prefix(Piece piece, ref bool __result)
            {
                if (!Restricted(piece) || IsAdmin)
                    return true;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.PlacePiece),
            new System.Type[] { typeof(Piece), typeof(Vector3), typeof(Quaternion), typeof(bool), typeof(bool) })]
        private static class Place
        {
            private static bool Prefix(Piece piece) => !Restricted(piece) || IsAdmin;
        }
    }
}
