using UnityEngine;

namespace EcoWash
{
    /// <summary>A machine that can be brought into the restoration bay, and the contract to clean it.</summary>
    [CreateAssetMenu(menuName = "EcoWash/Machine", fileName = "Machine")]
    public class MachineDefinition : ScriptableObject
    {
        public string machineId = "machine";
        public string displayName = "Machine";
        [Tooltip("Short classification shown under the name.")]
        public string designation = "Bipedal weapon platform";
        [Tooltip("Where it was recovered from - flavour text for the contract card.")]
        public string recoveredFrom = "Unknown site";
        [TextArea(3, 6)] public string briefing;

        [Header("Model")]
        public GameObject modelPrefab;
        public Vector3 modelEuler = Vector3.zero;
        [Tooltip("Resolution of the grime mask painted on the machine.")]
        public int maskResolution = 512;

        [Header("Contamination")]
        public GrimeType grime = GrimeType.Dirt;
        [Tooltip("Multiplies how thick the grime is (more = longer job).")]
        public float grimeThickness = 1f;

        [Header("Contract")]
        public int basePay = 1000;
        [Tooltip("Scales brush radius (linear) and tool consumption (squared). REX = 1.")]
        public float toolScale = 1f;
        [Tooltip("The low-impact tool the eco scoring rewards for this grime.")]
        public ToolDefinition recommendedTool;
    }
}
