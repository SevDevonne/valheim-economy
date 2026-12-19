using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    internal static class ShopkeeperNames
    {
        private static readonly HashSet<string> Reserved = new HashSet<string>(
            MerchantIdentity.Names().SelectMany(name => new[] { name, name + " Trader" })
                .Concat(new[] { "Haldor", "Hildir", "Bog Witch" }), StringComparer.OrdinalIgnoreCase);

        internal static string Clean(string name)
        {
            name = new string((name ?? "").Where(c => (c != '<' && c != '>' && !char.IsControl(c)) || char.IsWhiteSpace(c)).ToArray());
            name = string.Join(" ", name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length > 40) name = name.Substring(0, 40).TrimEnd();
            return string.IsNullOrWhiteSpace(name) ? ShopkeeperRegistration.DisplayName : name;
        }

        internal static bool Placeholder(string name) => Same(name, ShopkeeperRegistration.DisplayName);
        internal static bool Same(string first, string second) =>
            string.Equals(Clean(first), Clean(second), StringComparison.OrdinalIgnoreCase);
        internal static bool IsReserved(string name) => Reserved.Contains(Clean(name));
        internal static string Read(ZDO data) => Clean(data.GetString(ShopkeeperInteraction.NameKey, ShopkeeperRegistration.DisplayName));
    }

    public partial class Plugin
    {
        private long _shopkeeperNameToken;
        private float _shopkeeperNameDeadline;
        private Action<string> _shopkeeperNameReply;

        private void ResetShopkeeperNameRequest()
        {
            _shopkeeperNameToken = 0;
            _shopkeeperNameReply = null;
        }

        private void FinishShopkeeperNameRequest(string error)
        {
            var callback = _shopkeeperNameReply;
            ResetShopkeeperNameRequest();
            callback?.Invoke(error);
        }

        private void UpdateShopkeeperNameRequest()
        {
            if (_shopkeeperNameToken != 0 && Time.unscaledTime >= _shopkeeperNameDeadline)
                FinishShopkeeperNameRequest("Name check timed out. Try again.");
        }

        private void RequestShopkeeperName(ShopkeeperInteraction merchant, string name, Action<string> reply)
        {
            if (_shopkeeperNameToken != 0 || merchant == null || !merchant.InRange(Player.m_localPlayer) ||
                !merchant.IsOwner(Player.m_localPlayer) || !NetworkReady)
            { reply("Unable to check name. Try again."); return; }

            // An unchanged name is not a rename. Existing merchants can still edit equipment.
            if (string.Equals(name, merchant.MerchantName, StringComparison.Ordinal))
            { reply(""); return; }
            if (ShopkeeperNames.IsReserved(name))
            { reply("That trader name is already in use."); return; }

            if (!RemoteClient)
            {
                reply(ShopkeeperOwnership.ReserveName(merchant.Data, name));
                return;
            }

            _shopkeeperNameToken = ++_requestSequence;
            _shopkeeperNameDeadline = Time.unscaledTime + 10f;
            _shopkeeperNameReply = reply;
            SendRequestPacket(Request.ShopkeeperName, _shopkeeperNameToken,
                merchant.Data.m_uid.ToString(), name, 0, null);
        }

        private void HandleShopkeeperName(ZNetPeer peer, long player, long token, string id, string name)
        {
            if (token <= 0) return;
            string error;
            if (name.Length > 128 || !TryShopkeeperPeer(peer, player, out var position) ||
                !ResolveShopkeeper(id, out var data) || data.GetLong(ZDOVars.s_creator, 0L) != player ||
                !((position - data.GetPosition()).sqrMagnitude <= MerchantAccess.InteractionRangeSquared))
                error = "Unable to check name. Try again.";
            else
                error = ShopkeeperOwnership.ReserveName(data, ShopkeeperNames.Clean(name));
            Respond(peer.m_uid, Reply.ShopkeeperName, token, p => p.Write(error));
        }

        private void ReceiveShopkeeperName(long token, ZPackage package)
        {
            string error = package.ReadString();
            if (token != 0 && token == _shopkeeperNameToken)
                FinishShopkeeperNameRequest(error);
        }
    }
}
