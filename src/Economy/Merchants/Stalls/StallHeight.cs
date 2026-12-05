using System;

namespace ValeriusYAMM
{
    using global::System.Collections.Generic;
    using global::System.Linq;

    internal static class Elevation
    {
        // Extra metres after automatic development-station alignment. Positive values raise the entire stall.
        private static readonly Dictionary<string, float> Offsets = Tuning.Elevation.Stalls
            .ToDictionary(x => x.Blueprint, x => x.Offset, StringComparer.OrdinalIgnoreCase);

        internal static float Offset(string blueprint) => Offsets.TryGetValue(blueprint, out float value) ? value : 0f;
    }
}
