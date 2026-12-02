using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EcoWash
{
    /// <summary>All screens, built from code so the scene stays simple to read.</summary>
    public class GameUI : MonoBehaviour
    {
        GameManager _gm;
        Canvas _canvas;
        RectTransform _root;
        RectTransform _screen;          // current full screen (rebuilt per show)
        RectTransform _overlay;         // pause / how-to

        // HUD refs
        Text _hudTitle, _hudClean, _hudStats, _hudEco, _hudTool, _hudTip;
        RectTransform _hudCleanFill, _hudTargetMarker;
        Image _hudCleanFillImg;
        Button _certifyBtn;
        Image[] _crosshair;
        Text _prompt;
        readonly List<(ToolDefinition tool, Image bg, Text label)> _toolSlots = new List<(ToolDefinition, Image, Text)>();
        float _tipTimer;
        int _tipIndex;

        // ------------------------------------------------------------------ setup
        public void Build(GameManager gm)
        {
            _gm = gm;
            if (FindObjectOfType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                es.transform.SetParent(transform, false);
            }
            var cgo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            _canvas = cgo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)cgo.transform;
        }

        RectTransform NewScreen(string name)
        {
            if (_screen != null) Destroy(_screen.gameObject);
            CloseOverlay();
            _toolSlots.Clear();
            _screen = UIKit.Rect(name, _root).Fill();
            return _screen;
        }

        public bool OverlayOpen => _overlay != null;

        void CloseOverlay()
        {
            if (_overlay != null) Destroy(_overlay.gameObject);
            _overlay = null;
            Time.timeScale = 1f;
            if (_gm != null && _gm.State == GameState.Washing) _gm.LockCursor(true);
        }

        // ------------------------------------------------------------------ title
        public void ShowTitle()
        {
            var s = NewScreen("Title");
            var shade = UIKit.Panel(s, "Shade", new Color(0.01f, 0.03f, 0.06f, 0.55f), false);
            shade.rectTransform.Place(Vector2.zero, new Vector2(0.42f, 1f), Vector2.zero, Vector2.zero);

            var title = UIKit.Label(s, "ECOWASH", 110, UIKit.Text, TextAnchor.LowerLeft, FontStyle.Bold);
            title.rectTransform.Place(new Vector2(0, 0.62f), new Vector2(0.6f, 0.86f), new Vector2(90, 0), Vector2.zero);
            var sub = UIKit.Label(s, UIKit.Col("HEAVY MACHINERY RESTORATION DIVISION", UIKit.Accent), 26, UIKit.Text,
                TextAnchor.UpperLeft, FontStyle.Bold);
            sub.rectTransform.Place(new Vector2(0, 0.55f), new Vector2(0.6f, 0.62f), new Vector2(96, 0), Vector2.zero);
            var tag = UIKit.Label(s, "You are the bay technician. Decommissioned war machines arrive rusted, caked in mud, " +
                                     "overgrown or buried in dust. Restore them - and prove it can be done without wasting water.",
                20, UIKit.TextDim);
            tag.rectTransform.Place(new Vector2(0, 0.42f), new Vector2(0.4f, 0.55f), new Vector2(96, 0), Vector2.zero);

            var col = UIKit.Rect("Buttons", s).Place(new Vector2(0, 0.12f), new Vector2(0, 0.4f), new Vector2(96, 0), new Vector2(480, 0));
            UIKit.VList(col, 12);
            UIKit.Size(UIKit.Button(col, "BEGIN SHIFT", _gm.GoToJobBoard, 24), 64, 64);
            UIKit.Size(UIKit.Button(col, "HOW TO PLAY", ShowHowTo, 20), 52, 52);
            UIKit.Size(UIKit.Button(col, "RESET CAREER", () =>
            {
                _gm.ResetCareer();
                Toast("Career reset. Fresh start, technician.");
            }, 18, new Color(0.25f, 0.10f, 0.10f, 0.9f)), 46, 46);
            UIKit.Size(UIKit.Button(col, "QUIT", _gm.Quit, 18), 46, 46);

            var p = _gm.Profile;
            var career = UIKit.Label(s, $"Career: {p.jobsCompleted} restorations  |  {UIKit.Credits(p.credits)}  |  " +
                                        $"{p.totalLitersSaved:N0} L of fresh water saved", 18, UIKit.TextDim);
            career.rectTransform.Place(Vector2.zero, new Vector2(1, 0.06f), new Vector2(96, 0), Vector2.zero);
        }

        // ------------------------------------------------------------------ job board
        public void ShowJobBoard()
        {
            var s = NewScreen("JobBoard");
            TopBar(s, "CONTRACT BOARD");
            var db = _gm.database;
            var opts = _gm.PendingOptions;

            // contract list
            var list = UIKit.Panel(s, "Contracts", UIKit.PanelBg).rectTransform
                .Place(new Vector2(0, 0), new Vector2(0, 1), new Vector2(24, 24), new Vector2(560, -96));
            var listBody = UIKit.Rect("Body", list).Fill(14);
            UIKit.VList(listBody, 10);
            UIKit.Size(UIKit.Label(listBody, UIKit.Col("INCOMING MACHINES", UIKit.Accent), 18, UIKit.Text,
                TextAnchor.MiddleLeft, FontStyle.Bold), 28, 28);
            foreach (var m in db.machines)
            {
                var rec = _gm.Profile.Record(m.machineId);
                bool sel = m == opts.machine;
                var card = UIKit.Button(listBody, "", () => { _gm.SelectContract(m); ShowJobBoard(); }, 16,
                    sel ? new Color(0.12f, 0.30f, 0.40f, 0.95f) : new Color(0.07f, 0.12f, 0.17f, 0.95f));
                UIKit.Size(card, 112, 112);
                var t = card.GetComponentInChildren<Text>();
                t.alignment = TextAnchor.UpperLeft;
                t.fontStyle = FontStyle.Normal;
                t.rectTransform.Fill(12);
                t.text = $"<b><size=24>{m.displayName.ToUpper()}</size></b>   <size=15>{UIKit.Col(m.designation, UIKit.TextDim)}</size>\n" +
                         $"{UIKit.Col("■ " + GrimeInfo.Label(m.grime), GrimeInfo.UiColor(m.grime))}     Base pay {UIKit.Col(UIKit.Credits(m.basePay), UIKit.Good)}\n" +
                         $"<size=15>{UIKit.Col($"Restored {rec.timesRestored}x  ·  best grade {rec.bestGrade}" + (rec.timesRestored > 0 ? "  ·  grime builds up on repeat contracts" : ""), UIKit.TextDim)}</size>";
            }

            // detail + options
            var m0 = opts.machine;
            var detail = UIKit.Panel(s, "Detail", UIKit.PanelBg).rectTransform
                .Place(new Vector2(1, 0), new Vector2(1, 1), new Vector2(-620, 24), new Vector2(-24, -96));
            var body = UIKit.Rect("Body", detail).Fill(18);
            UIKit.VList(body, 10);
            UIKit.Size(UIKit.Label(body, $"<b>{m0.displayName.ToUpper()}</b>", 34, UIKit.Text), 44, 44);
            UIKit.Size(UIKit.Label(body, UIKit.Col($"Recovered from: {m0.recoveredFrom}", UIKit.TextDim), 17, UIKit.Text), 24, 24);
            UIKit.Size(UIKit.Label(body, m0.briefing, 18, UIKit.Text), 96, 96);
            UIKit.Size(UIKit.Label(body, UIKit.Col("Contamination: " + GrimeInfo.Label(m0.grime), GrimeInfo.UiColor(m0.grime)), 19,
                UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold), 26, 26);

            OptionRow(body, "SHIFT", new[] { "Day (peak)", "Night (off-peak)" }, opts.shift == Shift.Peak ? 0 : 1,
                i => { _gm.SetShift(i == 0 ? Shift.Peak : Shift.OffPeak); ShowJobBoard(); },
                opts.shift == Shift.Peak
                    ? $"+{db.economy.peakPayBonus:P0} rush pay, but energy costs more and strains the grid."
                    : "Cheaper energy and less strain on shared water and power supplies. Eco bonus.");
            OptionRow(body, "CHEMICALS", new[] { "Biodegradable", "Industrial solvent" }, opts.chemical == Chemical.Biodegradable ? 0 : 1,
                i => { opts.chemical = i == 0 ? Chemical.Biodegradable : Chemical.Solvent; ShowJobBoard(); },
                opts.chemical == Chemical.Biodegradable
                    ? "Phosphate-free, breaks down safely after treatment."
                    : $"Cheaper and {db.economy.solventPowerMultiplier:0.#}x stronger, but toxic run-off tanks your eco score.");
            OptionRow(body, "SERVICE", new[] { "Standard", "Premium" }, opts.tier == ServiceTier.Standard ? 0 : 1,
                i => { opts.tier = i == 0 ? ServiceTier.Standard : ServiceTier.Premium; ShowJobBoard(); },
                opts.tier == ServiceTier.Standard
                    ? $"Certify at {db.economy.standardCleanTarget:P0} clean."
                    : $"Certify at {db.economy.premiumCleanTarget:P0} clean for +{db.economy.premiumPayBonus:P0} pay.");

            float pay = m0.basePay * (_gm.Profile.Owns(UpgradeEffect.BayExpansion, db) ? db.economy.expansionPayMultiplier : 1f)
                        * (opts.shift == Shift.Peak ? 1f + db.economy.peakPayBonus : 1f)
                        * (opts.tier == ServiceTier.Premium ? 1f + db.economy.premiumPayBonus : 1f);
            UIKit.Size(UIKit.Label(body, $"Contract value: {UIKit.Col(UIKit.Credits(Mathf.RoundToInt(pay)), UIKit.Good)}  " +
                                         $"+ up to {UIKit.Col(UIKit.Credits(Mathf.RoundToInt(pay * db.economy.maxEcoBonus)), UIKit.Good)} eco bonus",
                20, UIKit.Text), 30, 30);
            var start = UIKit.Button(body, "START RESTORATION  ▶", _gm.StartJob, 24, new Color(0.08f, 0.35f, 0.25f, 0.95f));
            UIKit.Size(start, 64, 64);
        }

        void OptionRow(Transform parent, string label, string[] choices, int selected, System.Action<int> onPick, string note)
        {
            var row = UIKit.Rect(label, parent);
            UIKit.Size(row, 44, 44);
            UIKit.HList(row, 8);
            var l = UIKit.Label(row, UIKit.Col(label, UIKit.Accent), 17, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIKit.Size(l, -1, -1, 0, 130);
            for (int i = 0; i < choices.Length; i++)
            {
                int idx = i;
                var b = UIKit.Button(row, choices[i], () => onPick(idx), 17,
                    i == selected ? new Color(0.14f, 0.38f, 0.50f, 1f) : new Color(0.06f, 0.10f, 0.14f, 0.95f),
                    i == selected ? Color.white : UIKit.TextDim);
                UIKit.Size(b, -1, -1, 1);
            }
            UIKit.Size(UIKit.Label(parent, UIKit.Col(note, UIKit.TextDim), 15, UIKit.Text), 22, 22);
        }

        void TopBar(RectTransform s, string heading)
        {
            var bar = UIKit.Panel(s, "TopBar", UIKit.PanelBg).rectTransform
                .Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -72), Vector2.zero);
            var h = UIKit.Label(bar, $"<b>{heading}</b>", 28, UIKit.Text, TextAnchor.MiddleLeft);
            h.rectTransform.Place(Vector2.zero, new Vector2(0.3f, 1), new Vector2(28, 0), Vector2.zero);
            var p = _gm.Profile;
            var stats = UIKit.Label(bar, $"{UIKit.Col(UIKit.Credits(p.credits), UIKit.Good)}    " +
                                         $"Eco reputation {UIKit.Col(p.jobsCompleted == 0 ? "-" : $"{p.ecoReputation:0} ({EcoScoring.Grade(Mathf.RoundToInt(p.ecoReputation))})", UIKit.Accent)}    " +
                                         $"Saved {UIKit.Col($"{p.totalLitersSaved:N0} L", UIKit.Accent)}", 20, UIKit.Text, TextAnchor.MiddleCenter);
            stats.rectTransform.Place(new Vector2(0.28f, 0), new Vector2(0.62f, 1), Vector2.zero, Vector2.zero);
            var btns = UIKit.Rect("Nav", bar).Place(new Vector2(0.62f, 0), Vector2.one, new Vector2(0, 12), new Vector2(-16, -12));
            UIKit.HList(btns, 10);
            UIKit.Button(btns, "CONTRACTS", _gm.GoToJobBoard, 16);
            UIKit.Button(btns, "UPGRADES", _gm.GoToShop, 16);
            UIKit.Button(btns, "COMMUNITY", _gm.GoToCommunity, 16);
            UIKit.Button(btns, "MENU", _gm.GoToTitle, 16);
        }

        // ------------------------------------------------------------------ HUD
        public void ShowHud()
        {
            var s = NewScreen("HUD");
            var sess = _gm.Session;
            var m = sess.Machine;

            // contract + progress (top-left)
            var info = UIKit.Panel(s, "Contract", UIKit.PanelBg).rectTransform
                .Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -150), new Vector2(620, -20));
            _hudTitle = UIKit.Label(info, "", 22, UIKit.Text);
            _hudTitle.rectTransform.Place(new Vector2(0, 0.5f), Vector2.one, new Vector2(16, 0), new Vector2(-16, -10));
            _hudTitle.text = $"<b>{m.displayName.ToUpper()}</b>  {UIKit.Col(GrimeInfo.Label(m.grime), GrimeInfo.UiColor(m.grime))}\n" +
                             $"<size=15>{UIKit.Col($"{(sess.options.tier == ServiceTier.Premium ? "Premium" : "Standard")} service · {(sess.options.shift == Shift.Peak ? "Day shift" : "Night shift")} · {(sess.options.chemical == Chemical.Biodegradable ? "Biodegradable" : "Solvent")}", UIKit.TextDim)}</size>";
            var barRt = UIKit.Rect("CleanBar", info).Place(new Vector2(0, 0), new Vector2(1, 0.32f), new Vector2(16, 14), new Vector2(-120, 0));
            _hudCleanFill = UIKit.Bar(barRt, UIKit.Accent, out _hudCleanFillImg);
            _hudTargetMarker = UIKit.Rect("Target", barRt);
            var tm = _hudTargetMarker.gameObject.AddComponent<Image>();
            tm.color = UIKit.Warn;
            tm.raycastTarget = false;
            _hudTargetMarker.Place(new Vector2(sess.cleanTarget, -0.2f), new Vector2(sess.cleanTarget, 1.2f), new Vector2(-2, 0), new Vector2(2, 0));
            _hudClean = UIKit.Label(info, "", 24, UIKit.Text, TextAnchor.MiddleRight, FontStyle.Bold);
            _hudClean.rectTransform.Place(new Vector2(1, 0), new Vector2(1, 0.45f), new Vector2(-110, 8), new Vector2(-14, 0));

            // resources (top-right)
            var res = UIKit.Panel(s, "Resources", UIKit.PanelBg).rectTransform
                .Place(Vector2.one, Vector2.one, new Vector2(-420, -300), new Vector2(-20, -20));
            _hudStats = UIKit.Label(res, "", 18, UIKit.Text);
            _hudStats.rectTransform.Fill(16);
            _hudStats.lineSpacing = 1.15f;

            // eco gauge (under resources)
            var eco = UIKit.Panel(s, "Eco", UIKit.PanelBg).rectTransform
                .Place(Vector2.one, Vector2.one, new Vector2(-420, -390), new Vector2(-20, -310));
            _hudEco = UIKit.Label(eco, "", 20, UIKit.Text, TextAnchor.MiddleLeft);
            _hudEco.rectTransform.Fill(14);

            // tips (left middle)
            var tip = UIKit.Panel(s, "Tip", new Color(0.03f, 0.08f, 0.07f, 0.82f)).rectTransform
                .Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(20, -60), new Vector2(460, 120));
            _hudTip = UIKit.Label(tip, "", 17, UIKit.Text);
            _hudTip.rectTransform.Fill(14);
            _tipTimer = 0f;

            // toolbar (bottom centre)
            var bar = UIKit.Panel(s, "Tools", UIKit.PanelBg).rectTransform
                .Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-470, 14), new Vector2(330, 96));
            _hudTool = UIKit.Label(bar, "", 16, UIKit.TextDim, TextAnchor.MiddleCenter);
            _hudTool.rectTransform.Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, 0), new Vector2(-10, 34));
            var slots = UIKit.Rect("Slots", bar).Fill(6);
            UIKit.HList(slots, 6);
            foreach (var t in _gm.database.tools)
            {
                var tool = t;
                var b = UIKit.Button(slots, "", () => _gm.tools.Select(tool), 15);
                var label = b.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleCenter;
                label.fontStyle = FontStyle.Normal;
                int stars = tool.Stars(m.grime);
                string starStr = new string('★', stars) + new string('☆', 3 - stars);
                string use = tool.UsesWater ? $"{tool.waterLitersPerSecond * m.toolScale * m.toolScale:0.#} L/s" : "no water";
                label.fontSize = 14;
                label.text = $"{UIKit.Col($"[{KeyName(tool.hotkey)}]", UIKit.Accent)} <b>{tool.displayName}</b>\n" +
                             $"{UIKit.Col(starStr, stars >= 2 ? UIKit.Good : stars == 1 ? UIKit.Warn : UIKit.Bad)} <size=12>{UIKit.Col(use + $" · {tool.Reach(m.toolScale):0.#} m", UIKit.TextDim)}</size>";
                _toolSlots.Add((tool, b.GetComponent<Image>(), label));
            }

            // actions (bottom right)
            var act = UIKit.Rect("Actions", s).Place(Vector2.one, Vector2.one, new Vector2(-420, -520), new Vector2(-20, -400));
            UIKit.VList(act, 8);
            _certifyBtn = UIKit.Button(act, "CERTIFY & RELEASE [F]", _gm.Certify, 18, new Color(0.08f, 0.35f, 0.25f, 0.95f));
            UIKit.Size(_certifyBtn, 60, 60);
            UIKit.Size(UIKit.Button(act, "PAUSE [ESC / P]", TogglePause, 16), 44, 44);

            // controls (bottom left)
            var ctl = UIKit.Label(s, UIKit.Col("WASD move · Mouse look · Shift sprint · Space jump · W at a ladder to climb · LMB use tool · 1-5 / Wheel equip · Tab scan · F certify · Esc pause", UIKit.TextDim), 15, UIKit.Text);
            ctl.rectTransform.Place(Vector2.zero, Vector2.zero, new Vector2(20, 14), new Vector2(470, 120));
            ctl.alignment = TextAnchor.LowerLeft;

            // crosshair: four ticks + centre dot, tinted by reach
            var ch = UIKit.Rect("Crosshair", s).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-20, -20), new Vector2(20, 20));
            _crosshair = new Image[5];
            Vector2[] offs = { new Vector2(0, 12), new Vector2(0, -12), new Vector2(12, 0), new Vector2(-12, 0), Vector2.zero };
            for (int i = 0; i < 5; i++)
            {
                var tick = UIKit.Rect("Tick", ch);
                tick.anchorMin = tick.anchorMax = new Vector2(0.5f, 0.5f);
                tick.anchoredPosition = offs[i];
                tick.sizeDelta = i == 4 ? new Vector2(4, 4) : (i < 2 ? new Vector2(2, 9) : new Vector2(9, 2));
                _crosshair[i] = tick.gameObject.AddComponent<Image>();
                _crosshair[i].raycastTarget = false;
            }
            _prompt = UIKit.Label(s, "", 18, UIKit.Text, TextAnchor.UpperCenter, FontStyle.Bold);
            _prompt.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-300, -80), new Vector2(300, -30));
        }

        static string KeyName(KeyCode k) => k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9 ? ((int)(k - KeyCode.Alpha0)).ToString() : k.ToString();

        void Update()
        {
            if (_gm == null || _gm.State != GameState.Washing || _gm.Session == null || _hudStats == null) return;
            var s = _gm.Session;
            var db = _gm.database;
            bool solar = _gm.Profile.Owns(UpgradeEffect.SolarArray, db);

            UIKit.SetFill(_hudCleanFill, s.cleanFraction);
            bool ready = s.cleanFraction >= s.cleanTarget;
            _hudCleanFillImg.color = ready ? UIKit.Good : UIKit.Accent;
            _hudClean.text = $"{s.cleanFraction * 100f:0.0}%";
            _certifyBtn.interactable = ready;
            _certifyBtn.SetLabel(ready ? "CERTIFY & RELEASE [F]" : $"CLEAN TO {s.cleanTarget:P0} TO CERTIFY");

            int cost = EcoScoring.RunningCost(s, db.economy, solar);
            float ratio = s.conventionalLiters > 0 ? s.freshLiters / s.conventionalLiters : 0;
            Color ratioCol = ratio < 0.4f ? UIKit.Good : ratio < 0.9f ? UIKit.Warn : UIKit.Bad;
            _hudStats.text =
                $"{UIKit.Col("RESOURCE METER", UIKit.Accent)}\n" +
                $"Fresh water   {UIKit.Col($"{s.freshLiters:N1} L", ratioCol)}  <size=14>{UIKit.Col($"({_gm.tools.FreshRate:0.0} L/s)", UIKit.TextDim)}</size>\n" +
                $"Recycled      {UIKit.Col($"{s.recycledLiters:N1} L", UIKit.Good)}\n" +
                $"Conventional  {UIKit.Col($"{s.conventionalLiters:N0} L est.", UIKit.TextDim)}\n" +
                $"Energy        {s.energyKwh:0.00} kWh\n" +
                $"Chemicals     {s.chemicalUnits:0.0} u" + (s.solventUnits > 0 ? UIKit.Col("  solvent!", UIKit.Bad) : "") + "\n" +
                $"Running cost  {UIKit.Col(UIKit.Credits(cost), UIKit.Warn)}\n" +
                $"Time          {Mathf.FloorToInt(s.elapsed / 60f)}:{Mathf.FloorToInt(s.elapsed % 60f):00}";

            int score = EcoScoring.Score(s, solar, out _, out _, out _, out _);
            string grade = EcoScoring.Grade(score);
            Color gc = score >= 75 ? UIKit.Good : score >= 50 ? UIKit.Warn : UIKit.Bad;
            _hudEco.text = $"ECO SCORE  {UIKit.Col($"<size=30><b>{score}</b></size>", gc)}  grade {UIKit.Col($"<b>{grade}</b>", gc)}";

            var cur = _gm.tools.Current;
            foreach (var (tool, bg, label) in _toolSlots)
                bg.color = tool == cur ? new Color(0.14f, 0.40f, 0.52f, 1f) : new Color(0.06f, 0.10f, 0.14f, 0.95f);
            if (cur != null)
            {
                float eff = cur.Effectiveness(s.Machine.grime);
                _hudTool.text = $"{UIKit.Col(cur.displayName, cur.uiColor)}: {cur.description}  " +
                                UIKit.Col($"({eff:P0} vs {GrimeInfo.Label(s.Machine.grime).ToLower()})", eff >= 0.55f ? UIKit.Good : UIKit.Bad);
            }

            var aim = _gm.tools.Aim;
            Color chCol = aim == AimState.InReach ? UIKit.Good : aim == AimState.OutOfReach ? UIKit.Bad : new Color(1f, 1f, 1f, 0.7f);
            if (_crosshair != null) foreach (var img in _crosshair) img.color = chCol;
            string prompt = "";
            var fp = _gm.player;
            if (Cursor.lockState != CursorLockMode.Locked && !OverlayOpen) prompt = "Click to take control";
            else if (fp != null && fp.Climbing) prompt = "W / S climb · Space let go";
            else if (fp != null && fp.NearLadder) prompt = "Face the ladder and hold W to climb";
            else if (aim == AimState.OutOfReach) prompt = UIKit.Col($"Too far - {cur?.displayName} reaches {_gm.tools.CurrentReach:0.#} m. Get closer or climb the scaffold.", UIKit.Bad);
            if (_prompt != null) _prompt.text = prompt;

            // contextual tips: warn about wasteful choices, otherwise rotate field notes
            _tipTimer -= Time.unscaledDeltaTime;
            if (_tipTimer <= 0f)
            {
                _tipTimer = 9f;
                string tip;
                if (cur != null && _gm.tools.Spraying && cur.Effectiveness(s.Machine.grime) < 0.4f)
                    tip = $"{UIKit.Col("SUPERVISOR:", UIKit.Warn)} The {cur.displayName} barely touches {GrimeInfo.Label(s.Machine.grime).ToLower()}. " +
                          "Switch tools - every wasted second costs water and credits.";
                else if (cur != null && _gm.tools.Spraying && !_gm.tools.AimingAtMachine && cur.UsesWater)
                    tip = $"{UIKit.Col("SUPERVISOR:", UIKit.Warn)} You're spraying the floor. Water used off-target still counts.";
                else if (_gm.Session.elapsed < 20f)
                    tip = $"{UIKit.Col("SUPERVISOR:", UIKit.Warn)} Scaffolding is up around the machine. Ladders sit in the yellow hatches - " +
                          "climb up to reach the higher armour. Press Tab to see where grime is left.";
                else if (db.fieldNotes.Count > 0)
                    tip = $"{UIKit.Col("FIELD NOTE", UIKit.Good)}\n{db.fieldNotes[_tipIndex++ % db.fieldNotes.Count]}";
                else tip = "";
                _hudTip.text = tip;
            }
        }

        // ------------------------------------------------------------------ results
        public void ShowResults(JobResult r, JobSession s)
        {
            var scr = NewScreen("Results");
            var panel = UIKit.Panel(scr, "Report", UIKit.PanelBg).rectTransform
                .Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-640, -430), new Vector2(640, 430));
            var body = UIKit.Rect("Body", panel).Fill(26);
            UIKit.VList(body, 12);

            Color gc = r.ecoScore >= 75 ? UIKit.Good : r.ecoScore >= 50 ? UIKit.Warn : UIKit.Bad;
            string head = r.certified ? "RESTORATION CERTIFIED" : "CONTRACT ABANDONED";
            UIKit.Size(UIKit.Label(body, $"<b>{head}</b>  {UIKit.Col(s.Machine.displayName, UIKit.TextDim)}", 34,
                r.certified ? UIKit.Text : UIKit.Bad), 46, 46);

            var row = UIKit.Rect("Row", body);
            UIKit.Size(row, 360, 360);
            UIKit.HList(row, 24);

            var left = UIKit.Rect("Eco", row);
            UIKit.VList(left, 8);
            UIKit.Size(UIKit.Label(left, $"ECO GRADE {UIKit.Col($"<size=72><b>{r.grade}</b></size>", gc)}   {UIKit.Col($"{r.ecoScore}/100", gc)}", 24,
                UIKit.Text, TextAnchor.MiddleLeft), 90, 90);
            ScoreBar(left, "Water use vs. conventional", r.waterPoints, 50);
            ScoreBar(left, "Chemistry", r.chemistryPoints, 20);
            ScoreBar(left, "Energy & scheduling", r.energyPoints, 15);
            ScoreBar(left, "Right tool for the grime", r.methodPoints, 15);

            var right = UIKit.Rect("Money", row);
            UIKit.VList(right, 6);
            string money =
                $"{UIKit.Col("SETTLEMENT", UIKit.Accent)}\n" +
                $"Contract pay      {UIKit.Col(UIKit.Credits(r.contractPay), UIKit.Good)}\n" +
                $"Eco bonus         {UIKit.Col(UIKit.Credits(r.ecoBonus), UIKit.Good)}\n" +
                $"Water             {UIKit.Col(UIKit.Credits(-r.waterCost), UIKit.Bad)}\n" +
                $"Energy            {UIKit.Col(UIKit.Credits(-r.energyCost), UIKit.Bad)}\n" +
                $"Chemicals         {UIKit.Col(UIKit.Credits(-r.chemicalCost), UIKit.Bad)}\n" +
                $"<b>Net               {UIKit.Col(UIKit.Credits(r.certified ? r.Net : -(r.waterCost + r.energyCost + r.chemicalCost)), UIKit.Text)}</b>\n\n" +
                $"{UIKit.Col("WATER", UIKit.Accent)}\n" +
                $"Fresh used {r.freshLiters:N0} L · recycled {r.recycledLiters:N0} L\n" +
                $"Conventional wash ≈ {r.conventionalLiters:N0} L\n" +
                (r.certified ? $"Saved {UIKit.Col($"{r.litersSaved:N0} L", UIKit.Good)} for Operation Clear Water" : "") +
                (r.communityReward > 0 ? $"\n{UIKit.Col($"Community milestone reached! +{UIKit.Credits(r.communityReward)}", UIKit.Good)}" : "");
            UIKit.Size(UIKit.Label(right, money, 19, UIKit.Text), 340, 340);

            if (!string.IsNullOrEmpty(r.fieldNote))
            {
                var note = UIKit.Panel(body, "Note", new Color(0.03f, 0.09f, 0.07f, 0.9f));
                UIKit.Size(note, 110, 110);
                var nt = UIKit.Label(note.transform, $"{UIKit.Col("FIELD NOTE - REAL WORLD", UIKit.Good)}\n{r.fieldNote}", 18, UIKit.Text);
                nt.rectTransform.Fill(14);
            }
            var btns = UIKit.Rect("Buttons", body);
            UIKit.Size(btns, 60, 60);
            UIKit.HList(btns, 12);
            UIKit.Button(btns, "BACK TO CONTRACTS", _gm.GoToJobBoard, 20);
            UIKit.Button(btns, "UPGRADES", _gm.GoToShop, 20);
            UIKit.Button(btns, "COMMUNITY", _gm.GoToCommunity, 20);
        }

        void ScoreBar(Transform parent, string label, int value, int max)
        {
            UIKit.Size(UIKit.Label(parent, $"{label}  {UIKit.Col($"{value}/{max}", UIKit.TextDim)}", 17, UIKit.Text), 22, 22);
            var b = UIKit.Rect("bar", parent);
            UIKit.Size(b, 16, 16);
            var fill = UIKit.Bar(b, value >= max * 0.7f ? UIKit.Good : value >= max * 0.4f ? UIKit.Warn : UIKit.Bad, out _);
            UIKit.SetFill(fill, value / (float)max);
        }

        // ------------------------------------------------------------------ shop
        public void ShowShop()
        {
            var s = NewScreen("Shop");
            TopBar(s, "BAY UPGRADES");
            var area = UIKit.Rect("Grid", s).Place(Vector2.zero, Vector2.one, new Vector2(24, 24), new Vector2(-24, -96));
            var grid = area.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(600, 300);
            grid.spacing = new Vector2(18, 18);
            grid.childAlignment = TextAnchor.UpperCenter;
            foreach (var u in _gm.database.upgrades)
            {
                var up = u;
                bool owned = _gm.Profile.Owns(u.upgradeId);
                bool locked = u.requires != null && !_gm.Profile.Owns(u.requires.upgradeId);
                var card = UIKit.Panel(area, u.upgradeId, owned ? new Color(0.04f, 0.14f, 0.10f, 0.92f) : UIKit.PanelBg).rectTransform;
                var t = UIKit.Label(card, $"{UIKit.Col(u.category.ToUpper(), UIKit.Accent)}\n<size=26><b>{u.displayName}</b></size>\n{u.description}\n" +
                                          $"<size=15>{UIKit.Col(u.realWorldFact, UIKit.TextDim)}</size>", 17, UIKit.Text);
                t.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(16, 70), new Vector2(-16, -12));
                string label = owned ? "INSTALLED" : locked ? $"REQUIRES {u.requires.displayName.ToUpper()}" : $"BUY  {UIKit.Credits(u.cost)}";
                var b = UIKit.Button(card, label, () => { _gm.Buy(up); ShowShop(); }, 18,
                    owned ? new Color(0.06f, 0.25f, 0.16f, 1f) : new Color(0.10f, 0.20f, 0.28f, 0.95f));
                b.interactable = _gm.CanBuy(u);
                ((RectTransform)b.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(16, 12), new Vector2(-16, 62));
            }
        }

        // ------------------------------------------------------------------ community
        public void ShowCommunity()
        {
            var s = NewScreen("Community");
            TopBar(s, "OPERATION CLEAR WATER");
            var p = _gm.Profile;
            float goal = _gm.database.economy.communityGoalLiters;
            float total = CommunityChallenge.Total(p);

            var panel = UIKit.Panel(s, "Challenge", UIKit.PanelBg).rectTransform
                .Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-760, -440), new Vector2(760, 400));
            var body = UIKit.Rect("Body", panel).Fill(26);
            UIKit.VList(body, 12);
            UIKit.Size(UIKit.Label(body, $"<b>DIVISION CHALLENGE · SEASON {p.communitySeason}</b>", 30, UIKit.Text), 40, 40);
            UIKit.Size(UIKit.Label(body, "Every technician's saved fresh water (compared with a conventional pressure wash) goes into one shared total. " +
                                         "Like real community campaigns - neighbourhood water-saving pledges, drought challenges, school " +
                                         "conservation drives - small savings from many people add up to something big.", 18, UIKit.TextDim), 70, 70);
            UIKit.Size(UIKit.Label(body, $"{total:N0} / {goal:N0} L saved together", 24, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold), 34, 34);
            var barRt = UIKit.Rect("Bar", body);
            UIKit.Size(barRt, 34, 34);
            var fill = UIKit.Bar(barRt, UIKit.Good, out _);
            UIKit.SetFill(fill, total / goal);
            for (int i = 0; i < CommunityChallenge.TierFractions.Length; i++)
            {
                float f = CommunityChallenge.TierFractions[i];
                var mk = UIKit.Rect("Tier", barRt).Place(new Vector2(f, -0.3f), new Vector2(f, 1.3f), new Vector2(-2, 0), new Vector2(2, 0));
                var img = mk.gameObject.AddComponent<Image>();
                img.color = i < p.communityTiersClaimed ? UIKit.Good : UIKit.Warn;
            }
            string tiers = "";
            for (int i = 0; i < CommunityChallenge.TierFractions.Length; i++)
                tiers += $"{(i < p.communityTiersClaimed ? UIKit.Col("✔", UIKit.Good) : "○")} {CommunityChallenge.TierNames[i]} " +
                         $"({CommunityChallenge.TierFractions[i]:P0}) → {UIKit.Credits(CommunityChallenge.TierRewards[i])}     ";
            UIKit.Size(UIKit.Label(body, tiers, 17, UIKit.Text), 28, 28);

            UIKit.Size(UIKit.Label(body, UIKit.Col("LEADERBOARD", UIKit.Accent), 18, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold), 26, 26);
            int rank = 1;
            foreach (var e in CommunityChallenge.Leaderboard(p))
            {
                string line = $"{rank++}.  {e.callsign,-18}  {e.liters:N0} L";
                UIKit.Size(UIKit.Label(body, e.isPlayer ? UIKit.Col($"<b>{line}  ◀ you</b>", UIKit.Good) : line, 19, UIKit.Text), 26, 26);
            }
        }

        // ------------------------------------------------------------------ overlays
        public void TogglePause()
        {
            if (_overlay != null) { CloseOverlay(); return; }
            Overlay("PAUSED", "The bay is on standby. Nothing is being metered while paused.", new (string, UnityEngine.Events.UnityAction)[]
            {
                ("RESUME", CloseOverlay),
                ("HOW TO PLAY", ShowHowTo),
                ("ABANDON CONTRACT (costs so far are still billed)", () => { CloseOverlay(); _gm.Abandon(); }),
            });
        }

        public void ShowHowTo()
        {
            Overlay("HOW TO PLAY",
                "<b>Goal</b>  Clean each machine to the service target, then certify it. You're paid for the contract, " +
                "plus an eco bonus for how little fresh water, energy and harsh chemistry you used.\n\n" +
                "<b>Controls</b>  You're on foot. WASD to walk, mouse to look, Shift to sprint, Space to jump. " +
                "Hold LMB to use the equipped tool on whatever is under the crosshair - each tool has a limited reach " +
                "(the crosshair turns green when you're close enough). 1-5 or the mouse wheel equips a different tool. " +
                "Tab scans for leftover grime. F certifies. Esc pauses.\n\n" +
                "<b>Scaffolding</b>  The bay crew erects scaffolding around every machine. Ladders sit in the yellow hatches: " +
                "face the ladder and hold W to climb, Space to let go. Work your way up to reach the high armour.\n\n" +
                "<b>Pick the right tool</b>  Each contamination has a tool that removes it best (shown by stars):\n" +
                "  • Rust → Rust Converter & Brush (no water)\n  • Mud → Foam Lance (soak, then low-volume rinse)\n" +
                "  • Vines → Thermal Vine Cutter (no water)\n  • Dust & dirt → Air Blower (no water)\n" +
                "The Pressure Washer works on anything, slowly, and is very thirsty.\n\n" +
                "<b>Eco choices</b>  Night (off-peak) shifts, biodegradable chemicals, water reclaimers and rain cisterns all raise " +
                "your eco score. Saved water counts toward the division's community challenge.",
                new (string, UnityEngine.Events.UnityAction)[] { ("GOT IT", CloseOverlay) });
        }

        void Overlay(string title, string text, (string label, UnityEngine.Events.UnityAction action)[] buttons)
        {
            if (_overlay != null) Destroy(_overlay.gameObject);
            Time.timeScale = _gm.State == GameState.Washing ? 0f : 1f;
            _gm.LockCursor(false);
            _overlay = UIKit.Rect("Overlay", _root).Fill();
            var dim = _overlay.gameObject.AddComponent<Image>();
            dim.color = new Color(0, 0.01f, 0.03f, 0.7f);
            var p = UIKit.Panel(_overlay, "Panel", UIKit.PanelBgLight).rectTransform
                .Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-520, -360), new Vector2(520, 360));
            var body = UIKit.Rect("Body", p).Fill(28);
            UIKit.VList(body, 14);
            UIKit.Size(UIKit.Label(body, $"<b>{title}</b>", 32, UIKit.Accent), 44, 44);
            UIKit.Size(UIKit.Label(body, text, 19, UIKit.Text), 440, 440);
            foreach (var (label, action) in buttons)
                UIKit.Size(UIKit.Button(body, label, action, 18), 52, 52);
        }

        void Toast(string msg)
        {
            var t = UIKit.Label(_screen, UIKit.Col(msg, UIKit.Good), 20, UIKit.Text, TextAnchor.MiddleLeft);
            t.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(96, 60), new Vector2(0, 100));
            Destroy(t.gameObject, 3f);
        }
    }
}
