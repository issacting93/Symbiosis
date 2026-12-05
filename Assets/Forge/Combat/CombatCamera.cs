// Forge.Combat: on the Tank Camera, beside TankCamera. TankCamera puts the camera where the combat page's stands every LateUpdate;
// this runs after it and moves the camera a little further: the knock of a blow and the lean toward the attacker (CombatArena sets
// Offset every frame). TankCamera sets the position afresh each frame, so the offset never builds up.
//
// It also saves stills: SaveStill renders this camera into a texture of its own at the end of the frame's LateUpdates, when
// everything asked to be drawn this frame is still waiting to be drawn, and writes a PNG. What is in it: the creatures (TankView,
// in Update), the marks, raised ones too (CombatArena hands them to TankMarks in Update; TankMarks submits them in its LateUpdate,
// order 0), the tower and the plants (CombatArena's Update). This component's LateUpdate is order 1000, after all of them, so a
// still is never taken between the marks being asked for and being submitted; the log line says how many mark lines the frame
// drew, so an empty floor can be told from a missing draw. The readout and the impact's frames are IMGUI over the screen and are
// not in it. After CombatArena.Advance the still is of the frame that follows, which draws the fight where the advance left it.
using System;
using System.IO;
using Forge.Tank;
using UnityEngine;
using UnityEngine.Rendering;

namespace Forge.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(1000)]   // after TankCamera and TankMarks
    [AddComponentMenu("Forge/Combat Camera")]
    public sealed class CombatCamera : MonoBehaviour
    {
        /// <summary>World units added to where TankCamera put the camera, this frame.</summary>
        [NonSerialized] public Vector3 Offset;

        [Tooltip("A still's size in pixels.")]
        [Min(16)] public int stillWidth = 1920;
        [Min(16)] public int stillHeight = 1080;

        [Tooltip("The marks that should be in a still (to say how many were). Empty: found in the scene.")]
        public TankMarks marks;

        [NonSerialized] string _path;
        [NonSerialized] Camera _cam;

        /// <summary>A still has been asked for and will be taken at the end of this frame (or the next, if asked between frames).</summary>
        public bool StillPending { get { return _path != null; } }
        /// <summary>Mark lines in the frame the last still was taken in (-1: the marks were not drawn in that frame, or there is no TankMarks).</summary>
        public int LastStillMarkLines { get; private set; }

        /// <summary>The file the last still was written to (null: none yet, or it failed).</summary>
        public string LastStill { get; private set; }

        void OnEnable() { _cam = GetComponent<Camera>(); }

        /// <summary>Write a PNG of what this camera sees to `path`, at the end of this frame (in Play mode) or at once (in Edit mode, where the tank does not run: an empty floor).</summary>
        public void SaveStill(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (Application.isPlaying && isActiveAndEnabled) _path = path;
            else Capture(path);
        }

        void LateUpdate()
        {
            if (Offset.x != 0f || Offset.y != 0f || Offset.z != 0f) transform.position = transform.position + Offset;
            if (_path != null) { string p = _path; _path = null; Capture(p); }
        }

        void Capture(string path)
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null) return;
            int w = Mathf.Max(16, stillWidth), h = Mathf.Max(16, stillHeight);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = _cam.targetTexture; var active = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                // the render pipeline's own way to render one camera into a texture now (URP answers it); Camera.Render where there is none
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(_cam, request)) RenderPipeline.SubmitRenderRequest(_cam, request);
                else { _cam.targetTexture = rt; _cam.Render(); }
                RenderTexture.active = rt;
                tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply(false);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                LastStill = path;
                if (marks == null) marks = FindAnyObjectByType<TankMarks>();
                LastStillMarkLines = marks != null && marks.LastDrawnFrame == Time.frameCount ? marks.LastDrawnSegments : -1;
                Debug.Log("Combat: still saved to " + path + " (" + w + " x " + h + "); " +
                          (LastStillMarkLines >= 0 ? LastStillMarkLines + " mark lines in it." : Application.isPlaying ? "no marks were drawn in this frame." : "Edit mode: no marks."), this);
            }
            catch (Exception e)
            {
                LastStill = null;
                Debug.LogError("Combat: the still could not be saved to " + path + ": " + e.Message, this);
            }
            finally
            {
                _cam.targetTexture = before;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
                if (tex != null) { if (Application.isPlaying) Destroy(tex); else DestroyImmediate(tex); }
            }
        }
    }
}
