using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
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
            copy.Items = Items?.Select(item => item?.Copy()).ToList();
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
            copy.Items = Items?.Select(item => item?.Copy()).ToList();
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
        private List<MailParcel> _mail = new List<MailParcel>();
        private List<MailClaim> _claims = new List<MailClaim>();
        private List<MailAcknowledgement> _acknowledgements = new List<MailAcknowledgement>();

        public MailParcel[] Mail
        {
            get => _mail.Select(record => record?.Copy()).ToArray();
            set => _mail = value?.Select(record => record?.Copy()).ToList() ?? new List<MailParcel>();
        }

        public MailClaim[] MailClaims
        {
            get => _claims.Select(record => record?.Copy()).ToArray();
            set => _claims = value?.Select(record => record?.Copy()).ToList() ?? new List<MailClaim>();
        }

        public MailAcknowledgement[] MailAcknowledgements
        {
            get => _acknowledgements.Select(record => record?.Copy()).ToArray();
            set => _acknowledgements = value?.Select(record => record?.Copy()).ToList() ?? new List<MailAcknowledgement>();
        }

        internal IEnumerable<MailParcel> Parcels(long player) =>
            _mail.Where(record => record != null && record.Player == player).Select(record => record.Copy());

        internal int CountParcels(long player, long latestArrival = long.MaxValue) =>
            _mail.Count(record => record != null && record.Player == player && record.Arrives <= latestArrival);

        internal void AddParcel(MailParcel parcel) => _mail.Add(parcel.Copy());

        internal bool HasClaim(long player) => _claims.Any(record => record != null && record.Player == player);

        internal MailClaim Claim(long player, string id = null) =>
            _claims.Find(record => record != null && record.Player == player && (id == null || record.Id == id))?.Copy();

        internal void AddClaim(MailClaim claim) => _claims.Add(claim.Copy());

        internal void RemoveClaim(long player, string id) =>
            _claims.RemoveAll(record => record != null && record.Player == player && record.Id == id);

        internal bool HasAcknowledgement(long player, string id) =>
            _acknowledgements.Any(record => record != null && record.Player == player && record.Id == id);

        internal bool HasPendingMail(long now) => _mail.Any(record => record != null && record.Arrives > now);

        internal bool ExpediteMail(HashSet<long> players, long now, Func<bool> save, out HashSet<long> notified)
        {
            var pending = _mail.Where(record => record != null && players.Contains(record.Player) && record.Arrives > now).ToArray();
            notified = new HashSet<long>(pending.Select(record => record.Player));
            if (pending.Length == 0)
                return false;
            var deadlines = pending.Select(record => record.Arrives).ToArray();
            return XmlFiles.Commit(() =>
            {
                foreach (var record in pending)
                    record.Arrives = 0L;
            }, save, () =>
            {
                for (int i = 0; i < pending.Length; i++)
                    pending[i].Arrives = deadlines[i];
            });
        }

        internal bool RemoveParcelItems(long player, long now, Dictionary<string, int> requested,
            Func<bool> save, string claimId = null)
        {
            if (requested == null || requested.Any(entry => string.IsNullOrEmpty(entry.Key) || entry.Value < 0) ||
                (claimId != null && !_claims.Any(record => record != null && record.Player == player && record.Id == claimId)))
                return false;
            var parcels = _mail.Where(record => record != null && record.Player == player &&
                record.Arrives <= now && record.Items != null && (claimId != null ||
                record.Items.Any(item => item != null && item.Prefab != null && requested.ContainsKey(item.Prefab) && item.Amount > 0))).ToArray();
            var removed = new HashSet<MailParcel>(parcels);
            var replacements = parcels.Select(record => record.Copy()).ToArray();
            var remaining = new Dictionary<string, int>(requested, StringComparer.Ordinal);
            foreach (var parcel in replacements)
            {
                parcel.Items.RemoveAll(item => item == null);
                foreach (var item in parcel.Items)
                {
                    if (item.Prefab == null || item.Amount <= 0 ||
                        !remaining.TryGetValue(item.Prefab, out int quantity) || quantity == 0)
                        continue;
                    int take = Math.Min(quantity, item.Amount);
                    item.Amount -= take;
                    remaining[item.Prefab] -= take;
                }
                parcel.Items.RemoveAll(item => item.Amount <= 0);
            }
            if (remaining.Values.Any(quantity => quantity != 0))
                return false;
            var originalMail = _mail;
            var originalClaims = _claims;
            var originalAcks = _acknowledgements;
            return XmlFiles.Commit(() =>
            {
                _mail = originalMail.Where(record => !removed.Contains(record))
                    .Concat(replacements.Where(record => record.Items.Count > 0)).ToList();
                if (claimId == null)
                    return;
                _claims = originalClaims.Where(record => record == null || record.Player != player || record.Id != claimId).ToList();
                _acknowledgements = originalAcks.Where(record => record != null && record.Player != player).ToList();
                _acknowledgements.Add(new MailAcknowledgement { Player = player, Id = claimId });
            }, save, () =>
            {
                _mail = originalMail;
                _claims = originalClaims;
                _acknowledgements = originalAcks;
            });
        }
    }

}
