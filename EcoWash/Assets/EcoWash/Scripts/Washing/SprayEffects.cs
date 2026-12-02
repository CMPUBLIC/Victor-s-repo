using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Runtime-built particle + audio feedback for a cleaning tool: a stream from the nozzle
    /// to the surface, and an impact burst that shows what is coming off (water splash,
    /// foam, rust flakes, cut leaves, dust).
    /// </summary>
    public class SprayEffects : MonoBehaviour
    {
        ParticleSystem _stream, _impact;
        AudioSource _audio;
        AudioLowPassFilter _lowpass;
        float _volume;
        static Texture2D _softTex;
        static AudioClip _noise;

        public float scale = 1f;   // world scale of the effect (machine toolScale)

        void Awake()
        {
            _stream = MakeSystem("Stream", 0.15f);
            _impact = MakeSystem("Impact", 1f);
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.clip = NoiseClip();
            _audio.loop = true;
            _audio.playOnAwake = false;
            _audio.volume = 0f;
            _audio.spatialBlend = 0f;
            _lowpass = gameObject.AddComponent<AudioLowPassFilter>();
        }

        ParticleSystem MakeSystem(string n, float gravity)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 4000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            var tmpl = Resources.Load<Material>("EcoWash/SprayParticle");
            r.sharedMaterial = tmpl != null ? tmpl : new Material(Shader.Find("Legacy Shaders/Particles/Alpha Blended"));
            if (r.sharedMaterial.mainTexture == null) r.sharedMaterial.mainTexture = SoftTexture();
            ps.Play();
            return ps;
        }

        /// <summary>Emit one frame of effect.</summary>
        public void Spray(Vector3 nozzle, Vector3 target, Vector3 normal, bool hitSurface, SprayStyle style,
                          Color grimeColor, float dt)
        {
            Vector3 dir = target - nozzle;
            float dist = dir.magnitude;
            dir /= Mathf.Max(0.001f, dist);
            float s = scale;

            // stream
            int streamCount = style == SprayStyle.Brush || style == SprayStyle.Cutter ? 0 : Mathf.CeilToInt(220f * dt);
            Color streamColor = style == SprayStyle.Foam ? new Color(0.95f, 0.97f, 1f, 0.7f)
                              : style == SprayStyle.Air ? new Color(0.85f, 0.9f, 1f, 0.12f)
                              : new Color(0.7f, 0.88f, 1f, 0.55f);
            float speed = Mathf.Max(12f, dist / 0.35f);
            for (int i = 0; i < streamCount; i++)
            {
                var ep = new ParticleSystem.EmitParams
                {
                    position = nozzle + Random.insideUnitSphere * 0.03f * s,
                    velocity = (dir + Random.insideUnitSphere * (style == SprayStyle.Air ? 0.08f : 0.025f)) * speed,
                    startLifetime = dist / speed * Random.Range(0.9f, 1.05f),
                    startSize = (style == SprayStyle.Foam ? 0.25f : style == SprayStyle.Air ? 0.5f : 0.08f) * Mathf.Sqrt(s) * Random.Range(0.6f, 1.3f),
                    startColor = streamColor
                };
                _stream.Emit(ep, 1);
            }

            // impact
            if (hitSurface)
            {
                int n = Mathf.CeilToInt(160f * dt);
                for (int i = 0; i < n; i++)
                {
                    Vector3 bounce = (normal + Random.insideUnitSphere * 0.9f).normalized;
                    Color c; float size, spd, life;
                    switch (style)
                    {
                        case SprayStyle.Foam:
                            c = Color.Lerp(Color.white, grimeColor, Random.value * 0.4f); c.a = 0.85f;
                            size = 0.3f; spd = 0.6f; life = 1.4f; break;
                        case SprayStyle.Brush:
                            c = Random.value < 0.35f ? new Color(1f, 0.75f, 0.3f, 1f) : grimeColor;
                            size = 0.06f; spd = 4f; life = 0.9f; break;
                        case SprayStyle.Cutter:
                            c = Random.value < 0.25f ? new Color(1f, 0.55f, 0.15f, 1f) : grimeColor;
                            size = 0.11f; spd = 3f; life = 1.4f; break;
                        case SprayStyle.Air:
                            c = grimeColor; c.a = 0.35f;
                            size = 0.6f; spd = 2.2f; life = 1.6f; break;
                        default:
                            c = Color.Lerp(new Color(0.75f, 0.88f, 1f), grimeColor, Random.value * 0.7f); c.a = 0.7f;
                            size = 0.12f; spd = 3.5f; life = 0.8f; break;
                    }
                    var ep = new ParticleSystem.EmitParams
                    {
                        position = target + normal * 0.05f * s,
                        velocity = bounce * spd * Mathf.Sqrt(s) * Random.Range(0.4f, 1.2f),
                        startLifetime = life * Random.Range(0.6f, 1.2f),
                        startSize = size * Mathf.Sqrt(s) * Random.Range(0.5f, 1.4f),
                        startColor = c
                    };
                    _impact.Emit(ep, 1);
                }
            }

            // audio
            _volume = Mathf.MoveTowards(_volume, style == SprayStyle.Air ? 0.35f : 0.5f, dt * 4f);
            switch (style)
            {
                case SprayStyle.Water: _audio.pitch = 1.0f; _lowpass.cutoffFrequency = 5200; break;
                case SprayStyle.Foam: _audio.pitch = 0.8f; _lowpass.cutoffFrequency = 1800; break;
                case SprayStyle.Brush: _audio.pitch = 1.5f; _lowpass.cutoffFrequency = 7000; break;
                case SprayStyle.Cutter: _audio.pitch = 0.6f; _lowpass.cutoffFrequency = 900; break;
                default: _audio.pitch = 0.7f; _lowpass.cutoffFrequency = 2600; break;
            }
            if (!_audio.isPlaying) _audio.Play();
            _audio.volume = _volume;
        }

        public void Idle(float dt)
        {
            _volume = Mathf.MoveTowards(_volume, 0f, dt * 3f);
            _audio.volume = _volume;
            if (_volume <= 0f && _audio.isPlaying) _audio.Stop();
        }

        static Texture2D SoftTexture()
        {
            if (_softTex != null) return _softTex;
            const int s = 64;
            _softTex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                float a = Mathf.Clamp01(1f - d);
                _softTex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
            _softTex.Apply();
            return _softTex;
        }

        static AudioClip NoiseClip()
        {
            if (_noise != null) return _noise;
            int rate = 44100, len = rate * 2;
            var data = new float[len];
            var rng = new System.Random(7);
            float b = 0;
            for (int i = 0; i < len; i++)
            {
                float white = (float)(rng.NextDouble() * 2 - 1);
                b = b * 0.6f + white * 0.4f;
                data[i] = b * 0.5f;
            }
            // crossfade the ends so the loop is seamless
            int fade = 2000;
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                data[i] = data[i] * t + data[len - fade + i] * (1 - t);
            }
            var loop = new float[len - fade];
            System.Array.Copy(data, loop, loop.Length);
            _noise = AudioClip.Create("SprayNoise", loop.Length, 1, rate, false);
            _noise.SetData(loop, 0);
            return _noise;
        }
    }
}
