using UnityEngine;
using UnityEngine.Rendering;

namespace StealAndRun.UI
{
    /// <summary>
    /// A reflection probe that stays with the view camera, so glass, car paint and wet road mirror the street the
    /// player is actually in (GDD §14.14) without a probe baked per block. It renders the still city only (the World
    /// and VisionBlocker layers), one face a frame, every second or two; how sharp and how often is the graphics
    /// preset's (<see cref="GraphicsQuality"/>). On the lower presets it is off and reflections come from the sky.
    /// Added to the view camera by <see cref="Daylight"/>. Local presentation only.
    /// </summary>
    public sealed class ViewProbe : MonoBehaviour
    {
        ReflectionProbe _probe;
        int _render = -1;
        float _next;

        void Awake()
        {
            var go = new GameObject("View Probe");
            DontDestroyOnLoad(go);
            _probe = go.AddComponent<ReflectionProbe>();
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            _probe.size = new Vector3(4000f, 2000f, 4000f); // everything in the city reads this probe
            _probe.boxProjection = false;
            _probe.hdr = true;
            _probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            _probe.cullingMask = (1 << Layers.World) | (1 << Layers.VisionBlocker);
            _probe.nearClipPlane = 0.3f;
            _probe.farClipPlane = 400f;
            _probe.shadowDistance = 60f;
            _probe.importance = 1;
            Configure();
            GraphicsQuality.Changed += Configure;
        }

        void OnDestroy()
        {
            GraphicsQuality.Changed -= Configure;
            if (_probe != null) Destroy(_probe.gameObject);
        }

        void Configure()
        {
            if (_probe == null) return;
            int side = GraphicsQuality.ProbeResolution;
            _probe.enabled = side > 0;
            if (side > 0) _probe.resolution = side;
            _render = -1;
            _next = 0f;
        }

        void LateUpdate()
        {
            if (_probe == null || !_probe.enabled) return;
            if (_render != -1 && !_probe.IsFinishedRendering(_render)) return;
            if (Time.unscaledTime < _next) return;
            // Move only between renders: the six faces of one render must share a centre.
            _probe.transform.position = transform.position;
            _render = _probe.RenderProbe();
            _next = Time.unscaledTime + GraphicsQuality.ProbeInterval;
        }
    }
}
