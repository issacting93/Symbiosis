// Forge.Tank: the debug readout in the corner of the Game view — how many creatures, what a step and the drawing cost, the meals.
// IMGUI, so it needs no canvas and no input setup. Its text is rebuilt a few times a second (the only allocations in the tank's
// frame; disable the component to have none).
using System;
using System.Text;
using Forge.Render;
using UnityEngine;

namespace Forge.Tank
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Forge/Tank Readout")]
    public sealed class TankReadout : MonoBehaviour
    {
        public TankView view;
        [Tooltip("Seconds between rebuilding the text.")]
        [Range(0.1f, 2f)] public float every = 0.5f;
        [Tooltip("Log each catch, meal, sting and escape to the Console (births and deaths are only counted).")]
        public bool logEvents = false;

        [NonSerialized] readonly StringBuilder _sb = new StringBuilder(256);
        [NonSerialized] string _text = "";
        [NonSerialized] float _next, _frames, _since;
        [NonSerialized] GUIStyle _style;
        [NonSerialized] bool _hooked;

        void OnEnable()
        {
            if (view == null) view = FindAnyObjectByType<TankView>();
            if (view != null && !_hooked) { view.AnyEvent += OnEvent; _hooked = true; }
        }

        void OnDisable()
        {
            if (view != null && _hooked) view.AnyEvent -= OnEvent;
            _hooked = false;
        }

        void OnEvent(Forge.Sim.EcoEvent e)
        {
            if (!logEvents) return;
            var k = e.Kind;
            if (k == Forge.Sim.EcoEventKind.Born || k == Forge.Sim.EcoEventKind.Removed || k == Forge.Sim.EcoEventKind.Died) return;
            var keys = view.Data.Keys;
            Debug.Log("Tank: " + k + "  " + keys[e.ASpecies] + " #" + e.AId + (e.B >= 0 ? "  /  " + keys[e.BSpecies] + " #" + e.BId : ""), this);
        }

        void Update()
        {
            _frames++; _since += Time.unscaledDeltaTime;
            if (view == null || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + every;
            float fps = _since > 0f ? _frames / _since : 0f;
            _frames = 0; _since = 0;
            var sb = _sb;
            sb.Length = 0;
            if (view.World == null) { sb.Append(string.IsNullOrEmpty(view.Status) ? "Tank: waiting" : view.Status); }
            else
            {
                sb.Append(view.CreatureCount).Append(" creatures");
                if (view.DrawnCount != view.CreatureCount) sb.Append(" (").Append(view.DrawnCount).Append(" drawn)");
                sb.Append("   ").Append(view.SpeciesBuilt).Append(" species built");
                if (view.SpeciesWaiting > 0) sb.Append(", ").Append(view.SpeciesWaiting).Append(" waiting");
                sb.Append('\n');
                sb.Append("step ").Append(view.StepMs.ToString("0.00")).Append(" ms   draw ").Append(view.DrawMs.ToString("0.00")).Append(" ms   ")
                  .Append(view.DrawCalls).Append(" draws   ").Append(fps.ToString("0")).Append(" fps\n");
                sb.Append("meals ").Append(view.Meals).Append("   catches ").Append(view.Catches).Append("   escapes ").Append(view.Escapes)
                  .Append("   born ").Append(view.Births).Append("   died ").Append(view.Deaths).Append('\n');
                sb.Append("t ").Append(view.Clock.T.ToString("0.0")).Append(" s   ")
                  .Append(Time.frameCount - ForgeDisplayFeature.LastFrameUsed <= 3 && ForgeDisplayFeature.LastFrameUsed > 0 ? "display feature" : "forward fallback");
                if (view.paused) sb.Append("   PAUSED");
            }
            _text = sb.ToString();
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(_text)) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperLeft, richText = false };
                _style.normal.textColor = new Color(0.78f, 0.77f, 0.72f, 1f);
            }
            GUI.Label(new Rect(10f, 8f, 720f, 90f), _text, _style);
        }
    }
}
