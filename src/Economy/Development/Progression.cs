using System.Linq;

namespace ValeriusYAMM
{
    internal static class Progression
    {
        internal const int MaximumTier = 7;

        private static readonly Tuning.GateDefinition[] Gates = Tuning.Progression.Gates
            .OrderBy(gate => gate.Tier).ToArray();

        internal static int HighestUnlockedTier(bool requiresKey)
        {
            if (!requiresKey)
            {
                return MaximumTier;
            }

            if (ZoneSystem.instance == null)
            {
                return 1;
            }

            for (int i = Gates.Length - 1; i >= 0; i--)
            {

                if (ZoneSystem.instance.GetGlobalKey(Gates[i].Key))
                {

                    return Gates[i].Tier;
                }
            }

            return 1;
        }

        private static Tuning.GateDefinition ForTier(int tier)
        {
            foreach (Tuning.GateDefinition gate in Gates)
            {

                if (gate.Tier == tier)
                {

                    return gate;
                }
            }

            return null;
        }

        internal static string GateLabel(int tier)
        {
            Tuning.GateDefinition gate = ForTier(tier);
            return gate == null ? "world progression" : "defeating " + gate.Boss;
        }

        internal static string GateTrophy(int tier)
        {
            string trophy = ForTier(tier)?.Trophy;
            return string.IsNullOrEmpty(trophy) ? null : trophy;
        }

        private static string ToRoman(int n)
        {
            switch (n)
            {
                case 1:
                    return "I";
                case 2:
                    return "II";
                case 3:
                    return "III";
                case 4:
                    return "IV";
                case 5:
                    return "V";
                case 6:
                    return "VI";
                case 7:
                    return "VII";
                default:
                    return "?";
            }
        }
    }


}
