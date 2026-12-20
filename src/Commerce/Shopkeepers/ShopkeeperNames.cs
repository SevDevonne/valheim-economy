using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusYAMM
{
    internal static class ShopkeeperNames
    {
        private static readonly HashSet<string> Reserved = new HashSet<string>(
            MerchantIdentity.Names().Select(MerchantIdentity.DisplayName)
                .Concat(new[] { "Haldor", "Hildir", "Bog Witch", "The Bog Witch" }), StringComparer.OrdinalIgnoreCase);

        internal static string Clean(string name)
        {
            name = new string((name ?? "").Replace('’', '\'').Where(c => (c != '<' && c != '>' && !char.IsControl(c)) || char.IsWhiteSpace(c)).ToArray());
            name = string.Join(" ", name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (name.Length > 40) name = name.Substring(0, 40).TrimEnd();
            return string.IsNullOrWhiteSpace(name) ? ShopkeeperRegistration.DisplayName : name;
        }

        internal static bool Placeholder(string name) => Same(name, ShopkeeperRegistration.DisplayName);
        internal static bool Same(string first, string second) =>
            string.Equals(Clean(first), Clean(second), StringComparison.OrdinalIgnoreCase);
        internal static bool IsReserved(string name) => Reserved.Contains(Clean(name));
        private static readonly string[] Ordinals = { "", "First", "Second", "Third", "Fourth", "Fifth",
            "Sixth", "Seventh", "Eighth", "Ninth", "Tenth", "Eleventh", "Twelfth", "Thirteenth",
            "Fourteenth", "Fifteenth", "Sixteenth", "Seventeenth", "Eighteenth", "Nineteenth" };
        private static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };
        private static readonly string[] TensOrdinals = { "", "", "Twentieth", "Thirtieth", "Fortieth", "Fiftieth", "Sixtieth", "Seventieth", "Eightieth", "Ninetieth" };

        private static string Ordinal(int number)
        {
            if (number < Ordinals.Length) return Ordinals[number];
            if (number < 100) return number % 10 == 0 ? TensOrdinals[number / 10] : Tens[number / 10] + "-" + Ordinals[number % 10];
            int lastTwo = number % 100;
            string ending = lastTwo >= 11 && lastTwo <= 13 ? "th" :
                number % 10 == 1 ? "st" : number % 10 == 2 ? "nd" : number % 10 == 3 ? "rd" : "th";
            return number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ending;
        }

        internal static string DefaultName(string playerName, int number)
        {
            string suffix = "'s Shopkeeper" + (number == 1 ? "" : " the " + Ordinal(number));
            string prefix = Clean(playerName);
            if (prefix.Length + suffix.Length > 40) prefix = prefix.Substring(0, 40 - suffix.Length).TrimEnd();
            return prefix + suffix;
        }
        internal static string Read(ZDO data) => Clean(data.GetString(ShopkeeperInteraction.NameKey, ShopkeeperRegistration.DisplayName));
    }

    public sealed class ShopkeeperNameReservation
    {
        public long Player { get; set; }
        public string Name { get; set; }
    }

    public partial class EconomyState
    {
        // Replace the array rather than mutating it, so economy checkpoints remain valid.
        private ShopkeeperNameReservation[] _shopkeeperDefaultNames = Array.Empty<ShopkeeperNameReservation>();
        public ShopkeeperNameReservation[] ShopkeeperDefaultNames
        {
            get => _shopkeeperDefaultNames.Select(r => new ShopkeeperNameReservation { Player = r.Player, Name = r.Name }).ToArray();
            set => _shopkeeperDefaultNames = (value ?? Array.Empty<ShopkeeperNameReservation>())
                .Select(r => new ShopkeeperNameReservation { Player = r.Player, Name = r.Name }).ToArray();
        }

        internal string DefaultShopkeeperName(long player) => _shopkeeperDefaultNames.FirstOrDefault(r => r.Player == player)?.Name;
        internal bool DefaultShopkeeperNameTaken(string name, long player) => _shopkeeperDefaultNames.Any(r => r.Player != player && ShopkeeperNames.Same(r.Name, name));
        internal void ReserveDefaultShopkeeperName(long player, string name) => _shopkeeperDefaultNames = _shopkeeperDefaultNames
            .Concat(new[] { new ShopkeeperNameReservation { Player = player, Name = name } }).ToArray();
    }

    public partial class Plugin
    {
        // Server only; reserve before creating the piece, not after transferring ownership.
        internal bool EnsureShopkeeperDefaultName(long player, string playerName)
        {
            if (player <= 0 || string.IsNullOrWhiteSpace(playerName) || State == null || !World.IsHost(WorldUid)) return false;
            if (!string.IsNullOrEmpty(State.DefaultShopkeeperName(player))) return true;
            string name = ShopkeeperOwnership.FindDefaultName(player, playerName);
            return name != null && TryPersist(() => State.ReserveDefaultShopkeeperName(player, name));
        }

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
                reply(EnsureShopkeeperDefaultName(Player.m_localPlayer.GetPlayerID(), Player.m_localPlayer.GetPlayerName())
                    ? ShopkeeperOwnership.ReserveName(merchant.Data, name) : "Unable to reserve default name. Try again.");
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
            if (id.StartsWith(NpcMerchantNames.RequestPrefix, StringComparison.Ordinal))
            {
                error = CheckMerchantName(peer, player, id.Substring(NpcMerchantNames.RequestPrefix.Length), name);
                Respond(peer.m_uid, Reply.ShopkeeperName, token, p => p.Write(error));
                return;
            }
            if (name.Length > 128 || !TryShopkeeperPeer(peer, player, out var position) ||
                !ResolveShopkeeper(id, out var data) || ShopkeeperIsBeingRemoved(data) ||
                data.GetLong(ZDOVars.s_creator, 0L) != player ||
                !((position - data.GetPosition()).sqrMagnitude <= MerchantAccess.InteractionRangeSquared))
                error = "Unable to check name. Try again.";
            else if (!EnsureShopkeeperDefaultName(player, peer.m_playerName))
                error = "Unable to reserve default name. Try again.";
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
