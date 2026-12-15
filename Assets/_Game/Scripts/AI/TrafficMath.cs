using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>Pure traffic rules and geometry (GDD §9.1). No Unity objects, so EditMode tests can check them.</summary>
    public static class TrafficMath
    {
        /// <summary>
        /// The colour of one signal group at <paramref name="time"/>. Each phase runs green, amber, then all red;
        /// phase 0 gets <paramref name="mainGreen"/> seconds of green, the others <paramref name="sideGreen"/>.
        /// </summary>
        public static TrafficLight Signal(double time, int[] phases, int group, float mainGreen, float sideGreen,
            float amber, float allRed)
        {
            if (phases == null || phases.Length == 0) return TrafficLight.Green;
            double cycle = 0;
            for (int p = 0; p < phases.Length; p++) cycle += (p == 0 ? mainGreen : sideGreen) + amber + allRed;
            double t = time % cycle;
            if (t < 0) t += cycle;
            for (int p = 0; p < phases.Length; p++)
            {
                float green = p == 0 ? mainGreen : sideGreen;
                float span = green + amber + allRed;
                if (t < span)
                {
                    if ((phases[p] & (1 << group)) == 0) return TrafficLight.Red;
                    if (t < green) return TrafficLight.Green;
                    return t < green + amber ? TrafficLight.Amber : TrafficLight.Red;
                }
                t -= span;
            }
            return TrafficLight.Red;
        }

        /// <summary>
        /// On amber a driver goes on only when they could not stop comfortably before the line.
        /// </summary>
        public static bool GoesOnAmber(float distanceToLine, float speed, float comfortBrake) =>
            distanceToLine < speed * speed / (2f * Mathf.Max(0.1f, comfortBrake));

        /// <summary>The fastest a car can go now and still slow to <paramref name="endSpeed"/> within <paramref name="distance"/>.</summary>
        public static float SpeedToStopIn(float distance, float brake, float endSpeed = 0f) =>
            Mathf.Sqrt(Mathf.Max(0f, endSpeed * endSpeed + 2f * brake * Mathf.Max(0f, distance)));

        /// <summary>
        /// The speed for the bend at <paramref name="b"/> between points a and c, from the radius of the circle
        /// through the corner and the sideways grip allowed. Straight on gives infinity.
        /// </summary>
        public static float CornerSpeed(Vector3 a, Vector3 b, Vector3 c, float lateralAccel)
        {
            Vector3 ab = b - a, bc = c - b;
            ab.y = bc.y = 0f;
            float lab = ab.magnitude, lbc = bc.magnitude;
            if (lab < 0.01f || lbc < 0.01f) return float.PositiveInfinity;
            float angle = Vector3.Angle(ab, bc) * Mathf.Deg2Rad;
            if (angle < 0.02f) return float.PositiveInfinity;
            float radius = Mathf.Min(lab, lbc) / (2f * Mathf.Sin(angle * 0.5f));
            return Mathf.Sqrt(lateralAccel * radius);
        }

        /// <summary>0 straight on, 1 right turn, 2 left turn (traffic keeps right).</summary>
        public static int TurnRank(Vector3 enter, Vector3 leave)
        {
            enter.y = leave.y = 0f;
            float angle = Vector3.SignedAngle(enter, leave, Vector3.up);
            if (Mathf.Abs(angle) < 30f) return 0;
            return angle > 0f ? 1 : 2;
        }

        /// <summary>
        /// Steering for pure pursuit: the wheel turn that puts the car on a circle through the target point,
        /// as a fraction of the steering lock (-1 left .. 1 right).
        /// </summary>
        public static float PursuitSteer(Vector3 position, Vector3 forward, Vector3 target, float wheelBase, float maxSteerDegrees)
        {
            Vector3 to = target - position;
            to.y = forward.y = 0f;
            float distance = to.magnitude;
            if (distance < 0.01f || maxSteerDegrees <= 0f) return 0f;
            float alpha = Vector3.SignedAngle(forward, to, Vector3.up) * Mathf.Deg2Rad;
            float wheel = Mathf.Atan2(2f * wheelBase * Mathf.Sin(alpha), distance) * Mathf.Rad2Deg;
            return Mathf.Clamp(wheel / maxSteerDegrees, -1f, 1f);
        }

        /// <summary>
        /// A siren asks for the road when it is within <paramref name="range"/> and closing in, or close behind.
        /// </summary>
        public static bool SirenWantsWay(Vector3 me, Vector3 myForward, Vector3 siren, Vector3 sirenVelocity, float range)
        {
            Vector3 d = siren - me;
            d.y = 0f;
            float distance = d.magnitude;
            if (distance > range) return false;
            if (distance < 0.5f) return true;
            float closing = Vector3.Dot(sirenVelocity, -d / distance);
            if (closing > 1f) return true;
            myForward.y = 0f;
            return distance < range * 0.4f && Vector3.Dot(d, myForward) < 0f;
        }

        /// <summary>Where along a b the point falls (0..1), and how far it is from the segment, on the ground plane.</summary>
        public static float ProjectOnSegment(Vector3 p, Vector3 a, Vector3 b, out float distance)
        {
            Vector3 ab = b - a, ap = p - a;
            ab.y = ap.y = 0f;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-6f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / len2) : 0f;
            distance = (ap - ab * t).magnitude;
            return t;
        }

        /// <summary>
        /// Where a point lies along a path: distance along it from the first point, and distance off it.
        /// <paramref name="along"/> holds the running length at each point. False when it is off the path's ends.
        /// </summary>
        public static bool ProjectOnPath(Vector3 p, IReadOnlyList<Vector3> path, IReadOnlyList<float> along,
            out float s, out float offset)
        {
            s = 0f;
            offset = float.PositiveInfinity;
            bool end = true;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                float t = ProjectOnSegment(p, path[i], path[i + 1], out float d);
                if (d >= offset) continue;
                offset = d;
                s = Mathf.Lerp(along[i], along[i + 1], t);
                end = (i == 0 && t <= 0f) || (i + 2 == path.Count && t >= 1f);
            }
            return !end;
        }

        /// <summary>Two polylines cross somewhere other than a shared first point.</summary>
        public static bool PathsCross(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b)
        {
            for (int i = 0; i + 1 < a.Count; i++)
                for (int j = 0; j + 1 < b.Count; j++)
                {
                    if (i == 0 && j == 0 && (a[0] - b[0]).sqrMagnitude < 0.01f) continue;
                    if (SegmentsCross(a[i], a[i + 1], b[j], b[j + 1])) return true;
                }
            return false;
        }

        public static bool SegmentsCross(Vector3 a1, Vector3 a2, Vector3 b1, Vector3 b2)
        {
            float d1 = Cross(b1, b2, a1), d2 = Cross(b1, b2, a2), d3 = Cross(a1, a2, b1), d4 = Cross(a1, a2, b2);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        static float Cross(Vector3 o, Vector3 a, Vector3 b) => (a.x - o.x) * (b.z - o.z) - (a.z - o.z) * (b.x - o.x);
    }
}
