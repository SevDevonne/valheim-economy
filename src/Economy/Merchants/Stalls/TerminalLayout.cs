using System;
using System.Collections.Generic;
using UnityEngine;
using BlueprintPiece = ValeriusEconomy.StallBlueprints.BlueprintPiece;

namespace ValeriusEconomy
{
    internal static class TerminalLayout
    {
        private static readonly Dictionary<(string Merchant, int Tier), Layout> Layouts =
            new Dictionary<(string Merchant, int Tier), Layout>();

        private sealed class Layout
        {
            internal Vector3? Trader;
            internal Vector3? Development;
        }

        /// <summary>
        /// Resolves an interaction point for server-side distance validation.
        /// </summary>
        internal static bool TryPosition(MerchantState merchant, bool development, out Vector3 position)
        {
            position = Vector3.zero;
            if (merchant.ConstructionEndsUtcTicks > 0 && merchant.ConstructionTargetLevel > merchant.Level &&
                StallBlueprints.Resolve(StallBlueprints.ForState(merchant.Id, merchant.ConstructionTargetLevel)) != null &&
                TryMarker(merchant.Id, 0, development, out position))
                return true;
            for (int tier = merchant.Level; tier >= 1; tier--)
                if (TryMarker(merchant.Id, tier, development, out position))
                    return true;
            return false;
        }

        private static bool TryMarker(string merchant, int tier, bool development, out Vector3 position)
        {
            var key = (merchant, tier);
            if (!Layouts.TryGetValue(key, out Layout layout))
            {
                string file = StallBlueprints.ForState(merchant, tier);
                layout = Read(merchant, tier, file, StallBlueprints.Resolve(file));
                Layouts.Add(key, layout);
            }
            Vector3? marker = development ? layout.Development : layout.Trader;
            position = marker ?? Vector3.zero;
            return marker.HasValue;
        }

        private static Layout Read(string merchant, int tier, string file, string path)
        {
            var layout = new Layout();
            if (path == null)
                return layout;
            try
            {
                var blueprint = new BlueprintLayout(StallBlueprints.Parse(path), merchant, tier);
                float correction = Elevation.Offset(file);
                layout.Trader = blueprint.Position(false, correction);
                layout.Development = blueprint.Position(true, correction);
            }
            catch (Exception ex)
            {
                // Fail closed if the dedicated server cannot resolve the authoritative terminal.
                Plugin.Log.LogWarning(Diagnostics.Message(Diagnostic.StallBlueprintInvalid, path, ex.Message));
            }
            return layout;
        }
    }

    internal sealed class BlueprintLayout
    {
        internal BlueprintPiece Trader
        {
            get;
        }
        internal BlueprintPiece Development
        {
            get;
        }
        internal float AutomaticElevation
        {
            get;
        }
        internal Vector3 CenterOffset
        {
            get;
        }

        internal BlueprintLayout(List<BlueprintPiece> pieces, string merchant, int tier)
        {
            if (tier == 0)
                CenterOffset = StallBlueprints.CenterFootprint(pieces);
            Trader = StallBlueprints.FindMarker(pieces, merchant, false);
            Development = StallBlueprints.FindMarker(pieces, merchant, true);
            BlueprintPiece reference = Development ?? Trader;
            AutomaticElevation = reference == null ? 0f : -reference.Position.y;
        }

        internal BlueprintPiece Marker(bool development) => development ? Development : Trader;

        internal Vector3? Position(bool development, float correction)
        {
            BlueprintPiece marker = Marker(development);
            if (marker == null)
                return null;
            return marker.Position + Vector3.up * (AutomaticElevation + correction);
        }
    }
}
