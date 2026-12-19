using System;
using System.Globalization;

namespace ValeriusYAMM
{
    internal static class ShopkeeperIdentity
    {
        internal const string IdKey = "YAMM_ShopkeeperId";
        internal const string AuthorityKey = "YAMM_ShopkeeperAuthority";

        internal static string NewId() => Guid.NewGuid().ToString("N");
        internal static bool ValidId(string id) => Guid.TryParseExact(id, "N", out _);
        internal static string Read(ZDO data) => data?.GetString(IdKey) ?? "";

        // These coordinates are used only for upgrading old saves.
        internal static string LegacyKey(ZDO data)
        {
            var p = data.GetPosition();
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:F2}:{2:F2}:{3:F2}",
                data.GetLong(ZDOVars.s_creator, 0L), p.x, p.y, p.z);
        }

        internal static bool IsLegacyOwner(string legacy, long owner) =>
            !string.IsNullOrEmpty(legacy) && legacy.Split(':').Length == 4 &&
            legacy.StartsWith(owner.ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal);

        // Only called for newly placed objects, by the server.
        internal static void AssignNew(ZDO data)
        {
            if (data != null && string.IsNullOrEmpty(Read(data)) && string.IsNullOrEmpty(data.GetString(AuthorityKey)))
                data.Set(IdKey, NewId());
        }
    }
}
