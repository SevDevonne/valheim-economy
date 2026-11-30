using System;
using System.Collections.Generic;
using System.Linq;

namespace ValeriusEconomy
{
    [Serializable]
    public class MerchantState
    {
        public string Id { get; set; }
        public int Level { get; set; } = 1;
        public long ConstructionEndsUtcTicks { get; set; }
        public int ConstructionTargetLevel { get; set; }
        public List<Contribution> Contributions { get; set; } = new List<Contribution>();
    }
    [Serializable]
    public class Contribution
    {
        public string Prefab { get; set; }
        public int Amount { get; set; }
    }
    [Serializable]
    public class EconomyState
    {
        public string ActiveMerchant { get; set; }
        public string NextMerchant { get; set; }
        public long NextRotationUtcTicks { get; set; }
        public long RotationSerial { get; set; }
        public List<MerchantState> Merchants { get; set; } = new List<MerchantState>();
        public static readonly string[] Types = { "Woodland", "Agricultural", "Beastmaster", "Mountain", "Industrial" };
        public void Normalize()
        {
            if (Merchants == null) Merchants = new List<MerchantState>();
            foreach (string id in Types)
                if (!Merchants.Any(m => m != null && m.Id == id)) Merchants.Add(new MerchantState { Id = id });
            foreach (var m in Merchants.Where(m => m != null)) m.Level = Math.Max(1, Math.Min(5, m.Level));
        }
        public MerchantState Get(string id) => Merchants.First(m => m != null && m.Id == id);
        public bool Advance(long now, int rotationMinutes, int buildMinutes, bool rotationEnabled)
        {
            Normalize();
            bool changed = false;
            foreach (var m in Merchants)
            {
                if (m.ConstructionEndsUtcTicks > 0 && m.ConstructionEndsUtcTicks <= now)
                {
                    m.Level = Math.Max(m.Level, Math.Min(5, m.ConstructionTargetLevel));
                    m.ConstructionEndsUtcTicks = 0;
                    m.ConstructionTargetLevel = 0;
                    changed = true;
                }
            }
            if (!rotationEnabled) return changed;
            if (NextRotationUtcTicks == 0 || NextRotationUtcTicks <= now)
            {
                ChooseNext(now, rotationMinutes);
                changed = true;
            }
            return changed;
        }
        public void Skip(long now, int rotationMinutes) => ChooseNext(now, rotationMinutes);
        private void ChooseNext(long now, int rotationMinutes)
        {
            string previous = ActiveMerchant;
            var eligible = Types.Where(id => Get(id).ConstructionEndsUtcTicks == 0).ToList();
            if (eligible.Count > 1) eligible.Remove(previous);
            if (eligible.Count == 0) { ActiveMerchant = null; NextMerchant = null; NextRotationUtcTicks = now + TimeSpan.FromMinutes(1).Ticks; return; }
            // Deterministic round-robin so the upcoming merchant can be advertised accurately.
            int start = Array.IndexOf(Types, previous);
            ActiveMerchant = null;
            for (int offset = 1; offset <= Types.Length; offset++)
            {
                string candidate = Types[(start + offset + Types.Length) % Types.Length];
                if (eligible.Contains(candidate)) { ActiveMerchant = candidate; break; }
            }
            NextMerchant = null;
            int selectedIndex = Array.IndexOf(Types, ActiveMerchant);
            for (int offset = 1; offset <= Types.Length; offset++)
            {
                string candidate = Types[(selectedIndex + offset) % Types.Length];
                if (eligible.Contains(candidate)) { NextMerchant = candidate; break; }
            }
            NextRotationUtcTicks = now + TimeSpan.FromMinutes(rotationMinutes).Ticks;
            RotationSerial++;
        }
    }
}
