using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>Greybox bullet tracers. Local presentation only.</summary>
    public static class ShotEffects
    {
        public static void Tracer(Vector3 from, Vector3 to, Material material, Color color)
        {
            var go = new GameObject("Tracer");
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.startColor = line.endColor = color;
            line.startWidth = 0.035f;
            line.endWidth = 0.015f;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            Object.Destroy(go, 0.06f);
        }
    }
}
