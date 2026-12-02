using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    public enum GameState { Title, JobBoard, Washing, Results, Shop, Community }

    /// <summary>Owns the career loop: job board -> restoration -> results -> upgrades.</summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Content")]
        public GameDatabase database;

        [Header("Scene")]
        public Transform bayAnchor;
        public OrbitCamera orbitCamera;
        public ToolController tools;
        public ShiftLighting lighting;
        public GameUI ui;
        public FirstPersonController player;
        public Material scaffoldMaterial;

        public GameState State { get; private set; }
        public PlayerProfile Profile { get; private set; }
        public JobSession Session { get; private set; }
        public GrimeSurface Surface { get; private set; }
        public JobResult LastResult { get; private set; }
        public JobOptions PendingOptions { get; } = new JobOptions();

        GameObject _machine;
        ScaffoldBuilder _scaffold;
        public ScaffoldBuilder Scaffold => _scaffold;
        readonly List<AssistantDrone> _drones = new List<AssistantDrone>();

        void Awake()
        {
            Instance = this;
            Profile = PlayerProfile.Load();
            if (database.machines.Count > 0) PendingOptions.machine = database.machines[0];
        }

        void Start()
        {
            lighting.Apply(Shift.OffPeak);
            ui.Build(this);
            GoToTitle();
        }

        void Update()
        {
            if (State == GameState.Washing)
            {
                if (Input.GetKeyDown(KeyCode.F) && CanCertify) Certify();
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) ui.TogglePause();
                // clicking back into the game view re-captures the mouse
                if (Cursor.lockState != CursorLockMode.Locked && !ui.OverlayOpen && Input.GetMouseButtonDown(0)) LockCursor(true);
            }
        }

        // ------------------------------------------------------------------ navigation
        public void GoToTitle()
        {
            SetFirstPerson(false);
            State = GameState.Title;
            if (_machine == null) ShowcaseMachine(database.machines[Random.Range(0, database.machines.Count)]);
            orbitCamera.inputEnabled = false;
            orbitCamera.autoSpin = true;
            ui.ShowTitle();
        }

        public void GoToJobBoard()
        {
            SetFirstPerson(false);
            State = GameState.JobBoard;
            orbitCamera.inputEnabled = false;
            orbitCamera.autoSpin = true;
            if (PendingOptions.machine != null && (Surface == null || Session != null)) ShowcaseMachine(PendingOptions.machine);
            lighting.Apply(PendingOptions.shift);
            ui.ShowJobBoard();
        }

        public void GoToShop() { State = GameState.Shop; ui.ShowShop(); }
        public void GoToCommunity() { State = GameState.Community; ui.ShowCommunity(); }

        public void SelectContract(MachineDefinition m)
        {
            PendingOptions.machine = m;
            ShowcaseMachine(m);
        }

        public void SetShift(Shift s)
        {
            PendingOptions.shift = s;
            lighting.Apply(s);
        }

        // ------------------------------------------------------------------ jobs
        int Thickness(MachineDefinition m, out float thickness)
        {
            var rec = Profile.Record(m.machineId);
            thickness = m.grimeThickness * (1f + 0.08f * Mathf.Min(rec.timesRestored, 5));
            return rec.timesRestored * 7919 + m.machineId.GetHashCode();
        }

        /// <summary>Puts a dirty machine on display (title screen / job board preview).</summary>
        void ShowcaseMachine(MachineDefinition m)
        {
            int seed = Thickness(m, out float thick);
            SpawnMachine(m, thick, seed);
            Session = null;
        }

        void SpawnMachine(MachineDefinition m, float thickness, int seed)
        {
            ClearMachine();
            _machine = Instantiate(m.modelPrefab, bayAnchor);
            _machine.name = m.displayName;
            _machine.transform.localRotation = Quaternion.Euler(m.modelEuler);
            _machine.transform.localPosition = Vector3.zero;

            var mf = _machine.GetComponentInChildren<MeshFilter>();
            Surface = mf.gameObject.AddComponent<GrimeSurface>();
            float maxRadius = 0f;
            foreach (var t in database.tools) maxRadius = Mathf.Max(maxRadius, t.radius);
            Surface.Init(m.grime, m.maskResolution, thickness, maxRadius * m.toolScale, seed);

            // stand it on the bay floor, centred
            var b = Surface.Renderer.bounds;
            Vector3 offset = bayAnchor.position - new Vector3(b.center.x, b.min.y, b.center.z);
            _machine.transform.position += offset;
            Physics.SyncTransforms();
            _scaffold = ScaffoldBuilder.Build(Surface, scaffoldMaterial, bayAnchor);
            orbitCamera.Frame(Surface.Renderer.bounds, snap: State == GameState.Title);
        }

        void ClearMachine()
        {
            foreach (var d in _drones) if (d != null) Destroy(d.gameObject);
            _drones.Clear();
            if (_machine != null) Destroy(_machine);
            if (_scaffold != null) Destroy(_scaffold.gameObject);
            _machine = null;
            _scaffold = null;
            Surface = null;
        }

        public void StartJob()
        {
            var m = PendingOptions.machine;
            int seed = Thickness(m, out float thick);
            State = GameState.Washing;
            SetFirstPerson(false);
            SpawnMachine(m, thick, seed);
            // only grime you can actually reach from the floor or the scaffold counts toward progress
            float reach = 0f;
            foreach (var t in database.tools)
                if (t.Effectiveness(m.grime) >= 0.55f) reach = Mathf.Max(reach, t.Reach(m.toolScale));
            Surface.CullOutOfReach(_scaffold.Eyes, reach);
            var opts = new JobOptions
            {
                machine = m,
                shift = PendingOptions.shift,
                chemical = PendingOptions.chemical,
                tier = PendingOptions.tier
            };
            Session = new JobSession(opts, database.economy, Surface, database.tools[0]);
            tools.Begin(database, Profile, Session, Surface);
            lighting.Apply(opts.shift);

            var helperTool = m.recommendedTool != null ? m.recommendedTool : database.tools[0];
            if (Profile.Owns(UpgradeEffect.AssistantDrone, database))
                _drones.Add(AssistantDrone.Spawn(transform, Surface, helperTool, tools, Session, 0));
            if (Profile.Owns(UpgradeEffect.SecondDrone, database))
                _drones.Add(AssistantDrone.Spawn(transform, Surface, helperTool, tools, Session, 1));

            // the technician walks in from the front of the bay
            var mb = Surface.Renderer.bounds;
            Vector3 spawn = new Vector3(mb.center.x, bayAnchor.position.y + 0.05f, mb.min.z - 5.5f);
            SetFirstPerson(true);
            player.Teleport(spawn, 0f);
            player.LookAt(new Vector3(mb.center.x, Mathf.Min(mb.center.y, 3f), mb.center.z));
            tools.Select(tools.Current);   // the view model wakes with the player; equip now
            ui.ShowHud();
            if (!Profile.seenTutorial)
            {
                ui.ShowHowTo();
                Profile.seenTutorial = true;
                Profile.Save();
            }
        }

        public bool CanCertify => Session != null && Session.cleanFraction >= Session.cleanTarget;

        public void Certify() => FinishJob(true);
        public void Abandon() => FinishJob(false);

        void FinishJob(bool certified)
        {
            if (Session == null) return;
            Time.timeScale = 1f;
            tools.End();
            foreach (var d in _drones) if (d != null) Destroy(d.gameObject);
            _drones.Clear();

            SetFirstPerson(false);
            var r = EcoScoring.Evaluate(Session, Profile, database, certified);
            Profile.credits += certified ? r.Net : -(r.waterCost + r.energyCost + r.chemicalCost);
            Profile.totalFreshLiters += Session.freshLiters;
            Profile.totalRecycledLiters += Session.recycledLiters;
            if (certified)
            {
                Profile.jobsCompleted++;
                Profile.totalLitersSaved += r.litersSaved;
                Profile.ecoReputation = Profile.jobsCompleted == 1 ? r.ecoScore
                    : Mathf.Lerp(Profile.ecoReputation, r.ecoScore, 0.3f);
                var rec = Profile.Record(Session.Machine.machineId);
                rec.timesRestored++;
                if (r.ecoScore > rec.bestEcoScore)
                {
                    rec.bestEcoScore = r.ecoScore;
                    rec.bestGrade = r.grade;
                }
                r.communityReward = CommunityChallenge.Contribute(Profile, r.litersSaved, database.economy.communityGoalLiters);
            }
            Profile.Save();
            LastResult = r;
            orbitCamera.inputEnabled = false;
            orbitCamera.autoSpin = true;
            State = GameState.Results;
            ui.ShowResults(r, Session);
        }

        // ------------------------------------------------------------------ first person
        /// <summary>Switches between the menu orbit camera and the walking technician.</summary>
        void SetFirstPerson(bool on)
        {
            if (player == null) return;
            player.gameObject.SetActive(on);
            player.inputEnabled = on;
            orbitCamera.gameObject.SetActive(!on);
            orbitCamera.inputEnabled = false;
            orbitCamera.autoSpin = !on;
            tools.cam = on ? player.cam : orbitCamera.GetComponent<Camera>();
            LockCursor(on);
            lighting.Apply(Session != null ? Session.options.shift : PendingOptions.shift);
        }

        public void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // ------------------------------------------------------------------ upgrades
        public bool CanBuy(UpgradeDefinition u) =>
            !Profile.Owns(u.upgradeId) && Profile.credits >= u.cost &&
            (u.requires == null || Profile.Owns(u.requires.upgradeId));

        public void Buy(UpgradeDefinition u)
        {
            if (!CanBuy(u)) return;
            Profile.credits -= u.cost;
            Profile.ownedUpgrades.Add(u.upgradeId);
            Profile.Save();
        }

        public void ResetCareer()
        {
            PlayerProfile.Reset();
            Profile = PlayerProfile.Load();
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
