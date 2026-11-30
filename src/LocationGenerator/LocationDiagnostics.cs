using System;

namespace ValeriusLocationGenerator
{
    internal enum Diagnostic
    {
        TerrainLoadFailed,
        TerrainRecordLimitReached,
        TerrainProxyMissing,
        TerrainSaveFailed,
        LocationPlacementIncomplete,
        TerrainGradientUnresolved,
    }

    internal static class Diagnostics
    {
        internal static string Message(Diagnostic diagnostic, params object[] context) =>
            string.Format(Template(diagnostic), context);

        private static string Template(Diagnostic diagnostic)
        {
            switch (diagnostic)
            {
                case Diagnostic.TerrainLoadFailed:
                    return "Could not read saved location terrain: {0}";
                case Diagnostic.TerrainRecordLimitReached:
                    return "Location terrain record limit reached";
                case Diagnostic.TerrainProxyMissing:
                    return "Location proxy missing for terrain migration: {0}";
                case Diagnostic.TerrainSaveFailed:
                    return "Could not save location terrain: {0}";
                case Diagnostic.LocationPlacementIncomplete:
                    return "Location placement incomplete: {0}";
                case Diagnostic.TerrainGradientUnresolved:
                    return "Adaptive terrain at {0:0},{1:0}: {2} directions could not meet the gradient within the safety limit (platform radius {3:0.0}m).";
                default:
                    throw new ArgumentOutOfRangeException(nameof(diagnostic));
            }
        }
    }
}
