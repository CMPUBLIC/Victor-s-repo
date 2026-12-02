using UnityEngine;

namespace EcoWash
{
    public class JobResult
    {
        public bool certified;
        public float cleanFraction;
        public int contractPay;
        public int ecoBonus;
        public int waterCost;
        public int energyCost;
        public int chemicalCost;
        public int Net => contractPay + ecoBonus - waterCost - energyCost - chemicalCost;

        public int ecoScore;
        public string grade;
        public int waterPoints, chemistryPoints, energyPoints, methodPoints;
        public float litersSaved;
        public float freshLiters, recycledLiters, conventionalLiters;
        public string fieldNote;
        public int communityReward;
    }

    /// <summary>Turns a finished JobSession into money and an eco grade.</summary>
    public static class EcoScoring
    {
        public static float EnergyPrice(EconomySettings e, Shift shift, bool solar)
        {
            float p = shift == Shift.Peak ? e.energyPerKwhPeak : e.energyPerKwhOffPeak;
            return solar ? p * e.solarEnergyCostMultiplier : p;
        }

        public static int RunningCost(JobSession s, EconomySettings e, bool solar)
        {
            float chem = s.solventUnits * e.solventPerUnit + (s.chemicalUnits - s.solventUnits) * e.biodegradablePerUnit;
            return Mathf.RoundToInt(s.freshLiters * e.freshWaterPerLiter + s.recycledLiters * e.recycledWaterPerLiter
                                    + s.energyKwh * EnergyPrice(e, s.options.shift, solar) + chem);
        }

        /// <summary>Live eco score (0-100) - also used by the HUD while washing.</summary>
        public static int Score(JobSession s, bool solar, out int water, out int chem, out int energy, out int method)
        {
            float ratio = s.conventionalLiters <= 0 ? 0 : s.freshLiters / s.conventionalLiters;
            water = Mathf.RoundToInt(Mathf.Clamp01((1.1f - ratio) / 1.0f) * 50f);
            float solventShare = s.chemicalUnits > 0.01f ? s.solventUnits / s.chemicalUnits : 0f;
            chem = Mathf.RoundToInt(20f * (1f - solventShare));
            energy = Mathf.Min(15, (s.options.shift == Shift.OffPeak ? 10 : 4) + (solar ? 5 : 0));
            method = s.sprayingSeconds < 0.5f ? 15 : Mathf.RoundToInt(15f * Mathf.Clamp01(s.recommendedToolSeconds / s.sprayingSeconds * 1.15f));
            return Mathf.Clamp(water + chem + energy + method, 0, 100);
        }

        public static string Grade(int score)
        {
            if (score >= 90) return "S";
            if (score >= 75) return "A";
            if (score >= 60) return "B";
            if (score >= 40) return "C";
            return "D";
        }

        public static JobResult Evaluate(JobSession s, PlayerProfile profile, GameDatabase db, bool certified)
        {
            var e = db.economy;
            bool solar = profile.Owns(UpgradeEffect.SolarArray, db);
            var r = new JobResult
            {
                certified = certified,
                cleanFraction = s.cleanFraction,
                freshLiters = s.freshLiters,
                recycledLiters = s.recycledLiters,
                conventionalLiters = s.conventionalLiters
            };

            r.ecoScore = Score(s, solar, out r.waterPoints, out r.chemistryPoints, out r.energyPoints, out r.methodPoints);
            r.grade = Grade(r.ecoScore);

            if (certified)
            {
                float pay = s.Machine.basePay;
                if (profile.Owns(UpgradeEffect.BayExpansion, db)) pay *= e.expansionPayMultiplier;
                if (s.options.shift == Shift.Peak) pay *= 1f + e.peakPayBonus;
                if (s.options.tier == ServiceTier.Premium) pay *= 1f + e.premiumPayBonus;
                r.contractPay = Mathf.RoundToInt(pay);
                r.ecoBonus = Mathf.RoundToInt(pay * e.maxEcoBonus * r.ecoScore / 100f);
                r.litersSaved = Mathf.Max(0f, s.conventionalLiters - s.freshLiters);
            }

            float chem = s.solventUnits * e.solventPerUnit + (s.chemicalUnits - s.solventUnits) * e.biodegradablePerUnit;
            r.waterCost = Mathf.RoundToInt(s.freshLiters * e.freshWaterPerLiter + s.recycledLiters * e.recycledWaterPerLiter);
            r.energyCost = Mathf.RoundToInt(s.energyKwh * EnergyPrice(e, s.options.shift, solar));
            r.chemicalCost = Mathf.RoundToInt(chem);

            if (db.fieldNotes.Count > 0)
                r.fieldNote = db.fieldNotes[(profile.jobsCompleted + Random.Range(0, db.fieldNotes.Count)) % db.fieldNotes.Count];
            return r;
        }
    }
}
