using System;
using UnityEngine;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private static readonly WorldSession<EconomyState> World = new WorldSession<EconomyState>();
        internal static EconomyState State => World.State;
        // ZNet exists before the client receives the world during the connection handshake.
        internal static long WorldUid => ZNet.instance == null ? 0L : ZNet.World?.m_uid ?? 0L;
        private readonly WorldNotices _worldNotices = new WorldNotices();
        private float _nextWorldUpdate;
        private bool _stockNoticePending;
        internal bool MailboxAvailable => State != null && State.MailboxUnlocked && WorldUid != 0L &&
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
                return;
            long uid = WorldUid;
            if (uid == 0L)
                return;
            if (!World.IsHost(uid))
            {
                Load(uid);
                _nextWorldUpdate = 0f;
            }
            if (State == null || Time.unscaledTime < _nextWorldUpdate)
                return;
            // World deadlines only need a one-second tick; UI and networking still update each frame.
            _nextWorldUpdate = Time.unscaledTime + 1f;
            long now = DateTime.UtcNow.Ticks;
            bool changed = State.AdvanceSchedule(now, BountyCatalog.RefreshMinutes.Value, out bool refreshed);
            _stockNoticePending |= refreshed;
            if ((changed || World.SavePending) && !Save())
                return;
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
            // Contract readiness notifications must fire once per merchant, not per frame.
            if (Player.m_localPlayer != null && !TestModeActive)
            {
                long pid = Player.m_localPlayer.GetPlayerID();
                foreach (string merchantId in EconomyState.Types)
                {
                    bool ready = State.CooldownRemainingTicks(merchantId, pid, now, ContractCooldownMinutes.Value) <= 0L;
                    if (_worldNotices.BountyReady(merchantId, pid, ready))
                        PushNotice(Notice.BountyReady, MerchantIdentity.DisplayName(merchantId) + " has a new order.", 4.5f);
                }
            }
            foreach (string id in EconomyState.Types)
            {
                int level = State.Tier(id);
                if (_worldNotices.TierIncreased(id, level))
                {
                    BroadcastUpgrade(id, level);
                    PushNotice(Notice.MerchantUpgraded, MerchantIdentity.DisplayName(id) + " has reached Tier " + ToRoman(level), 6f);
                }
            }
        }

        private void Load(long uid)
        {
            _stockNoticePending = false;
            try
            {
                World.Open(uid, WorldStorage.Load(uid));
                State.Normalize();
                bool unlockedMailbox = State.UnlockMailbox();
                bool restoredReservations = RestoreAbandonedReservations();
                // Initialize premium rotation on older worlds without refilling purchased normal stock.
                bool initializedPremiumOffers = State.EnsurePremiumOffers();
                // Reset retired cost overrides without changing the save schema.
                State.UpgradeCoinCostMultiplier = 1f;
                State.ConstructionMinutes = Math.Max(1, BuildMinutes.Value);
                _snapshotCache.Clear();
                _worldNotices.Clear();
                _pending.Clear();
                bool resetCooldowns = State.ResetCooldownsForConfig(ContractCooldownMinutes.Value);
                if (resetCooldowns || initializedPremiumOffers || restoredReservations || unlockedMailbox)
                    Save();
            }
            catch (Exception ex)
            {
                // Never silently overwrite an unreadable state file.
                string path = WorldStorage.WorldPath(uid);
                Log.LogError(Diagnostics.Message(Diagnostic.EconomyLoadFailed, path, ex));
                string backup = path + XmlFiles.BackupSuffix;
                if (WorldStorage.CheckBackup(uid, out Exception backupError))
                    Log.LogWarning(Diagnostics.Message(Diagnostic.EconomyBackupAvailable, backup, path));
                else if (backupError != null)
                    Log.LogWarning(Diagnostics.Message(Diagnostic.EconomyBackupInvalid, backup, backupError));
                World.Clear();
                enabled = false;
            }
        }

        internal bool Save() => SaveState(publish: true);

        private bool SaveJournal() => SaveState(publish: false);

        private bool SaveState(bool publish)
        {
            if (RemoteClient || (ZNet.instance != null && !World.IsHost(WorldUid)))
                return false;
            bool notify = publish || World.SavePending;
            if (!World.TrySave(WorldStorage.Save, ex => Log.LogError(Diagnostics.Message(Diagnostic.EconomySaveFailed, ex)), publish))
                return false;
            if (!notify)
                return true;
            try
            {
                NotifyEconomyChanged();
            }
            catch (Exception ex) { Log.LogError(Diagnostics.Message(Diagnostic.StateNotificationFailed, ex)); }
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
