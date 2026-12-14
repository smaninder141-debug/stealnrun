using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>One pellet of one shot, as the shooter saw it.</summary>
    public struct PelletReport : INetworkSerializable
    {
        /// <summary>Where the pellet stopped (for tracers and the server's line check).</summary>
        public Vector3 End;
        public bool HasTarget;
        public NetworkObjectReference Target;
        /// <summary>Hit point in the target's own space (see <see cref="IDamageable"/>).</summary>
        public Vector3 HitSpacePoint;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref End);
            serializer.SerializeValue(ref HasTarget);
            if (!HasTarget) return;
            serializer.SerializeValue(ref Target);
            serializer.SerializeValue(ref HitSpacePoint);
        }
    }
}
