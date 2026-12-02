using UnityEngine;

namespace EcoWash
{
    public enum SprayStyle
    {
        Water,
        Foam,
        Brush,
        Cutter,
        Air
    }

    /// <summary>
    /// A cleaning tool the technician can switch to. All rates are for a machine with
    /// toolScale = 1 (Metal Gear REX); bigger/smaller machines scale radius by toolScale
    /// and consumption by toolScale squared.
    /// </summary>
    [CreateAssetMenu(menuName = "EcoWash/Tool", fileName = "Tool")]
    public class ToolDefinition : ScriptableObject
    {
        public string toolId = "tool";
        public string displayName = "Tool";
        public KeyCode hotkey = KeyCode.Alpha1;
        [TextArea(2, 4)] public string description;
        public Color uiColor = Color.cyan;
        public SprayStyle style = SprayStyle.Water;

        [Header("Cleaning")]
        [Tooltip("Brush radius in metres at toolScale 1.")]
        public float radius = 1f;
        [Tooltip("Grime removed per second at the centre of the brush.")]
        public float power = 2.5f;
        [Tooltip("How far from your eyes the tool works, in metres (0 = default 4 m). Contact tools are short.")]
        public float reach;

        /// <summary>Reach for a machine of the given toolScale (big machines get bigger nozzles).</summary>
        public float Reach(float toolScale) => (reach > 0f ? reach : 4f) * Mathf.Max(1f, Mathf.Sqrt(toolScale));

        [Header("Effectiveness per grime type (0-1)")]
        [Range(0, 1)] public float vsRust = 0.5f;
        [Range(0, 1)] public float vsMud = 0.5f;
        [Range(0, 1)] public float vsVines = 0.5f;
        [Range(0, 1)] public float vsDirt = 0.5f;

        [Header("Consumption per second (toolScale 1)")]
        public float waterLitersPerSecond;
        public float energyKwhPerSecond;
        [Tooltip("Units of detergent / chemical per second. Affected by the job's chemical choice.")]
        public float chemicalPerSecond;

        public bool UsesWater => waterLitersPerSecond > 0f;
        public bool UsesChemical => chemicalPerSecond > 0f;

        public float Effectiveness(GrimeType t)
        {
            switch (t)
            {
                case GrimeType.Rust: return vsRust;
                case GrimeType.Mud: return vsMud;
                case GrimeType.Vines: return vsVines;
                default: return vsDirt;
            }
        }

        /// <summary>0-3 star rating used by the HUD.</summary>
        public int Stars(GrimeType t)
        {
            float e = Effectiveness(t);
            if (e >= 0.85f) return 3;
            if (e >= 0.55f) return 2;
            if (e >= 0.2f) return 1;
            return 0;
        }
    }
}
