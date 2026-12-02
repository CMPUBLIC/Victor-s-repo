using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// The equipment held in the technician's hands (first-person view model).
    /// Builds one model per tool from primitives and animates bob, sway, equip swaps and
    /// tool-specific motion (spinning brush disc, glowing cutter blade, blower fan).
    /// </summary>
    public class ToolViewModel : MonoBehaviour
    {
        public FirstPersonController player;
        public Vector3 restPosition = new Vector3(0.22f, -0.19f, 0.42f);

        class Model
        {
            public GameObject root;
            public Transform nozzle;
            public Transform spinner;
            public Vector3 spinAxis = Vector3.forward;
            public float spinSpeed;
            public Material glow;
            public Color glowColor;
        }

        readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        Model _current;
        string _pendingId;
        float _equip = 1f;     // 0 = lowered, 1 = raised
        bool _lowering;
        bool _active;
        Vector3 _sway;
        float _bobT, _kick;

        Material _metal, _dark, _rubber, _steel, _white;

        public Transform Nozzle => _current != null ? _current.nozzle : transform;

        void Awake()
        {
            _metal = MatUtil.Standard(new Color(0.55f, 0.58f, 0.6f), 0.85f, 0.55f);
            _steel = MatUtil.Standard(new Color(0.75f, 0.77f, 0.8f), 0.9f, 0.75f);
            _dark = MatUtil.Standard(new Color(0.12f, 0.13f, 0.14f), 0.3f, 0.35f);
            _rubber = MatUtil.Standard(new Color(0.06f, 0.06f, 0.06f), 0f, 0.15f);
            _white = MatUtil.Standard(new Color(0.9f, 0.92f, 0.94f), 0f, 0.6f);
            BuildPressureWasher();
            BuildFoamLance();
            BuildRustConverter();
            BuildVineCutter();
            BuildAirBlower();
            foreach (var m in _models.Values) m.root.SetActive(false);
            transform.localPosition = restPosition;
            transform.localScale = Vector3.one * 0.8f;
        }

        public void Equip(ToolDefinition tool)
        {
            if (tool == null || !_models.ContainsKey(tool.toolId)) return;
            if (_current != null && _current == _models[tool.toolId] && !_lowering) return;
            _pendingId = tool.toolId;
            if (_current == null) { Swap(); _equip = 0f; }
            else _lowering = true;
        }

        public void SetActive(bool active) => _active = active;

        void Swap()
        {
            if (_current != null) _current.root.SetActive(false);
            _current = _models[_pendingId];
            _current.root.SetActive(true);
            _lowering = false;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            // equip transition
            if (_lowering)
            {
                _equip = Mathf.MoveTowards(_equip, 0f, dt * 6f);
                if (_equip <= 0f) Swap();
            }
            else _equip = Mathf.MoveTowards(_equip, 1f, dt * 4f);

            // bob + sway
            float speed = player != null ? player.Speed01 : 0f;
            _bobT += dt * Mathf.Lerp(1.2f, 11f, speed);
            Vector3 bob = new Vector3(Mathf.Cos(_bobT * 0.5f) * 0.012f, Mathf.Sin(_bobT) * 0.008f, 0f) * (0.3f + speed * 2f);
            Vector2 look = player != null ? player.LookDelta : Vector2.zero;
            _sway = Vector3.Lerp(_sway, new Vector3(-look.x, -look.y, 0f) * 0.006f, dt * 8f);
            _kick = _active ? Mathf.MoveTowards(_kick, 1f, dt * 8f) : Mathf.MoveTowards(_kick, 0f, dt * 5f);
            Vector3 shake = _active ? Random.insideUnitSphere * 0.003f : Vector3.zero;
            Vector3 lowered = new Vector3(0f, -0.35f, -0.1f) * (1f - Mathf.SmoothStep(0f, 1f, _equip));
            transform.localPosition = restPosition + bob + _sway + lowered + shake + new Vector3(0f, 0f, -0.025f * _kick);
            transform.localRotation = Quaternion.Euler(-_sway.y * 200f + (1f - _equip) * 25f, _sway.x * 200f, _sway.x * 120f);

            if (_current == null) return;
            if (_current.spinner != null)
                _current.spinner.Rotate(_current.spinAxis, _current.spinSpeed * (_active ? 1f : 0.05f) * dt, Space.Self);
            if (_current.glow != null)
            {
                float g = _active ? 1.6f + Mathf.Sin(Time.time * 30f) * 0.3f : 0.35f;
                _current.glow.SetColor("_EmissionColor", _current.glowColor * g);
            }
        }

        // ------------------------------------------------------------------ builders
        Model NewModel(string id)
        {
            var root = new GameObject("VM_" + id);
            root.transform.SetParent(transform, false);
            var m = new Model { root = root };
            _models[id] = m;
            return m;
        }

        Transform Part(Model m, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent != null ? parent : m.root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        Transform MakeNozzle(Model m, Vector3 pos)
        {
            var t = new GameObject("Nozzle").transform;
            t.SetParent(m.root.transform, false);
            t.localPosition = pos;
            return t;
        }

        // Spray gun body shared by the water tools
        void Gun(Model m, Material body)
        {
            Part(m, PrimitiveType.Cube, new Vector3(0, 0, 0), Vector3.zero, new Vector3(0.055f, 0.09f, 0.2f), body);
            Part(m, PrimitiveType.Cube, new Vector3(0, -0.085f, -0.06f), new Vector3(18, 0, 0), new Vector3(0.045f, 0.13f, 0.05f), _rubber);
            Part(m, PrimitiveType.Cube, new Vector3(0, -0.055f, 0.0f), new Vector3(-10, 0, 0), new Vector3(0.015f, 0.05f, 0.02f), _dark);
            Part(m, PrimitiveType.Cube, new Vector3(0, -0.035f, 0.01f), Vector3.zero, new Vector3(0.05f, 0.012f, 0.09f), _dark);
            // hose back to the cart
            Part(m, PrimitiveType.Cylinder, new Vector3(0, -0.16f, -0.12f), new Vector3(35, 0, 0), new Vector3(0.025f, 0.12f, 0.025f), _rubber);
        }

        void BuildPressureWasher()
        {
            var m = NewModel("pressure");
            var body = MatUtil.Standard(new Color(0.95f, 0.75f, 0.1f), 0.1f, 0.5f);
            Gun(m, body);
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0.01f, 0.38f), new Vector3(90, 0, 0), new Vector3(0.016f, 0.28f, 0.016f), _steel);
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0.01f, 0.16f), new Vector3(90, 0, 0), new Vector3(0.03f, 0.04f, 0.03f), _dark);
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0.01f, 0.67f), new Vector3(90, 0, 0), new Vector3(0.028f, 0.025f, 0.028f), _dark);
            Part(m, PrimitiveType.Cube, new Vector3(0, -0.02f, 0.45f), Vector3.zero, new Vector3(0.03f, 0.05f, 0.06f), _rubber); // fore grip
            m.nozzle = MakeNozzle(m, new Vector3(0, 0.01f, 0.7f));
        }

        void BuildFoamLance()
        {
            var m = NewModel("foam");
            var body = MatUtil.Standard(new Color(0.15f, 0.5f, 0.85f), 0.1f, 0.5f);
            Gun(m, body);
            Part(m, PrimitiveType.Cylinder, new Vector3(0, -0.09f, 0.15f), Vector3.zero, new Vector3(0.09f, 0.07f, 0.09f), _white); // foam bottle
            Part(m, PrimitiveType.Cylinder, new Vector3(0, -0.02f, 0.15f), Vector3.zero, new Vector3(0.05f, 0.012f, 0.05f), _dark);
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0.01f, 0.28f), new Vector3(90, 0, 0), new Vector3(0.05f, 0.08f, 0.05f), _metal); // cannon
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0.01f, 0.4f), new Vector3(90, 0, 0), new Vector3(0.07f, 0.035f, 0.07f), _dark);
            Part(m, PrimitiveType.Cylinder, new Vector3(0.04f, 0.05f, 0.25f), new Vector3(0, 0, 0), new Vector3(0.02f, 0.02f, 0.02f), body); // dial
            m.nozzle = MakeNozzle(m, new Vector3(0, 0.01f, 0.45f));
        }

        void BuildRustConverter()
        {
            var m = NewModel("rust");
            var body = MatUtil.Standard(new Color(0.9f, 0.38f, 0.1f), 0.1f, 0.45f);
            // angle-grinder style wire-brush tool with a converter-gel reservoir
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0, 0.06f), new Vector3(90, 0, 0), new Vector3(0.07f, 0.13f, 0.07f), body);
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0, -0.1f), new Vector3(90, 0, 0), new Vector3(0.06f, 0.05f, 0.06f), _rubber);
            Part(m, PrimitiveType.Cube, new Vector3(0, 0.0f, 0.22f), Vector3.zero, new Vector3(0.08f, 0.06f, 0.07f), _dark);   // gear head
            Part(m, PrimitiveType.Cylinder, new Vector3(-0.1f, 0.0f, 0.18f), new Vector3(0, 0, 90), new Vector3(0.025f, 0.07f, 0.025f), _rubber); // side handle
            var guard = Part(m, PrimitiveType.Cylinder, new Vector3(0, 0.03f, 0.3f), new Vector3(0, 0, 0), new Vector3(0.17f, 0.005f, 0.17f), _metal);
            guard.localScale = new Vector3(0.17f, 0.004f, 0.17f);
            var disc = new GameObject("Disc").transform;
            disc.SetParent(m.root.transform, false);
            disc.localPosition = new Vector3(0, -0.005f, 0.3f);
            Part(m, PrimitiveType.Cylinder, Vector3.zero, Vector3.zero, new Vector3(0.14f, 0.012f, 0.14f), _dark, disc);
            for (int i = 0; i < 12; i++)   // wire bristle tufts
            {
                float a = i * Mathf.PI * 2f / 12f;
                Part(m, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * 0.06f, -0.012f, Mathf.Sin(a) * 0.06f), new Vector3(0, -a * Mathf.Rad2Deg, 0),
                     new Vector3(0.028f, 0.02f, 0.008f), _steel, disc);
            }
            Part(m, PrimitiveType.Cylinder, new Vector3(0.05f, 0.06f, 0.0f), Vector3.zero, new Vector3(0.04f, 0.035f, 0.04f), _white); // gel bottle
            m.spinner = disc;
            m.spinAxis = Vector3.up;
            m.spinSpeed = 2400f;
            m.nozzle = MakeNozzle(m, new Vector3(0, -0.03f, 0.3f));
        }

        void BuildVineCutter()
        {
            var m = NewModel("cutter");
            var body = MatUtil.Standard(new Color(0.25f, 0.6f, 0.2f), 0.1f, 0.45f);
            Part(m, PrimitiveType.Cube, new Vector3(0, 0, 0), Vector3.zero, new Vector3(0.07f, 0.1f, 0.22f), body);           // power unit
            Part(m, PrimitiveType.Cube, new Vector3(0, 0.07f, -0.02f), Vector3.zero, new Vector3(0.03f, 0.03f, 0.16f), _rubber); // top handle
            Part(m, PrimitiveType.Cube, new Vector3(0, -0.08f, -0.06f), new Vector3(15, 0, 0), new Vector3(0.04f, 0.11f, 0.045f), _rubber);
            Part(m, PrimitiveType.Cube, new Vector3(0, 0, 0.36f), Vector3.zero, new Vector3(0.012f, 0.07f, 0.34f), _steel);    // blade bar
            var glow = MatUtil.Standard(new Color(1f, 0.4f, 0.1f), 0f, 0.3f, new Color(1f, 0.35f, 0.05f));
            Part(m, PrimitiveType.Cube, new Vector3(0, -0.038f, 0.37f), Vector3.zero, new Vector3(0.014f, 0.01f, 0.32f), glow); // heated edge
            Part(m, PrimitiveType.Cube, new Vector3(0, 0.038f, 0.37f), Vector3.zero, new Vector3(0.014f, 0.006f, 0.32f), _dark);
            for (int i = 0; i < 3; i++)
                Part(m, PrimitiveType.Cube, new Vector3(0.0f, 0.0f, 0.12f + i * 0.02f), Vector3.zero, new Vector3(0.08f, 0.11f, 0.006f), _dark); // heat fins
            m.glow = glow;
            m.glowColor = new Color(1f, 0.35f, 0.05f);
            m.nozzle = MakeNozzle(m, new Vector3(0, -0.03f, 0.5f));
        }

        void BuildAirBlower()
        {
            var m = NewModel("air");
            var body = MatUtil.Standard(new Color(0.75f, 0.72f, 0.6f), 0.1f, 0.5f);
            Part(m, PrimitiveType.Cylinder, new Vector3(0, 0, 0), new Vector3(0, 0, 90), new Vector3(0.14f, 0.04f, 0.14f), body);   // fan housing
            var fan = new GameObject("Fan").transform;
            fan.SetParent(m.root.transform, false);
            fan.localPosition = new Vector3(-0.045f, 0, 0);
            fan.localEulerAngles = new Vector3(0, 0, 90);
            for (int i = 0; i < 5; i++)
                Part(m, PrimitiveType.Cube, Vector3.zero, new Vector3(0, i * 72f, 0), new Vector3(0.12f, 0.004f, 0.025f), _dark, fan);
            Part(m, PrimitiveType.Cylinder, new Vector3(-0.05f, 0, 0), new Vector3(0, 0, 90), new Vector3(0.13f, 0.003f, 0.13f), _metal); // grille
            Part(m, PrimitiveType.Cube, new Vector3(0, 0.09f, -0.02f), Vector3.zero, new Vector3(0.035f, 0.03f, 0.14f), _rubber); // handle
            Part(m, PrimitiveType.Cylinder, new Vector3(0.0f, -0.01f, 0.3f), new Vector3(90, 0, 0), new Vector3(0.05f, 0.22f, 0.05f), body); // tube
            Part(m, PrimitiveType.Cylinder, new Vector3(0.0f, -0.01f, 0.55f), new Vector3(90, 0, 0), new Vector3(0.065f, 0.03f, 0.065f), _dark); // flared tip
            m.spinner = fan;
            m.spinAxis = Vector3.up;
            m.spinSpeed = 3000f;
            m.nozzle = MakeNozzle(m, new Vector3(0, -0.01f, 0.58f));
        }
    }
}
