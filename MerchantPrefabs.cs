using System;
using System.Linq;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace ValeriusEconomy
{
    [HarmonyPatch(typeof(ZNetScene), "Awake")]
    internal static class RegisterMerchantPrefabs
    {
        private static void Prefix(ZNetScene __instance)
        {
            GameObject source = __instance.m_prefabs.FirstOrDefault(p => p != null && p.name == "sign");
            if (source == null)
            {
                Plugin.Log.LogError("Merchant placeholders: vanilla 'sign' prefab not found.");
                return;
            }

            foreach (string id in EconomyState.Types)
            {
                Register(__instance, source, id, false);
                Register(__instance, source, id, true);
            }
        }

        private static void Register(ZNetScene scene, GameObject source, string id, bool upgrade)
        {
            string name = upgrade
                ? $"ValeriusMerchant_{id}_UpgradeStation"
                : $"ValeriusMerchant_{id}";

            if (scene.m_prefabs.Any(p => p != null && p.name == name))
                return;

            // Jotunn clones under its inactive prefab container. The clone's
            // activeSelf stays true, so real world instances run ZNetView.Awake.
            // No source prefab mutation and no template ZDO are required.
            GameObject clone = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (clone == null)
            {
                Plugin.Log.LogError($"Merchant placeholder {name}: Jotunn clone failed.");
                return;
            }

            // This must remain activeSelf=true for ZNetScene.CreateObject.
            // The Jotunn prefab container itself stays inactive.
            clone.SetActive(true);

            Sign sign = clone.GetComponent<Sign>();
            if (sign != null)
                UnityEngine.Object.DestroyImmediate(sign);

            // Infinity Hammer requires a Piece on placed objects.
            // Do not register these with a build PieceTable; they remain
            // admin-spawned world prefabs in ZNetScene.m_prefabs only.
            Piece piece = clone.GetComponent<Piece>();
            if (piece == null)
            {
                Plugin.Log.LogError($"Merchant placeholder {name}: source has no Piece component.");
                UnityEngine.Object.DestroyImmediate(clone);
                return;
            }
            piece.m_name = name;
            piece.m_resources = Array.Empty<Piece.Requirement>();

            // Merchant signs must never modify or level the heightmap.
            // Strip terrain operations from the template before registration.
            TerrainModifier[] modifiers = clone.GetComponentsInChildren<TerrainModifier>(true);
            TerrainOp[] operations = clone.GetComponentsInChildren<TerrainOp>(true);
            foreach (TerrainModifier modifier in modifiers)
            {
                modifier.enabled = false;
                UnityEngine.Object.DestroyImmediate(modifier);
            }
            foreach (TerrainOp operation in operations)
            {
                operation.enabled = false;
                UnityEngine.Object.DestroyImmediate(operation);
            }

            piece.m_groundPiece = false;
            piece.m_groundOnly = false;
            piece.m_clipGround = false;
            piece.m_clipEverything = false;
            piece.m_allowAltGroundPlacement = false;

            Plugin.Log.LogInfo($"Merchant {name}: stripped terrain modifiers={modifiers.Length}, " +
                               $"terrain ops={operations.Length}");

            if (clone.GetComponent<ZNetView>() == null)
            {
                Plugin.Log.LogError($"Merchant placeholder {name}: source has no ZNetView.");
                UnityEngine.Object.DestroyImmediate(clone);
                return;
            }

            MerchantTerminal terminal = clone.AddComponent<MerchantTerminal>();
            terminal.MerchantId = id;
            terminal.Upgrade = upgrade;

            // Jotunn adds the prefab to ZNetScene after ZNetScene.Awake.
            // The prefab template is inactive in hierarchy, not inactiveSelf.
            PrefabManager.Instance.AddPrefab(clone);
            Plugin.Log.LogInfo($"Registered merchant prefab {name} (Jotunn managed, activeSelf={clone.activeSelf})");
        }
    }

    public class MerchantTerminal : MonoBehaviour, Hoverable, Interactable
    {
        public string MerchantId;
        public bool Upgrade;

        public string GetHoverName() => $"{MerchantId} Trader";
        public float GetHoverOffset() => 0f;
        public string GetHoverText() => $"{MerchantId} Trader\n[<color=yellow><b>$KEY_Use</b></color>] " +
                                        (Upgrade ? "View merchant development" : "View contract board");

        public bool Interact(Humanoid character, bool hold, bool alt)
        {
            if (hold || !(character is Player)) return false;
            Plugin.OpenInfo(MerchantId, Upgrade);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
