using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Serialization;

namespace ValeriusEconomy
{
    public partial class EconomyState
    {
        /// <summary>
        /// Creates a temporary view containing only the recipient's personal records.
        /// </summary>
        internal EconomyState ForPlayer(long player)
        {
            // Serialize a short-lived view without mutating the authoritative lists.
            var view = (EconomyState)MemberwiseClone();
            view.AssignedContracts = _assignments.Records.Where(record => record != null && record.Player == player).ToArray();
            view.CompletedTrades = _completed.Records.Where(record => record != null && record.Player == player).ToArray();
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
        /// <summary>
        /// Serializes shared economy data without private transaction or mail records.
        /// </summary>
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
