using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ValeriusYAMM
{
    internal static class MerchantTuning
    {
        internal static GenerationTuning Generation { get; } = new GenerationTuning();
        internal static AppearanceTuning Appearance { get; } = new AppearanceTuning();
        internal sealed class GenerationTuning
        {
            internal int Quantity { get; } = 1;
            internal float MinimumDistance { get; } = 500f;
            internal float MaximumDistance { get; } = 5000f;
            internal float MinimumSpacing { get; } = 0f;
            internal float MaximumTerrainDelta { get; } = 4f;
            internal float MinimumAltitude { get; } = 1f;
            internal float PlatformRadius { get; } = 20f;
            internal float BlendPadding { get; } = 10f;
            internal bool SmoothTerrain { get; } = true;
            internal IReadOnlyList<BiomeDefinition> Merchants { get; } = Array.AsReadOnly(new BiomeDefinition[]
                {
                    new BiomeDefinition(MerchantId.Woodland, "BlackForest"),
                    new BiomeDefinition(MerchantId.Agricultural, "Meadows"),
                    new BiomeDefinition(MerchantId.Beastmaster, "BlackForest"),
                    new BiomeDefinition(MerchantId.Mountaineer, "Mountain"),
                    new BiomeDefinition(MerchantId.Industrial, "Plains"),
                });
        }
        internal sealed class BiomeDefinition
        {
            internal MerchantId Id { get; }
            internal string Biome { get; }

            internal BiomeDefinition(MerchantId id, string biome)
            {
                Id = id;
                Biome = biome;
            }
        }
        internal static IReadOnlyList<ElevationDefinition> StallElevations { get; } = Array.AsReadOnly(new ElevationDefinition[]
            {
                new ElevationDefinition("agricultural_tier1.blueprint", 0f),
                new ElevationDefinition("agricultural_tier2.blueprint", 0f),
                new ElevationDefinition("agricultural_tier3.blueprint", 0f),
                new ElevationDefinition("agricultural_tier4.blueprint", 0f),
                new ElevationDefinition("agricultural_tier5.blueprint", 0f),
                new ElevationDefinition("beastmaster_tier1.blueprint", 0f),
                new ElevationDefinition("beastmaster_tier2.blueprint", 0f),
                new ElevationDefinition("beastmaster_tier3.blueprint", 0f),
                new ElevationDefinition("beastmaster_tier4.blueprint", 0f),
                new ElevationDefinition("beastmaster_tier5.blueprint", 0f),
                new ElevationDefinition("industrial_tier1.blueprint", 0f),
                new ElevationDefinition("industrial_tier2.blueprint", 0f),
                new ElevationDefinition("industrial_tier3.blueprint", 0f),
                new ElevationDefinition("industrial_tier4.blueprint", 0f),
                new ElevationDefinition("industrial_tier5.blueprint", 0f),
                new ElevationDefinition("merchant_under_construction.blueprint", 0f),
                new ElevationDefinition("mountaineer_tier1.blueprint", 0f),
                new ElevationDefinition("mountaineer_tier2.blueprint", 0f),
                new ElevationDefinition("mountaineer_tier3.blueprint", 0f),
                new ElevationDefinition("mountaineer_tier4.blueprint", 0f),
                new ElevationDefinition("mountaineer_tier5.blueprint", 0f),
                new ElevationDefinition("woodland_tier1.blueprint", 0f),
                new ElevationDefinition("woodland_tier2.blueprint", 0f),
                new ElevationDefinition("woodland_tier3.blueprint", 0f),
                new ElevationDefinition("woodland_tier4.blueprint", 0f),
                new ElevationDefinition("woodland_tier5.blueprint", 0f),
            });
        internal sealed class ElevationDefinition
        {
            internal string Blueprint { get; }
            internal float Offset { get; }

            internal ElevationDefinition(string blueprint, float offset)
            {
                Blueprint = blueprint;
                Offset = offset;
            }
        }
        internal sealed class AppearanceTuning
        {
            internal int Revision { get; } = 1;
            internal IReadOnlyList<AppearanceDefinition> Merchants { get; } = Array.AsReadOnly(new AppearanceDefinition[]
                {
                    new AppearanceDefinition(MerchantId.Woodland, "ArmorRootChest", "ArmorRootLegs", "HelmetTrollLeather", "CapeTrollHide", "StaffGreenRoots", "", false, false, 0, true, "Hair1", "Beard1", 0f, 0f),
                    new AppearanceDefinition(MerchantId.Agricultural, "ArmorLeatherChest", "ArmorLeatherLegs", "HelmetStrawHat", "", "Scythe", "", true, false, 1, true, "Hair1", "Beard1", 0f, 0f),
                    new AppearanceDefinition(MerchantId.Beastmaster, "ArmorBerserkerChest", "ArmorBerserkerLegs", "HelmetBerserkerHood", "CapeWolf", "BowHuntsman", "", false, false, 0, true, "Hair1", "Beard1", 0f, 0f),
                    new AppearanceDefinition(MerchantId.Mountaineer, "ArmorWolfChest", "ArmorWolfLegs", "HelmetDrake", "CapeWolf", "SpearWolfFang", "", true, false, 0, true, "Hair1", "Beard1", 0f, 0f),
                    new AppearanceDefinition(MerchantId.Industrial, "ArmorIronChest", "ArmorIronLegs", "", "", "", "Hammer", false, true, 0, true, "Hair1", "Beard1", 0f, 0f),
                });
            internal IReadOnlyList<ColorDefinition> HairColors { get; } = Array.AsReadOnly(new ColorDefinition[]
                {
                    new ColorDefinition(0.13f, 0.09f, 0.07f),
                    new ColorDefinition(0.28f, 0.17f, 0.10f),
                    new ColorDefinition(0.52f, 0.34f, 0.17f),
                    new ColorDefinition(0.72f, 0.53f, 0.29f),
                    new ColorDefinition(0.48f, 0.20f, 0.10f),
                    new ColorDefinition(0.32f, 0.29f, 0.26f),
                });
        }
        internal sealed class AppearanceDefinition
        {
            internal MerchantId? Id { get; }
            internal string Chest { get; }
            internal string Legs { get; }
            internal string Helmet { get; }
            internal string Cape { get; }
            internal string RightHand { get; }
            internal string LeftHand { get; }
            internal bool Idle { get; }
            internal bool FemaleOnly { get; }
            internal int Model { get; }
            internal bool Randomize { get; }
            internal string Hair { get; }
            internal string Beard { get; }
            internal float Facing { get; }
            internal float HeightOffset { get; }

            internal AppearanceDefinition(MerchantId? id, string chest, string legs, string helmet, string cape, string rightHand, string leftHand,
                bool idle, bool femaleOnly, int model, bool randomize, string hair, string beard, float facing,
                float heightOffset)
            {
                Id = id;
                Chest = chest;
                Legs = legs;
                Helmet = helmet;
                Cape = cape;
                RightHand = rightHand;
                LeftHand = leftHand;
                Idle = idle;
                FemaleOnly = femaleOnly;
                Model = model;
                Randomize = randomize;
                Hair = hair;
                Beard = beard;
                Facing = facing;
                HeightOffset = heightOffset;
            }
        }
        internal sealed class ColorDefinition
        {
            internal float Red { get; }
            internal float Green { get; }
            internal float Blue { get; }

            internal ColorDefinition(float red, float green, float blue)
            {
                Red = red;
                Green = green;
                Blue = blue;
            }
        }
        internal static IReadOnlyDictionary<MerchantId, IReadOnlyList<string>> Dialogue { get; } = new ReadOnlyDictionary<MerchantId, IReadOnlyList<string>>(
            new Dictionary<MerchantId, IReadOnlyList<string>>
            {
                [MerchantId.Woodland] = Array.AsReadOnly(new string[]
                {
                    "Fine weather for berry picking.",
                    "The forest has plenty to offer.",
                    "A handful of berries can be worth a pouch of coin.",
                    "Mind the thorns on your way back.",
                    "The woods reward a patient gatherer.",
                }),
                [MerchantId.Agricultural] = Array.AsReadOnly(new string[]
                {
                    "A good harvest makes a good bargain.",
                    "The soil remembers diligent hands.",
                    "A full granary is a fine sight.",
                    "What have your fields yielded?",
                    "Even the smallest seed has promise.",
                }),
                [MerchantId.Beastmaster] = Array.AsReadOnly(new string[]
                {
                    "Show me what the wilds have yielded.",
                    "A skilled hunter wastes nothing.",
                    "Fresh tracks lead to good trade.",
                    "Mind your step around the beasts.",
                    "Pelts and trophies tell their own stories.",
                }),
                [MerchantId.Mountaineer] = Array.AsReadOnly(new string[]
                {
                    "The mountain gives nothing freely.",
                    "Cold winds, hard bargains.",
                    "Every summit exacts a price.",
                    "Found anything worth hauling down?",
                    "The peaks keep their secrets.",
                }),
                [MerchantId.Industrial] = Array.AsReadOnly(new string[]
                {
                    "The forge never sleeps.",
                    "Good metal makes good coin.",
                    "Keep the coals hot and the bellows steady.",
                    "There's honest value in ore.",
                    "A true smith wastes nothing.",
                }),
            });
    }
}
