using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// The pure rules behind a pedestrian (GDD §9.1): which way to walk on at a corner, whether a car is about to run
    /// them over and which way to step, which way to flee, and where one that went down comes back. No scene, so
    /// EditMode tests cover them. Everything is measured flat, on the ground.
    /// </summary>
    public static class PedestrianMath
    {
        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// The next sidewalk point to walk to from a point with these <paramref name="neighbours"/>, never straight back
        /// to <paramref name="cameFrom"/> unless it is the only way on. <paramref name="random01"/> picks among the rest.
        /// Returns -1 for a point with no neighbours.
        /// </summary>
        public static int NextNode(IReadOnlyList<int> neighbours, int cameFrom, float random01)
        {
            if (neighbours == null || neighbours.Count == 0) return -1;
            int choices = 0;
            for (int i = 0; i < neighbours.Count; i++) if (neighbours[i] != cameFrom) choices++;
            if (choices == 0) return neighbours[0];
            int pick = Mathf.Min(choices - 1, Mathf.FloorToInt(Mathf.Clamp01(random01) * choices));
            for (int i = 0; i < neighbours.Count; i++)
            {
                if (neighbours[i] == cameFrom) continue;
                if (pick-- == 0) return neighbours[i];
            }
            return neighbours[0];
        }

        /// <summary>
        /// Will a car at <paramref name="car"/> moving at <paramref name="carVelocity"/> pass within
        /// <paramref name="radius"/> of <paramref name="me"/> in the next <paramref name="lookAhead"/> seconds?
        /// A car that has already gone past, or is standing still, will not.
        /// </summary>
        public static bool WillPassClose(Vector3 me, Vector3 car, Vector3 carVelocity, float lookAhead, float radius)
        {
            Vector3 v = Flat(carVelocity), toMe = Flat(me - car);
            float speedSq = v.sqrMagnitude;
            if (speedSq < 0.01f) return false;
            float t = Vector3.Dot(toMe, v) / speedSq;
            if (t < 0f || t > lookAhead) return false;
            return (toMe - v * t).magnitude <= radius;
        }

        /// <summary>Which way to step out of a car's path: square to it, on the side <paramref name="me"/> is already on.</summary>
        public static Vector3 DodgeDirection(Vector3 me, Vector3 car, Vector3 carVelocity)
        {
            Vector3 v = Flat(carVelocity).normalized;
            if (v.sqrMagnitude < 0.01f) return Vector3.zero;
            Vector3 side = new Vector3(v.z, 0f, -v.x); // the car's right
            float onSide = Vector3.Dot(Flat(me - car), side);
            return onSide >= 0f ? side : -side;
        }

        /// <summary>Straight away from <paramref name="threat"/>; <paramref name="fallback"/> when standing on it.</summary>
        public static Vector3 FleeDirection(Vector3 me, Vector3 threat, Vector3 fallback)
        {
            Vector3 away = Flat(me - threat);
            if (away.sqrMagnitude > 0.0001f) return away.normalized;
            Vector3 f = Flat(fallback);
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }

        /// <summary>
        /// Where a pedestrian that went down comes back: one of the points at least <paramref name="minDistance"/> from
        /// every player (<paramref name="random01"/> picks which), or else the point furthest from the nearest player.
        /// </summary>
        public static int ReplacementNode(IReadOnlyList<Vector3> nodes, IReadOnlyList<Vector3> players, float minDistance, float random01)
        {
            if (nodes == null || nodes.Count == 0) return -1;
            int farEnough = 0, best = 0;
            float bestGap = -1f;
            for (int i = 0; i < nodes.Count; i++)
            {
                float gap = NearestGap(nodes[i], players);
                if (gap >= minDistance) farEnough++;
                if (gap > bestGap) { bestGap = gap; best = i; }
            }
            if (farEnough == 0) return best;
            int pick = Mathf.Min(farEnough - 1, Mathf.FloorToInt(Mathf.Clamp01(random01) * farEnough));
            for (int i = 0; i < nodes.Count; i++)
            {
                if (NearestGap(nodes[i], players) < minDistance) continue;
                if (pick-- == 0) return i;
            }
            return best;
        }

        /// <summary>Flat distance from <paramref name="point"/> to the nearest of <paramref name="players"/> (infinity with none).</summary>
        public static float NearestGap(Vector3 point, IReadOnlyList<Vector3> players)
        {
            float nearest = float.PositiveInfinity;
            if (players == null) return nearest;
            for (int i = 0; i < players.Count; i++)
                nearest = Mathf.Min(nearest, Flat(players[i] - point).magnitude);
            return nearest;
        }
    }
}
