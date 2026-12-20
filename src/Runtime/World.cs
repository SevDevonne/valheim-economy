using System;
using System.IO;
using System.Xml.Serialization;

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
        private float _nextWorldUpdate, _marketViewSaveAt;

        private void ScheduleMarketViewSave()
        {
            // Viewing an offer changes market statistics, not inventory or a balance.
            if (_marketViewSaveAt == 0f) _marketViewSaveAt = Time.unscaledTime + 30f;
        }

        private void FlushMarketViews()
        {
            if (_marketViewSaveAt != 0f && World.IsHost(World.HostUid)) Save();
        }
        private bool _stockNoticePending;
        internal bool MailboxAvailable => State != null && (State.MailboxUnlocked || RestrictionsRemoved) && WorldUid != 0L &&
            (RemoteClient ? _clientWorld : World.HostUid) == WorldUid;

        internal bool ShopkeeperAvailable => State != null && (State.ShopkeeperUnlocked || RestrictionsRemoved) && WorldUid != 0L &&
            (RemoteClient ? _clientWorld : World.HostUid) == WorldUid;

        private void UpdateWorld()
        {
            if (ZNet.instance == null)
            {
                FlushMarketViews();
                World.Clear();
                _marketViewSaveAt = 0f;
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
            bool marketViewsDue = _marketViewSaveAt != 0f && Time.unscaledTime >= _marketViewSaveAt;
            if ((changed || World.SavePending || marketViewsDue) && !Save())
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
            _marketViewSaveAt = 0f;
            try
            {
                World.Open(uid, WorldStorage.Load(uid));
                var marketSettings = MarketTuning.Load(WorldStorage.Root);
                bool marketModeChanged = State.InstallMarketTuning(marketSettings);
                State.Normalize();
                bool normalizedStock = State.NormalizeStockLimits(marketModeChanged);
                bool unlockedMailbox = State.UnlockMailbox();
                bool unlockedShopkeeper = State.UnlockShopkeeper();
                bool restoredReservations = RestoreAbandonedReservations();
                // Initialize premium offers without refilling standard stock.
                bool initializedPremiumOffers = State.EnsurePremiumOffers();
                State.ConstructionMinutes = Math.Max(1, BuildMinutes.Value);
                _snapshotCache.Clear();
                _worldNotices.Clear();
                _pending.Clear();
                ShopkeeperOwnership.ResumePackedRemovals();
                bool resetCooldowns = State.ResetCooldownsForConfig(ContractCooldownMinutes.Value);
                if (marketModeChanged || resetCooldowns || initializedPremiumOffers || restoredReservations || unlockedMailbox || unlockedShopkeeper || normalizedStock)
                {
                    Save();
                }
            }
            catch (Exception ex)
            {
                // Never overwrite an unreadable save automatically.
                string path = WorldStorage.WorldPath(uid);
                Log.LogError(string.Format("Could not load merchant data at {0}. The economy has been disabled to protect saved progress: {1}", path, ex));
                string backup = path + XmlFiles.BackupSuffix;
                if (WorldStorage.CheckBackup(uid, out Exception backupError))
                {
                    Log.LogWarning(string.Format("A backup is available at {0}. Stop the game or server and keep copies of the current save and transaction recovery files. Check for trades made since the backup before restoring it to {1}. Restoring automatically could lose or duplicate items.", backup, path));
                }

                else if (backupError != null)
                {
                    Log.LogWarning(string.Format("Could not read the merchant backup at {0}: {1}", backup, backupError));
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

            // Any successful write also includes outstanding market-view flags.
            publish |= _marketViewSaveAt != 0f;
            bool notify = publish || World.SavePending;
            if (!World.TrySave(WorldStorage.Save, ex => Log.LogError(string.Format("Could not save merchant data: {0}", ex)), publish))
            {
                return false;
            }

            _marketViewSaveAt = 0f;
            if (!notify)
            {
                return true;
            }

            try
            {
                NotifyEconomyChanged();
            }
            catch (Exception ex) { Log.LogError(string.Format("Merchant data was saved, but the update could not be sent: {0}", ex)); }
            return true;
        }

        private void OnDestroy()
        {
            Save();
            DisposeNativeMenu();
            MerchantGeneration.Dispose();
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

namespace ValeriusYAMM
{
    using global::BepInEx;

    internal static class WorldStorage
    {
        internal static string Root => Path.Combine(Paths.ConfigPath, "ValeriusYAMM");
        internal static string WorldPath(long uid) => Path.Combine(Root, $"world_{uid}.xml");
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(EconomyState));

        // Loads the main save without automatically restoring an older backup.
        internal static EconomyState Load(long uid)
        {
            Directory.CreateDirectory(Root);
            string path = WorldPath(uid);
            if (File.Exists(path))
            {

                return XmlFiles.Read<EconomyState>(path, Serializer);
            }

            if (File.Exists(path + XmlFiles.BackupSuffix))
            {

                throw new System.IO.InvalidDataException(string.Format("Primary economy save is missing: {0}. A backup exists; refusing to create a new economy.", path));
            }

            return new EconomyState();
        }

        internal static bool CheckBackup(long uid, out System.Exception error)
        {
            if (!XmlFiles.TryReadBackup<EconomyState>(WorldPath(uid), Serializer, out var backup, out error))
            {

                return false;
            }

            try
            {
                backup.Normalize();
                return true;
            }
            catch (System.Exception ex)
            {
                error = ex;
                return false;
            }
        }

        internal static EconomyState DeserializeSnapshot(string xml)
        {
            using (var reader = new StringReader(xml))
            {

                return (EconomyState)Serializer.Deserialize(reader);
            }
        }

        // Writes the world economy while keeping the previous save as a backup.
        internal static void Save(long uid, EconomyState state)
        {
            XmlFiles.Write(WorldPath(uid), Serializer, state, keepBackup: true);
        }
    }
}

namespace ValeriusYAMM
{
    using global::System;

    internal static class XmlFiles
    {
        internal static bool Commit(Action change, Func<bool> save, Action rollback)
        {
            bool committed = false;
            try
            {
                change();
                committed = save();
                return committed;
            }
            finally
            {
                if (!committed)
                {
                    rollback();
                }
            }
        }

        internal const string BackupSuffix = ".bak";

        internal static T Read<T>(string path, XmlSerializer serializer) where T : class
        {
            using (var stream = File.OpenRead(path))
            {

                return serializer.Deserialize(stream) as T ?? throw new System.IO.InvalidDataException(string.Format("Save contains no record: {0}", path));
            }
        }

        internal static bool TryReadBackup<T>(string path, XmlSerializer serializer, out T backup,
            out Exception error) where T : class
        {
            backup = null;
            error = null;
            string backupPath = path + BackupSuffix;
            if (!File.Exists(backupPath))
            {

                return false;
            }

            try
            {
                backup = Read<T>(backupPath, serializer);
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                return false;
            }
        }

        internal static void Write<T>(string path, XmlSerializer serializer, T value, bool keepBackup = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                serializer.Serialize(stream, value);
                stream.Flush(true);
            }
            if (File.Exists(path))
            {
                File.Replace(temporary, path, keepBackup ? path + BackupSuffix : null);
            }
            else
            {

                File.Move(temporary, path);
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;
    using global::System;

    [Serializable]
    public partial class EconomyState
    {
        public void Normalize()
        {
            NormalizeMarket();
            NormalizeBounties();
            NormalizeMerchants();
        }

        internal bool AdvanceSchedule(long now, int refreshMinutes, out bool refreshed)
        {
            bool changed = Advance(now);
            if (MarketUpdatedUtcTicks <= 0 || MarketUpdatedUtcTicks > now)
            {
                InitializeMarketClock(now, refreshMinutes);
                changed = true;
            }
            refreshed = NextGlobalOfferRefreshUtcTicks > 0L && now >= NextGlobalOfferRefreshUtcTicks;
            if (refreshed)
            {
                ExpireAssignments(now);
                RefreshMarket(now);
                RefillBuyStock();
            }
            if (refreshed || NextGlobalOfferRefreshUtcTicks <= 0L)
            {
                NextGlobalOfferRefreshUtcTicks = now + TimeSpan.FromMinutes(refreshMinutes).Ticks;
                changed = true;
            }
            return changed;
        }
    }

    // Contributions share a key across players.
    internal sealed class GroupedRecordIndex<TKey, TRecord> where TRecord : class
    {
        private readonly Dictionary<TKey, List<TRecord>> _entries;
        private readonly Func<TRecord, TKey> _key;
        internal IEnumerable<TRecord> Records => _entries.Values.SelectMany(records => records);

        internal GroupedRecordIndex(Func<TRecord, TKey> key)
        {
            _key = key;
            _entries = new Dictionary<TKey, List<TRecord>>();
        }

        internal IReadOnlyList<TRecord> Matches(TKey key) => _entries.TryGetValue(key, out var records)
            ? (IReadOnlyList<TRecord>)records : Array.Empty<TRecord>();

        internal void Add(TRecord record)
        {
            TKey key = _key(record);
            if (!_entries.TryGetValue(key, out var records))
            {
                _entries.Add(key, records = new List<TRecord>());
            }

            records.Add(record);
        }

        internal void Remove(TRecord record)
        {
            TKey key = _key(record);
            var records = _entries[key];
            records.Remove(record);
            if (records.Count == 0)
            {
                _entries.Remove(key);
            }
        }

        internal void RemoveAll(Predicate<TRecord> match)
        {
            foreach (var records in _entries.Values)
            {
                records.RemoveAll(match);
            }

            foreach (var key in _entries.Where(pair => pair.Value.Count == 0).Select(pair => pair.Key).ToArray())
            {
                _entries.Remove(key);
            }
        }

        internal void Clear() => _entries.Clear();
        internal GroupedRecordIndex<TKey, TRecord> Copy(Func<TRecord, TRecord> copy)
        {
            var index = new GroupedRecordIndex<TKey, TRecord>(_key);
            foreach (var pair in _entries)
            {
                index._entries.Add(pair.Key, pair.Value.Select(copy).ToList());
            }

            return index;
        }
        internal TRecord[] Export(Func<TRecord, TRecord> copy) => Records.Select(copy).ToArray();

        internal static GroupedRecordIndex<TKey, TRecord> Import(IEnumerable<TRecord> records,
            Func<TRecord, TKey> key, Func<TRecord, TRecord> copy)
        {
            var index = new GroupedRecordIndex<TKey, TRecord>(key);
            foreach (var record in records ?? Enumerable.Empty<TRecord>())
                if (record != null)
                    index.Add(copy(record));

            return index;
        }
    }

    // Stock, completed trades, assignments and market entries have unique keys.
    internal sealed class RecordIndex<TKey, TRecord> where TRecord : class
    {
        private readonly Dictionary<TKey, TRecord> _entries;
        private readonly Func<TRecord, TKey> _key;
        internal IEnumerable<TRecord> Records => _entries.Values;

        internal RecordIndex(Func<TRecord, TKey> key, IEqualityComparer<TKey> comparer = null)
        {
            _key = key;
            _entries = new Dictionary<TKey, TRecord>(comparer);
        }

        internal TRecord Find(TKey key) => _entries.TryGetValue(key, out var record) ? record : null;
        internal void Add(TRecord record) => _entries.Add(_key(record), record);
        internal void Set(TRecord record) => _entries[_key(record)] = record;
        internal void Remove(TKey key) => _entries.Remove(key);
        internal void Clear() => _entries.Clear();

        internal int RemoveAll(Predicate<TRecord> match)
        {
            var keys = _entries.Where(pair => match(pair.Value)).Select(pair => pair.Key).ToArray();
            foreach (var key in keys)
            {
                _entries.Remove(key);
            }

            return keys.Length;
        }

        internal RecordIndex<TKey, TRecord> Copy(Func<TRecord, TRecord> copy)
        {
            var index = new RecordIndex<TKey, TRecord>(_key, _entries.Comparer);
            foreach (var pair in _entries)
            {
                index._entries.Add(pair.Key, copy(pair.Value));
            }

            return index;
        }

        internal TRecord[] Export(Func<TRecord, TRecord> copy) => Records.Select(copy).ToArray();

        internal static RecordIndex<TKey, TRecord> Import(IEnumerable<TRecord> records,
            Func<TRecord, TKey> key, Func<TRecord, TRecord> copy, IEqualityComparer<TKey> comparer = null)
        {
            var index = new RecordIndex<TKey, TRecord>(key, comparer);
            foreach (var record in records ?? Enumerable.Empty<TRecord>())
                if (record != null)
                    index.Add(copy(record));

            return index;
        }
    }

    internal static class StateRecords
    {
        internal static List<T> CopyList<T>(IEnumerable<T> records, Func<T, T> copy) where T : class =>
            records?.Where(record => record != null).Select(copy).ToList() ?? new List<T>();
    }
}
