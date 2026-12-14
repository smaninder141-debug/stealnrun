using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>
    /// Anything a bullet can hurt. Hits travel over the network as a point in the target's own space,
    /// so the server judges them against where it sees the target (TECH §2).
    /// </summary>
    public interface IDamageable
    {
        bool CanBeHit { get; }
        /// <summary>Current speed in m/s, used to widen the server's tolerance for fast targets.</summary>
        float Speed { get; }
        Vector3 WorldToHitSpace(Vector3 worldPoint);
        /// <summary>Server: is this point really on the target? Returns where it is in the world now.</summary>
        bool ResolveHit(Vector3 hitSpacePoint, out Vector3 worldPoint);
        /// <summary>Server: apply one validated hit. Returns true if it put the target down.</summary>
        bool TakeHit(float damage, ulong attackerClientId, Vector3 hitSpacePoint, out bool critical);
    }
}
