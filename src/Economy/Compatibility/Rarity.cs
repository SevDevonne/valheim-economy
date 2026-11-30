using System;

namespace ValeriusEconomy
{
    internal enum EpicRarity
    {
        Magic, Rare, Epic, Legendary, Mythic, Ancient
    }

    internal static class EpicRarityNames
    {
        internal static EpicRarity Parse(string name)
        {
            switch (name)
            {
                case "Magic":
                    return EpicRarity.Magic;
                case "Rare":
                    return EpicRarity.Rare;
                case "Epic":
                    return EpicRarity.Epic;
                case "Legendary":
                    return EpicRarity.Legendary;
                case "Mythic":
                    return EpicRarity.Mythic;
                case "Ancient":
                    return EpicRarity.Ancient;
                default:
                    throw Errors.Format(Failure.UnknownRarity, name);
            }
        }

        internal static string Suffix(EpicRarity rarity)
        {
            switch (rarity)
            {
                case EpicRarity.Magic:
                    return "Magic";
                case EpicRarity.Rare:
                    return "Rare";
                case EpicRarity.Epic:
                    return "Epic";
                case EpicRarity.Legendary:
                    return "Legendary";
                case EpicRarity.Mythic:
                    return "Mythic";
                case EpicRarity.Ancient:
                    return "Ancient";
                default:
                    throw new ArgumentOutOfRangeException(nameof(rarity));
            }
        }
    }
}
