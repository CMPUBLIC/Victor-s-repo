using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Hired help: a hovering maintenance drone that picks dirty spots and cleans them with the
    /// contract's recommended (low-impact) tool, drawing only from the reclaimed-water tank.
    /// </summary>
    public class AssistantDrone : MonoBehaviour
    {
        const float PowerShare = 0.3f;

        GrimeSurface _surface;
        ToolDefinition _tool;
        ToolController _meter;
        JobSession _session;
        SprayEffects _fx;
        float _scale;
        Vector3 _target, _normal, _velocity;
        float _retarget, _bob;
        Transform _rotorA, _rotorB;

        public static AssistantDrone Spawn(Transform parent, GrimeSurface surface, ToolDefinition tool,
                                           ToolController meter, JobSession session, int index)
        {
            var go = new GameObject("AssistantDrone_" + index);
            go.transform.SetParent(parent, false);
            var d = go.AddComponent<AssistantDrone>();
            d._surface = surface;
            d._tool = tool;
            d._meter = meter;
            d._session = session;
            d._scale = session.Machine.toolScale;
            d._bob = index * 1.7f;
            d.BuildBody();
            d._fx = go.AddComponent<SprayEffects>();
            d._fx.scale = d._scale * 0.6f;
            var b = surface.Renderer.bounds;
            go.transform.position = b.center + new Vector3(index == 0 ? b.extents.x : -b.extents.x, b.extents.y, 0) * 1.2f;
            return d;
        }

        void BuildBody()
        {
            float s = Mathf.Max(0.25f, _scale * 0.7f);
            var mat = new Material(Shader.Find("Standard"));
            mat.color = new Color(0.85f, 0.88f, 0.9f);
            mat.SetFloat("_Metallic", 0.4f);
            mat.SetFloat("_Glossiness", 0.6f);
            var accent = new Material(Shader.Find("Standard"));
            accent.color = new Color(0.1f, 0.6f, 0.35f);
            accent.EnableKeyword("_EMISSION");
            accent.SetColor("_EmissionColor", new Color(0.1f, 0.9f, 0.5f) * 1.5f);

            Part(PrimitiveType.Sphere, Vector3.zero, new Vector3(0.6f, 0.35f, 0.6f) * s, mat);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.02f, 0) * s, new Vector3(0.75f, 0.03f, 0.75f) * s, accent);
            Part(PrimitiveType.Cube, new Vector3(0, -0.2f, 0.18f) * s, new Vector3(0.08f, 0.08f, 0.35f) * s, mat); // nozzle
            for (int i = 0; i < 2; i++)
            {
                float x = (i == 0 ? -0.55f : 0.55f) * s;
                Part(PrimitiveType.Cube, new Vector3(x * 0.5f, 0, 0), new Vector3(0.5f, 0.05f, 0.08f) * s, mat);
                var rotor = Part(PrimitiveType.Cylinder, new Vector3(x, 0.08f * s, 0), new Vector3(0.5f, 0.01f, 0.5f) * s, accent);
                if (i == 0) _rotorA = rotor; else _rotorB = rotor;
            }
        }

        Transform Part(PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(transform, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            p.GetComponent<Renderer>().sharedMaterial = mat;
            return p.transform;
        }

        void Update()
        {
            if (_surface == null || _session == null) return;
            float dt = Time.deltaTime;
            _retarget -= dt;
            if (_retarget <= 0f)
            {
                if (!_surface.TryGetDirtyPoint(out _target, out _normal))
                {
                    _fx.Idle(dt);
                    return;
                }
                _retarget = Random.Range(2.5f, 4.5f);
            }

            float hover = 1.8f * Mathf.Max(0.4f, _scale);
            Vector3 want = _target + _normal * hover + Vector3.up * Mathf.Sin(Time.time * 2f + _bob) * 0.1f * _scale;
            want.y = Mathf.Max(want.y, 0.4f * _scale + 0.3f);
            transform.position = Vector3.SmoothDamp(transform.position, want, ref _velocity, 0.8f, 6f * Mathf.Max(0.5f, _scale));
            Vector3 look = _target - transform.position;
            if (look.sqrMagnitude > 1e-4f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), dt * 4f);
            if (_rotorA) _rotorA.Rotate(0, 1500f * dt, 0);
            if (_rotorB) _rotorB.Rotate(0, -1500f * dt, 0);

            bool inPosition = (transform.position - want).magnitude < hover * 0.6f;
            if (inPosition)
            {
                float radius = _tool.radius * _scale * 0.7f;
                float power = _tool.power * _tool.Effectiveness(_surface.Grime) * PowerShare;
                _surface.Clean(_target, -_normal, radius, power * dt);
                _meter.Meter(_tool, _scale * 0.6f, dt, out _, forceRecycled: true);
                _fx.Spray(transform.position, _target, _normal, true, _tool.style, GrimeInfo.UiColor(_surface.Grime), dt);
            }
            else
            {
                _fx.Idle(dt);
            }
        }
    }
}
