using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    public partial class Plugin
    {
        private bool TryDiscardMail(long player, string[] names, int[] amounts)
        {
            if (names == null || amounts == null || names.Length == 0 || names.Length != amounts.Length ||
                names.Length > MaximumParcels * TransferLimits.MaximumItemTypes || State == null ||
                names.Any(name => string.IsNullOrEmpty(name) || name.Length > 100) || amounts.Any(amount => amount <= 0) ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length ||
                State.HasClaim(player))
                return false;

            var requested = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < names.Length; i++)
                requested.Add(names[i], amounts[i]);
            long now = DateTime.UtcNow.Ticks;
            var parcels = PlayerMail(player).Where(parcel => parcel.Arrives <= now && parcel.Items != null &&
                parcel.Items.Any(item => item != null && item.Prefab != null && requested.ContainsKey(item.Prefab) && item.Amount > 0)).ToArray();
            var available = parcels.SelectMany(parcel => parcel.Items)
                .Where(item => item != null && item.Prefab != null && requested.ContainsKey(item.Prefab) && item.Amount > 0)
                .GroupBy(item => item.Prefab, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Amount), StringComparer.Ordinal);
            // Reject the entire discard if any confirmed quantity has changed.
            if (requested.Any(entry => !available.TryGetValue(entry.Key, out long amount) || entry.Value != Math.Min(int.MaxValue, amount)))
                return false;

            return State.RemoveParcelItems(player, now, requested, Save);
        }

        private bool TryBeginMailClaim(long player, string selected, out MailClaim claim)
        {
            claim = null;
            bool all = string.IsNullOrEmpty(selected); // Retain support for the previous Collect All request.
            string[] names = all ? Array.Empty<string>() : selected.Split('|');
            if (names.Length > MaximumParcels * TransferLimits.MaximumItemTypes || names.Any(name => string.IsNullOrEmpty(name) || name.Length > 100))
                return false;
            var selection = new HashSet<string>(names, StringComparer.Ordinal);
            claim = State.Claim(player);
            if (claim != null)
                return all || claim.Items.All(item => selection.Contains(item.Prefab)); // Resume an existing offer without expanding it.
            var items = ReadyItems(PlayerMail(player)).Where(i => Compatibility.Registered(i.Prefab) &&
                (all || selection.Contains(i.Prefab))).Take(MaximumParcels * TransferLimits.MaximumItemTypes).ToList();
            if (items.Count == 0)
                return false;
            claim = new MailClaim { Player = player, Id = Guid.NewGuid().ToString("N"), Selected = selected, Items = items };
            State.AddClaim(claim);
            if (Save())
                return true;
            State.RemoveClaim(claim.Player, claim.Id);
            claim = null;
            return false;
        }

        private bool TryCompleteClaim(long player, string id, int[] delivered)
        {
            if (string.IsNullOrEmpty(id))
                return false;
            if (State.HasAcknowledgement(player, id))
                return true;
            var claim = State.Claim(player, id);
            if (claim == null || delivered == null || delivered.Length != claim.Items.Count)
                return false;
            long now = DateTime.UtcNow.Ticks;
            var parcels = PlayerMail(player).Where(p => p.Arrives <= now && p.Items != null).ToArray();
            var available = parcels.SelectMany(p => p.Items)
                .Where(item => item != null && !string.IsNullOrEmpty(item.Prefab) && item.Amount > 0)
                .GroupBy(item => item.Prefab, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Amount), StringComparer.Ordinal);
            var requested = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < delivered.Length; i++)
            {
                MailItem item = claim.Items[i];
                if (item == null || string.IsNullOrEmpty(item.Prefab) || delivered[i] < 0 ||
                    delivered[i] > item.Amount || requested.ContainsKey(item.Prefab))
                    return false;
                available.TryGetValue(item.Prefab, out long quantity);
                if (delivered[i] > quantity)
                    return false;
                requested.Add(item.Prefab, delivered[i]);
            }
            return State.RemoveParcelItems(player, now, requested, Save, id);
        }
    }
}
