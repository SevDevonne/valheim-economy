using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private const int MaximumParcels = 100;
        private static readonly int DeliveryMinutes = Tuning.Mail.DeliveryMinutes;
        private readonly List<MailParcel> _remoteMail = new List<MailParcel>();
        private long _mailWorld;
        private long _mailPlayer;
        internal MailPresence MailPresence { get; } = new MailPresence();
        private readonly HashSet<long> _mailDispatches = new HashSet<long>();

        private IEnumerable<MailParcel> PlayerMail(long player) => State == null
            ? Enumerable.Empty<MailParcel>() : State.Parcels(player);
        private bool CanQueueMail(long player) => State != null && State.CountParcels(player) < MaximumParcels;
        private void QueueMail(long player, IEnumerable<RewardItemSpec> rewards, bool instant)
        {
            var items = rewards.Where(r => r != null && r.Amount > 0)
                .Select(r => new MailItem { Prefab = r.Prefab, Amount = r.Amount }).ToList();
            if (items.Count == 0)
                return;
            State.AddParcel(new MailParcel { Player = player, Arrives = instant ? 0L : DateTime.UtcNow.AddMinutes(DeliveryMinutes).Ticks, Items = items });
        }

        private void UpdateAdminMail()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || !World.IsHost(WorldUid))
                return;
            long now = DateTime.UtcNow.Ticks;
            if (!State.HasPendingMail(now))
                return;
            var players = new HashSet<long>();
            if (Player.m_localPlayer != null && AdminTestMode.Value)
            {
                long local = Player.m_localPlayer.GetPlayerID();
                if (local != 0L)
                    players.Add(local);
            }
            var peers = new List<ZNetPeer>();
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                if (peer == null || !peer.IsReady() || !ServerAllowsAdminTest(peer))
                    continue;
                long player = ResolvePeerPlayerID(peer);
                if (player <= 0L)
                    continue;
                peer.m_playerID = player;
                players.Add(player);
                peers.Add(peer);
            }
            if (players.Count == 0)
                return;
            if (!State.ExpediteMail(players, now, Save, out var notified))
                return;
            if (NetworkReady)
                foreach (ZNetPeer peer in peers)
                    if (notified.Contains(peer.m_playerID))
                        SendState(peer.m_uid, 0L);
        }

        private int MailCount => Player.m_localPlayer == null || State == null ? 0 : RemoteClient
            ? _remoteMail.Count : State.CountParcels(Player.m_localPlayer.GetPlayerID());
        internal int ReadyMail => Player.m_localPlayer == null || State == null ? 0 : RemoteClient
            ? _remoteMail.Count(p => p.Arrives <= DateTime.UtcNow.Ticks)
            : State.CountParcels(Player.m_localPlayer.GetPlayerID(), DateTime.UtcNow.Ticks);

        private void TrackMailDispatch(Request action, long token)
        {
            if (!Protocol.IsPostal(action))
                return;
            if (_mailDispatches.Count >= 32)
                _mailDispatches.Remove(_mailDispatches.Min());
            _mailDispatches.Add(token);
        }

        private void CompleteMailDispatch(long token)
        {
            if (_mailDispatches.Remove(token))
                MailboxTerminal.Dispatch();
        }

        private void UpdateMail()
        {
            long world = WorldUid;
            long player = world == 0L || Player.m_localPlayer == null ? 0L : Player.m_localPlayer.GetPlayerID();
            if (world != _mailWorld || player != _mailPlayer)
            {
                _mailWorld = world;
                _mailPlayer = player;
                _remoteMail.Clear();
                _mailReceipt.Clear();
                if (IsMailbox || _navigation.Page == MenuPage.PostalTrade)
                    CloseMerchantWindow();
                _mailInbox = false;
                _mailDiscard = null;
                _mailSelected.Clear();
                _mailDiscardPending = false;
                ResetMailRecovery();
                ResetPaymentRecovery();
                _mailCartToken = _mailClaimToken = _mailQuoteToken = 0;
                MailPresence.Reset();
                _mailDispatches.Clear();
                _nextMailUpdate = 0f;
                _nextNetworkSync = 0f;
            }
            if (Time.unscaledTime < _nextMailUpdate)
                return;
            _nextMailUpdate = Time.unscaledTime + .5f;
            bool loaded = world != 0L && player != 0L && State != null &&
                (RemoteClient ? _clientWorld == world : World.HostUid == world);
            if (loaded && MailPresence.Ready < 0 && MailPresence.Observe(ReadyMail, MailCount) && IsMailbox)
                _nativeDirty = true;
            UpdateMailRecovery();
            UpdatePaymentRecovery();
            UpdateAdminMail();
            if (_mailQuoteToken != 0 && Time.unscaledTime >= _mailQuoteExpires)
            {
                _mailQuoteToken = 0;
                _mailMessage = "Merchant request timed out. Select the merchant again.";
                _nativeDirty = true;
            }
            if (_mailClaimToken != 0 && Time.unscaledTime >= _mailClaimExpires)
            {
                _mailClaimToken = 0;
                if (_mailDiscardPending)
                {
                    _mailDiscardPending = false;
                    _mailMessage = "Discard response timed out. Review the mailbox before retrying.";
                    _nextNetworkSync = 0f;
                }
                _nativeDirty = true;
            }
            if (!loaded)
                return;
            if (MailPresence.Observe(ReadyMail, MailCount) && IsMailbox)
                _nativeDirty = true;
        }
        private float _nextMailUpdate;

        private MailItem[] ReadyItems(IEnumerable<MailParcel> parcels)
        {
            long now = DateTime.UtcNow.Ticks;
            return parcels.Where(p => p.Arrives <= now && p.Items != null).SelectMany(p => p.Items)
                .Where(i => i != null && !string.IsNullOrEmpty(i.Prefab) && i.Amount > 0)
                .GroupBy(i => i.Prefab, StringComparer.Ordinal)
                .Select(g => new MailItem { Prefab = g.Key, Amount = (int)Math.Min(int.MaxValue, g.Sum(i => (long)i.Amount)) })
                .OrderBy(i => i.Prefab == Prefabs.Coins ? 0 : 1).ThenBy(i => ItemLabel(i.Prefab)).ToArray();
        }

        private MailItem[] VisibleMail() => ReadyItems(RemoteClient ? _remoteMail : PlayerMail(_mailPlayer));

        private void WriteMailDeadlines(ZPackage package, long player)
        {
            var parcels = PlayerMail(player).ToArray();
            package.Write(parcels.Length);
            foreach (var parcel in parcels)
            {
                package.Write(parcel.Arrives);
                var items = parcel.Items.Where(i => i != null && i.Amount > 0).ToArray();
                Packet.WriteAmounts(package, items.Select(i => i.Prefab).ToArray(), items.Select(i => i.Amount).ToArray());
            }
        }

        private static List<MailParcel> ReadMailDeadlines(ZPackage package)
        {
            int count = package.ReadInt();
            if (count < 0 || count > MaximumParcels)
                throw Errors.Data(Failure.InvalidMailCount);
            var parcels = new List<MailParcel>();
            for (int i = 0; i < count; i++)
            {
                long arrives = package.ReadLong();
                Packet.ReadAmounts(package, out var names, out var amounts, 256, int.MaxValue);
                parcels.Add(new MailParcel
                {
                    Arrives = arrives,
                    Items = names.Select((n, index) =>
                    new MailItem { Prefab = n, Amount = amounts[index] }).ToList()
                });
            }
            return parcels;
        }

        private void ApplyMailSnapshot(IEnumerable<MailParcel> parcels)
        {
            _remoteMail.Clear();
            _remoteMail.AddRange(parcels);
        }
    }
}
