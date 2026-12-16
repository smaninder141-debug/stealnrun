using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>What an officer may do to the robber it is after (GDD §9.3), by that robber's heat.</summary>
    public enum PoliceForce : byte { Watch = 0, Taser = 1, Guns = 2 }

    /// <summary>One robber with heat as an officer knows them (GDD §9.3): the cops' map plus its own eyes.</summary>
    public readonly struct Suspect
    {
        /// <summary>The robber's heat. Only a robber with heat (more than 0) is a suspect.</summary>
        public readonly int heat;
        /// <summary>Spotted (GDD §4.3): some cop, player or officer, sees them, so their live position is known.</summary>
        public readonly bool spotted;
        /// <summary>This officer sees them itself.</summary>
        public readonly bool ownSight;
        /// <summary>Another officer that is up already has them as its target.</summary>
        public readonly bool claimed;
        /// <summary>This officer's own target.</summary>
        public readonly bool current;
        /// <summary>Where they are: live when seen, else the last known position (the centre of their search circle).</summary>
        public readonly Vector3 position;

        public Suspect(int heat, bool spotted, bool ownSight, bool claimed, bool current, Vector3 position)
        {
            this.heat = heat;
            this.spotted = spotted;
            this.ownSight = ownSight;
            this.claimed = claimed;
            this.current = current;
            this.position = position;
        }
    }

    /// <summary>
    /// The pure rules behind an AI officer (GDD §9.3): how much force a robber's heat allows, which robber to go after,
    /// where to keep behind a robber, where to look next in a search circle, whether a shot could hit a bystander, and
    /// when a weapon is ready again. No scene, no physics and no random numbers of its own (the caller passes them), so
    /// EditMode tests cover them. Distances between people are measured flat, on the ground.
    /// </summary>
    public static class PoliceMath
    {
        /// <summary>
        /// GDD §9.3: from <paramref name="gunsFromHeat"/> officers shoot, from <paramref name="taserFromHeat"/> they use the
        /// taser and tackle; below that (and with no heat at all) they only watch.
        /// </summary>
        public static PoliceForce ForceFor(int heat, int taserFromHeat, int gunsFromHeat)
        {
            if (heat <= 0) return PoliceForce.Watch;
            if (heat >= gunsFromHeat) return PoliceForce.Guns;
            if (heat >= taserFromHeat) return PoliceForce.Taser;
            return PoliceForce.Watch;
        }

        /// <summary>
        /// GDD §9.3: which of <paramref name="suspects"/> an officer standing at <paramref name="me"/> goes after, or -1 for
        /// none. A robber without heat is nobody's suspect, and one another officer already has is left to it below
        /// <paramref name="taserFromHeat"/> ("one unit comes to look"). First the robbers it sees itself (more force first,
        /// then the one it is already after, then the nearer); then the one it is already after; then other Spotted robbers
        /// (more heat first, then nearer); then search circles (more heat first, then nearer).
        /// </summary>
        public static int PickSuspect(IReadOnlyList<Suspect> suspects, Vector3 me, int taserFromHeat, int gunsFromHeat)
        {
            if (suspects == null) return -1;
            int best = -1;
            for (int i = 0; i < suspects.Count; i++)
            {
                var s = suspects[i];
                if (s.heat <= 0 || (s.claimed && s.heat < taserFromHeat)) continue;
                if (best < 0 || Before(s, suspects[best], me, taserFromHeat, gunsFromHeat)) best = i;
            }
            return best;
        }

        // 0: in this officer's own sight; 1: the one it is after; 2: Spotted by someone else; 3: Hunted (a search circle).
        static int Rank(Suspect s) => s.ownSight ? 0 : s.current ? 1 : s.spotted ? 2 : 3;

        static bool Before(Suspect a, Suspect b, Vector3 me, int taserFromHeat, int gunsFromHeat)
        {
            int ra = Rank(a), rb = Rank(b);
            if (ra != rb) return ra < rb;
            if (ra == 0)
            {
                var fa = ForceFor(a.heat, taserFromHeat, gunsFromHeat);
                var fb = ForceFor(b.heat, taserFromHeat, gunsFromHeat);
                if (fa != fb) return fa > fb;
                if (a.current != b.current) return a.current;
            }
            else if (ra >= 2 && a.heat != b.heat) return a.heat > b.heat;
            return Flat(me, a.position) < Flat(me, b.position);
        }

        /// <summary>
        /// GDD §9.3, a robber an officer only watches: the point <paramref name="distance"/> short of
        /// <paramref name="robber"/> on the flat line from <paramref name="me"/> (at the robber's height), or
        /// <paramref name="me"/> itself when already that close.
        /// </summary>
        public static Vector3 FollowPoint(Vector3 me, Vector3 robber, float distance)
        {
            Vector3 d = robber - me;
            d.y = 0f;
            float gap = d.magnitude;
            if (gap <= distance) return me;
            return robber - d / gap * distance;
        }

        /// <summary>
        /// GDD §4.3, §9.3: a spot to search inside the circle of <paramref name="radius"/> around <paramref name="centre"/>,
        /// every part of the flat disc as likely as any other (<paramref name="random01A"/> picks how far out,
        /// <paramref name="random01B"/> which way).
        /// </summary>
        public static Vector3 SearchPoint(Vector3 centre, float radius, float random01A, float random01B)
        {
            float r = Mathf.Max(0f, radius) * Mathf.Sqrt(Mathf.Clamp01(random01A));
            float angle = 2f * Mathf.PI * Mathf.Clamp01(random01B);
            return new Vector3(centre.x + r * Mathf.Cos(angle), centre.y, centre.z + r * Mathf.Sin(angle));
        }

        /// <summary>Distance between <paramref name="a"/> and <paramref name="b"/> on the ground (height ignored).</summary>
        public static float Flat(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// GDD §9.3: an officer has had the robber in its own sight since <paramref name="sightSince"/> (negative: not in
        /// sight now) for at least <paramref name="reactionSeconds"/>, so it may dart, shoot or tackle.
        /// </summary>
        public static bool Reacted(float now, float sightSince, float reactionSeconds) =>
            sightSince >= 0f && now - sightSince >= reactionSeconds;

        /// <summary>
        /// GDD §9.3: officers hold fire unless only the robber can be hit. Whether a body of <paramref name="radius"/>
        /// centred on <paramref name="centre"/> is inside the cone a round fired from <paramref name="origin"/> along
        /// <paramref name="dir"/> (normalised) can stray into, out to <paramref name="maxRange"/> (where a miss stops),
        /// with <paramref name="spreadDegrees"/> of spread. Bodies behind the shooter are safe; one right at the muzzle
        /// is not.
        /// </summary>
        public static bool InDangerCone(Vector3 origin, Vector3 dir, Vector3 centre, float radius, float maxRange, float spreadDegrees)
        {
            Vector3 v = centre - origin;
            float d = v.magnitude;
            if (d > maxRange) return false;
            if (d < 0.001f) return true;
            if (Vector3.Dot(v, dir) <= 0f) return false;
            return Vector3.Angle(dir, v) <= spreadDegrees + Mathf.Atan2(radius, d) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// GDD §9.3: <see cref="InDangerCone"/> for a long body such as a car: a capsule of <paramref name="radius"/> around
        /// the segment through <paramref name="centre"/> along <paramref name="axis"/> (normalised), <paramref name="halfLength"/>
        /// to each end, tested as overlapping spheres. A car parked beside the line of fire is safe; one across it is not.
        /// </summary>
        public static bool InDangerConeAlong(Vector3 origin, Vector3 dir, Vector3 centre, Vector3 axis, float halfLength, float radius,
            float maxRange, float spreadDegrees)
        {
            radius = Mathf.Max(0.01f, radius);
            float straight = Mathf.Max(0f, halfLength - radius);
            // Spheres half a radius apart: the gap between neighbours is under 3 % of the radius.
            int steps = Mathf.Max(1, Mathf.CeilToInt(straight * 2f / (radius * 0.5f)));
            for (int i = 0; i <= steps; i++)
            {
                Vector3 point = centre + axis * Mathf.Lerp(-straight, straight, (float)i / steps);
                if (InDangerCone(origin, dir, point, radius, maxRange, spreadDegrees)) return true;
            }
            return false;
        }

        /// <summary>
        /// GDD §9.3: when an officer's weapon is ready again after a round fired at <paramref name="now"/>. With rounds left
        /// in the magazine, after the weapon's own interval or the officer's <paramref name="shotSeconds"/>, whichever is
        /// longer; empty, after the reload (a player's taser and pistol reload times).
        /// </summary>
        public static float NextReady(float now, int roundsLeftAfterShot, float fireInterval, float shotSeconds, float reloadSeconds) =>
            roundsLeftAfterShot > 0
                ? now + Mathf.Max(fireInterval, shotSeconds)
                : now + Mathf.Max(fireInterval, reloadSeconds);

        // ------------------------------------------------------------ cruisers (GDD §9.3)

        /// <summary>
        /// GDD §9.3: whether a cruiser whose front bumper is at (<paramref name="x"/>, <paramref name="z"/>) in the frame of
        /// the robber's car (x to its right, z forward, from its middle) is alongside that car's rear quarter, where steering
        /// into it spins it (a PIT): level with its rear wheel, up to just short of its middle, beside it and close, not on
        /// top of it. Further back the cruiser would turn in behind the car and miss it.
        /// </summary>
        public static bool InPitWindow(float x, float z, float halfLength, float halfWidth, float myHalfWidth)
        {
            float side = Mathf.Abs(x);
            return z >= -halfLength * 0.8f && z <= halfLength * 0.1f
                && side >= halfWidth + myHalfWidth * 0.5f && side <= halfWidth + myHalfWidth + 2f;
        }

        /// <summary>
        /// GDD §9.3: whether a touch at (<paramref name="x"/>, <paramref name="z"/>) in the frame of the robber's car (x to
        /// its right, z forward, from its middle) is a PIT's: on the side of its rear quarter, not its back bumper or its front half.
        /// </summary>
        public static bool IsPitTouch(float x, float z, float halfLength, float halfWidth) =>
            z <= halfLength * 0.1f && z >= -halfLength * 1.05f && Mathf.Abs(x) >= halfWidth * 0.6f;

        /// <summary>
        /// The push (N s) across a car at <paramref name="lever"/> m from its middle that sets it turning at
        /// <paramref name="spinRadians"/> rad/s, for a car of yaw inertia <paramref name="yawInertia"/> kg m²: the turn a
        /// push gives is push times lever over inertia. Nothing too close to the middle, where it would only shove the car.
        /// </summary>
        public static float PitImpulse(float spinRadians, float yawInertia, float lever) =>
            lever < 0.5f || spinRadians <= 0f || yawInertia <= 0f ? 0f : spinRadians * yawInertia / lever;

        /// <summary>GDD §9.3: from taser heat a cruiser PITs a robber's car going at least <paramref name="pitMinKmh"/>; a slower one it rams head on.</summary>
        public static bool Pits(float carKmh, float pitMinKmh) => carKmh >= pitMinKmh;

        /// <summary>
        /// The impulse (N s) between two cars of mass <paramref name="me"/> and <paramref name="them"/> closing at
        /// <paramref name="closing"/> m/s along the contact normal, as two free bodies with restitution
        /// <paramref name="restitution"/>: (1 + e) m1 m2 / (m1 + m2) times the closing speed. Nothing if they are not closing.
        /// </summary>
        public static float RamImpulse(float me, float them, float closing, float restitution) =>
            closing <= 0f || me <= 0f || them <= 0f ? 0f : (1f + restitution) * me * them / (me + them) * closing;

        /// <summary>
        /// The share of a steady push a car of mass <paramref name="them"/> takes from one of mass <paramref name="me"/>
        /// pressing on it, of what the pusher would put into a wall: pushing a free car, the engine moves both, so the
        /// car pushed takes m_them / (m_me + m_them) of it.
        /// </summary>
        public static float PressShare(float me, float them) => me + them <= 0f ? 0f : them / (me + them);

        /// <summary>
        /// GDD §9.3, an officer with a cruiser on foot: back to the car once the job is better done by car. Nothing to do
        /// (patrol); the robber it is after more than <paramref name="remountRange"/> away, or driving off faster than it
        /// runs; a search circle more than <paramref name="remountRange"/> off. A cuff or a recovery is finished on foot.
        /// <paramref name="distance"/> is to the robber, or to the edge of the search circle.
        /// </summary>
        public static bool BackToCar(PoliceState job, float distance, bool targetDrivingOff, float remountRange)
        {
            switch (job)
            {
                case PoliceState.Patrol: return true;
                case PoliceState.Pursue: return targetDrivingOff || distance > remountRange;
                case PoliceState.Search: return distance > remountRange;
                default: return false;
            }
        }

        /// <summary>
        /// GDD §9.3, an officer in its cruiser: whether this job is done on foot once the car has stopped within
        /// dismountRange of it. A robber on foot, a robber to cuff, a bag, a search: yes. A robber in a car: only once that
        /// car has stood still long enough within dismountRange of the cruiser (from taser heat). Patrol: never.
        /// </summary>
        public static bool GetsOutFor(PoliceState job, bool targetInCar, bool carStoodStill)
        {
            switch (job)
            {
                case PoliceState.Pursue: return !targetInCar || carStoodStill;
                case PoliceState.Cuff:
                case PoliceState.Recover:
                case PoliceState.Search: return true;
                default: return false;
            }
        }
    }
}
