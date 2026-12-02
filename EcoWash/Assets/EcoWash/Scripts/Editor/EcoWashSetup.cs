using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace EcoWash.EditorTools
{
    /// <summary>
    /// One-click project setup: EcoWash ▸ Setup Project.
    /// Creates (or refreshes) materials, content assets and the RestorationBay scene.
    /// Existing data assets are kept so hand-tuned values survive a re-run.
    /// </summary>
    public static class EcoWashSetup
    {
        const string Root = "Assets/EcoWash";
        const string ScenePath = Root + "/Scenes/RestorationBay.unity";

        [MenuItem("EcoWash/Setup Project (assets + scene)")]
        public static void SetupAll()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            QualitySettings.shadowDistance = 140f;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.pixelLightCount = Mathf.Max(QualitySettings.pixelLightCount, 8);

            var mats = CreateMaterials();
            var db = CreateContent();
            BuildScene(db, mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[EcoWash] Setup complete. Open " + ScenePath + " and press Play.");
        }

        [MenuItem("EcoWash/Reset Saved Career")]
        public static void ResetCareer()
        {
            PlayerProfile.Reset();
            Debug.Log("[EcoWash] Saved career cleared.");
        }

        // ------------------------------------------------------------------ materials
        struct Mats { public Material env; }

        static Mats CreateMaterials()
        {
            EnsureFolder(Root + "/Resources/EcoWash");
            EnsureFolder(Root + "/Materials");

            var grime = LoadOrCreate(Root + "/Resources/EcoWash/MachineGrime.mat", () => new Material(Shader.Find("EcoWash/MachineGrime")));
            grime.shader = Shader.Find("EcoWash/MachineGrime");
            EditorUtility.SetDirty(grime);

            var spray = LoadOrCreate(Root + "/Resources/EcoWash/SprayParticle.mat",
                () => new Material(Shader.Find("Legacy Shaders/Particles/Alpha Blended")));
            spray.mainTexture = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
            EditorUtility.SetDirty(spray);

            var std = LoadOrCreate(Root + "/Resources/EcoWash/StandardTemplate.mat", () => new Material(Shader.Find("Standard")));
            std.EnableKeyword("_EMISSION");                 // keeps the emissive variant in builds
            std.SetColor("_EmissionColor", Color.black);
            EditorUtility.SetDirty(std);

            string wearPath = Root + "/Materials/HangarWear.asset";
            var wear = AssetDatabase.LoadAssetAtPath<Texture2D>(wearPath);
            if (wear == null)
            {
                wear = GrimeTextureFactory.BuildWear();
                AssetDatabase.CreateAsset(wear, wearPath);
            }
            var env = LoadOrCreate(Root + "/Materials/Environment.mat", () => new Material(Shader.Find("EcoWash/Environment")));
            env.shader = Shader.Find("EcoWash/Environment");
            env.SetTexture("_WearTex", wear);
            EditorUtility.SetDirty(env);
            return new Mats { env = env };
        }

        // ------------------------------------------------------------------ content
        static GameDatabase CreateContent()
        {
            EnsureFolder(Root + "/Data/Tools");
            EnsureFolder(Root + "/Data/Machines");
            EnsureFolder(Root + "/Data/Upgrades");

            var pw = Tool("PressureWasher", t =>
            {
                t.toolId = "pressure"; t.reach = 6.5f; t.displayName = "Pressure Washer"; t.hotkey = KeyCode.Alpha1;
                t.description = "High-pressure water. Strips mud and grit fast - and drinks water just as fast.";
                t.uiColor = new Color(0.35f, 0.75f, 1f); t.style = SprayStyle.Water;
                t.radius = 1.1f; t.power = 3.0f;
                t.vsRust = 0.12f; t.vsMud = 1f; t.vsVines = 0.3f; t.vsDirt = 0.75f;
                t.waterLitersPerSecond = 8f; t.energyKwhPerSecond = 0.0012f; t.chemicalPerSecond = 0f;
            });
            var foam = Tool("FoamLance", t =>
            {
                t.toolId = "foam"; t.reach = 5.0f; t.displayName = "Foam Lance"; t.hotkey = KeyCode.Alpha2;
                t.description = "Detergent foam lifts grime so a low-volume rinse carries it away. A quarter of the water.";
                t.uiColor = new Color(0.9f, 0.95f, 1f); t.style = SprayStyle.Foam;
                t.radius = 1.4f; t.power = 1.8f;
                t.vsRust = 0.25f; t.vsMud = 0.65f; t.vsVines = 0.25f; t.vsDirt = 1f;
                t.waterLitersPerSecond = 1.2f; t.energyKwhPerSecond = 0.0004f; t.chemicalPerSecond = 1f;
            });
            var rust = Tool("RustConverter", t =>
            {
                t.toolId = "rust"; t.reach = 2.6f; t.displayName = "Rust Converter"; t.hotkey = KeyCode.Alpha3;
                t.description = "Wire brush + converter gel turns corrosion into a stable primer layer. No water.";
                t.uiColor = new Color(1f, 0.55f, 0.2f); t.style = SprayStyle.Brush;
                t.radius = 1.0f; t.power = 3.2f;
                t.vsRust = 1f; t.vsMud = 0.15f; t.vsVines = 0.05f; t.vsDirt = 0.4f;
                t.waterLitersPerSecond = 0f; t.energyKwhPerSecond = 0.0006f; t.chemicalPerSecond = 0.5f;
            });
            var cutter = Tool("VineCutter", t =>
            {
                t.toolId = "cutter"; t.reach = 2.8f; t.displayName = "Thermal Vine Cutter"; t.hotkey = KeyCode.Alpha4;
                t.description = "Heated blade severs overgrowth at the stem - no herbicides, no water.";
                t.uiColor = new Color(0.45f, 1f, 0.35f); t.style = SprayStyle.Cutter;
                t.radius = 1.0f; t.power = 3.5f;
                t.vsRust = 0f; t.vsMud = 0.05f; t.vsVines = 1f; t.vsDirt = 0.1f;
                t.waterLitersPerSecond = 0f; t.energyKwhPerSecond = 0.002f; t.chemicalPerSecond = 0f;
            });
            var air = Tool("AirBlower", t =>
            {
                t.toolId = "air"; t.reach = 4.5f; t.displayName = "Air Blower"; t.hotkey = KeyCode.Alpha5;
                t.description = "Compressed air lifts loose dust and dirt without a single drop of water.";
                t.uiColor = new Color(0.85f, 0.8f, 0.6f); t.style = SprayStyle.Air;
                t.radius = 1.5f; t.power = 2.0f;
                t.vsRust = 0f; t.vsMud = 0.08f; t.vsVines = 0.12f; t.vsDirt = 0.9f;
                t.waterLitersPerSecond = 0f; t.energyKwhPerSecond = 0.0015f; t.chemicalPerSecond = 0f;
            });

            var jug = Machine("Juggernaut", m =>
            {
                m.machineId = "juggernaut"; m.displayName = "Juggernaut"; m.designation = "Heavy bipedal artillery walker";
                m.recoveredFrom = "Flooded coastal test range";
                m.briefing = "Decades in salt air have left this walker's armour scabbed with corrosion. Stabilise the rust " +
                             "so the plating can be inspected - blasting it with water only spreads the damage.";
                m.grime = GrimeType.Rust; m.basePay = 4000; m.toolScale = 1f; m.maskResolution = 512;
                m.recommendedTool = rust;
            }, "Juggernaut");
            var col = Machine("Colossus", m =>
            {
                m.machineId = "colossus"; m.displayName = "Colossus"; m.designation = "Six-legged siege walker";
                m.recoveredFrom = "Collapsed riverbank excavation";
                m.briefing = "Dug out of a riverbank after a landslide, the Colossus is caked in mud from its feet to its " +
                             "turret. It's huge - soak it with foam and rinse smart, or you'll empty the city's reservoir.";
                m.grime = GrimeType.Mud; m.basePay = 6500; m.toolScale = 1.6f; m.maskResolution = 512;
                m.recommendedTool = foam;
            }, "Colossus");
            var str = Machine("Strider", m =>
            {
                m.machineId = "strider"; m.displayName = "Strider"; m.designation = "Organic-legged recon walker";
                m.recoveredFrom = "Abandoned jungle outpost";
                m.briefing = "Left standing in the rainforest for years, this walker has become a trellis. Cut the vines " +
                             "away at the stem - chemical weedkillers would end up in the groundwater.";
                m.grime = GrimeType.Vines; m.basePay = 1800; m.toolScale = 0.6f; m.maskResolution = 512;
                m.recommendedTool = cutter;
            }, "Strider");
            var skit = Machine("Skitter", m =>
            {
                m.machineId = "skitter"; m.displayName = "Skitter"; m.designation = "Four-legged maintenance drone";
                m.recoveredFrom = "Desert supply depot";
                m.briefing = "A small drone pulled from a sand-blown depot. It's covered in fine dust that settled " +
                             "thickest on its top surfaces. Water would turn it to sludge - blow it off dry.";
                m.grime = GrimeType.Dirt; m.basePay = 700; m.toolScale = 0.18f; m.maskResolution = 256;
                m.recommendedTool = air;
            }, "Skitter");

            var reclaim = Upgrade("WaterReclaimer", u =>
            {
                u.upgradeId = "reclaimer"; u.displayName = "Greywater Reclaimer"; u.category = "Water"; u.cost = 3000;
                u.effect = UpgradeEffect.WaterReclaimer;
                u.description = "Filters and reuses wash water: 70% of every litre you spray comes from the reclaim tanks.";
                u.realWorldFact = "Commercial car washes with water reclamation systems commonly reuse well over half of their wash water.";
            });
            Upgrade("LowFlowNozzle", u =>
            {
                u.upgradeId = "lowflow"; u.displayName = "Low-Flow Turbo Nozzles"; u.category = "Equipment"; u.cost = 1500;
                u.effect = UpgradeEffect.LowFlowNozzle;
                u.description = "Water tools use 45% less water and clean 10% harder.";
                u.realWorldFact = "Low-flow, high-pressure nozzles clean with momentum rather than volume - the same idea as water-saving showerheads.";
            });
            Upgrade("RainCistern", u =>
            {
                u.upgradeId = "cistern"; u.displayName = "Rooftop Rain Cistern"; u.category = "Water"; u.cost = 1800;
                u.effect = UpgradeEffect.RainCistern;
                u.description = "A quarter of the fresh water you'd draw from the mains comes from harvested rain instead.";
                u.realWorldFact = "Rainwater harvesting for non-drinking uses like washing reduces demand on treated mains water.";
            });
            Upgrade("SolarArray", u =>
            {
                u.upgradeId = "solar"; u.displayName = "Hangar Solar Array"; u.category = "Energy"; u.cost = 2500;
                u.effect = UpgradeEffect.SolarArray;
                u.description = "Energy costs drop 60% and every job earns extra energy eco points.";
                u.realWorldFact = "Pumping and treating water takes a lot of energy, so saving water also saves power - and the reverse.";
            });
            var drone = Upgrade("AssistantDrone", u =>
            {
                u.upgradeId = "drone1"; u.displayName = "Hire: Maintenance Drone"; u.category = "Staff"; u.cost = 2000;
                u.effect = UpgradeEffect.AssistantDrone;
                u.description = "An automated helper cleans alongside you with the contract's low-impact tool, using reclaimed water only.";
                u.realWorldFact = "Well-trained staff with the right tools use far less water than untrained crews with a hose.";
            });
            Upgrade("SecondDrone", u =>
            {
                u.upgradeId = "drone2"; u.displayName = "Hire: Second Drone"; u.category = "Staff"; u.cost = 3500;
                u.effect = UpgradeEffect.SecondDrone; u.requires = drone;
                u.description = "Another helper drone. Big machines finish much faster.";
                u.realWorldFact = "Teams that share good habits multiply the savings - one reason workplace sustainability programmes work.";
            });
            Upgrade("BayExpansion", u =>
            {
                u.upgradeId = "expansion"; u.displayName = "Bay Expansion"; u.category = "Business"; u.cost = 5000;
                u.effect = UpgradeEffect.BayExpansion; u.requires = reclaim;
                u.description = "A second wash line attracts bigger clients: all contracts pay 25% more.";
                u.realWorldFact = "Growing a business sustainably means scaling the water-saving systems along with it.";
            });

            var db = LoadOrCreate(Root + "/Data/GameDatabase.asset", () => ScriptableObject.CreateInstance<GameDatabase>());
            db.tools = new List<ToolDefinition> { pw, foam, rust, cutter, air };
            db.machines = new List<MachineDefinition> { skit, str, jug, col };
            db.upgrades = new List<UpgradeDefinition>();
            foreach (var guid in AssetDatabase.FindAssets("t:UpgradeDefinition", new[] { Root + "/Data/Upgrades" }))
                db.upgrades.Add(AssetDatabase.LoadAssetAtPath<UpgradeDefinition>(AssetDatabase.GUIDToAssetPath(guid)));
            db.upgrades.Sort((a, b) => a.cost.CompareTo(b.cost));
            if (db.fieldNotes == null || db.fieldNotes.Count == 0)
                db.fieldNotes = new List<string>
                {
                    "Storm drains usually flow straight to rivers and streams without treatment. Washing vehicles on the street sends soap, oil and metals directly into waterways.",
                    "Phosphates in some detergents act as fertiliser in rivers and lakes, feeding algae blooms that starve the water of oxygen. Phosphate-free, biodegradable soaps avoid this.",
                    "Washing a car at home with a running hose can use several hundred litres. A trigger nozzle that stops the flow between rinses saves most of that.",
                    "Professional wash facilities send their wastewater to treatment, and many filter and reuse it on the next vehicle.",
                    "Dry methods - brushes, compressed air and waterless cleaners - can remove dust without using any water at all.",
                    "A tap dripping once per second wastes more than 10,000 litres a year. Fixing leaks is one of the cheapest ways to save water.",
                    "Running water-hungry equipment off-peak eases pressure on water and power networks when demand is highest.",
                    "Pulling or cutting weeds instead of spraying herbicide keeps chemicals out of soil and groundwater.",
                    "Treating and pumping drinking water uses energy. Every litre saved also cuts the electricity behind it.",
                    "Rust converters chemically turn iron oxide into a stable coating, so less metal has to be blasted away and replaced.",
                    "Only a tiny fraction of the water on Earth is fresh water that is easy for people to reach. The rest is salty or locked in ice and deep underground.",
                    "Community water-saving challenges work because small changes - shorter rinses, fixed leaks - add up across thousands of people.",
                };
            EditorUtility.SetDirty(db);
            return db;
        }

        static ToolDefinition Tool(string file, System.Action<ToolDefinition> init)
        {
            string path = $"{Root}/Data/Tools/{file}.asset";
            var t = AssetDatabase.LoadAssetAtPath<ToolDefinition>(path);
            if (t == null)
            {
                t = ScriptableObject.CreateInstance<ToolDefinition>();
                init(t);
                AssetDatabase.CreateAsset(t, path);
            }
            else if (t.reach <= 0f)
            {
                // assets made before first-person mode: take the new reach value only
                var fresh = ScriptableObject.CreateInstance<ToolDefinition>();
                init(fresh);
                t.reach = fresh.reach;
                Object.DestroyImmediate(fresh);
                EditorUtility.SetDirty(t);
            }
            return t;
        }

        static MachineDefinition Machine(string file, System.Action<MachineDefinition> init, string fbx)
        {
            string path = $"{Root}/Data/Machines/{file}.asset";
            var m = AssetDatabase.LoadAssetAtPath<MachineDefinition>(path);
            if (m == null)
            {
                m = ScriptableObject.CreateInstance<MachineDefinition>();
                init(m);
                AssetDatabase.CreateAsset(m, path);
            }
            if (m.modelPrefab == null)
                m.modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Models/Machines/{fbx}.fbx");
            EditorUtility.SetDirty(m);
            return m;
        }

        static UpgradeDefinition Upgrade(string file, System.Action<UpgradeDefinition> init)
        {
            string path = $"{Root}/Data/Upgrades/{file}.asset";
            var u = AssetDatabase.LoadAssetAtPath<UpgradeDefinition>(path);
            if (u == null)
            {
                u = ScriptableObject.CreateInstance<UpgradeDefinition>();
                init(u);
                AssetDatabase.CreateAsset(u, path);
            }
            return u;
        }

        // ------------------------------------------------------------------ scene
        static void BuildScene(GameDatabase db, Mats mats)
        {
            EnsureFolder(Root + "/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // hangar
            var hangar = new GameObject("Hangar");
            foreach (var part in new[] { "Hangar_Floor", "Hangar_Walls", "Hangar_Roof", "Hangar_Props" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Models/Hangar/{part}.fbx");
                if (prefab == null) { Debug.LogWarning("[EcoWash] Missing " + part); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, hangar.transform);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                {
                    r.sharedMaterial = mats.env;
                    r.shadowCastingMode = part == "Hangar_Roof" ? ShadowCastingMode.TwoSided : ShadowCastingMode.On;
                }
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                if (part != "Hangar_Roof")   // walkable: floor, walls, catwalks, stairs, props
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                        mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }

            // lighting
            var lightsRoot = new GameObject("Lighting");
            var sky = NewLight("Skylight", lightsRoot.transform, LightType.Directional, new Vector3(0, 30, 0), Quaternion.Euler(62, -35, 0));
            sky.shadows = LightShadows.Soft;
            sky.shadowStrength = 0.85f;
            var floods = new List<Light>();
            Vector3[] floodPos = { new Vector3(-14, 22, -12), new Vector3(14, 22, -12), new Vector3(-14, 22, 12), new Vector3(14, 22, 12) };
            for (int i = 0; i < floodPos.Length; i++)
            {
                var l = NewLight("Floodlight_" + i, lightsRoot.transform, LightType.Spot, floodPos[i],
                    Quaternion.LookRotation(new Vector3(0, 3, 0) - floodPos[i]));
                l.spotAngle = 85f; l.innerSpotAngle = 30f; l.range = 60f;
                l.color = new Color(0.82f, 0.90f, 1f);
                l.shadows = i < 2 ? LightShadows.Soft : LightShadows.None;
                floods.Add(l);
            }
            foreach (var x in new[] { -24.5f, 24.5f })
            {
                var l = NewLight("ControlRoomGlow", lightsRoot.transform, LightType.Point, new Vector3(x, 13.5f, 30f), Quaternion.identity);
                l.color = new Color(0.55f, 0.8f, 1f); l.range = 18f; l.intensity = 1.6f;
            }
            var warn = new List<Light>();
            foreach (var x in new[] { -12f, 12f })
            {
                var l = NewLight("DoorWarning", lightsRoot.transform, LightType.Point, new Vector3(x, 15.5f, 34f), Quaternion.identity);
                l.color = new Color(1f, 0.55f, 0.15f); l.range = 10f; l.intensity = 2f;
                warn.Add(l);
            }
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0.6f;

            // camera
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.1f, 0.16f);
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            var orbit = camGo.AddComponent<OrbitCamera>();
            camGo.transform.position = new Vector3(12, 8, -18);
            camGo.transform.LookAt(new Vector3(0, 4, 0));

            // reflection probe so metal picks up the cold hangar tones
            var probeGo = new GameObject("ReflectionProbe", typeof(ReflectionProbe));
            probeGo.transform.position = new Vector3(0, 8, 0);
            var probe = probeGo.GetComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.size = new Vector3(88, 34, 76);
            probe.intensity = 0.8f;

            // the technician (first-person rig), inactive until a job starts
            var playerGo = new GameObject("Technician", typeof(CharacterController));
            var cc = playerGo.GetComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0);
            cc.stepOffset = 0.45f; cc.slopeLimit = 50f; cc.skinWidth = 0.04f;
            var fpc = playerGo.AddComponent<FirstPersonController>();
            var pcamGo = new GameObject("PlayerCamera", typeof(Camera), typeof(AudioListener));
            pcamGo.tag = "MainCamera";
            pcamGo.transform.SetParent(playerGo.transform, false);
            pcamGo.transform.localPosition = new Vector3(0, 1.65f, 0);
            var pcam = pcamGo.GetComponent<Camera>();
            pcam.clearFlags = CameraClearFlags.SolidColor;
            pcam.backgroundColor = cam.backgroundColor;
            pcam.fieldOfView = 70f;
            pcam.nearClipPlane = 0.03f;
            pcam.farClipPlane = 400f;
            pcam.allowHDR = true;
            pcam.allowMSAA = true;
            fpc.cam = pcam;
            var vmGo = new GameObject("ToolViewModel");
            vmGo.transform.SetParent(pcamGo.transform, false);
            var vm = vmGo.AddComponent<ToolViewModel>();
            vm.player = fpc;
            playerGo.SetActive(false);

            // game systems
            var bay = new GameObject("BayAnchor").transform;
            var gmGo = new GameObject("GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            var lighting = gmGo.AddComponent<ShiftLighting>();
            lighting.skylight = sky;
            lighting.floodlights = floods.ToArray();
            lighting.warningLights = warn.ToArray();
            var toolsGo = new GameObject("TechnicianTools");
            toolsGo.transform.SetParent(gmGo.transform, false);
            var tools = toolsGo.AddComponent<ToolController>();
            tools.cam = cam;
            tools.effects = toolsGo.AddComponent<SprayEffects>();
            tools.viewModel = vm;
            var uiGo = new GameObject("UI");
            uiGo.transform.SetParent(gmGo.transform, false);
            var ui = uiGo.AddComponent<GameUI>();
            gm.database = db;
            gm.bayAnchor = bay;
            gm.orbitCamera = orbit;
            gm.tools = tools;
            gm.lighting = lighting;
            gm.ui = ui;
            gm.player = fpc;
            gm.scaffoldMaterial = mats.env;

            lighting.Apply(Shift.OffPeak);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static Light NewLight(string name, Transform parent, LightType type, Vector3 pos, Quaternion rot)
        {
            var go = new GameObject(name, typeof(Light));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var l = go.GetComponent<Light>();
            l.type = type;
            return l;
        }

        // ------------------------------------------------------------------ utils
        static T LoadOrCreate<T>(string path, System.Func<T> create) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = create();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
