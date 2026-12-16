using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>
    /// Someone on foot a car can run into who is not a player: a pedestrian (GDD §9.1) or an AI officer (GDD §9.3). The
    /// machine simulating the car finds them on the AI layer; the server decides what happens to them (GDD §6.3).
    /// </summary>
    public interface ICarVictim
    {
        /// <summary>Up and in the world: a car can hurt them now.</summary>
        bool CanBeHit { get; }
        Transform transform { get; }
        NetworkObject NetworkObject { get; }
        /// <summary>
        /// Server: a car moving at <paramref name="carVelocity"/> ran into them, driven by
        /// <paramref name="driverClientId"/> (or nobody, <c>ulong.MaxValue</c>). The same knock-down speeds as for players.
        /// </summary>
        void HitByCar(Vector3 carVelocity, ulong driverClientId);
    }
}
