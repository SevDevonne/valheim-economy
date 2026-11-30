using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    internal static class MerchantDefinitions
    {
        private static readonly Dictionary<string, Heightmap.Biome> Biomes = Tuning.Generation.Merchants
            .ToDictionary(row => MerchantIdentity.Name(row.Id), row =>
                (Heightmap.Biome)Enum.Parse(typeof(Heightmap.Biome), row.Biome), StringComparer.Ordinal);

        internal static Heightmap.Biome Biome(string merchant) => Biomes[merchant];

    }
}
