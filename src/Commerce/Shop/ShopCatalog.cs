using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusYAMM
{
    internal sealed class BuyListing
    {
        internal string Merchant
        {
            get;
        }
        internal string DefaultPrefab
        {
            get;
        }
        private string PrefabOverride
        {
            get; set;
        }
        internal string Prefab
        {
            get; private set;
        }
        internal int UnlockTier
        {
            get; private set;
        }
        internal int BaseUnitPrice
        {
            get; private set;
        }
        internal int BaseStock
        {
            get; private set;
        }
        internal bool Premium
        {
            get;
        }
        internal bool Optional
        {
            get;
        }
        internal string Key
        {
            get; private set;
        }

        internal BuyListing(string merchant, string prefab, int tier, int price, int stock, bool premium, bool optional)
        {
            Merchant = merchant;
            DefaultPrefab = prefab;
            SetPrefabOverride(premium ? null : prefab);
            UnlockTier = tier;
            BaseUnitPrice = price;
            BaseStock = stock;
            Premium = premium;
            Optional = optional;
        }

        private void SetPrefabOverride(string value)
        {
            PrefabOverride = value;
            Prefab = ResolvePrefab(DefaultPrefab, value);
            Key = Merchant + ":" + Prefab;
        }

        internal static string ResolvePrefab(string defaultPrefab, string prefabOverride) =>
            string.IsNullOrWhiteSpace(prefabOverride) ? defaultPrefab : prefabOverride.Trim();

        internal void ApplyServerValues(string prefabOverride, int tier, int price, int stock)
        {
            SetPrefabOverride(prefabOverride);
            UnlockTier = Math.Max(1, Math.Min(Progression.MaximumTier, tier));
            BaseUnitPrice = Math.Max(1, Math.Min(ShopLimits.MaximumUnitPrice, price));
            BaseStock = Math.Max(0, Math.Min(ShopLimits.MaximumBaseStock, stock));
        }

        internal void WriteSnapshot(ZPackage packet)
        {
            // Preserve the original field order for network compatibility.
            packet.Write(Merchant);
            packet.Write(DefaultPrefab);
            packet.Write(PrefabOverride ?? "");
            packet.Write(UnlockTier);
            packet.Write(BaseUnitPrice);
            packet.Write(BaseStock);
        }
    }

    internal static class MerchantBuyCatalog
    {
        private static readonly List<BuyListing> Items = new List<BuyListing>();
        private static readonly Dictionary<string, BuyListing> ByPrefab = new Dictionary<string, BuyListing>(StringComparer.Ordinal);
        private static readonly Dictionary<string, BuyListing> ByDefault = new Dictionary<string, BuyListing>(StringComparer.Ordinal);
        private static readonly Dictionary<string, BuyListing[]> ByMerchant = new Dictionary<string, BuyListing[]>(StringComparer.Ordinal);
        private static readonly HashSet<string> Warned = new HashSet<string>();
        private static readonly HashSet<string> RemoteListings = new HashSet<string>(StringComparer.Ordinal);

        internal static void WriteSnapshot(ZPackage packet)
        {
            // Include disabled optional rows so clients also replace their local settings.
            var listings = Items.Where(x => !x.Optional || Compatibility.Registered(x.Prefab)).ToArray();
            packet.Write(listings.Length);
            foreach (BuyListing listing in listings)
            {
                listing.WriteSnapshot(packet);
            }
        }

        internal sealed class ListingSnapshot
        {
            internal string Merchant
            {
                get;
            }
            internal string DefaultPrefab
            {
                get;
            }
            internal string PrefabOverride
            {
                get;
            }
            internal int UnlockTier
            {
                get;
            }
            internal int BaseUnitPrice
            {
                get;
            }
            internal int BaseStock
            {
                get;
            }

            internal ListingSnapshot(ZPackage packet)
            {
                Merchant = packet.ReadString();
                DefaultPrefab = packet.ReadString();
                PrefabOverride = packet.ReadString();
                UnlockTier = packet.ReadInt();
                BaseUnitPrice = packet.ReadInt();
                BaseStock = packet.ReadInt();
            }
        }

        private const int MaximumListings = 256;

        internal static ListingSnapshot[] ReadSnapshot(ZPackage packet)
        {
            int count = packet.ReadInt();
            if (count < 0 || count > MaximumListings)
            {

                throw new System.IO.InvalidDataException("Invalid buy catalog size");
            }

            var listings = new ListingSnapshot[count];
            for (int i = 0; i < count; i++)
            {
                listings[i] = new ListingSnapshot(packet);
            }

            return listings;
        }

        internal static void ApplySnapshot(IEnumerable<ListingSnapshot> listings)
        {
            var remoteListings = new HashSet<string>(StringComparer.Ordinal);
            foreach (ListingSnapshot entry in listings)
            {
                string prefab = BuyListing.ResolvePrefab(entry.DefaultPrefab, entry.PrefabOverride);
                remoteListings.Add(entry.Merchant + ":" + prefab);
                if (ByDefault.TryGetValue(entry.Merchant + ":" + entry.DefaultPrefab, out var listing) &&
                    (!listing.Optional || Compatibility.Registered(prefab)))
                {
                    listing.ApplyServerValues(entry.PrefabOverride, entry.UnlockTier, entry.BaseUnitPrice, entry.BaseStock);
                }
            }
            IndexPrefabs();
            RemoteListings.Clear();
            RemoteListings.UnionWith(remoteListings);
        }

        private static bool OfferedByServer(BuyListing listing) => !listing.Optional ||
            ZNet.instance == null || ZNet.instance.IsServer() || RemoteListings.Contains(listing.Key);
        internal static IEnumerable<BuyListing> All => Items.Where(x => !x.Optional ||
            (x.BaseStock > 0 && Compatibility.Registered(x.Prefab)));

        internal static BuyListing Listing(string merchant, string prefab, int tier, int price, int stock, bool premium = false, bool optional = false) =>
            new BuyListing(merchant, prefab, tier, price, stock, premium, optional);

        private static readonly HashSet<string> PremiumExcludedFromOrdinary = new HashSet<string>(
            ShopTuning.OrdinaryExclusions, StringComparer.OrdinalIgnoreCase);

        internal static void Initialize()
        {
            RemoteListings.Clear();
            Monstrum.ResetSnapshot();
            VanillaBounties.ResetSnapshot();
            Items.Clear();
            Items.AddRange(ShopTuning.Items.Select(x => Listing(MerchantIdentity.Name(x.Merchant), x.Prefab,
                x.UnlockTier, x.BaseUnitPrice, x.BaseStock, x.Premium))
                .Where(x => x.Premium || !PremiumExcludedFromOrdinary.Contains(x.Prefab)));
            Items.AddRange(Monstrum.Listings());
            ByDefault.Clear();
            ByMerchant.Clear();
            foreach (var listing in Items)
            {
                string key = listing.Merchant + ":" + listing.DefaultPrefab;
                if (!ByDefault.ContainsKey(key))
                {
                    ByDefault.Add(key, listing);
                }
            }
            foreach (var group in Items.GroupBy(item => item.Merchant))
            {
                ByMerchant.Add(group.Key, group.ToArray());
            }

            IndexPrefabs();
        }

        private static readonly Dictionary<string, BuyListing> ByCommodity = new Dictionary<string, BuyListing>(StringComparer.OrdinalIgnoreCase);

        internal static int CommodityBasePrice(string prefab) => ByCommodity.TryGetValue(prefab, out var row)
            ? row.BaseUnitPrice : 0;

        private static void IndexPrefabs()
        {
            ByPrefab.Clear();
            ByCommodity.Clear();
            foreach (var group in Items.GroupBy(x => x.Prefab, StringComparer.OrdinalIgnoreCase))
            {
                ByCommodity.Add(group.Key, group.First());
            }
            // Keep the original first-match order if an override introduces a duplicate.
            foreach (var listing in Items)
            {
                if (!ByPrefab.ContainsKey(listing.Key))
                {
                    ByPrefab.Add(listing.Key, listing);
                }
            }
        }

        internal static bool IsRegistered(BuyListing listing)
        {
            if (ObjectDB.instance == null)
            {

                return false;
            }

            bool valid = Compatibility.Registered(listing.Prefab);
            if (!valid && !listing.Optional && Warned.Add(listing.Prefab) && Plugin.Log != null)
            {

                Plugin.Log.LogWarning(string.Format("Shop item {0} is missing from the game and will not be offered.", listing.Key));
            }

            return valid;
        }

        internal static BuyListing Find(string merchant, string prefab) =>
            ByPrefab.TryGetValue(merchant + ":" + prefab, out var listing) ? listing : null;

        private static bool IsOffered(BuyListing listing, EconomyState state) =>
            !listing.Premium || (state != null && state.IsPremiumOffered(listing.Merchant, listing.Prefab));

        internal static bool IsUnlocked(BuyListing listing, int merchantTier, EconomyState state) =>
            merchantTier >= listing.UnlockTier && listing.BaseStock > 0 && OfferedByServer(listing) && IsOffered(listing, state);

        internal static IEnumerable<BuyListing> Eligible(string merchant, int level, EconomyState state,
            Func<BuyListing, bool> include = null) =>
            merchant != null && ByMerchant.TryGetValue(merchant, out var listings)
                ? listings.Where(x => (include == null || include(x)) && x.UnlockTier <= level && x.BaseStock > 0 && OfferedByServer(x) &&
                    IsOffered(x, state) && IsRegistered(x))
                : Enumerable.Empty<BuyListing>();

        internal static int DiscountedUnitPrice(BuyListing listing, int merchantLevel, EconomyState state) =>
            state != null ? state.ShopUnitPrice(listing, merchantLevel) :
                EconomyState.PositiveInt(Math.Ceiling((double)listing.BaseUnitPrice * (100 - DevelopmentTuning.PurchaseDiscount(merchantLevel)) / 100.0));
    }
}
