namespace ValeriusYAMM
{
    using global::System;
    using global::UnityEngine;

    public partial class Plugin
    {
        private static readonly WorldSession<EconomyState> World = new WorldSession<EconomyState>();
        internal static EconomyState State => World.State;
        // ZNet exists before the client receives the world during the connection handshake.
        internal static long WorldUid => ZNet.instance == null ? 0L : ZNet.World?.m_uid ?? 0L;
        private readonly WorldNotices _worldNotices = new WorldNotices();
        private float _nextWorldUpdate;
        private bool _stockNoticePending;
        internal bool MailboxAvailable => State != null && (State.MailboxUnlocked || RestrictionsRemoved) && WorldUid != 0L &&
            (RemoteClient ? _clientWorld : World.HostUid) == WorldUid;

        private void UpdateWorld()
        {
            if (ZNet.instance == null)
            {
                World.Clear();
                _nextWorldUpdate = 0f;
                return;
            }
            if (!ZNet.instance.IsServer())
            {
                return;
            }

            long uid = WorldUid;
            if (uid == 0L)
            {
                return;
            }

            if (!World.IsHost(uid))
            {
                Load(uid);
                _nextWorldUpdate = 0f;
            }
            if (State == null || Time.unscaledTime < _nextWorldUpdate)
            {
                return;
            }
            // Check world deadlines once per second; keep UI and networking per frame.

            _nextWorldUpdate = Time.unscaledTime + 1f;
            long now = DateTime.UtcNow.Ticks;
            bool changed = State.AdvanceSchedule(now, BountyCatalog.RefreshMinutes.Value, out bool refreshed);
            _stockNoticePending |= refreshed;
            if ((changed || World.SavePending) && !Save())
            {
                return;
            }

            if (_stockNoticePending)
            {
                _stockNoticePending = false;
                PushNotice(Notice.OrdersRefreshed, "New bounties are available from all merchants.", 5f);
                BroadcastStockRefresh();
            }
            NotifyWorldProgress(now);
        }

        private void NotifyWorldProgress(long now)
        {
            if (Player.m_localPlayer != null && !RestrictionsRemoved)
            {
                long pid = Player.m_localPlayer.GetPlayerID();
                foreach (string merchantId in EconomyState.Types)
                {
                    bool ready = State.CooldownRemainingTicks(merchantId, pid, now, ContractCooldownMinutes.Value) <= 0L;
                    if (_worldNotices.BountyReady(merchantId, pid, ready))
                    {
                        PushNotice(Notice.BountyReady, merchantId + " has a new order.", 4.5f);
                    }
                }
            }
            foreach (string id in EconomyState.Types)
            {
                int level = State.Tier(id);
                if (_worldNotices.TierIncreased(id, level))
                {
                    BroadcastUpgrade(id, level);
                    PushNotice(Notice.MerchantUpgraded, id + " has reached Tier " + ToRoman(level), 6f);
                }
            }
        }

        private void Load(long uid)
        {
            _stockNoticePending = false;
            try
            {
                World.Open(uid, WorldStorage.Load(uid));
                var marketSettings = MarketSettings.Load(WorldStorage.Root);
                bool marketModeChanged = State.InstallMarketTuning(marketSettings);
                State.Normalize();
                bool normalizedStock = State.NormalizeStockLimits(marketModeChanged);
                bool unlockedMailbox = State.UnlockMailbox();
                bool restoredReservations = RestoreAbandonedReservations();
                // Initialize premium offers without refilling standard stock.
                bool initializedPremiumOffers = State.EnsurePremiumOffers();
                State.ConstructionMinutes = Math.Max(1, BuildMinutes.Value);
                _snapshotCache.Clear();
                _worldNotices.Clear();
                _pending.Clear();
                bool resetCooldowns = State.ResetCooldownsForConfig(ContractCooldownMinutes.Value);
                if (marketModeChanged || resetCooldowns || initializedPremiumOffers || restoredReservations || unlockedMailbox || normalizedStock)
                {
                    Save();
                }
            }
            catch (Exception ex)
            {
                // Never overwrite an unreadable save automatically.
                string path = WorldStorage.WorldPath(uid);
                Log.LogError(string.Format("Failed to load {0}. Economy DISABLED to avoid overwriting saved progress: {1}", path, ex));
                string backup = path + XmlFiles.BackupSuffix;
                if (WorldStorage.CheckBackup(uid, out Exception backupError))
                {
                    Log.LogWarning(string.Format("A readable economy backup exists at {0}. Stop the game/server, preserve the primary and journals, then copy the backup to {1} only after checking for transactions since the backup. Automatic rollback is unsafe.", backup, path));
                }

                else if (backupError != null)
                {
                    Log.LogWarning(string.Format("Economy backup {0} is unreadable: {1}", backup, backupError));
                }

                World.Clear();
                enabled = false;
            }
        }

        internal bool Save() => SaveState(publish: true);

        private bool SaveJournal() => SaveState(publish: false);

        private bool SaveState(bool publish)
        {
            if (RemoteClient || (ZNet.instance != null && !World.IsHost(WorldUid)))
            {
                return false;
            }

            bool notify = publish || World.SavePending;
            if (!World.TrySave(WorldStorage.Save, ex => Log.LogError(string.Format("Economy save failed: {0}", ex)), publish))
            {
                return false;
            }

            if (!notify)
            {
                return true;
            }

            try
            {
                NotifyEconomyChanged();
            }
            catch (Exception ex) { Log.LogError(string.Format("Economy state saved but notification failed: {0}", ex)); }
            return true;
        }

        private void OnDestroy()
        {
            Save();
            DisposeNativeMenu();
            MerchantGeneration.Dispose();
            Handshake.Dispose();
        }
        private void OnApplicationQuit() => Save();

    }
}

namespace ValeriusYAMM
{
    using global::System;

    internal sealed class WorldSession<T> where T : class
    {
        internal T State
        {
            get; private set;
        }
        internal long HostUid
        {
            get; private set;
        }
        internal int Revision { get; private set; } = 1;
        internal bool SavePending
        {
            get; private set;
        }
        private bool _saveWarned;

        internal void Open(long uid, T state)
        {
            Clear();
            HostUid = uid;
            State = state;
        }

        internal void Accept(T snapshot)
        {
            Clear();
            State = snapshot;
        }

        internal void Restore(T checkpoint) => State = checkpoint;

        internal void Clear()
        {
            State = null;
            HostUid = 0;
            Revision = 1;
            SavePending = false;
            _saveWarned = false;
        }

        internal bool IsHost(long uid) => State != null && HostUid != 0 && HostUid == uid;

        internal void AdvanceRevision()
        {
            unchecked
            {
                Revision++;
            }
        }

        // Publishes a new revision only after saving succeeds.
        internal bool TrySave(Action<long, T> write, Action<Exception> report, bool publish = true)
        {
            if (!IsHost(HostUid))
            {

                return false;
            }

            try
            {
                write(HostUid, State);
            }
            catch (Exception error)
            {
                SavePending = true;
                if (!_saveWarned)
                {
                    report(error);
                }

                _saveWarned = true;
                return false;
            }
            // A previous failure may have left visible changes waiting to be saved.
            if (publish || SavePending)
            {
                AdvanceRevision();
            }

            SavePending = false;
            _saveWarned = false;
            return true;
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;

    // Remember only outstanding cooldowns, not players whose notices have already been shown.
    internal sealed class WorldNotices
    {
        private readonly HashSet<(string Merchant, long Player)> _cooldowns = new HashSet<(string Merchant, long Player)>();
        private readonly Dictionary<string, int> _tiers = new Dictionary<string, int>();

        internal bool BountyReady(string merchant, long player, bool ready)
        {
            var key = (merchant, player);
            if (ready)
            {

                return _cooldowns.Remove(key);
            }

            _cooldowns.Add(key);
            return false;
        }

        internal bool TierIncreased(string merchant, int tier)
        {
            bool increased = _tiers.TryGetValue(merchant, out int previous) && tier > previous;
            _tiers[merchant] = tier;
            return increased;
        }

        internal void ClearTiers() => _tiers.Clear();

        internal void Clear()
        {
            _cooldowns.Clear();
            ClearTiers();
        }
    }
}
