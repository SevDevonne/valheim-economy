using System;
using System.Collections.Generic;

namespace ValeriusYAMM
{
    internal static class MailboxTuning
    {
        internal static int DeliveryMinutes { get; } = 3;
        internal static int PostagePerKilometre { get; } = 10;
        internal static int MinimumPostage { get; } = 5;
        internal static IReadOnlyList<MailboxMaterial> Materials { get; } = Array.AsReadOnly(new MailboxMaterial[]
        {
            new MailboxMaterial("MoltenCore", 1, true),
            new MailboxMaterial("Wood", 10, true),
            new MailboxMaterial("IronNails", 5, true),
        });

        internal sealed class MailboxMaterial
        {
            internal string Prefab { get; }
            internal int Amount { get; }
            internal bool Recover { get; }

            internal MailboxMaterial(string prefab, int amount, bool recover)
            {
                Prefab = prefab;
                Amount = amount;
                Recover = recover;
            }
        }
    }
}
