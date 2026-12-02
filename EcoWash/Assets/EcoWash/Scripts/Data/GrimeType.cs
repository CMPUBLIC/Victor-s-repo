using UnityEngine;

namespace EcoWash
{
    /// <summary>The kind of contamination caked onto a machine. Each job uses one.</summary>
    public enum GrimeType
    {
        Rust,
        Mud,
        Vines,
        Dirt
    }

    public static class GrimeInfo
    {
        public static string Label(GrimeType t)
        {
            switch (t)
            {
                case GrimeType.Rust: return "Corrosion / Rust";
                case GrimeType.Mud: return "Caked Mud";
                case GrimeType.Vines: return "Vine Overgrowth";
                default: return "Dust & Dirt";
            }
        }

        public static Color UiColor(GrimeType t)
        {
            switch (t)
            {
                case GrimeType.Rust: return new Color(0.85f, 0.42f, 0.16f);
                case GrimeType.Mud: return new Color(0.55f, 0.40f, 0.25f);
                case GrimeType.Vines: return new Color(0.35f, 0.70f, 0.25f);
                default: return new Color(0.80f, 0.72f, 0.52f);
            }
        }

        /// <summary>Surface response of the grime layer in the machine shader.</summary>
        public static void SurfaceParams(GrimeType t, out float smoothness, out float edgeSharpness)
        {
            switch (t)
            {
                case GrimeType.Rust: smoothness = 0.12f; edgeSharpness = 5f; break;
                case GrimeType.Mud: smoothness = 0.38f; edgeSharpness = 3.5f; break;
                case GrimeType.Vines: smoothness = 0.28f; edgeSharpness = 3.5f; break;
                default: smoothness = 0.08f; edgeSharpness = 2.5f; break;
            }
        }
    }
}
