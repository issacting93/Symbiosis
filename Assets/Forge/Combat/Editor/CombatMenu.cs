// Forge.Combat (Editor): the Forge/Combat menu.
//
//   Create Combat Scene      a new scene: an arena-sized tank with nothing in it (the combat page's: 2240 x 2240, depth 0.143, lit
//                            evenly, no shadow fish), the Combat camera, a steered player, the floor marks, and a CombatArena on
//                            pattern 01, holding what the tower and the plants are made from (the tower's shader; flora.json and
//                            the Flora shaders). The arena makes a CombatTower and a CombatFlora the first time a fight needs
//                            them. Press Play.
//   Pattern/Next, Previous   the next pattern, alone (all seventeen)  Stack/Add Next, Stack/Clear   up to three at once
//   Pattern/08 Under the Floor, 10 False Plant, 11 Hanging Drop, 17 Cloak Stalk   straight to one of the four laid out in depth
//   Advance/1 Second, 5 Seconds   Play mode: the whole arena moved on by that much of the tank's time in this one call (60 steps a
//                            second, the patterns ticking, the autopilot walking), so a fight can be driven while frames come slowly
//   Toggle Tower Always      the tower in every fight, as on the page (else only for the Hanging Drop)
//   Chase/Next   Size/Next   Pace/Next   Toggle Autopilot   Toggle Far View   Toggle Reduced Motion
//   Hit Now                  a hit from nowhere, to see the impact (Play mode)
//   Lunge Once               the player coils to the full and strikes, without a key (Play mode)
//   Save Still               the combat camera, offscreen, to <project>/Stills/combat-<pattern>.png (Play mode): the creatures,
//                            the marks, the tower and the plants as the frame it is taken in draws them; the Console says how
//                            many mark lines that frame drew
//   Log State                what the arena is doing, to the Console
//
// Everything but Create works on the CombatArena in the open scene, in Edit mode (it changes the saved fields) and in Play mode
// (it changes the fight at once), so the arena can be driven without the Inspector.
using System.Collections.Generic;
using System.IO;
using Forge.Flora;
using Forge.Kit;
using Forge.Specimen.EditorTools;
using Forge.Tank;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Forge.Combat.EditorTools
{
    public static class CombatMenu
    {
        const string DatabasePath = "Assets/Forge/Generated/ForgeDatabase.asset";
        const string FoodwebPath = "Assets/Forge/Data/ecology/foodweb.json";
        const string SpeciesFolder = "Assets/Forge/Data/species";
        /// <summary>The player's creature in a new combat scene. Not the Blade Hunter: the Rage recolours its whole species.</summary>
        const string PlayerSpecies = "dragon";

        [MenuItem("Forge/Combat/Create Combat Scene", priority = 80)]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            if (db == null) Debug.LogWarning("Combat: " + DatabasePath + " not found. Run Forge/Import Data, then Forge/Tank/Assign Data To Selected Tank (or run this menu again).");
            var foodweb = AssetDatabase.LoadAssetAtPath<TextAsset>(FoodwebPath);
            if (foodweb == null) Debug.LogWarning("Combat: " + FoodwebPath + " not found.");
            var species = LoadSpeciesFiles();
            if (species.Length == 0) Debug.LogWarning("Combat: no species files found in " + SpeciesFolder + ".");

            Material linesMat, coreMat;
            if (!SpecimenSceneMenu.EnsureMaterials(out linesMat, out coreMat))
                Debug.LogError("Combat: shader Forge/CreatureLines or Forge/CreatureCore was not found. Check Assets/Forge/Render/Shaders for compile errors.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // NewScene unloads unused assets, which destroys what was loaded above: load them again
            db = AssetDatabase.LoadAssetAtPath<ForgeDatabase>(DatabasePath);
            foodweb = AssetDatabase.LoadAssetAtPath<TextAsset>(FoodwebPath);
            species = LoadSpeciesFiles();
            SpecimenSceneMenu.EnsureMaterials(out linesMat, out coreMat);

            // the tank: the combat page's, emptied; only what a pattern puts in it lives here
            var go = new GameObject("Combat Tank");
            var view = go.AddComponent<TankView>();
            view.database = db; view.foodweb = foodweb; view.speciesJson = species; view.lineMaterial = linesMat; view.coreMaterial = coreMat;
            view.count = 0; view.seed = 7; view.view = 560f; view.depth = 0.143f; view.warmUpSteps = 0;
            view.glow = 0f; view.dark = 0f; view.depthGloom = false;
            var marks = go.AddComponent<TankMarks>();
            marks.view = view; marks.demo = false;
            var player = go.AddComponent<TankPlayer>();
            player.view = view; player.marks = marks; player.speciesKey = PlayerSpecies; player.keepsHunting = false; player.freeWhenIdle = false; player.ring = true;

            var camGo = new GameObject("Combat Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            SpecimenSceneMenu.SetUpCamera(cam);
            var rig = camGo.AddComponent<TankCamera>();
            rig.view = view; rig.player = player; rig.mode = TankCameraMode.Combat;
            var knock = camGo.AddComponent<CombatCamera>();

            var arena = go.AddComponent<CombatArena>();
            arena.view = view; arena.player = player; arena.marks = marks; arena.cameraRig = rig; arena.combatCamera = knock;
            arena.pattern = CombatPattern.Charge; arena.autopilot = true;
            // what the tower and the plants are made from, loaded AFTER NewScene (which unloads what was loaded before it). The arena
            // makes its CombatTower and CombatFlora the first time a fight needs them, and hands them these.
            AssignTowerAndFlora(arena, true);
            rig.arena = 150f * arena.playerLength / 50f;
            PlaceCamera(cam, view, rig);

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = go;

            bool display = SpecimenSceneMenu.InstallDisplayFeature(true);
            Debug.Log("Combat: scene made (pattern 01 Charge, Maw: Auto). Press Play: the arena only runs in Play mode. WASD or a gamepad's left stick walks the player (and takes it " +
                      "from the autopilot), Space or the south button held coils the lunge, 1-9 pick a pattern; Forge > Combat has the rest. The scene is not saved yet." +
                      (display ? "" : " ForgeDisplayFeature is not on the URP renderer: see-through looks (glass) are approximated. Forge/Specimen/Install Display Feature adds it."));
        }

        /// <summary>The tower's shader, flora.json and the Flora shaders, onto an arena (and onto its CombatTower / CombatFlora if it already has them). Returns what is missing, or "".</summary>
        static string AssignTowerAndFlora(CombatArena arena, bool warn)
        {
            string missing = "";
            var tower = Shader.Find("Forge/CombatTower");
            if (tower == null) missing += " shader Forge/CombatTower (Assets/Forge/Combat/Shaders/CombatTower.shader);";
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(CombatFlora.DataPath);
            if (json == null) missing += " " + CombatFlora.DataPath + " (Forge/Import Data);";
            Shader lines = Shader.Find("Forge/FloraLines"), tubes = Shader.Find("Forge/FloraTubes"), ground = Shader.Find("Forge/FloraGround");
            if (lines == null || tubes == null || ground == null) missing += " shader Forge/FloraLines, Forge/FloraTubes or Forge/FloraGround (Assets/Forge/Flora/Shaders);";
            arena.towerShader = tower; arena.floraJson = json; arena.floraLinesShader = lines; arena.floraTubesShader = tubes; arena.floraGroundShader = ground;
            var t = arena.GetComponent<CombatTower>(); if (t != null && t.shader == null) t.shader = tower;
            var f = arena.GetComponent<CombatFlora>();
            if (f != null) { if (f.floraJson == null) f.floraJson = json; if (f.linesShader == null) f.linesShader = lines; if (f.tubesShader == null) f.tubesShader = tubes; if (f.groundShader == null) f.groundShader = ground; }
            if (warn && missing.Length > 0) Debug.LogWarning("Combat: not found:" + missing + " The tower is then drawn as lines alone and the plants not at all; the fights still run.");
            return missing;
        }

        [MenuItem("Forge/Combat/Assign Tower And Flora To Arena", priority = 81)]
        static void AssignMenu()
        {
            var a = Arena("Assign tower and flora"); if (a == null) return;
            string missing = AssignTowerAndFlora(a, true);
            Done(a, "the tower's shader, flora.json and the Flora shaders are on the arena" + (missing.Length > 0 ? " (missing:" + missing + ")" : ""));
        }

        static TextAsset[] LoadSpeciesFiles()
        {
            var list = new List<TextAsset>();
            if (!AssetDatabase.IsValidFolder(SpeciesFolder)) return list.ToArray();
            foreach (string guid in AssetDatabase.FindAssets("t:TextAsset", new[] { SpeciesFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetExtension(path).ToLowerInvariant() != ".json") continue;
                var t = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (t != null) list.Add(t);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list.ToArray();
        }

        // TankCamera's Combat view at rest (tilt 34, yaw 0, 1.8 arenas in view, looking at the floor in the middle), for the scene before Play.
        static void PlaceCamera(Camera cam, TankView view, TankCamera rig)
        {
            double TW = view.TankW, TH = view.TankH, TD = view.TankDepth;
            double tanHalf = System.Math.Tan(TankCamera.Fov * 0.5 * System.Math.PI / 180.0);
            double dist = rig.arena * 1.8 * 0.5 / tanHalf, t = rig.combatTilt * System.Math.PI / 180.0;
            Vector3 centre = view.WorldFromTank(TW / 2.0, TH / 2.0, 0.97 * TD);
            Vector3 eye = centre + view.WorldDirFromTank(0.0, System.Math.Sin(t), -System.Math.Cos(t)) * ((float)dist * view.WorldScale);
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(centre - eye, view.WorldDirFromTank(0.0, -1.0, -0.25));
            cam.fieldOfView = TankCamera.Fov;
            cam.nearClipPlane = Mathf.Max(0.01f, (float)(dist * 0.1) * view.WorldScale);
            cam.farClipPlane = (float)(dist * 4.0 + TD * 2.0) * view.WorldScale;
        }

        // ---- driving the arena without the Inspector ----

        static CombatArena Arena(string what)
        {
            var a = Object.FindAnyObjectByType<CombatArena>();
            if (a == null) { Debug.LogWarning("Combat: no CombatArena in the open scene (Forge/Combat/Create Combat Scene makes one)."); return null; }
            if (!Application.isPlaying) Undo.RecordObject(a, what);
            return a;
        }

        static void Done(CombatArena a, string said)
        {
            if (!Application.isPlaying) EditorUtility.SetDirty(a);
            Debug.Log("Combat: " + said + (Application.isPlaying ? "" : " (Edit mode: it takes hold at Play.)"), a);
        }

        static string Name(CombatArena a)
        {
            var all = Patterns.All; var d = all[(int)a.pattern];
            string s = d.Number.ToString("00") + " " + d.Name;
            for (int i = 0; i < a.stack.Count; i++) s += " + " + all[(int)a.stack[i]].Name;
            return s;
        }

        [MenuItem("Forge/Combat/Pattern/Next", priority = 100)]
        static void PatternNext() { var a = Arena("Next pattern"); if (a == null) return; a.StepPattern(1); Done(a, "pattern " + Name(a) + ". Counter: " + Patterns.All[(int)a.pattern].Counter); }

        [MenuItem("Forge/Combat/Pattern/Previous", priority = 101)]
        static void PatternPrevious() { var a = Arena("Previous pattern"); if (a == null) return; a.StepPattern(-1); Done(a, "pattern " + Name(a) + ". Counter: " + Patterns.All[(int)a.pattern].Counter); }

        static void PickPattern(CombatPattern which)
        {
            var a = Arena("Pick a pattern"); if (a == null) return;
            a.pattern = which; a.stack.Clear();
            Done(a, "pattern " + Name(a) + ". Counter: " + Patterns.All[(int)a.pattern].Counter);
        }

        [MenuItem("Forge/Combat/Pattern/08 Under the Floor", priority = 104)]
        static void PatternUnder() { PickPattern(CombatPattern.UnderTheFloor); }
        [MenuItem("Forge/Combat/Pattern/10 False Plant", priority = 105)]
        static void PatternPlant() { PickPattern(CombatPattern.FalsePlant); }
        [MenuItem("Forge/Combat/Pattern/11 Hanging Drop", priority = 106)]
        static void PatternDrop() { PickPattern(CombatPattern.HangingDrop); }
        [MenuItem("Forge/Combat/Pattern/17 Cloak Stalk", priority = 107)]
        static void PatternCloak() { PickPattern(CombatPattern.CloakStalk); }

        [MenuItem("Forge/Combat/Stack/Add Next", priority = 102)]
        static void StackNext()
        {
            var a = Arena("Stack a pattern"); if (a == null) return;
            // the next ported pattern after the last one in play that is not in play already
            var all = Patterns.All; int n = all.Length, i = a.stack.Count > 0 ? (int)a.stack[a.stack.Count - 1] : (int)a.pattern;
            for (int k = 0; k < n; k++)
            {
                i = (i + 1) % n;
                if (all[i].Ported && (CombatPattern)i != a.pattern && !a.stack.Contains((CombatPattern)i)) break;
            }
            a.StackPattern((CombatPattern)i);
            Done(a, "stack " + Name(a));
        }

        [MenuItem("Forge/Combat/Stack/Clear", priority = 103)]
        static void StackClear() { var a = Arena("Clear the stack"); if (a == null) return; a.stack.Clear(); Done(a, "pattern " + Name(a) + ", alone"); }

        [MenuItem("Forge/Combat/Chase/Next", priority = 110)]
        static void ChaseNext() { var a = Arena("Next chase style"); if (a == null) return; a.StepChase(1); Done(a, "chase " + Chase.Of(a.chase).Name); }

        [MenuItem("Forge/Combat/Size/Next", priority = 111)]
        static void SizeNext() { var a = Arena("Next size"); if (a == null) return; a.StepSize(1); Done(a, "size " + CombatSession.Sizes[(int)a.size].ToString(System.Globalization.CultureInfo.InvariantCulture) + "x (the fight starts again)"); }

        [MenuItem("Forge/Combat/Pace/Next", priority = 112)]
        static void PaceNext() { var a = Arena("Next pace"); if (a == null) return; a.StepPace(1); Done(a, "pace " + a.pace); }

        [MenuItem("Forge/Combat/Toggle Autopilot", priority = 120)]
        static void ToggleAutopilot() { var a = Arena("Toggle autopilot"); if (a == null) return; a.ToggleAutopilot(); Done(a, "Maw: " + (a.autopilot ? "Auto (it walks the figure of eight until the stick is touched)" : "Mine")); }

        [MenuItem("Forge/Combat/Toggle Far View", priority = 121)]
        static void ToggleFar() { var a = Arena("Toggle far view"); if (a == null) return; a.farView = !a.farView; Done(a, "view " + (a.farView ? "Far" : "Near")); }

        [MenuItem("Forge/Combat/Toggle Reduced Motion", priority = 122)]
        static void ToggleReduced() { var a = Arena("Toggle reduced motion"); if (a == null) return; a.reducedMotion = !a.reducedMotion; Done(a, "reduced motion " + (a.reducedMotion ? "on (no hitstop, impact frames, speed lines or knock)" : "off")); }

        [MenuItem("Forge/Combat/Toggle Tower Always", priority = 123)]
        static void ToggleTower() { var a = Arena("Toggle tower always"); if (a == null) return; a.towerAlways = !a.towerAlways; Done(a, "the tower " + (a.towerAlways ? "stands in every fight, as on the page" : "stands only while a pattern hangs from it (the Hanging Drop)") + " (the fight starts again)"); }

        // ---- moving the fight on without waiting for frames ----

        static void AdvanceBy(double seconds)
        {
            var a = Object.FindAnyObjectByType<CombatArena>();
            if (a == null || !Application.isPlaying) { Debug.LogWarning("Combat: Advance needs a CombatArena in Play mode (it steps the running tank)."); return; }
            int done = a.Advance(seconds);
            var ses = a.Session;
            if (done == 0 || ses == null) { Debug.LogWarning("Combat: nothing advanced: the arena is not ready yet (the tank has no world, or the player no creature; let a frame or two pass after Play and try again).", a); return; }
            string s = "advanced " + (done / 60.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s (" + done + " steps): clock " + ses.Clock.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s; hits " + ses.Player.Hits +
                       ", health " + ses.Player.Health + "/" + ses.Player.MaxHealth + "; says \"" + ses.Say + "\" [" + ses.Tone + "]; " + ses.Marks.Count + " marks";
            for (int i = 0; i < ses.Act.Count; i++) { var r = ses.Act[i]; s += "\n  " + r.Def.Number.ToString("00") + " " + r.Def.Name + ": phase " + r.Phase.Id + " t " + r.T.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + (r.B != null && r.B.Hidden ? " (its creature is hidden)" : ""); }
            if (ses.TowerUp) s += "\n  the tower stands"; if (ses.Plants.Count > 0) s += "\n  " + ses.Plants.Count + " plants stand";
            Debug.Log("Combat: " + s + "\nThe next frame draws it; Save Still then shows it.", a);
        }

        [MenuItem("Forge/Combat/Advance/1 Second", priority = 132)]
        static void Advance1() { AdvanceBy(1.0); }
        [MenuItem("Forge/Combat/Advance/5 Seconds", priority = 133)]
        static void Advance5() { AdvanceBy(5.0); }
        [MenuItem("Forge/Combat/Advance/0.25 Second", priority = 134)]
        static void AdvanceQuarter() { AdvanceBy(0.25); }

        [MenuItem("Forge/Combat/Hit Now", priority = 130)]
        static void HitNow()
        {
            var a = Object.FindAnyObjectByType<CombatArena>();
            if (a == null || !Application.isPlaying || a.Session == null) { Debug.LogWarning("Combat: Hit Now needs a CombatArena in Play mode."); return; }
            a.HitNow();
            Debug.Log("Combat: a hit (" + a.Session.Player.Hits + " so far).", a);
        }

        [MenuItem("Forge/Combat/Lunge Once", priority = 131)]
        static void LungeOnce()
        {
            var a = Object.FindAnyObjectByType<CombatArena>();
            if (a == null || !Application.isPlaying || a.Session == null) { Debug.LogWarning("Combat: Lunge Once needs a CombatArena in Play mode."); return; }
            a.LungeOnce();
            Debug.Log("Combat: the player coils to the full and strikes at the nearest thing a pattern has set down (food first)." + (a.Session.Player.CoolT > 0 ? " The jaw is ready in " + a.Session.Player.CoolT.ToString("0.0") + " s." : ""), a);
        }

        [MenuItem("Forge/Combat/Save Still", priority = 140)]
        static void SaveStill()
        {
            var a = Object.FindAnyObjectByType<CombatArena>();
            var cc = a != null && a.combatCamera != null ? a.combatCamera : Object.FindAnyObjectByType<CombatCamera>();
            if (cc == null) { Debug.LogWarning("Combat: no CombatCamera in the open scene (Forge/Combat/Create Combat Scene puts one on the camera)."); return; }
            string id = a != null ? a.PatternId : "scene";
            string path = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Stills"), "combat-" + id + ".png");
            if (!Application.isPlaying) Debug.LogWarning("Combat: not in Play mode, so the tank is not running: the still shows the scene as it stands (no creatures, no marks).");
            else Debug.Log("Combat: the still is taken at the end of the next frame, after that frame's creatures, marks, tower and plants have been asked for (" + (a != null && a.Session != null ? a.Session.Marks.Count + " marks stand now" : "no fight yet") + ").", cc);
            cc.SaveStill(path);
        }

        [MenuItem("Forge/Combat/Log State", priority = 141)]
        static void LogState()
        {
            var a = Object.FindAnyObjectByType<CombatArena>();
            if (a == null) { Debug.LogWarning("Combat: no CombatArena in the open scene."); return; }
            string s = "pattern " + Name(a) + "; chase " + Chase.Of(a.chase).Name + "; size " + CombatSession.Sizes[(int)a.size].ToString(System.Globalization.CultureInfo.InvariantCulture) + "x; pace " + a.pace +
                       "; Maw " + (a.autopilot ? "Auto" : "Mine") + "; view " + (a.farView ? "Far" : "Near") + (a.reducedMotion ? "; reduced motion" : "");
            var ses = a.Session;
            if (Application.isPlaying && ses != null)
            {
                s += "\nplaying " + ses.Act.Count + " pattern(s), " + ses.Field.Count + " creature(s) in the field; u0 " + ses.U0.ToString("0.00") + " tank units, arena " + ses.Arena.ToString("0") +
                     "; hits " + ses.Player.Hits + ", clean " + ses.Player.Clean.ToString("0.0") + " s, health " + ses.Player.Health + "/" + ses.Player.MaxHealth + ", falls " + ses.Player.Falls +
                     "; player at (" + ses.P.X.ToString("0") + ", " + ses.P.Y.ToString("0") + ") walking " + ses.P.Walk.ToString("0") + " /s; lunge " + ses.Player.State + "; says \"" + ses.Say + "\" [" + ses.Tone + "]";
                for (int i = 0; i < ses.Act.Count; i++)
                {
                    var r = ses.Act[i];
                    s += "\n  " + r.Def.Number.ToString("00") + " " + r.Def.Name + ": phase " + r.Phase.Id + " (" + r.Kind + ") t " + r.T.ToString("0.00") + ", hits " + r.Hits + ", its creature at (" + r.B.X.ToString("0") + ", " + r.B.Y.ToString("0") + "), " + r.Extra.Count + " more";
                }
            }
            else s += "\n(not playing)";
            Debug.Log("Combat: " + s, a);
        }
    }
}
