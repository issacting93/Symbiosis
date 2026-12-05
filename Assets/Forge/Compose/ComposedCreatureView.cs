// Forge.Compose: a composed design on screen, swimming in place: its line art and its solid core, drawn the way SpecimenView
// draws a tank species (the same SpeciesMeshBuilder, SpecimenSwimmer and CreatureGpuData; this file is SpecimenView's frame
// with the species made from a design instead of looked up in the database).
//
// Why not SpecimenView itself: it takes a species key and looks it up in the ForgeDatabase; a design is not in the database.
// If SpecimenView grows a way to be handed a SpeciesData, this component can go.
//
// One creature view at a time: the creature buffers are bound as shader globals (CreatureGpuData.BindGlobals), so this view and
// a SpecimenView enabled together would both be drawn from whichever bound last. Forge/Compose's "Send to Specimen" switches the
// scene's SpecimenView off while this one shows, and "Show The Species Again" switches back.
using System;
using Forge.Kit;
using Forge.Render;
using Forge.Specimen;
using UnityEngine;

namespace Forge.Compose
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Composed Creature View")]
    public sealed class ComposedCreatureView : MonoBehaviour
    {
        [Header("What")]
        public ForgeDatabase database;
        [Tooltip("A saved design. Used when the JSON below is empty.")]
        public ComposeDesignAsset design;
        [Tooltip("A design as the web's JSON (set by Forge/Compose's Send to Specimen). Wins over the asset when not empty.")]
        [TextArea(2, 8)] public string designJson = "";
        [Tooltip("Wear this look. Empty: the look of the tank species drawn from the design's sheet, if there is one.")]
        public LookDef lookOverride;
        [Tooltip("Off: no look. Lines in the sheet species' own hue with the full iris film, and a bare dark core.")]
        public bool wearLook = true;

        [Header("Draw")]
        public bool core = true;
        public bool lines = true;
        [Range(0.25f, 6f)] public float lineWidthCss = 1f;
        [Tooltip("Device pixels per CSS pixel. 0: automatic.")]
        [Range(0f, 4f)] public float screenScale = 0f;
        [Range(0f, 1.5f)] public float glow = 0f;
        [Range(0f, 1.5f)] public float coreBrightness = 1f;
        [Tooltip("Coarser solid meshes (quicker to build).")]
        public bool lightDetail = false;

        [Header("Swim")]
        [Range(0f, 4f)] public float pace = 1f;
        [Min(0.001f)] public float bodyLength = 1f;
        [Range(0f, 1f)] public float cruise = 0.6f;
        [Range(0f, 1f)] public float wander = 0.35f;
        public bool flapFins = true;
        public bool animateInEditMode = true;

        [NonSerialized] CreatureGpuData _gpu;
        [NonSerialized] SpeciesGeometry _geo;
        [NonSerialized] Mesh _lineMesh, _coreMesh;
        [NonSerialized] Material _lineMat, _coreMat;
        [NonSerialized] SpeciesData _sp;
        [NonSerialized] SpecimenSwimmer _swimmer;
        [NonSerialized] bool _dirty = true, _warned, _failed;
        [NonSerialized] int _assetRevision = -1;
        [NonSerialized] double _lastTime = -1, _clock;
#if UNITY_EDITOR
        [NonSerialized] double _lastTick;
#endif
        [NonSerialized] string _status = "";
        [NonSerialized] readonly Vector3[] _local = new Vector3[SpecimenSwimmer.K];
        [NonSerialized] readonly Vector3[] _world = new Vector3[SpecimenSwimmer.K];
        [NonSerialized] readonly float[] _rolls = new float[SpecimenSwimmer.K];

        public string Status { get { return _status; } }
        public SpeciesData Species { get { return _sp; } }
        public SpeciesGeometry Geometry { get { return _geo; } }

        /// <summary>Show this design (kept on the component as JSON, so it survives a reload).</summary>
        public void Show(ComposeDesign d)
        {
            designJson = d != null ? d.ToRecordJson(null) : "";
            Rebuild();
        }

        public void Rebuild() { _dirty = true; _warned = false; }

        public ComposeDesign CurrentDesign()
        {
            if (!string.IsNullOrEmpty(designJson)) { try { return ComposeDesign.FromJson(designJson); } catch (Exception) { return null; } }
            return design != null ? design.ToDesign() : null;
        }

        float ScreenScale()
        {
            if (screenScale > 0f) return screenScale;
#if UNITY_EDITOR
            return Mathf.Max(1f, UnityEditor.EditorGUIUtility.pixelsPerPoint);
#else
            float dpi = Screen.dpi;
            return dpi > 0f ? Mathf.Clamp(Mathf.Round(dpi / 110f), 1f, 3f) : 1f;
#endif
        }

        void OnEnable()
        {
            _dirty = true; _lastTime = -1; _warned = false; _failed = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorTick;
            UnityEditor.EditorApplication.update += EditorTick;
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorTick;
#endif
            Release();
        }

        void OnDestroy() { Release(); }
        void OnValidate() { _dirty = true; _warned = false; }

        void Release()
        {
            if (_gpu != null) { _gpu.Dispose(); _gpu = null; }
            Kill(_lineMesh); _lineMesh = null;
            Kill(_coreMesh); _coreMesh = null;
            Kill(_lineMat); _lineMat = null;
            Kill(_coreMat); _coreMat = null;
            _geo = null; _sp = null;
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

#if UNITY_EDITOR
        void EditorTick()
        {
            if (this == null) { UnityEditor.EditorApplication.update -= EditorTick; return; }
            if (Application.isPlaying || !isActiveAndEnabled || !animateInEditMode) return;
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            if (now - _lastTick < 1.0 / 60.0) return;
            _lastTick = now;
            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            UnityEditor.SceneView.RepaintAll();
        }
#endif

        void Update()
        {
            if (design != null && string.IsNullOrEmpty(designJson) && design.revision != _assetRevision) _dirty = true;
            if (!EnsureBuilt()) return;

            double now = Time.realtimeSinceStartupAsDouble;
            double dt = _lastTime < 0 ? 0 : Math.Max(0, Math.Min(0.05, now - _lastTime));
            _lastTime = now;
            if (!Application.isPlaying && !animateInEditMode) dt = 0;
            dt *= pace;

            var sp = _sp;
            _clock += dt;
            _swimmer.Step(sp, dt, cruise, wander);
            _swimmer.WriteLocal(sp, bodyLength, _local, _rolls);
            var tr = transform;
            for (int k = 0; k < SpecimenSwimmer.K; k++) _world[k] = tr.TransformPoint(_local[k]);

            _gpu.BeginFrame();
            _gpu.SetSpine(0, _world, _rolls);
            _gpu.SetCreature(0, new ForgeCreatureGpu
            {
                scale = bodyLength * tr.lossyScale.x / _geo.len, dim = 1f, alert = 0f, fade = 1f,
                species = 0, boneBase = 0, phase = (float)_swimmer.phase, seed = (float)_swimmer.seed,
                tuck = flapFins ? _swimmer.tuck : 0f, turn = flapFins ? (float)_swimmer.turnS : 0f, puff = flapFins ? _swimmer.puff : 0f,
                glide = flapFins ? _swimmer.glide : 0f, flap = flapFins ? _swimmer.flap : 0f, wings = flapFins ? 1f : 0f,
            });
            _gpu.CoreBrightness = coreBrightness;
            _gpu.Glow = glow;
            _gpu.LightDirection = tr.TransformDirection(CreatureGpuData.WebLight(_swimmer.HeadingAngle));
            _gpu.Upload(1, 0);
            _gpu.BindGlobals((float)_clock);

            if (_lineMat != null) _lineMat.SetFloat("_LineWidthPx", lineWidthCss * ScreenScale());
            float reach = bodyLength * tr.lossyScale.x * Mathf.Max(1f, _geo.span / _geo.len) * 1.5f + 1f;
            var bounds = new Bounds(tr.position, new Vector3(reach * 2f, reach * 2f, reach * 2f));
            if (core && _coreMesh != null && _coreMat != null) _gpu.Draw(_coreMesh, _coreMat, 0, 1, bounds, gameObject.layer);
            if (lines && _lineMesh != null && _lineMat != null) _gpu.Draw(_lineMesh, _lineMat, 0, 1, bounds, gameObject.layer);
        }

        bool EnsureBuilt()
        {
            if (!_dirty) return _geo != null && _gpu != null && !_failed;
            _dirty = false; _failed = false;
            try
            {
                if (database == null) return Fail("No ForgeDatabase assigned (Assets/Forge/Generated/ForgeDatabase.asset; run Forge/Import Data if it does not exist).");
                var d = CurrentDesign();
                if (d == null) return Fail("No design: give this view a Compose Design asset, or use Forge/Compose's Send to Specimen.");
                _assetRevision = design != null ? design.revision : -1;
                string note;
                var sp = ComposeUnity.BuildSpecies(database, d, out note);
                if (sp == null) return Fail(note);
                Release();
                _sp = sp;

                var opts = new SpeciesCoreOptions { light = lightDetail };
                _geo = SpeciesMeshBuilder.Build(sp, database.shapeDefaults, opts, core);
                _lineMesh = SpeciesMeshBuilder.LineMesh(_geo, null);
                if (_lineMesh != null) _lineMesh.hideFlags = HideFlags.HideAndDontSave;
                _coreMesh = SpeciesMeshBuilder.CoreMesh(_geo, null);
                if (_coreMesh != null) _coreMesh.hideFlags = HideFlags.HideAndDontSave;
                _gpu = new CreatureGpuData(1, Mathf.Max(1, _geo.bones.Length), 1, Mathf.Max(1, sp.parts.Count));
                _swimmer = new SpecimenSwimmer(); _swimmer.Reset(sp);

                if (!ApplyLook(d, note)) return false;
                _warned = false;
                return true;
            }
            catch (Exception e)
            {
                _status = "Build failed: " + e.Message;
                if (!_warned) { Debug.LogException(e, this); _warned = true; }
                Release(); _failed = true;
                return false;
            }
        }

        bool Fail(string why)
        {
            _status = why;
            if (!_warned) { Debug.LogWarning("ComposedCreatureView: " + why, this); _warned = true; }
            Release(); _failed = true;
            return false;
        }

        bool ApplyLook(ComposeDesign d, string note)
        {
            var sp = _sp;
            {
                var rows = SpeciesMeshBuilder.RigParts(sp);
                if (!flapFins) for (int i = 0; i < rows.Length; i++) { rows[i].R.x = 0f; rows[i].pose = Vector4.zero; }
                _gpu.SetRig(0, SpeciesMeshBuilder.Rig(sp, _geo), rows);
            }
            float raise = core && _coreMesh != null && _geo.core != null ? _geo.core.H * 1.05f : 0f;
            var bas = ComposeUnity.BaseSpecies(database, d.sheet);
            LookDef lookDef = wearLook ? (lookOverride != null ? lookOverride : (bas != null ? database.Look(bas.Key) : null)) : null;
            LookData look = lookDef != null ? lookDef.data : null;
            ForgeLookMaterial? matKind = null; bool transparent = false; string lookNote;
            if (look != null && look.colors != null && look.colors.Length >= 5)
            {
                ForgeLookMaterial m = ParseMaterial(look.material);
                float seed = SpeciesDef.Has(look.present, "veinSeed") ? look.veinSeed : 1f;
                float opacity = look.opacity > 0f || SpeciesDef.Has(look.present, "opacity") ? look.opacity : 1f;
                float tint = (float)lookDef.Extra("tint").AsDouble;
                _gpu.SetLook(0, ForgeLookGpu.FromLook(look.colors, m, ParsePattern(look.pattern), look.vein, look.veinSize > 0f ? look.veinSize : 1f, seed, look.fresnel,
                    opacity, look.emissive, tint, raise, 0.16f, true));
                matKind = m; transparent = opacity < 1f;
                lookNote = "look: " + (string.IsNullOrEmpty(look.name) ? look.key : look.name);
            }
            else
            {
                var hiC = new Color(0.38f, 0.898f, 0.749f);
                if (sp.hue != null && sp.hue.hi != null && sp.hue.hi.Length >= 3) hiC = new Color(sp.hue.hi[0], sp.hue.hi[1], sp.hue.hi[2]);
                var loC = new Color(hiC.r * 0.556f, hiC.g * 0.556f, hiC.b * 0.556f);
                string hi = "#" + ColorUtility.ToHtmlStringRGB(hiC), lo = "#" + ColorUtility.ToHtmlStringRGB(loC);
                _gpu.SetLook(0, ForgeLookGpu.FromLook(new[] { hi, lo, hi, hi, hi }, ForgeLookMaterial.Plain, ForgeLookPattern.None, lineRaise: raise, iris: 1f, hasLook: false));
                lookNote = "no look: bare core";
            }

            Kill(_lineMat); Kill(_coreMat);
            _lineMat = Make("Forge/CreatureLines");
            _coreMat = Make("Forge/CreatureCore");
            if (_lineMat == null || _coreMat == null) return Fail("Shader Forge/CreatureLines or Forge/CreatureCore not found (or it failed to compile).");
            _lineMat.SetShaderPassEnabled("SRPDefaultUnlit", false);
            CreatureGpuData.ConfigureCoreMaterial(_coreMat, matKind, transparent);

            var c = _geo.core;
            _status = (string.IsNullOrEmpty(sp.name) ? sp.key : sp.name) + ": " + note + ", " + _geo.lines.segments + " line segments" +
                      (c != null ? ", core " + c.pos.Count + " verts / " + (c.idx.Count / 3) + " tris (" + c.tally + ")" : ", no core") +
                      ", built in " + _geo.buildMs.ToString("0") + " ms. " + lookNote;
            return true;
        }

        static Material Make(string shaderName)
        {
            var sh = Shader.Find(shaderName); if (sh == null) return null;
            return new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
        }

        static ForgeLookMaterial ParseMaterial(string s)
        {
            switch ((s ?? "plain").ToLowerInvariant())
            {
                case "skin": return ForgeLookMaterial.Skin;
                case "glass": return ForgeLookMaterial.Glass;
                case "ember": return ForgeLookMaterial.Ember;
                case "shell": return ForgeLookMaterial.Shell;
                default: return ForgeLookMaterial.Plain;
            }
        }

        static ForgeLookPattern ParsePattern(string s)
        {
            switch ((s ?? "none").ToLowerInvariant())
            {
                case "spots": return ForgeLookPattern.Spots;
                case "bands": return ForgeLookPattern.Bands;
                case "veins": return ForgeLookPattern.Veins;
                case "koi": return ForgeLookPattern.Koi;
                case "scales": return ForgeLookPattern.Scales;
                default: return ForgeLookPattern.None;
            }
        }
    }
}
