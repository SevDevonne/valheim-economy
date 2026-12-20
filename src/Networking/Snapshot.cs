using System.Collections.Generic;

namespace ValeriusYAMM
{
    using global::System.IO;
    using global::System.Linq;
    using global::System.Xml.Serialization;

    public partial class EconomyState
    {
        internal EconomyState ForPlayer(long player)
        {
            var view = (EconomyState)MemberwiseClone();
            view.AssignedContracts = _assignments.Records.Where(record => record.Player == player).ToArray();
            view.CompletedTrades = _completed.Records.Where(record => record.Player == player).ToArray();
            view.OwnedContributions = PlayerRecords.Contributions(_contributions.Records, player).ToArray();
            return view;
        }
    }

    internal static class Snapshot
    {
        private static readonly XmlSerializer SharedEconomyXml = CreateSharedEconomySerializer();
        private static XmlSerializer CreateSharedEconomySerializer()
        {
            var overrides = new XmlAttributeOverrides();
            overrides.Add(typeof(EconomyState), nameof(EconomyState.Mail), new XmlAttributes { XmlIgnore = true });
            overrides.Add(typeof(EconomyState), nameof(EconomyState.ShopkeeperLedgers), new XmlAttributes { XmlIgnore = true });
            overrides.Add(typeof(EconomyState), nameof(EconomyState.ShopkeeperDefaultNames), new XmlAttributes { XmlIgnore = true });
            overrides.Add(typeof(EconomyState), nameof(EconomyState.TransactionReceipts), new XmlAttributes { XmlIgnore = true });
            overrides.Add(typeof(EconomyState), nameof(EconomyState.StockReservations), new XmlAttributes { XmlIgnore = true });
            overrides.Add(typeof(EconomyState), nameof(EconomyState.MailClaims), new XmlAttributes { XmlIgnore = true });
            overrides.Add(typeof(EconomyState), nameof(EconomyState.MailAcknowledgements), new XmlAttributes { XmlIgnore = true });
            return new XmlSerializer(typeof(EconomyState), overrides);
        }
        // Prepares shared economy data without private transaction or mail records.
        internal static string Serialize(EconomyState state, long player)
        {
            using (var writer = new StringWriter())
            {
                SharedEconomyXml.Serialize(writer, state.ForPlayer(player));
                return writer.ToString();
            }
        }
    }
}

namespace ValeriusYAMM
{
    using global::System;

    internal sealed class SnapshotCache
    {
        private const int Capacity = 32;
        private readonly Dictionary<long, byte[]> _snapshots = new Dictionary<long, byte[]>();
        private int _revision;

        internal byte[] Get(int revision, long player, Func<long, byte[]> build)
        {
            if (_revision != revision)
            {
                Clear();
                _revision = revision;
            }
            if (_snapshots.TryGetValue(player, out byte[] snapshot))
            {
                return snapshot;
            }

            snapshot = build(player);
            if (_snapshots.Count >= Capacity)
            {
                Clear();
            }

            _snapshots.Add(player, snapshot);
            return snapshot;
        }

        // Clear on world changes because revision numbers restart.
        internal void Clear() => _snapshots.Clear();
    }

    internal static class RevisionOrder
    {
        // Subtraction handles signed revision counter rollover.
        internal static bool IsNewer(int candidate, int current) => unchecked(candidate - current) > 0;
    }
}

namespace ValeriusYAMM
{
    using UnityEngine;

    public partial class Plugin
    {
        private void ReceiveStateSnapshot(ZPackage pkg)
        {
            long world = pkg.ReadLong();
            int version = pkg.ReadInt();
            long sequence = pkg.ReadLong();
            bool adminTestAllowed = pkg.ReadBool();
            long localWorld = WorldUid;
            if (world != localWorld)
            {
                // While joining, the local world is not initialized yet.
                if (localWorld != 0L)
                    LogWarningOnce(string.Format("Merchant data belongs to a different world (server: {0}, game: {1}).", world, localWorld));
                return;
            }
            if (sequence <= _receivedSnapshotSequence || (State != null && RevisionOrder.IsNewer(_clientRevision, version)))
            {
                return;
            }

            // Parse every section before replacing the current client data.

            string xml = System.Text.Encoding.UTF8.GetString(pkg.ReadByteArray());
            EconomyState snapshot = WorldStorage.DeserializeSnapshot(xml);
            if (snapshot.MarketTuning == null)
            {

                throw new System.FormatException("Server market settings are missing.");
            }

            snapshot.MarketTuning.Validate();
            var listings = MerchantBuyCatalog.ReadSnapshot(pkg);
            var optionalCommodities = Monstrum.ReadSnapshot(pkg);
            var vanillaCommodities = VanillaBounties.ReadSnapshot(pkg);
            var parcels = ReadMailDeadlines(pkg);

            int previousReset = State == null ? -1 : State.MerchantResetSerial;
            MerchantBuyCatalog.ApplySnapshot(listings);
            Monstrum.ApplySnapshot(optionalCommodities);
            VanillaBounties.ApplySnapshot(vanillaCommodities);
            snapshot.Normalize();
            ApplyMailSnapshot(parcels);
            World.Accept(snapshot);
            _clientRevision = version;
            _receivedSnapshotSequence = sequence;
            _nativeStatePending = true;
            _forceSnapshot = false;
            if (!RevisionOrder.IsNewer(_highestAnnouncedRevision, version))
            {
                _highestAnnouncedRevision = version;
            }

            _nextNetworkSync = RevisionOrder.IsNewer(_highestAnnouncedRevision, version) ? 0f :
                Time.unscaledTime + (RestrictionsRequested && !adminTestAllowed ? SyncRetrySeconds : SyncCheckSeconds);
            if (_remoteAdminTestAllowed != adminTestAllowed)
            {
                _menuUpdatePending = true;
            }

            _remoteAdminTestAllowed = adminTestAllowed;
            if (previousReset >= 0 && previousReset != State.MerchantResetSerial)
            {
                RefreshAfterMerchantReset();
            }

            if (_navigation.IsCommerce && !_navigation.Has(MenuDialog.Settlement))
            {
                _contract = CurrentContract();
            }
        }
    }
}
