using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// A traffic light beside a stop line. Every machine works the colour out from the network clock
    /// (<see cref="LaneGraph.LightAt(int)"/>), so nothing is sent.
    /// </summary>
    public sealed class SignalHead : MonoBehaviour
    {
        static readonly Color Red = new Color(1f, 0.12f, 0.1f);
        static readonly Color Amber = new Color(1f, 0.65f, 0.1f);
        static readonly Color Green = new Color(0.15f, 1f, 0.35f);
        const float Dim = 0.12f;

        [SerializeField] LaneGraph graph;
        [SerializeField] int stop;
        [SerializeField] Renderer redLamp, amberLamp, greenLamp;

        MaterialPropertyBlock _block;
        TrafficLight _shown;
        bool _any;
        float _next;

        public int Stop => stop;
        public TrafficLight Shown => _shown;

        void Update()
        {
            if (graph == null || stop < 0 || stop >= graph.StopCount || Time.time < _next) return;
            _next = Time.time + 0.1f;
            var light = graph.LightAt(stop);
            if (_any && light == _shown) return;
            _any = true;
            _shown = light;
            Show(redLamp, Red, light == TrafficLight.Red);
            Show(amberLamp, Amber, light == TrafficLight.Amber);
            Show(greenLamp, Green, light == TrafficLight.Green);
        }

        void Show(Renderer lamp, Color colour, bool lit)
        {
            if (lamp == null) return;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor("_BaseColor", lit ? colour : colour * Dim);
            lamp.SetPropertyBlock(_block);
        }
    }
}
