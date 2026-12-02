using UnityEngine;

namespace EcoWash
{
    public enum UpgradeEffect
    {
        WaterReclaimer,   // most wash water is recycled
        LowFlowNozzle,    // water tools use less water, clean slightly harder
        SolarArray,       // cheaper, cleaner energy
        AssistantDrone,   // staff: an automated helper cleans alongside you
        SecondDrone,      // staff: a second helper
        BayExpansion,     // expansion: bigger contracts pay more
        RainCistern       // part of the fresh water comes from harvested rain
    }

    [CreateAssetMenu(menuName = "EcoWash/Upgrade", fileName = "Upgrade")]
    public class UpgradeDefinition : ScriptableObject
    {
        public string upgradeId = "upgrade";
        public string displayName = "Upgrade";
        public string category = "Equipment";
        [TextArea(2, 4)] public string description;
        [TextArea(2, 4)] public string realWorldFact;
        public int cost = 1000;
        public UpgradeEffect effect;
        [Tooltip("Upgrade that must be owned first (optional).")]
        public UpgradeDefinition requires;
    }
}
