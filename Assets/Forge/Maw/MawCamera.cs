// Forge.Maw: the camera that follows the Maw, by the web's rules (Forge.Maw.Logic.MawCameraLogic, from the page that plays it): it keeps
// its heading, so a direction on screen is a direction on the floor; it follows quicker the quicker the Maw goes (2.2 to 5 a second),
// looks ahead of where it walks, leans toward the aim while it coils, frames a locked prey (40% toward it, pulled back to hold both),
// comes round and lowers on a wall, and is punched in by a hit.
using System;
using UnityEngine;

namespace Forge.Maw
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]   // after the Maw has moved
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Forge/Maw Camera")]
    public sealed class MawCamera : MonoBehaviour
    {
        public MawController maw;
        [Tooltip("How far back it stands, in body lengths (the web's page comes to 5.25 with its default settings).")]
        [Range(1.5f, 12f)] public float distance = 5.25f;
        [Tooltip("Set the camera's field of view to the web's 40 degrees.")]
        public bool setFieldOfView = true;

        [NonSerialized] readonly MawCameraLogic _logic = new MawCameraLogic();
        [NonSerialized] double _lastTime = -1;
        [NonSerialized] Camera _cam;

        public MawCameraLogic Logic { get { return _logic; } }

        void OnEnable() { _lastTime = -1; _logic.Reset(); }

        void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            double dt = _lastTime < 0 ? 0 : Math.Max(0, Math.Min(0.05, now - _lastTime));
            _lastTime = now;
            if (maw != null && (maw.paused || (!Application.isPlaying && !maw.animateInEditMode))) dt = 0;
            Follow(dt);
        }

        /// <summary>Follow for this long (a long time brings it all the way to where it should be). Stands the camera.</summary>
        public void Follow(double dt)
        {
            if (maw == null || !maw.Ready) return;
            MawView v; maw.Maw.View(out v);
            _logic.distance = distance;
            _logic.Step(ref v, maw.Feel, dt);
            Vector3 eye = maw.ToWorld(_logic.eyeX, _logic.eyeY, _logic.eyeZ), at = maw.ToWorld(_logic.cx, _logic.cy, _logic.cz), up = maw.DirToWorld(_logic.upX, _logic.upY, _logic.upZ);
            if ((at - eye).sqrMagnitude < 1e-8f) return;
            transform.position = eye;
            transform.rotation = Quaternion.LookRotation(at - eye, up.normalized);
            if (setFieldOfView)
            {
                if (_cam == null) _cam = GetComponent<Camera>();
                if (_cam != null) _cam.fieldOfView = (float)MawCameraLogic.FovDeg;
            }
        }

        /// <summary>Stand it where it should be now, with nothing eased.</summary>
        public void Snap() { _logic.Reset(); Follow(0); }
    }
}
