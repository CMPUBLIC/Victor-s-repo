using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Cold blue industrial lighting for the hangar. The day (peak) shift lets daylight in
    /// through the roof; the night (off-peak) shift runs on the bay floodlights.
    /// </summary>
    public class ShiftLighting : MonoBehaviour
    {
        public Light skylight;            // directional through the roof
        public Light[] floodlights;       // spot/point lights in the bay
        public Light[] warningLights;     // small accent lights

        public void Apply(Shift shift)
        {
            bool day = shift == Shift.Peak;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = day ? new Color(0.36f, 0.45f, 0.58f) : new Color(0.12f, 0.17f, 0.27f);
            RenderSettings.ambientEquatorColor = day ? new Color(0.22f, 0.27f, 0.34f) : new Color(0.08f, 0.11f, 0.17f);
            RenderSettings.ambientGroundColor = day ? new Color(0.11f, 0.12f, 0.14f) : new Color(0.04f, 0.05f, 0.07f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = day ? new Color(0.30f, 0.37f, 0.46f) : new Color(0.07f, 0.10f, 0.16f);
            RenderSettings.fogDensity = day ? 0.008f : 0.012f;

            if (skylight != null)
            {
                skylight.color = day ? new Color(0.80f, 0.88f, 1.0f) : new Color(0.35f, 0.45f, 0.75f);
                skylight.intensity = day ? 1.05f : 0.25f;
            }
            if (floodlights != null)
                foreach (var l in floodlights)
                    if (l != null) l.intensity = day ? 0.8f : 1.45f;
            if (warningLights != null)
                foreach (var l in warningLights)
                    if (l != null) l.enabled = !day;

            foreach (var cam in FindObjectsOfType<Camera>(true))
                cam.backgroundColor = RenderSettings.fogColor;
        }
    }
}
