using System.Collections;
using Jotunn.Entities;
using Jotunn.Managers;
using System.Collections.Generic;
using System.Linq;
using System;

namespace ValeriusYAMM
{
    using global::UnityEngine;

    // The server controls the economy, but client inventories are not cheat-proof.
    public partial class Plugin
    {

        private const string RequestRpc = "YAMM_Request_2";
        private const string ReplyRpc = "YAMM_Reply_2";
        private ZRoutedRpc _registeredRpc;
        private CustomRPC _snapshotRpc;
        private long _snapshotSequence, _receivedSnapshotSequence;

        private void RegisterSnapshotRpc() => _snapshotRpc = NetworkManager.Instance.AddRPC(
            "EconomySnapshot2", IgnoreSnapshotRequest, ReceiveSnapshotRpc);

        private static IEnumerator IgnoreSnapshotRequest(long sender, ZPackage package) { yield break; }

        private IEnumerator ReceiveSnapshotRpc(long sender, ZPackage package)
        {
            ReceiveMerchantReply(sender, package);
            yield break;
        }
        private readonly RequestLimiter _requestLimiter = new RequestLimiter();
        private long _clientWorld;
        private long _requestSequence;
        private float _nextNetworkSync;
        private float _nextPendingCleanup;
        private int _clientRevision;
        private bool _forceSnapshot;
        private bool _remoteAdminTestAllowed;
        private bool _lastRestrictionsRequested;
        private const float SyncRetrySeconds = 3f;
        private const float SyncCheckSeconds = 90f; // recovery check; normal updates are pushed
        private readonly SnapshotCache _snapshotCache = new SnapshotCache();
        private int _highestAnnouncedRevision;
        private long _lastStockNoticeEpoch;
        private readonly Dictionary<long, PendingMerchantTransaction> _pending = new Dictionary<long, PendingMerchantTransaction>();
        // Clients can opt in, but the server checks Valheim's admin list.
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
            internal string ShopkeeperKey, ShopkeeperLedger;
            internal string[] ShopkeeperOutput;
            internal int[] ShopkeeperOutputAmounts;
            internal ShopkeeperSaleLine[] ShopkeeperSaleLines;
            internal int ShopkeeperCollectedCoins, ShopkeeperRemainingCoins;
            internal long ShopkeeperCreator;
            internal ZDOID ShopkeeperId;
        }
        private static bool RestrictionsRequested => RemoveRestrictions.Value || Player.m_debugMode;
        private bool RestrictionsRemoved => RestrictionsRequested && (!RemoteClient || _remoteAdminTestAllowed);
        private bool RemoteClient => ZNet.instance != null && !ZNet.instance.IsServer();
        private bool NetworkReady => ZNet.instance != null && ZRoutedRpc.instance != null;

        private void UpdateMerchantNetwork()
        {
            if (!NetworkReady)
            {
                if (_registeredRpc != null)
                {
                    _registeredRpc = null;
                    FlushMarketViews();
                    World.Clear();
                    _marketViewSaveAt = 0f;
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
                ResetShopkeeperNetwork();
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
            UpdateShopkeeperRequest();
            long world = WorldUid;
            if (world == 0L)
            {
                return;
            }

            if (_lastRestrictionsRequested != RestrictionsRequested)
            {
                _lastRestrictionsRequested = RestrictionsRequested;
                _nextNetworkSync = 0f;
                _remoteAdminTestAllowed = false;
                _menuUpdatePending = true;
            }

            if (RemoteClient)
            {
                if (Player.m_localPlayer == null)
                {
                    return;
                }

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
                if (Time.unscaledTime >= _nextNetworkSync)
                {
                    _nextNetworkSync = Time.unscaledTime + (State == null || _forceSnapshot || (RestrictionsRequested && !_remoteAdminTestAllowed) ? SyncRetrySeconds : SyncCheckSeconds);
                    SendMerchantRequest(State == null || _forceSnapshot ? Request.Sync : Request.Check,
                        "", "", _clientRevision, null);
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
            _receivedSnapshotSequence = 0;
            _forceSnapshot = false;
            _highestAnnouncedRevision = 0;
            _lastStockNoticeEpoch = 0L;
            _remoteAdminTestAllowed = false;
        }

        private void SendMerchantRequest(Request action, string merchant, string prefab, int count, int[] amounts)
        {
            if (!RemoteClient || !NetworkReady || WorldUid == 0L)
            {
                return;
            }

            long token = ++_requestSequence;
            TrackMailDispatch(action, token);
            SendRequestPacket(action, token, merchant, prefab, count, amounts);
        }

        private void SendCommit(Request action, long token) => SendRequestPacket(action, token, "", "", 0, null);

        private void SendRequestPacket(Request action, long token, string merchant, string prefab, int count, int[] amounts)
        {
            var pkg = Packet.Create(action, token);
            pkg.Write(merchant ?? "");
            pkg.Write(prefab ?? "");
            pkg.Write(count);
            pkg.Write(amounts?.Length ?? 0);
            if (amounts != null)
            {

                foreach (int amount in amounts)
                {
                    pkg.Write(amount);
                }
            }

            pkg.Write(RestrictionsRequested);
            ZRoutedRpc.instance.InvokeRoutedRPC(RequestRpc, pkg);
        }
        private void Respond(long peer, Reply status, long token, Action<ZPackage> payload = null)
        {
            var pkg = Packet.Create(status, token);
            payload?.Invoke(pkg);
            ZRoutedRpc.instance.InvokeRoutedRPC(peer, ReplyRpc, pkg);
        }
        private void Reject(long peer, long token, string message, ErrorCode code = ErrorCode.General) =>
            Respond(peer, Reply.Error, token, p =>
            {
                p.Write(message);
                p.Write((int)code);
            });
        private void RejectChangedCommission(long peer, long token, string merchant) =>
            Respond(peer, Reply.ContractChanged, token, p => p.Write(merchant));

        private void SendState(long peer, long token)
        {
            if (!World.IsHost(WorldUid) || World.SavePending)
            {
                return;
            }

            ZNetPeer destination = ZNet.instance.GetPeer(peer);
            if (destination == null)
            {
                return;
            }

            long player = ResolvePeerPlayerID(destination);
            if (player <= 0L)
            {
                return;
            }

            var p = Packet.Create(Reply.State, token);
            p.Write(World.HostUid);
            p.Write(World.Revision);
            p.Write(++_snapshotSequence);
            p.Write(ServerAllowsAdminTest(destination));
            p.Write(_snapshotCache.Get(World.Revision, player, id =>
                System.Text.Encoding.UTF8.GetBytes(Snapshot.Serialize(State, id))));
            MerchantBuyCatalog.WriteSnapshot(p);
            Monstrum.WriteSnapshot(p);
            VanillaBounties.WriteSnapshot(p);
            WriteMailDeadlines(p, player);
            _snapshotRpc.SendPackage(peer, p);
        }
        private void NotifyEconomyChanged()
        {
            if (!NetworkReady || RemoteClient)
            {
                return;
            }

            _snapshotCache.Clear();
            Respond(ZRoutedRpc.Everybody, Reply.Revision, 0L, p => p.Write(World.Revision));
        }
        private bool ServerAllowsAdminTest(ZNetPeer peer)
        {
            return peer != null && peer.m_socket != null &&
                _serverAdminRequested.Contains(peer.m_uid) &&
                ZNet.instance != null && ZNet.instance.IsServer() &&
                ZNet.instance.IsAdmin(peer.m_socket.GetHostName());
        }
        // Send each refresh notice once, without replaying it to late joiners.
        private void BroadcastStockRefresh()
        {
            if (!NetworkReady || RemoteClient)
            {
                return;
            }
            // Use event time because interval changes can move deadlines backwards.

            Respond(ZRoutedRpc.Everybody, Reply.StockRefreshNotice, 0L, p => p.Write(DateTime.UtcNow.Ticks));
        }
        private void BroadcastUpgrade(string merchant, int tier)
        {
            if (!NetworkReady || RemoteClient)
            {
                return;
            }

            Respond(ZRoutedRpc.Everybody, Reply.MerchantNotice, 0L, p =>
            {
                p.Write(merchant);
                p.Write(tier);
            });
        }
        private AssignedContract ActivePurchaseCommission(string merchant, long player, long now, bool testMode)
        {
            return State?.ActiveBounty(merchant, player, now, ContractCooldownMinutes.Value, testMode);
        }
        private bool ItemRequestedByActiveCommission(string merchant, long player, string prefab, bool testMode)
        {
            AssignedContract assignment = ActivePurchaseCommission(merchant, player, DateTime.UtcNow.Ticks, testMode);
            return BountyCatalog.FromAssignment(assignment)?.Items?.Any(i => i != null && i.Prefab == prefab) == true;
        }
        // Valheim 1.0.21 can leave m_playerID empty; use the character ZDO instead.
        private static long ResolvePeerPlayerID(ZNetPeer peer)
        {
            if (peer == null)
            {
                return 0L;
            }

            if (peer.m_playerID > 0L)
            {
                return peer.m_playerID;
            }

            if (peer.m_characterID.IsNone() || ZDOMan.instance == null)
            {

                return 0L;
            }

            ZDO zdo = ZDOMan.instance.GetZDO(peer.m_characterID);
            return zdo == null ? 0L : zdo.GetLong(ZDOVars.s_playerID, 0L);
        }
    }
}

namespace ValeriusYAMM
{
    internal sealed class RequestLimiter
    {
        internal const int MaximumRequests = 120;
        internal const long WindowTicks = TimeSpan.TicksPerSecond * 10;
        private const long ExpiryTicks = WindowTicks * 6;
        private readonly Dictionary<long, Window> _windows = new Dictionary<long, Window>();
        private long _nextCleanup;

        private sealed class Window
        {
            internal long Started;
            internal int Count;
        }

        internal bool Allow(long peer, long now)
        {
            if (now >= _nextCleanup)
            {
                foreach (long key in _windows.Where(entry => now - entry.Value.Started >= ExpiryTicks).Select(entry => entry.Key).ToArray())
                {
                    _windows.Remove(key);
                }
                _nextCleanup = now + ExpiryTicks;
            }
            if (!_windows.TryGetValue(peer, out Window window))
            {
                window = new Window { Started = now };
                _windows.Add(peer, window);
            }
            if (now < window.Started || now - window.Started >= WindowTicks)
            {
                window.Started = now;
                window.Count = 0;
            }
            if (window.Count >= MaximumRequests)
            {

                return false;
            }

            window.Count++;
            return true;
        }

        internal void Clear()
        {
            _windows.Clear();
            _nextCleanup = 0;
        }
    }
}
