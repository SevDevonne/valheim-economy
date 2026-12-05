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
