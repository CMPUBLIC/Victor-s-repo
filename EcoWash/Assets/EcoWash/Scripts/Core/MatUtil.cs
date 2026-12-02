using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Runtime material helper. Clones a Standard-shader template from Resources so the
    /// shader (and its emission variant) is guaranteed to be included in builds.
    /// </summary>
    public static class MatUtil
    {
        static Material _template;

        public static Material Standard(Color color, float metallic, float smoothness, Color? emission = null)
        {
            if (_template == null)
            {
                _template = Resources.Load<Material>("EcoWash/StandardTemplate");
                if (_template == null) _template = new Material(Shader.Find("Standard"));
            }
            var m = new Material(_template) { color = color };
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Glossiness", smoothness);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            return m;
        }
    }
}
