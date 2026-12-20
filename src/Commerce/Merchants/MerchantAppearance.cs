using System;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    internal static class NpcMerchantNames
    {
        internal const string Key = "YAMM_MerchantName";
        internal const string RequestPrefix = "npc:";

        private static readonly System.Collections.Generic.Dictionary<int, string> Roles =
            MerchantIdentity.Names().ToDictionary(merchant => Prefabs.Merchant(merchant).GetStableHashCode());

        internal static string Clean(string name)
        {
            name = new string((name ?? "").Replace('’', '\'').Where(c => (c != '<' && c != '>' && !char.IsControl(c)) || char.IsWhiteSpace(c)).ToArray());
            name = string.Join(" ", name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length > 40) name = name.Substring(0, 40).TrimEnd();
            return string.IsNullOrWhiteSpace(name) ? ShopkeeperRegistration.DisplayName : name;
        }

        internal static bool Same(string first, string second) =>
            string.Equals(Clean(first), Clean(second), StringComparison.OrdinalIgnoreCase);

        internal static string Normalize(string name, string merchant)
        {
            string fallback = MerchantIdentity.DisplayName(merchant);
            if (string.IsNullOrWhiteSpace(name)) return fallback;
            string clean = Clean(name);
            return Same(clean, fallback) ? fallback : clean;
        }

        internal static string Read(ZDO data, string merchant)
        {
            string name = data?.GetString(Key, "") ?? "";
            return string.IsNullOrWhiteSpace(name) ? MerchantIdentity.DisplayName(merchant) : name;
        }

        internal static string Read(EconomyTerminal terminal) =>
            Read(terminal.GetComponentInParent<ZNetView>()?.GetZDO(), terminal.MerchantId);

        internal static string Role(ZDO data)
        {
            return data != null && data.IsValid() && Roles.TryGetValue(data.GetPrefab(), out var role) ? role : null;
        }
    }

    // NPCs have randomized identities on first creation. Remember those values
    // before the first edit so Reset can restore the actual original character.
    internal sealed class MerchantAppearanceDefaults
    {
        private const string Prefix = "YAMM_DefaultAppearance_";
        internal int Model, Hair, Beard;
        internal Vector3 Skin, HairColor;

        internal static MerchantAppearanceDefaults Read(ZDO data, MerchantTuning.AppearanceDefinition outfit)
        {
            int model = data.GetInt(Prefix + "Model", -1);
            if (model >= 0)
                return new MerchantAppearanceDefaults
                {
                    Model = model, Hair = data.GetInt(Prefix + "Hair"), Beard = data.GetInt(Prefix + "Beard"),
                    Skin = data.GetVec3(Prefix + "Skin", Vector3.one),
                    HairColor = data.GetVec3(Prefix + "HairColor", Vector3.one)
                };
            if (data.GetInt(MerchantVisualController.CustomAppearanceKey) == 0)
                return new MerchantAppearanceDefaults
                {
                    Model = Mathf.Clamp(data.GetInt(ZDOVars.s_modelIndex), 0, 1),
                    Hair = data.GetInt(ZDOVars.s_hairItem), Beard = data.GetInt(ZDOVars.s_beardItem),
                    Skin = data.GetVec3(ZDOVars.s_skinColor, Vector3.one),
                    HairColor = data.GetVec3(ZDOVars.s_hairColor, Vector3.one)
                };

            // NPCs edited before defaults were stored cannot recover their old
            // randomized identity; use the authored profession defaults instead.
            var color = MerchantTuning.Appearance.HairColors[0];
            int body = outfit.FemaleOnly ? 1 : Mathf.Clamp(outfit.Model, 0, 1);
            return new MerchantAppearanceDefaults
            {
                Model = body,
                Hair = string.IsNullOrEmpty(outfit.Hair) ? 0 : outfit.Hair.GetStableHashCode(),
                Beard = body == 1 || string.IsNullOrEmpty(outfit.Beard) ? 0 : outfit.Beard.GetStableHashCode(),
                Skin = Vector3.one, HairColor = new Vector3(color.Red, color.Green, color.Blue)
            };
        }

        internal void Remember(ZDO data)
        {
            if (data.GetInt(Prefix + "Model", -1) >= 0) return;
            data.Set(Prefix + "Model", Model);
            data.Set(Prefix + "Hair", Hair);
            data.Set(Prefix + "Beard", Beard);
            data.Set(Prefix + "Skin", Skin);
            data.Set(Prefix + "HairColor", HairColor);
        }
    }

    public partial class Plugin
    {
        private EconomyTerminal _appearanceTerminal;
        private bool IsAppearancePage => _navigation.Page == MenuPage.PlayerAppearance ||
            _navigation.Page == MenuPage.MerchantAppearance;

        private static bool CanEditMerchantAppearance(EconomyTerminal terminal)
        {
            var player = Player.m_localPlayer;
            var view = terminal != null ? terminal.GetComponentInParent<ZNetView>() : null;
            return player != null && !player.IsDead() && terminal != null && terminal.CanEditAppearance &&
                MerchantVisualController.DefaultOutfit(terminal.MerchantId) != null &&
                view != null && view.IsValid() && !Player.IsPlacementGhost(view.gameObject) &&
                (player.transform.position - terminal.transform.position).sqrMagnitude <= MerchantAccess.InteractionRangeSquared;
        }

        private bool MerchantAppearanceSessionValid => CanEditMerchantAppearance(_appearanceTerminal);

        internal bool OpenMerchantAppearance(EconomyTerminal terminal)
        {
            if (!CanEditMerchantAppearance(terminal)) return false;
            if (IsMenuOpen) CloseMerchantWindow();
            _appearanceTerminal = terminal;
            _interactionAnchor = terminal.transform;
            _merchant = terminal.MerchantId;
            _navigation.Open(MenuPage.MerchantAppearance);
            RedrawShopkeeper();
            return true;
        }

        private void RequestMerchantName(EconomyTerminal terminal, string name, Action<string> reply)
        {
            if (_shopkeeperNameToken != 0 || !CanEditMerchantAppearance(terminal) || !NetworkReady)
            { reply("Unable to check name. Try again."); return; }
            var data = terminal.GetComponentInParent<ZNetView>().GetZDO();
            if (string.Equals(name, NpcMerchantNames.Read(data, terminal.MerchantId), StringComparison.Ordinal))
            { reply(""); return; }
            if (!RemoteClient)
            { reply(ShopkeeperOwnership.ReserveMerchantName(data, terminal.MerchantId, name)); return; }

            SendMerchantNameRequest(NpcMerchantNames.RequestPrefix + data.m_uid.ToString(), name, reply);
        }

        private void SendMerchantNameRequest(string id, string name, Action<string> reply)
        {
            _shopkeeperNameToken = ++_requestSequence;
            _shopkeeperNameDeadline = Time.unscaledTime + 10f;
            _shopkeeperNameReply = reply;
            SendRequestPacket(Request.ShopkeeperName, _shopkeeperNameToken,
                id, name, 0, null);
        }

        private string CheckMerchantName(ZNetPeer peer, long player, string id, string name)
        {
            if (!ServerAllowsAdminTest(peer) || name.Length > 128 ||
                !TryShopkeeperPeer(peer, player, out var position))
                return "Unable to check name. Try again.";
            string[] parts = id.Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[0], out long user) || !uint.TryParse(parts[1], out uint number))
                return "Unable to find merchant.";
            ZDO data = ZDOMan.instance?.GetZDO(new ZDOID(user, number));
            string role = NpcMerchantNames.Role(data);
            if (role == null || (position - data.GetPosition()).sqrMagnitude > MerchantAccess.SiteRangeSquared)
                return "Unable to find merchant.";
            var view = ZNetScene.instance == null ? null : ZNetScene.instance.FindInstance(data);
            var stall = view == null ? null : view.GetComponent<MerchantStallController>();
            bool nearby = stall != null && stall.HasLoadedStructure ? stall.NearTerminal(position, false) :
                State != null && TerminalLayout.TryPosition(State.FindMerchant(role), false, out var local) &&
                MerchantAccess.NearUnloadedTerminal(position, data.GetPosition() + data.GetRotation() * local);
            return nearby ? ShopkeeperOwnership.ReserveMerchantName(data, role, NpcMerchantNames.Normalize(name, role)) :
                "Move closer to the merchant.";
        }

        private bool TryEditMerchantAppearance(EconomyTerminal terminal)
        {
            if (_navigation.Page != MenuPage.MerchantAppearance || _appearanceTerminal != terminal ||
                !MerchantAppearanceSessionValid) return false;
            var view = terminal.GetComponentInParent<ZNetView>();
            if (!view.IsOwner()) view.ClaimOwnership();
            return view.IsOwner();
        }
    }
}
