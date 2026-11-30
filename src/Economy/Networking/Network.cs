using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValeriusEconomy
{
    // Server owns economy state; the two-phase protocol authorizes client-owned inventory changes but is not anti-cheat attestation.
    public partial class Plugin
    {

        private const string RequestRpc = "ValeriusEconomy_Request_v6";
        private const string ReplyRpc = "ValeriusEconomy_Reply_v6";
        private ZRoutedRpc _registeredRpc;
        private readonly RequestLimiter _requestLimiter = new RequestLimiter();
        private long _clientWorld;
        private long _requestSequence;
        private float _nextNetworkSync;
        private float _nextPendingCleanup;
        private int _clientRevision;
        private bool _forceSnapshot;
        private bool _remoteAdminTestAllowed;
        private bool _remoteRequireWorldKey = true;
        private const float SyncRetrySeconds = 3f;
        private const float SyncCheckSeconds = 90f; // recovery check; normal updates are pushed
        private readonly SnapshotCache _snapshotCache = new SnapshotCache();
        private int _highestAnnouncedRevision;
        private long _lastStockNoticeEpoch;
        private readonly Dictionary<long, PendingMerchantTransaction> _pending = new Dictionary<long, PendingMerchantTransaction>();
        // Opt-in is client local, but authorization is exclusively checked against Valheim's server admin list.
        private readonly HashSet<long> _serverAdminRequested = new HashSet<long>();

        private sealed class PendingMerchantTransaction
        {
            internal long Peer, Player, Token, Expires, StockEpoch;
            internal Request Kind;
            internal string Merchant, Prefab, ContractFingerprint;
            internal int Quantity, Coins, Tier, Postage;
            internal CartOrder[] Cart;
            internal bool Free, ViaMailbox;
            internal string[] Items;
            internal int[] Amounts;
        }
        private bool TestModeActive => AdminTestMode.Value && (!RemoteClient || _remoteAdminTestAllowed);
        private bool RemoteClient => ZNet.instance != null && !ZNet.instance.IsServer();
        private bool NetworkReady => ZNet.instance != null && ZRoutedRpc.instance != null;

        private void UpdateMerchantNetwork()
        {
            if (!NetworkReady)
            {
                if (_registeredRpc != null)
                {
                    _registeredRpc = null;
                    World.Clear();
                    MerchantBuyCatalog.Initialize();
                    ResetClientSync();
                    _clientWorld = 0L;
                }
                return;
            }
            if (_registeredRpc != ZRoutedRpc.instance)
            {
                _registeredRpc = ZRoutedRpc.instance;
                _registeredRpc.Register<ZPackage>(RequestRpc, ReceiveMerchantRequest);
                _registeredRpc.Register<ZPackage>(ReplyRpc, ReceiveMerchantReply);
                ResetClientSync();
                _snapshotCache.Clear();
                MerchantBuyCatalog.Initialize();
                _pending.Clear();
                _requestLimiter.Clear();
                _nextPendingCleanup = 0f;
                _requestSequence = Math.Max(_requestSequence, DateTime.UtcNow.Ticks);
                _commissionDepositToken = 0;
                ResetSettlement();
                _resetRequestToken = 0L;
                _serverAdminRequested.Clear();
                if (RemoteClient)
                {
                    _clientWorld = WorldUid;
                    World.Clear();
                }
            }
            long world = WorldUid;
            if (world == 0L)
                return;
            if (RemoteClient)
            {
                if (Player.m_localPlayer == null)
                    return;
                if (world != _clientWorld)
                {
                    MerchantBuyCatalog.Initialize();
                    ResetSettlement();
                    _clientWorld = world;
                    World.Clear();
                    ResetClientSync();
                }
                if (_settlementToken != 0 && Time.unscaledTime >= _settlementExpires &&
                    (_paymentJournal == null || _paymentJournal.Token != _settlementToken))
                {
                    SendCommit(Request.Abort, _settlementToken);
                    FinishSettlement(_settlementToken, false);
                }
                if (Player.m_localPlayer != null && Time.unscaledTime >= _nextNetworkSync)
                {
                    _nextNetworkSync = Time.unscaledTime + (State == null || _forceSnapshot || (AdminTestMode.Value && !_remoteAdminTestAllowed) ? SyncRetrySeconds : SyncCheckSeconds);
                    SendMerchantRequest(State == null || _forceSnapshot ? Request.Sync : Request.Check,
                        Protocol.AdminPreference(AdminTestMode.Value), "", _clientRevision, null);
                }
            }
            else if (World.IsHost(world) && _pending.Count > 0 && Time.unscaledTime >= _nextPendingCleanup)
            {
                _nextPendingCleanup = Time.unscaledTime + 1f;
                long now = DateTime.UtcNow.Ticks;
                foreach (var entry in _pending.Values.Where(p => p.Expires < now).ToArray())
                {
                    CancelReservation(entry);
                    _pending.Remove(entry.Peer);
                }
            }
        }

        private void ResetClientSync()
        {
            _nextNetworkSync = 0f;
            _clientRevision = 0;
            _forceSnapshot = false;
            _highestAnnouncedRevision = 0;
            _lastStockNoticeEpoch = 0L;
            _remoteAdminTestAllowed = false;
            _remoteRequireWorldKey = true;
        }

        private void SendMerchantRequest(Request action, string merchant, string prefab, int count, int[] amounts)
        {
            if (!RemoteClient || !NetworkReady || WorldUid == 0L)
                return;
            var pkg = Packet.Create(action, ++_requestSequence);
            TrackMailDispatch(action, _requestSequence);
            pkg.Write(merchant ?? "");
            pkg.Write(prefab ?? "");
            pkg.Write(count);
            if (amounts != null)
            {
                pkg.Write(amounts.Length);
                foreach (int n in amounts)
                    pkg.Write(n);
            }
            else
                pkg.Write(0);
            // Optional trailing opt-in keeps older request payloads readable.
            pkg.Write(AdminTestMode.Value);
            ZRoutedRpc.instance.InvokeRoutedRPC(RequestRpc, pkg);
        }
        /// <summary>
        /// Sends a transaction outcome request for the specified token.
        /// </summary>
        private void SendCommit(Request action, long token)
        {
            var pkg = Packet.Create(action, token);
            pkg.Write("");
            pkg.Write("");
            pkg.Write(0);
            pkg.Write(0);
            pkg.Write(AdminTestMode.Value);
            ZRoutedRpc.instance.InvokeRoutedRPC(RequestRpc, pkg);
        }
        private void Respond(long peer, Reply status, long token, Action<ZPackage> payload = null)
        {
            var pkg = Packet.Create(status, token);
            payload?.Invoke(pkg);
            ZRoutedRpc.instance.InvokeRoutedRPC(peer, ReplyRpc, pkg);
        }
        private void Reject(long peer, long token, Rejection reason) =>
            Respond(peer, Reply.Error, token, p =>
            {
                p.Write(Rejections.Message(reason));
                p.Write((int)Rejections.WireCode(reason));
            });
        private void RejectChangedCommission(long peer, long token, string merchant) =>
            Respond(peer, Reply.ContractChanged, token, p => p.Write(merchant));

        /// <summary>
        /// Sends the recipient's filtered economy state.
        /// </summary>
        private void SendState(long peer, long token)
        {
            if (!World.IsHost(WorldUid) || World.SavePending)
                return;
            ZNetPeer destination = ZNet.instance.GetPeer(peer);
            if (destination == null)
                return;
            long player = ResolvePeerPlayerID(destination);
            if (player <= 0L)
                return;
            Respond(peer, Reply.State, token, p =>
            {
                p.Write(World.HostUid);
                p.Write(World.Revision);
                p.Write(ServerAllowsAdminTest(destination));
                p.Write(_snapshotCache.Get(World.Revision, player, id =>
                    Utils.Compress(System.Text.Encoding.UTF8.GetBytes(Snapshot.Serialize(State, id)))));
                MerchantBuyCatalog.WriteSnapshot(p);
                p.Write(RequireWorldKeyForUpgrade.Value);
                WriteMailDeadlines(p, player);
            });
        }
        private void NotifyEconomyChanged()
        {
            if (!NetworkReady || RemoteClient)
                return;
            _snapshotCache.Clear();
            var pkg = Packet.Create(Reply.Revision, 0L);
            pkg.Write(World.Revision);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ReplyRpc, pkg);
        }
        private bool ServerAllowsAdminTest(ZNetPeer peer)
        {
            return peer != null && peer.m_socket != null &&
                _serverAdminRequested.Contains(peer.m_uid) &&
                ZNet.instance != null && ZNet.instance.IsServer() &&
                ZNet.instance.IsAdmin(peer.m_socket.GetHostName());
        }
        // The refresh epoch deduplicates live notices without sending snapshots or replaying notices to late joiners.
        private void BroadcastStockRefresh()
        {
            if (!NetworkReady || RemoteClient)
                return;
            var packet = Packet.Create(Reply.StockRefreshNotice, 0L);
            // Use event time rather than the next refresh deadline: changing the interval can move that deadline backwards.
            packet.Write(DateTime.UtcNow.Ticks);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ReplyRpc, packet);
        }
        private void BroadcastUpgrade(string merchant, int tier)
        {
            if (!NetworkReady || RemoteClient)
                return;
            var packet = Packet.Create(Reply.MerchantNotice, 0L);
            packet.Write(merchant);
            packet.Write(tier);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, ReplyRpc, packet);
        }
        // Same commission scope on the host, remote client and dedicated server.
        /// <summary>
        /// Resolves the bounty that can restrict a player's purchases.
        /// </summary>
        private AssignedContract ActivePurchaseCommission(string merchant, long player, long now, bool testMode)
        {
            return State?.ActiveBounty(merchant, player, now, ContractCooldownMinutes.Value, testMode);
        }
        private bool ItemRequestedByActiveCommission(string merchant, long player, string prefab, bool testMode)
        {
            AssignedContract assignment = ActivePurchaseCommission(merchant, player, DateTime.UtcNow.Ticks, testMode);
            return BountyCatalog.FromAssignment(assignment)?.Items?.Any(i => i != null && i.Prefab == prefab) == true;
        }
        // Valheim 1.0.21 may not populate m_playerID; resolve the profile ID from the peer-owned character ZDO, never client input.
        private static long ResolvePeerPlayerID(ZNetPeer peer)
        {
            if (peer == null)
                return 0L;
            if (peer.m_playerID > 0L)
                return peer.m_playerID;
            if (peer.m_characterID.IsNone() || ZDOMan.instance == null)
                return 0L;
            ZDO zdo = ZDOMan.instance.GetZDO(peer.m_characterID);
            return zdo == null ? 0L : zdo.GetLong(ZDOVars.s_playerID, 0L);
        }
    }
}
