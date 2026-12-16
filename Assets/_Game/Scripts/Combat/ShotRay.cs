using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>
    /// What a shot hits (GDD §8.1): solid things plus body hitboxes, which are triggers on their own layer (TECH §6.8).
    /// One rule for players' shots (<see cref="WeaponHandler"/>) and AI officers' shots (GDD §9.3).
    /// </summary>
    public static class ShotRay
    {
        /// <summary>Solid things plus body hitboxes.</summary>
        public const int Mask = (1 << 0) | (1 << Layers.World) | (1 << Layers.VisionBlocker) | (1 << Layers.Vehicle)
                                | (1 << Layers.Hitbox);
        /// <summary>The static world only: what the server's rough line-of-sight check on a shot looks against.</summary>
        public const int CoverMask = (1 << 0) | (1 << Layers.World) | (1 << Layers.VisionBlocker);

        static readonly RaycastHit[] s_hits = new RaycastHit[16];

        /// <summary>
        /// The nearest thing on the line from <paramref name="origin"/> out to <paramref name="distance"/>, skipping
        /// anything under <paramref name="shooter"/> or <paramref name="ownCar"/> (either may be null) and triggers that
        /// are not hitboxes. Returns whether anything was hit.
        /// </summary>
        public static bool Cast(Vector3 origin, Vector3 direction, float distance, Transform shooter, Transform ownCar, out RaycastHit nearest)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, s_hits, distance, Mask, QueryTriggerInteraction.Collide);
            nearest = default;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hitCollider = s_hits[i].collider;
                if (hitCollider.isTrigger && hitCollider.gameObject.layer != Layers.Hitbox) continue;
                var t = hitCollider.transform;
                if ((shooter != null && t.IsChildOf(shooter)) || (ownCar != null && t.IsChildOf(ownCar))) continue;
                if (s_hits[i].distance < best) { best = s_hits[i].distance; nearest = s_hits[i]; }
            }
            return best < float.MaxValue;
        }
    }
}
