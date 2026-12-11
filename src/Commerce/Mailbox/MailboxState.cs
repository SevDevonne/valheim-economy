using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusYAMM
{
    public sealed class MailItem
    {
        public string Prefab
        {
            get; set;
        }
        public int Amount
        {
            get; set;
        }
        internal MailItem Copy() => (MailItem)MemberwiseClone();
    }

    public sealed class MailParcel
    {
        public long Player
        {
            get; set;
        }
        public long Arrives
        {
            get; set;
        }
        public List<MailItem> Items { get; set; } = new List<MailItem>();

        internal MailParcel Copy()
        {
            var copy = (MailParcel)MemberwiseClone();
            copy.Items = StateRecords.CopyList(Items, item => item.Copy());
            return copy;
        }
    }

    public sealed class MailClaim
    {
        public long Player
        {
            get; set;
        }
        public string Id
        {
            get; set;
        }
        public string Selected
        {
            get; set;
        }
        public List<MailItem> Items { get; set; } = new List<MailItem>();

        internal MailClaim Copy()
        {
            var copy = (MailClaim)MemberwiseClone();
            copy.Items = StateRecords.CopyList(Items, item => item.Copy());
            return copy;
        }
    }

    public sealed class MailAcknowledgement
    {
        public long Player
        {
            get; set;
        }
        public string Id
        {
            get; set;
        }
        internal MailAcknowledgement Copy() => (MailAcknowledgement)MemberwiseClone();
    }

    public partial class EconomyState
    {
        public bool MailboxUnlocked
        {
            get; set;
        }

        // Permanently unlocks mail once a merchant reaches the required tier.
        internal bool UnlockMailbox()
        {
            if (MailboxUnlocked || !_merchants.Values.Any(m => DevelopmentTuning.HasRemoteTrading(m.Level)))
            {

                return false;
            }

            MailboxUnlocked = true;
            return true;
        }

        private List<MailParcel> _mail = new List<MailParcel>();
        private RecordIndex<long, MailClaim> _claims =
            new RecordIndex<long, MailClaim>(entry => entry.Player);
        private RecordIndex<long, MailAcknowledgement> _acknowledgements =
            new RecordIndex<long, MailAcknowledgement>(entry => entry.Player);

        public MailParcel[] Mail
        {
            get => _mail.Select(record => record.Copy()).ToArray();
            set => _mail = StateRecords.CopyList(value, record => record.Copy());
        }

        public MailClaim[] MailClaims
        {
            get => _claims.Export(entry => entry.Copy());
            set => _claims = RecordIndex<long, MailClaim>.Import(value, entry => entry.Player, entry => entry.Copy());
        }

        public MailAcknowledgement[] MailAcknowledgements
        {
            get => _acknowledgements.Export(entry => entry.Copy());
            set => _acknowledgements = RecordIndex<long, MailAcknowledgement>.Import(value, entry => entry.Player, entry => entry.Copy());
        }

        internal IEnumerable<MailParcel> Parcels(long player) =>
            _mail.Where(record => record.Player == player);

        internal int CountParcels(long player, long latestArrival = long.MaxValue) =>
            _mail.Count(record => record.Player == player && record.Arrives <= latestArrival);

        internal void AddParcel(MailParcel parcel) => _mail.Add(parcel);

        internal bool HasClaim(long player) => _claims.Find(player) != null;

        internal MailClaim Claim(long player, string id = null)
        {
            var claim = _claims.Find(player);
            return id == null || claim?.Id == id ? claim : null;
        }

        internal void AddClaim(MailClaim claim) => _claims.Add(claim);

        internal void RemoveClaim(long player, string id)
        {
            if (Claim(player, id) != null)
            {
                _claims.Remove(player);
            }
        }

        internal bool HasAcknowledgement(long player, string id) =>
            _acknowledgements.Find(player)?.Id == id;

        internal bool HasPendingMail(long now) => _mail.Any(record => record.Arrives > now);

        internal bool ExpediteMail(HashSet<long> players, long now, Func<bool> save, out HashSet<long> notified)
        {
            var pending = _mail.Where(record => players.Contains(record.Player) && record.Arrives > now).ToArray();
            notified = new HashSet<long>(pending.Select(record => record.Player));
            if (pending.Length == 0)
            {

                return false;
            }

            var deadlines = pending.Select(record => record.Arrives).ToArray();
            return XmlFiles.Commit(() =>
            {
                foreach (var record in pending)
                {

                    record.Arrives = 0L;
                }
            }, save, () =>
            {
                for (int i = 0; i < pending.Length; i++)
                {
                    pending[i].Arrives = deadlines[i];
                }
            });
        }

        internal bool RemoveParcelItems(long player, long now, Dictionary<string, int> requested,
            Func<bool> save, string claimId = null)
        {
            if (requested == null || requested.Any(entry => string.IsNullOrEmpty(entry.Key) || entry.Value < 0) ||
                (claimId != null && Claim(player, claimId) == null))
            {
                return false;
            }

            var retained = new List<MailParcel>(_mail.Count);
            var replacements = new List<MailParcel>();
            var remaining = new Dictionary<string, int>(requested, StringComparer.Ordinal);
            foreach (var record in _mail)
            {
                if (record.Player != player || record.Arrives > now || (claimId == null &&
                    !record.Items.Any(item => item.Prefab != null && requested.ContainsKey(item.Prefab) && item.Amount > 0)))
                {
                    retained.Add(record);
                    continue;
                }
                var parcel = record.Copy();
                foreach (var item in parcel.Items)
                {
                    if (item.Prefab == null || item.Amount <= 0 ||
                        !remaining.TryGetValue(item.Prefab, out int quantity) || quantity == 0)
                    {
                        continue;
                    }

                    int take = Math.Min(quantity, item.Amount);
                    item.Amount -= take;
                    remaining[item.Prefab] = quantity - take;
                }
                parcel.Items.RemoveAll(item => item.Amount <= 0);
                if (parcel.Items.Count > 0)
                {
                    replacements.Add(parcel);
                }
            }
            if (remaining.Values.Any(quantity => quantity != 0))
            {

                return false;
            }

            var originalMail = _mail;
            var originalClaims = _claims;
            var originalAcks = _acknowledgements;
            return XmlFiles.Commit(() =>
            {
                retained.AddRange(replacements);
                _mail = retained;
                if (claimId == null)
                {
                    return;
                }

                _claims = originalClaims.Copy(entry => entry);
                _claims.Remove(player);
                _acknowledgements = originalAcks.Copy(entry => entry);
                _acknowledgements.Set(new MailAcknowledgement { Player = player, Id = claimId });
            }, save, () =>
            {
                _mail = originalMail;
                _claims = originalClaims;
                _acknowledgements = originalAcks;
            });
        }
    }
}
