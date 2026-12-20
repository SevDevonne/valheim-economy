using System;
using System.Linq;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValeriusYAMM
{
    internal static class ShopkeeperRegistration
    {
        internal const string PrefabName = "YAMM_Shopkeeper";
        internal const string DisplayName = "Shopkeeper";
        internal const string Description = "Sell your own items to other players";

        internal static bool IsShopkeeper(Piece piece) => piece != null &&
            (piece.GetComponent<ShopkeeperInteraction>() != null ||
             Utils.GetPrefabName(piece.gameObject) == PrefabName);

        internal static readonly MerchantTuning.AppearanceDefinition DefaultAppearance =
            new MerchantTuning.AppearanceDefinition(null, "ArmorRagsChest", "ArmorRagsLegs",
                "", "", "", "", false, false, 0, false, "Hair1", "", 0f, 0f);

        // Minimap may initialize after the piece is registered. Its vanilla
        // location sprite table supplies the same icon without loading new assets.
        [HarmonyPatch(typeof(Minimap), "Start")]
        private static class LateIcon
        {
            private static void Postfix(Minimap __instance)
            {
                var piece = ZNetScene.instance?.GetPrefab(PrefabName)?.GetComponent<Piece>();
                var icon = MapPins.FindTraderIcon(__instance);
                if (piece != null && icon != null)
                {
                    piece.m_icon = icon;
                    MerchantBuildIcons.Apply(icon);
                }
            }
        }

        internal static void Register(ZNetScene scene, GameObject source)
        {
            string name = PrefabName;
            if (scene.m_prefabs.Any(p => p != null && p.name == name))
                return;

            GameObject root = PrefabManager.Instance.CreateClonedPrefab(name, source);
            if (root == null)
            {
                Plugin.Log.LogError("Could not create " + name);
                return;
            }

            root.SetActive(false);
            Piece piece = root.GetComponent<Piece>();
            if (piece == null || root.GetComponent<ZNetView>() == null)
            {
                Plugin.Log.LogError(name + " is missing required building or multiplayer components.");
                UnityEngine.Object.DestroyImmediate(root);
                return;
            }

            RegisterMerchantPrefabs.RemoveSign(root);
            RegisterMerchantPrefabs.StripTerrainComponents(root);
            RegisterMerchantPrefabs.StripWear(root);
            RegisterMerchantPrefabs.ConfigurePiecePlacement(piece);
            RegisterMerchantPrefabs.ConfigureInteractionCollider(root, false);
            piece.m_resources = Array.Empty<Piece.Requirement>();
            piece.m_canBeRemoved = true;
            piece.m_name = DisplayName;
            root.GetComponent<ZNetView>().m_persistent = true;
            root.AddComponent<MerchantVisualController>().IsShopkeeper = true;
            root.AddComponent<ShopkeeperInteraction>();

            // Jotunn/build pieces may also have a generic HoverText on the root.
            // Give the merchant its own nearest hoverable/interactable raycast target.
            // The root retains Piece and ZNetView, including creator and saved ledger.
            BoxCollider rootHitbox = root.GetComponent<BoxCollider>();
            var interaction = new GameObject("ShopkeeperInteractionTarget");
            interaction.layer = root.layer;
            interaction.transform.SetParent(root.transform, false);
            var hitbox = interaction.AddComponent<BoxCollider>();
            hitbox.center = rootHitbox.center;
            hitbox.size = rootHitbox.size;
            hitbox.sharedMaterial = rootHitbox.sharedMaterial;
            hitbox.isTrigger = false;
            rootHitbox.enabled = false;
            interaction.AddComponent<ShopkeeperInteractionTarget>();
            RegisterMerchantPrefabs.SetFallbackIcon(scene, piece);
            Sprite icon = MapPins.FindTraderIcon(Minimap.instance) ??
                Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(sprite => sprite != null && sprite.name == "mapicon_trader");
            if (icon != null) piece.m_icon = icon;
            root.SetActive(true);

            var config = new PieceConfig
            {
                Name = DisplayName,
                Description = ShopkeeperRegistration.Description,
                PieceTable = Prefabs.Hammer,
                Category = "Misc",
                Icon = piece.m_icon
            };
            var custom = new CustomPiece(root, false, config);
            piece.m_enabled = false; // Same discovery lifecycle as the mailbox.
            if (!PieceManager.Instance.AddPiece(custom))
                Plugin.Log.LogError("Could not add " + name + " to the hammer menu.");
        }
    }
}
