// Forge.Specimen: a small lighting rig for the LIT look of a specimen (SpecimenView.lit). Three lights (key, rim, fill), an optional
// dark floor far below, and a post-processing Volume (Bloom, vignette; tonemapping forced to None). Three presets, each with one job:
//   0 "Specimen jar"  a soft key from above and to one side, a gentle cool rim, a little warm fill. The body shows its colour and
//                     its form; a dark floor far below is lit just enough to say "something is under it" (the only rig whose
//                     background is not pure black), and the vignette lets that floor fall off to black.
//   1 "Backlit"       the hero shot. One strong warm light from behind and below, aimed straight at the lens, and almost nothing
//                     from the front: the body is a dark shape, thin parts fill with light in the creature's own glow colour,
//                     edges go above white and Bloom takes them.
//   2 "Deep"          almost dark. A trace of cold light from above and behind; the creature's own emissive (raised here) and its
//                     line art carry the picture.
// Made by Forge/Specimen/Lighting/Create Lit Specimen Scene; Forge/Specimen/Lighting/Next Rig steps `rig`.
// `litAmount` is the dial between the replica's flat graphic shading (0) and the full lit look (1): it goes to the lit shader as a
// global, so it needs nothing from the SpecimenView (Forge/Specimen/Lighting/Lit Amount/...).
// It has nothing to do with the web replica: with SpecimenView.lit off, nothing here touches the creature.
//
// Why Tonemapping is None: the line art is laid over the picture BEFORE post-processing, in the web's exact colours. Neutral
// tonemapping takes a line at 1.0 down to 0.63 (the gold went brown); ACES shifts its hue as well. The lit cores roll their own
// highlights off in the shader instead. Bloom thresholds stay at 1 or above so only light above white spills.
//
// Directions are in this object's own frame, which the menu lines up with the specimen: +Z toward the head, +Y its back.
// The numbers below were tuned in a CPU emulation of the shader (see lit-study/notes.md), not in the editor: expect to nudge them.
using Forge.Render;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Forge.Specimen
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Specimen Light Rig")]
    public sealed class SpecimenLightRig : MonoBehaviour
    {
        public static readonly string[] Names = { "Specimen jar", "Backlit", "Deep" };
        /// <summary>The names as they go into a still's file name.</summary>
        public static readonly string[] Slugs = { "jar", "backlit", "deep" };

        [Tooltip("0 Specimen jar, 1 Backlit, 2 Deep.")]
        [Range(0, 2)] public int rig = 0;
        [Tooltip("The dial: 0 the replica's flat graphic shading, 1 fully lit. Applies to every lit creature (a shader global).")]
        [Range(0f, 1f)] public float litAmount = 1f;
        public Light key, rim, fill;
        [Tooltip("A dark plane far below the creature (shown in the Specimen jar rig only). May be empty.")]
        public GameObject floor;
        [Tooltip("Untick to keep the floor hidden in every rig (pure black behind the creature).")]
        public bool allowFloor = true;
        [Tooltip("The global Volume whose Bloom, Vignette and Tonemapping the rigs set. May be empty.")]
        public Volume volume;
        [Tooltip("Write the rig's ambient colour into the scene's Environment Lighting (flat colour).")]
        public bool setAmbient = true;
        [Tooltip("Set the main camera's background to pure black (the web page's own background).")]
        public bool blackBackground = true;

        struct Preset
        {
            public Vector3 keyDir, rimDir, fillDir;       // the way the light travels
            public Color keyCol, rimCol, fillCol, ambient;
            public float keyInt, rimInt, fillInt;
            public bool floor, rimIsSun;
            public float bloomThreshold, bloomIntensity, bloomScatter, vignette, emissive;
        }

        static Preset Get(int i)
        {
            switch (i)
            {
                case 1:   // Backlit
                    return new Preset
                    {
                        keyDir = new Vector3(-0.45f, -0.55f, -0.7f), keyCol = new Color(1f, 0.9f, 0.78f), keyInt = 0.16f,
                        rimDir = new Vector3(0.12f, 0.78f, -0.61f), rimCol = new Color(1f, 0.93f, 0.84f), rimInt = 3.2f,
                        fillDir = new Vector3(-0.8f, -0.25f, 0.3f), fillCol = new Color(1f, 0.72f, 0.5f), fillInt = 0f,
                        ambient = new Color(0.012f, 0.01f, 0.012f), floor = false, rimIsSun = true,
                        bloomThreshold = 1.1f, bloomIntensity = 0.9f, bloomScatter = 0.7f, vignette = 0f, emissive = 0.15f,
                    };
                case 2:   // Deep
                    return new Preset
                    {
                        keyDir = new Vector3(0f, -1f, 0.1f), keyCol = new Color(0.35f, 0.55f, 1f), keyInt = 0.2f,
                        rimDir = new Vector3(-0.3f, 0.6f, -0.74f), rimCol = new Color(0.3f, 0.5f, 1f), rimInt = 0.55f,
                        fillDir = new Vector3(-0.8f, -0.25f, 0.3f), fillCol = new Color(1f, 0.72f, 0.5f), fillInt = 0f,
                        ambient = new Color(0.004f, 0.006f, 0.012f), floor = false, rimIsSun = false,
                        bloomThreshold = 1f, bloomIntensity = 1.25f, bloomScatter = 0.75f, vignette = 0f, emissive = 0.9f,
                    };
                default:  // Specimen jar
                    return new Preset
                    {
                        keyDir = new Vector3(0.5f, -0.72f, -0.42f), keyCol = new Color(1f, 0.96f, 0.9f), keyInt = 1.35f,
                        rimDir = new Vector3(0.3f, 0.7f, -0.65f), rimCol = new Color(0.6f, 0.78f, 1f), rimInt = 0.35f,
                        fillDir = new Vector3(-0.8f, -0.25f, 0.3f), fillCol = new Color(1f, 0.72f, 0.5f), fillInt = 0.18f,
                        ambient = new Color(0.02f, 0.02f, 0.028f), floor = true, rimIsSun = false,
                        bloomThreshold = 1.15f, bloomIntensity = 0.5f, bloomScatter = 0.6f, vignette = 0.42f, emissive = 0f,
                    };
            }
        }

        public string RigName { get { return Names[Mathf.Clamp(rig, 0, Names.Length - 1)]; } }
        public string RigSlug { get { return Slugs[Mathf.Clamp(rig, 0, Slugs.Length - 1)]; } }

        void OnEnable() { Apply(); }
        void OnDisable()
        {
            Shader.SetGlobalFloat(ForgeLit.EmissiveRigId, 0f);
            Shader.SetGlobalFloat(ForgeLit.FlatRigId, 0f);
        }

        public void Next() { rig = (Mathf.Clamp(rig, 0, Names.Length - 1) + 1) % Names.Length; Apply(); }

        /// <summary>Sets the dial (0 the replica's flat shading .. 1 fully lit) and applies it.</summary>
        public void SetLitAmount(float amount)
        {
            litAmount = Mathf.Clamp01(amount);
            Shader.SetGlobalFloat(ForgeLit.FlatRigId, 1f - litAmount);
        }

        /// <summary>Sets the lights, the floor, the ambient colour, the dial and the Volume's Bloom / Vignette / Tonemapping for the current rig.</summary>
        [ContextMenu("Apply rig")]
        public void Apply()
        {
            rig = Mathf.Clamp(rig, 0, Names.Length - 1);
            var p = Get(rig);
            // in Backlit the rim is the scene's sun (URP's main light); the key casts the shadows in the other two
            Set(key, p.keyDir, p.keyCol, p.keyInt, !p.rimIsSun);
            Set(rim, p.rimDir, p.rimCol, p.rimInt, false);
            Set(fill, p.fillDir, p.fillCol, p.fillInt, false);
            bool showFloor = p.floor && allowFloor;
            if (floor != null && floor.activeSelf != showFloor) floor.SetActive(showFloor);

            Light sun = p.rimIsSun ? rim : key;
            if (sun != null) RenderSettings.sun = sun;
            if (setAmbient)
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = p.ambient;
            }
            if (blackBackground)
            {
                var cam = Camera.main;
                if (cam != null) cam.backgroundColor = Color.black;
            }
            Shader.SetGlobalFloat(ForgeLit.EmissiveRigId, p.emissive);
            SetLitAmount(litAmount);

            var profile = volume != null ? volume.sharedProfile : null;
            if (profile != null)
            {
                Bloom bloom;
                if (profile.TryGet(out bloom))
                {
                    bloom.threshold.Override(p.bloomThreshold);
                    bloom.intensity.Override(p.bloomIntensity);
                    bloom.scatter.Override(p.bloomScatter);
                }
                Vignette vig;
                if (profile.TryGet(out vig))
                {
                    vig.intensity.Override(showFloor ? p.vignette : 0f);
                    vig.color.Override(Color.black);
                }
                // the lines must reach the screen as the web drew them: see the note at the top
                Tonemapping tone;
                if (profile.TryGet(out tone)) tone.mode.Override(TonemappingMode.None);
            }
        }

        void Set(Light l, Vector3 travel, Color col, float intensity, bool shadows)
        {
            if (l == null) return;
            l.type = LightType.Directional;
            l.transform.rotation = Quaternion.LookRotation(transform.TransformDirection(travel.normalized), transform.TransformDirection(Vector3.forward));
            l.color = col;
            l.intensity = intensity;
            l.enabled = intensity > 0f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            if (shadows) l.shadowStrength = 0.8f;
        }
    }
}
