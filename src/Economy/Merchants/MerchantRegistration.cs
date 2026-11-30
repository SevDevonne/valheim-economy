using System;
using System.Linq;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Entities;
using Jotunn.Configs;
using UnityEngine;

namespace ValeriusEconomy
{
    [HarmonyPatch(typeof(ZNetScene), "Awake")]
    internal static class RegisterMerchantPrefabs
    {
        private static void Prefix(ZNetScene __instance)
        {
            GameObject source = __instance.m_prefabs.FirstOrDefault(p => p != null && p.name == Prefabs.Sign);
            if (source == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.VanillaSignUnavailable));
                return;
            }
            foreach (string merchant in EconomyState.Types)
            {
                Register(__instance, source, merchant, false);
                Register(__instance, source, merchant, true);
            }
            RegisterStallPiece(__instance, source, MerchantIdentity.Beastmaster, true);
            foreach (string merchant in EconomyState.Types)
                RegisterStallPiece(__instance, source, merchant, false);
            Signs.Register(__instance, source);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            // Queue locations once the network prefabs exist, before ZoneSystem.Start injects them.
            if (Plugin.Instance != null)
                MerchantGeneration.RegisterLocations();
        }

        private static void Register(ZNetScene scene, GameObject source, string id, bool upgrade)
        {
            string name = Prefabs.Merchant(id, upgrade);
            if (scene.m_prefabs.Any(p => p != null && p.name == name))
                return;

            GameObject prefab = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (prefab == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MerchantRegistrationFailed, name));
                return;
            }
            prefab.SetActive(true); // Jotunn's containing prefab root remains inactive.

            // Retain the sign's mesh until a real, placed instance has a working replacement. Never disable all renderers on the network prefab.
            Sign sign = prefab.GetComponent<Sign>();
            if (sign != null)
            {
                // Disable only text rendering. Disabling the entire hierarchy can hide unrelated geometry belonging to the source sign prefab.
                if (sign.m_textWidget != null)
                    sign.m_textWidget.enabled = false;
                UnityEngine.Object.DestroyImmediate(sign);
            }

            Piece piece = prefab.GetComponent<Piece>();
            ZNetView view = prefab.GetComponent<ZNetView>();
            if (piece == null || view == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.MerchantComponentsMissing, name));
                UnityEngine.Object.DestroyImmediate(prefab);
                return;
            }
            piece.m_name = name;
            piece.m_resources = Array.Empty<Piece.Requirement>();
            piece.m_groundPiece = false;
            piece.m_groundOnly = false;
            piece.m_clipGround = false;
            // Use the direct ray-hit placement branch for both merchant and table, including built floors; their hitboxes would offset the ghost.
            piece.m_clipEverything = true;
            piece.m_allowAltGroundPlacement = false;

            foreach (TerrainModifier modifier in prefab.GetComponentsInChildren<TerrainModifier>(true))
            {
                modifier.enabled = false;
                UnityEngine.Object.DestroyImmediate(modifier);
            }
            foreach (TerrainOp operation in prefab.GetComponentsInChildren<TerrainOp>(true))
            {
                operation.enabled = false;
                UnityEngine.Object.DestroyImmediate(operation);
            }

            MerchantWear.Strip(prefab);
            // Keep the enlarged interaction collider on the root so Player.FindHoverObject resolves the terminal.
            ConfigureInteractionCollider(prefab, upgrade);

            var visuals = prefab.AddComponent<MerchantVisualController>();
            visuals.MerchantId = id;
            visuals.Upgrade = upgrade;

            var terminal = prefab.AddComponent<MerchantTerminal>();
            terminal.MerchantId = id;
            terminal.Upgrade = upgrade;
            PrefabManager.Instance.AddPrefab(prefab);
        }
        // One networked stall root owns two local terminals; the controller swaps cosmetic structures from world economy state.
        private static void RegisterStallPiece(ZNetScene scene, GameObject source, string merchant, bool legacy)
        {
            string name = Prefabs.Stall(merchant, legacy);
            if (scene.m_prefabs.Any(p => p != null && p.name == name))
                return;
            GameObject root = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (root == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.PrefabCloneFailed, name));
                return;
            }
            root.SetActive(false);
            Sign sign = root.GetComponent<Sign>();
            if (sign != null)
                UnityEngine.Object.DestroyImmediate(sign);
            foreach (TerrainModifier component in root.GetComponentsInChildren<TerrainModifier>(true))
                UnityEngine.Object.DestroyImmediate(component);
            foreach (TerrainOp component in root.GetComponentsInChildren<TerrainOp>(true))
                UnityEngine.Object.DestroyImmediate(component);

            Piece piece = root.GetComponent<Piece>();
            if (piece == null || root.GetComponent<ZNetView>() == null)
            {
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.PrefabComponentsMissing, name));
                UnityEngine.Object.DestroyImmediate(root);
                return;
            }
            piece.m_resources = Array.Empty<Piece.Requirement>();
            piece.m_groundPiece = false;
            piece.m_groundOnly = false;
            piece.m_clipGround = false;
            piece.m_clipEverything = true;
            piece.m_allowAltGroundPlacement = false;

            MerchantWear.Strip(root);
            // Disable sign collision so both child terminals have their own raycast target.
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
            AddStallTerminal(root.transform, source, merchant, false,
                new Vector3(4.482952f, 0.1999969f, 9.981354f),
                new Quaternion(0f, 0.7071068f, 0f, -0.7071068f), Vector3.one);
            AddStallTerminal(root.transform, source, merchant, true,
                new Vector3(4.447853f, 0.2999973f, 3.935547f),
                new Quaternion(0f, 0.5555702f, 0f, -0.8314697f), new Vector3(0.75f, 0.75f, 0.75f));
            root.AddComponent<MerchantStallController>().MerchantId = merchant;
            root.SetActive(true);

            if (piece.m_icon == null)
            {
                GameObject workbench = scene.m_prefabs.FirstOrDefault(p => p != null && p.name == Prefabs.Workbench);
                if (workbench != null)
                    piece.m_icon = workbench.GetComponent<Piece>()?.m_icon;
            }
            var cfg = new PieceConfig
            {
                Name = MerchantIdentity.DisplayName(merchant) + (legacy ? " Stall (Tier Test)" : " Stall"),
                Description = "Merchant, development table and tiered stall structure",
                PieceTable = Prefabs.Hammer,
                Category = "Misc",
                Icon = piece.m_icon
            };
            if (!PieceManager.Instance.AddPiece(new CustomPiece(root, false, cfg)))
                Plugin.Log.LogError(Diagnostics.Message(Diagnostic.HammerRegistrationFailed, name));
        }

        private static void AddStallTerminal(Transform root, GameObject source, string merchant, bool upgrade,
            Vector3 position, Quaternion rotation, Vector3 scale)
        {
            // These are children, NOT independent ZNetViews: both interactions and both visuals belong to the stall's one persistent ZDO.
            GameObject child = UnityEngine.Object.Instantiate(source, root, false);
            child.name = merchant + (upgrade ? "_Development" : "_Trader");
            child.SetActive(false);
            child.transform.localPosition = position;
            child.transform.localRotation = rotation;
            child.transform.localScale = scale;
            Sign sign = child.GetComponent<Sign>();
            if (sign != null)
                UnityEngine.Object.DestroyImmediate(sign);
            MerchantWear.Strip(child);
            ZNetView view = child.GetComponent<ZNetView>();
            if (view != null)
                UnityEngine.Object.DestroyImmediate(view);
            Piece piece = child.GetComponent<Piece>();
            if (piece != null)
                UnityEngine.Object.DestroyImmediate(piece);
            foreach (TerrainModifier component in child.GetComponentsInChildren<TerrainModifier>(true))
                UnityEngine.Object.DestroyImmediate(component);
            foreach (TerrainOp component in child.GetComponentsInChildren<TerrainOp>(true))
                UnityEngine.Object.DestroyImmediate(component);
            ConfigureInteractionCollider(child, upgrade);
            var visual = child.AddComponent<MerchantVisualController>();
            visual.MerchantId = merchant;
            visual.Upgrade = upgrade;
            var terminal = child.AddComponent<MerchantTerminal>();
            terminal.MerchantId = merchant;
            terminal.Upgrade = upgrade;
            child.SetActive(true);
        }

        internal static void ConfigureInteractionCollider(GameObject prefab, bool upgrade)
        {
            BoxCollider hitbox = prefab.GetComponent<BoxCollider>();
            if (hitbox == null)
                hitbox = prefab.AddComponent<BoxCollider>();

            // Other inherited sign colliders would continue to intercept the look ray at the base of the model. Use one root interaction collider.
            foreach (Collider other in prefab.GetComponentsInChildren<Collider>(true))
            {
                if (other != null && other != hitbox)
                    other.enabled = false;
            }

            hitbox.center = upgrade ? new Vector3(0f, 0.8f, 0f) : new Vector3(0f, 1.05f, 0f);
            hitbox.size = upgrade ? new Vector3(3.2f, 1.6f, 2.2f) : new Vector3(1.2f, 2.1f, 1.2f);
            hitbox.isTrigger = false; // Player hover raycast uses the normal interact mask.
            hitbox.enabled = true;
        }
    }
}
