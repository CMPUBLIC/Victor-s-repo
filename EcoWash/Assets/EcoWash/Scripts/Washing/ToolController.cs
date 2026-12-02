using UnityEngine;

namespace EcoWash
{
    public enum AimState { Nothing, InReach, OutOfReach }

    /// <summary>
    /// The technician's equipment: switches the equipped tool, aims from the crosshair,
    /// cleans the machine within the tool's reach and meters every litre, kWh and chemical
    /// unit into the JobSession.
    /// </summary>
    public class ToolController : MonoBehaviour
    {
        public Camera cam;
        public SprayEffects effects;
        public ToolViewModel viewModel;

        public ToolDefinition Current { get; private set; }
        public bool Spraying { get; private set; }
        public bool AimingAtMachine => Aim == AimState.InReach;
        public AimState Aim { get; private set; }
        public float FreshRate { get; private set; }     // L/s right now, for the HUD
        public float CurrentReach { get; private set; }

        GameDatabase _db;
        PlayerProfile _profile;
        JobSession _session;
        GrimeSurface _surface;
        float _wetness, _scan;

        public void Begin(GameDatabase db, PlayerProfile profile, JobSession session, GrimeSurface surface)
        {
            _db = db;
            _profile = profile;
            _session = session;
            _surface = surface;
            effects.scale = Mathf.Max(0.4f, session.Machine.toolScale);
            if (Current == null && db.tools.Count > 0) Current = db.tools[0];
            if (viewModel != null) viewModel.Equip(Current);
        }

        public void End()
        {
            if (_surface != null) _surface.SetBrush(Vector3.zero, 0.1f, Color.clear, false);
            _session = null;
            _surface = null;
            Spraying = false;
            Aim = AimState.Nothing;
            if (viewModel != null) viewModel.SetActive(false);
        }

        public void Select(ToolDefinition tool)
        {
            if (tool == null) return;
            Current = tool;
            if (viewModel != null) viewModel.Equip(tool);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (_session == null || _surface == null || Time.timeScale == 0f)
            {
                Spraying = false;
                effects.Idle(Time.unscaledDeltaTime);
                if (viewModel != null) viewModel.SetActive(false);
                return;
            }

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (locked)
            {
                foreach (var t in _db.tools)
                    if (t != null && Input.GetKeyDown(t.hotkey)) Select(t);
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f)
                {
                    int i = _db.tools.IndexOf(Current);
                    Select(_db.tools[(i + (wheel < 0 ? 1 : _db.tools.Count - 1)) % _db.tools.Count]);
                }
            }

            var m = _session.Machine;
            float s = m.toolScale;
            float radius = Current.radius * s;
            CurrentReach = Current.Reach(s);
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            bool hitMachine = Physics.Raycast(ray, out RaycastHit hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                              hit.collider.GetComponentInParent<GrimeSurface>() == _surface;
            Aim = !hitMachine ? AimState.Nothing : hit.distance <= CurrentReach ? AimState.InReach : AimState.OutOfReach;
            bool showRing = hitMachine && hit.distance <= CurrentReach * 1.6f;
            _surface.SetBrush(hitMachine ? hit.point : Vector3.zero, radius,
                              Aim == AimState.InReach ? Current.uiColor : new Color(1f, 0.25f, 0.2f), showRing);

            Spraying = locked && Input.GetMouseButton(0);
            if (viewModel != null) viewModel.SetActive(Spraying);
            FreshRate = 0f;
            if (Spraying)
            {
                Meter(Current, s, dt, out float fresh);
                FreshRate = fresh / Mathf.Max(dt, 1e-5f);
                _session.AddToolTime(Current, dt);

                if (Aim == AimState.InReach)
                {
                    float power = Current.power * Current.Effectiveness(_surface.Grime);
                    if (Current.UsesChemical && _session.options.chemical == Chemical.Solvent)
                        power *= _db.economy.solventPowerMultiplier;
                    if (Current.UsesWater && _profile.Owns(UpgradeEffect.LowFlowNozzle, _db))
                        power *= _db.economy.lowFlowPowerMultiplier;
                    _surface.Clean(hit.point, ray.direction, radius, power * dt);
                }

                Vector3 nozzle = viewModel != null ? viewModel.Nozzle.position : cam.transform.TransformPoint(new Vector3(0.3f, -0.3f, 0.8f));
                Vector3 target = Aim == AimState.InReach ? hit.point : ray.GetPoint(Mathf.Min(CurrentReach, hitMachine ? hit.distance : CurrentReach));
                effects.Spray(nozzle, target, Aim == AimState.InReach ? hit.normal : -ray.direction, Aim == AimState.InReach,
                              Current.style, GrimeInfo.UiColor(_surface.Grime), dt);
                if (Current.UsesWater) _wetness = Mathf.Min(1f, _wetness + dt * 0.5f);
            }
            else
            {
                effects.Idle(dt);
            }
            if (locked && Input.GetKeyDown(KeyCode.Tab)) _scan = 2.5f;
            _scan = Mathf.Max(0f, _scan - dt);
            _surface.SetScan(Mathf.Clamp01(_scan));
            _wetness = Mathf.Max(0f, _wetness - dt * 0.05f);
            _surface.SetWetness(_wetness);
            _session.cleanFraction = _surface.CleanFraction;
            _session.elapsed += dt;
        }

        /// <summary>Accounts for water, energy and chemicals used by a tool this frame.</summary>
        public void Meter(ToolDefinition tool, float toolScale, float dt, out float freshUsed, bool forceRecycled = false)
        {
            var e = _db.economy;
            float s2 = toolScale * toolScale;
            float water = tool.waterLitersPerSecond * s2 * dt;
            if (tool.UsesWater && _profile.Owns(UpgradeEffect.LowFlowNozzle, _db)) water *= e.lowFlowWaterMultiplier;

            float recycledShare = forceRecycled ? 1f : _profile.Owns(UpgradeEffect.WaterReclaimer, _db) ? e.reclaimerRecycleShare : 0f;
            float recycled = water * recycledShare;
            float fresh = water - recycled;
            if (_profile.Owns(UpgradeEffect.RainCistern, _db))
            {
                float rain = fresh * e.cisternShare;
                fresh -= rain;
                recycled += rain;
            }
            _session.freshLiters += fresh;
            _session.recycledLiters += recycled;
            _session.energyKwh += tool.energyKwhPerSecond * s2 * dt;
            float chem = tool.chemicalPerSecond * s2 * dt;
            _session.chemicalUnits += chem;
            if (_session.options.chemical == Chemical.Solvent) _session.solventUnits += chem;
            freshUsed = fresh;
        }
    }
}
