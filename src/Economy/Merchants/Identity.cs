using System;
using System.Collections.Generic;

namespace ValeriusEconomy
{
    internal enum MerchantId
    {
        Woodland, Agricultural, Beastmaster, Mountaineer, Industrial
    }

    internal static class MerchantIdentity
    {
        // These names are also stored in existing saves and sent over the network.
        internal const string Woodland = "Woodland";
        internal const string Agricultural = "Agricultural";
        internal const string Beastmaster = "Beastmaster";
        // Keep the original key so existing merchants, saves and blueprints still resolve.
        internal const string MountaineerKey = "Mountain";
        internal const string Industrial = "Industrial";
        internal const string Mountaineer = "Mountaineer";

        private static readonly Dictionary<string, MerchantId> Ids = new Dictionary<string, MerchantId>(StringComparer.Ordinal)
        {
            { Woodland, MerchantId.Woodland },
            { Agricultural, MerchantId.Agricultural },
            { Beastmaster, MerchantId.Beastmaster },
            { MountaineerKey, MerchantId.Mountaineer },
            { Industrial, MerchantId.Industrial }
        };

        internal static bool TryParse(string name, out MerchantId id)
        {
            id = default;
            return name != null && Ids.TryGetValue(name, out id);
        }

        internal static MerchantId Parse(string name)
        {
            if (TryParse(name, out var id))
                return id;
            throw Errors.Format(Failure.UnknownMerchant, name);
        }

        internal static string Name(MerchantId id)
        {
            switch (id)
            {
                case MerchantId.Woodland:
                    return Woodland;
                case MerchantId.Agricultural:
                    return Agricultural;
                case MerchantId.Beastmaster:
                    return Beastmaster;
                case MerchantId.Mountaineer:
                    return MountaineerKey;
                case MerchantId.Industrial:
                    return Industrial;
                default:
                    throw new ArgumentOutOfRangeException(nameof(id));
            }
        }

        internal static string DisplayName(string name) => name == MountaineerKey ? Mountaineer : name;
        internal static string[] Names() => new[] { Woodland, Agricultural, Beastmaster, MountaineerKey, Industrial };
    }
}
