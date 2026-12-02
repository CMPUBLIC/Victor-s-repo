using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    public enum Shift { Peak, OffPeak }
    public enum Chemical { Biodegradable, Solvent }
    public enum ServiceTier { Standard, Premium }

    /// <summary>Choices made on the job board before a restoration starts.</summary>
    public class JobOptions
    {
        public MachineDefinition machine;
        public Shift shift = Shift.OffPeak;
        public Chemical chemical = Chemical.Biodegradable;
        public ServiceTier tier = ServiceTier.Standard;
    }

    /// <summary>Everything measured while one machine is being cleaned.</summary>
    public class JobSession
    {
        public readonly JobOptions options;
        public readonly float cleanTarget;
        public readonly float conventionalLiters;  // what a conventional pressure-wash would use

        public float freshLiters;
        public float recycledLiters;     // reclaimed or harvested water
        public float energyKwh;
        public float chemicalUnits;
        public float solventUnits;
        public float elapsed;
        public float sprayingSeconds;
        public float recommendedToolSeconds;
        public float cleanFraction;
        public readonly Dictionary<string, float> toolSeconds = new Dictionary<string, float>();

        public MachineDefinition Machine => options.machine;
        public float TotalLiters => freshLiters + recycledLiters;

        public JobSession(JobOptions options, EconomySettings eco, GrimeSurface surface, ToolDefinition pressureWasher)
        {
            this.options = options;
            cleanTarget = options.tier == ServiceTier.Premium ? eco.premiumCleanTarget : eco.standardCleanTarget;
            conventionalLiters = EstimateConventionalLiters(surface, pressureWasher, cleanTarget);
        }

        /// <summary>
        /// Litres a technician would use blasting the whole job with only a pressure washer,
        /// including typical overspray. This is the baseline the eco score compares against.
        /// </summary>
        public static float EstimateConventionalLiters(GrimeSurface surface, ToolDefinition pw, float target)
        {
            if (surface == null || pw == null) return 1000f;
            float eff = Mathf.Max(0.6f, pw.Effectiveness(surface.Grime));
            const float avgFalloff = 0.675f;  // matches GrimeSurface.Clean
            const float overspray = 3.5f;  // a hand-held hose job wastes a lot (calibrated by play-testing)
            float removalPerSecond = pw.power * eff * avgFalloff * Mathf.PI * pw.radius * pw.radius; // per toolScale^2
            float seconds = surface.InitialVolume * target / Mathf.Max(0.001f, removalPerSecond);
            return Mathf.Max(5f, seconds * pw.waterLitersPerSecond * overspray);
        }

        public void AddToolTime(ToolDefinition tool, float dt)
        {
            toolSeconds.TryGetValue(tool.toolId, out float t);
            toolSeconds[tool.toolId] = t + dt;
            sprayingSeconds += dt;
            if (Machine.recommendedTool == tool) recommendedToolSeconds += dt;
        }
    }
}
