using System;
using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    [Serializable]
    public class EconomySettings
    {
        [Header("Prices (credits)")]
        public float freshWaterPerLiter = 0.25f;
        public float recycledWaterPerLiter = 0.04f;
        public float energyPerKwhPeak = 120f;
        public float energyPerKwhOffPeak = 55f;
        public float biodegradablePerUnit = 6f;
        public float solventPerUnit = 3f;

        [Header("Modifiers")]
        [Tooltip("Industrial solvent cleans this much harder with chemical tools.")]
        public float solventPowerMultiplier = 1.5f;
        [Tooltip("Clients pay this much more for day-shift (peak) turnaround.")]
        public float peakPayBonus = 0.15f;
        public float premiumPayBonus = 0.4f;
        [Range(0, 1)] public float standardCleanTarget = 0.9f;
        [Range(0, 1)] public float premiumCleanTarget = 0.98f;
        [Tooltip("Max share of the contract paid as an eco bonus at a perfect eco score.")]
        public float maxEcoBonus = 0.3f;

        [Header("Upgrades")]
        [Range(0, 1)] public float reclaimerRecycleShare = 0.7f;
        [Range(0, 1)] public float cisternShare = 0.25f;
        public float lowFlowWaterMultiplier = 0.55f;
        public float lowFlowPowerMultiplier = 1.1f;
        public float solarEnergyCostMultiplier = 0.4f;
        public float expansionPayMultiplier = 1.25f;

        [Header("Community challenge")]
        public float communityGoalLiters = 40000f;
    }

    /// <summary>Everything the game needs to know about content. One asset lives in Data/.</summary>
    [CreateAssetMenu(menuName = "EcoWash/Game Database", fileName = "GameDatabase")]
    public class GameDatabase : ScriptableObject
    {
        public List<MachineDefinition> machines = new List<MachineDefinition>();
        public List<ToolDefinition> tools = new List<ToolDefinition>();
        public List<UpgradeDefinition> upgrades = new List<UpgradeDefinition>();
        public EconomySettings economy = new EconomySettings();

        [Tooltip("Real-world water-conservation facts shown as ArmsTech Field Notes.")]
        [TextArea(2, 5)] public List<string> fieldNotes = new List<string>();

        public MachineDefinition Machine(string id) => machines.Find(m => m != null && m.machineId == id);
        public ToolDefinition Tool(string id) => tools.Find(t => t != null && t.toolId == id);
        public UpgradeDefinition Upgrade(string id) => upgrades.Find(u => u != null && u.upgradeId == id);
    }
}
