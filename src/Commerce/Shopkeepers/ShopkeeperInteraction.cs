using System;
using HarmonyLib;
using Splatform;
using UnityEngine;

namespace ValeriusYAMM
{
    // The collider lives on a dedicated child, so vanilla finds this component
    // before any generic root hover text added by other build-piece code.
    public sealed class ShopkeeperInteractionTarget : MonoBehaviour, Hoverable, Interactable
    {
        private ShopkeeperInteraction _merchant;
        private ShopkeeperInteraction Merchant => _merchant != null
            ? _merchant : (_merchant = GetComponentInParent<ShopkeeperInteraction>());

        public string GetHoverName() => Merchant?.GetHoverName() ?? "";
        public string GetHoverText() => Merchant?.GetHoverText() ?? "";
        public float GetHoverOffset() => 0f;
        public bool Interact(Humanoid human, bool hold, bool alt) =>
            Merchant != null && Merchant.Interact(human, hold, alt);
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }

    // Piece creator is permanent character ownership; ZNetView owner is temporary simulation authority.
    public sealed class ShopkeeperInteraction : MonoBehaviour, Hoverable, Interactable, IPlaced
    {
        private ZNetView _view;
        internal const string NameKey = "YAMM_ShopkeeperName";
        internal ZNetView View => _view != null ? _view : (_view = GetComponent<ZNetView>());
        internal bool Valid => View != null && View.IsValid() && !Player.IsPlacementGhost(gameObject);
        internal ZDO Data => Valid ? View.GetZDO() : null;
        internal long Creator => Data?.GetLong(ZDOVars.s_creator, 0L) ?? 0L;
        internal string MerchantName => Data?.GetString(NameKey, ShopkeeperRegistration.DisplayName) ?? ShopkeeperRegistration.DisplayName;

        internal bool IsOwner(Player player) => player != null && Creator != 0L && Creator == player.GetPlayerID();
        internal bool InRange(Player player) => Valid && player != null && !player.IsDead() &&
            (player.transform.position - transform.position).sqrMagnitude <= MerchantAccess.InteractionRangeSquared;

        private bool BeingRemoved => Plugin.Instance?.ShopkeeperIsBeingRemoved(Data) == true;
        internal bool CanEdit => InRange(Player.m_localPlayer) && IsOwner(Player.m_localPlayer) && View.IsOwner() && !BeingRemoved;

        // Vanilla calls IPlaced.OnPlaced on the actual newly placed instance.
        // Shopkeeper ownership is mandatory even if a build tool disables ordinary piece attribution.
        internal bool AssignBuilder(long builder, PlatformUserID platform, string playerName)
        {
            if (builder <= 0 || !Valid || !View.IsOwner() || ZNet.instance == null || !ZNet.instance.IsServer() ||
                (Creator != 0 && Creator != builder)) return false;
            var piece = GetComponent<Piece>();
            if (piece == null || Plugin.Instance == null || !Plugin.Instance.EnsureShopkeeperDefaultName(builder, playerName)) return false;
            if (Creator == 0)
            {
                // Do not call SetCreator again: attribution mods can intercept that method.
                // Set the same persistent fields and cached values as vanilla Piece.SetCreator.
                var creatorField = AccessTools.Field(typeof(Piece), "m_creator");
                var platformField = AccessTools.Field(typeof(Piece), "m_creatorPlatformUserIDIndex");
                if (creatorField == null || platformField == null || ZNet.World == null) return false;
                int index = ZNet.World.m_playerHistory.FindIndex(entry => entry.m_id == platform);
                Data.Set(ZDOVars.s_creator, builder);
                Data.Set(ZDOVars.s_creatorIndex, index);
                creatorField.SetValue(piece, builder);
                platformField.SetValue(piece, index);
            }
            if (string.IsNullOrEmpty(ShopkeeperIdentity.Read(Data)) && string.IsNullOrEmpty(Data.GetString(ShopkeeperIdentity.AuthorityKey)) &&
                !ShopkeeperOwnership.CanPlace(builder, refresh: true, ignore: Data.m_uid)) return false;
            if (string.IsNullOrEmpty(Data.GetString(NameKey)))
            {
                string name = ShopkeeperOwnership.FindDefaultName(builder, playerName);
                if (string.IsNullOrEmpty(name)) return false;
                Data.Set(NameKey, name);
            }
            return ShopkeeperOwnership.RegisterPlaced(Data) && Creator == builder;
        }

        public void OnPlaced()
        {
            var player = Player.m_localPlayer;
            if (player == null || !Valid || !View.IsOwner() || ZNet.instance == null || !ZNet.instance.IsServer()) return;
            if (!AssignBuilder(player.GetPlayerID(), PlatformManager.DistributionPlatform.LocalUser.PlatformUserID, player.GetPlayerName()))
            {
                Plugin.Log.LogError("Could not give the newly placed shopkeeper to its builder.");
                if (Valid && string.IsNullOrEmpty(ShopkeeperIdentity.Read(Data)) &&
                    string.IsNullOrEmpty(Data.GetString(ShopkeeperIdentity.AuthorityKey)))
                {
                    Data.Set(ZDOVars.s_creator, 0L);
                    View.Destroy();
                }
            }
        }

        public string GetHoverName() => MerchantName;
        public float GetHoverOffset() => 0f;
        public string GetHoverText()
        {
            if (!Valid) return MerchantName + "\nMerchant network data unavailable";
            if (Creator == 0L)
                return MerchantName + "\nUnowned Shopkeeper";
            return MerchantName + (IsOwner(Player.m_localPlayer)
                ? "\n[<color=yellow><b>E</b></color>] Manage trade\n[<color=yellow><b>Shift + E</b></color>] Appearance"
                : "\n[<color=yellow><b>E</b></color>] Buy items");
        }

        public bool Interact(Humanoid human, bool hold, bool alt)
        {
            if (hold || !(human is Player player) || player != Player.m_localPlayer) return false;
            if (!InRange(player) || Plugin.Instance == null || BeingRemoved) return false;

            if (Creator == 0L)
            {
                player.Message(MessageHud.MessageType.Center, "Shopkeeper has no owner. Place a new Shopkeeper using the Hammer.");
                return false;
            }

            bool owner = IsOwner(player);
            // Vanilla passes AltPlace rather than a hardcoded key. Also accept either Shift key.
            bool alternate = alt || ZInput.GetKey(KeyCode.LeftShift) || ZInput.GetKey(KeyCode.RightShift);
            Plugin.Instance.OpenShopkeeper(this, owner ? (alternate ? MenuPage.PlayerAppearance : MenuPage.PlayerStock) : MenuPage.PlayerTrade);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;

        internal void Rename(string name)
        {
            if (!CanEdit) return;
            Data.Set(NameKey, ShopkeeperNames.Clean(name));
            GetComponent<ValeriusYAMM.MerchantName>()?.Rename(MerchantName);
            Plugin.Instance?.InvalidateShopkeeperPlacement();
        }

        // Piece.SetCreator is invoked by vanilla hammer placement and server-side placement.
        [HarmonyPatch(typeof(Piece), nameof(Piece.SetCreator))]
        private static class RegisterCreator
        {
            private static void Postfix(Piece __instance, long uid)
            {
                var merchant = __instance.GetComponent<ShopkeeperInteraction>();
                if (merchant != null && merchant.Valid && merchant.Creator == uid && merchant.View.IsOwner())
                    ShopkeeperOwnership.RegisterPlaced(merchant.Data);
            }
        }

        // Explicitly route the hit to our dedicated child even when another
        // component or a mod identifies the root as the hovered object.
        [HarmonyPatch(typeof(Player), "FindHoverObject")]
        private static class RouteHover
        {
            private static void Postfix(ref GameObject hover)
            {
                if (hover == null) return;
                var merchant = hover.GetComponentInParent<ShopkeeperInteraction>();
                if (merchant == null || !merchant.Valid) return;
                var target = merchant.GetComponentInChildren<ShopkeeperInteractionTarget>();
                if (target != null) hover = target.gameObject;
            }
        }

        [HarmonyPatch(typeof(Player), "Interact", typeof(GameObject), typeof(bool), typeof(bool))]
        private static class RouteInteraction
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(Player __instance, ref GameObject go, bool hold, bool alt)
            {
                var merchant = go == null ? null : go.GetComponentInParent<ShopkeeperInteraction>();
                if (merchant == null) return true;
                var target = merchant.GetComponentInChildren<ShopkeeperInteractionTarget>();
                if (target != null && target.GetComponentInParent<Interactable>() == (Interactable)target)
                {
                    go = target.gameObject;
                    return true; // Preserve vanilla interaction timing and animation.
                }
                if (!__instance.InAttack() && !__instance.InDodge())
                    merchant.Interact(__instance, hold, alt);
                return false;
            }
        }

        internal static string StockRemovalReason(ShopkeeperState state)
        {
            if (state == null) return "Could not read shopkeeper stock. Try again.";
            bool stocked = !state.Listings.TrueForAll(row => row.Stock == 0);
            if (stocked && state.Coins > 0) return "Withdraw stock and collect earnings first.";
            if (stocked) return "Withdraw all shopkeeper stock first.";
            if (state.Coins > 0) return "Collect the shopkeeper's earnings first.";
            return null;
        }

        private static bool _checkingRemoval;
        private static string _removalFeedback;

        // CanBeRemoved is also called outside hammer removal. Only show the
        // reason when the player actually attempts to remove the piece.
        [HarmonyPatch(typeof(Player), "RemovePiece")]
        private static class RemovalFeedback
        {
            private static void Prefix(Player __instance)
            {
                _checkingRemoval = __instance == Player.m_localPlayer;
                _removalFeedback = null;
            }

            private static void Postfix(Player __instance, bool __result)
            {
                if (_checkingRemoval && !__result && !string.IsNullOrEmpty(_removalFeedback))
                    __instance.Message(MessageHud.MessageType.Center, _removalFeedback);
            }

            private static Exception Finalizer(Exception __exception)
            {
                _checkingRemoval = false;
                _removalFeedback = null;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.CanBeRemoved))]
        private static class ProtectStock
        {
            private static void Postfix(Piece __instance, ref bool __result)
            {
                var merchant = __instance.GetComponent<ShopkeeperInteraction>();
                if (merchant == null || !merchant.Valid) return;
                string reason = null;
                if (!merchant.IsOwner(Player.m_localPlayer))
                    reason = "Only the shopkeeper's owner can remove it.";
                else if (!ShopkeeperState.TryRead(merchant, out var state))
                    reason = "Could not read shopkeeper stock. Try again.";
                else
                {
                    reason = StockRemovalReason(state);
                    if (reason == null && (Plugin.Instance == null || !Plugin.Instance.ShopkeeperRemovalAllowed(merchant)))
                        reason = "Shopkeeper busy or unavailable. Try again.";
                }
                if (reason == null) return;
                __result = false;
                if (_checkingRemoval) _removalFeedback = reason;
            }
        }
    }
}
