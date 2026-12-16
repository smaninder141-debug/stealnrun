using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>One crime in a witness call. <see cref="Id"/> 0: a weapon out (heat "at least", so it never adds up).</summary>
    public struct ReportedCrime
    {
        public Crime Crime;
        public int Id;

        public ReportedCrime(Crime crime, int id)
        {
            Crime = crime;
            Id = id;
        }
    }

    /// <summary>
    /// One pedestrian's phone call about one robber (GDD §9.1), and the rules around it. The pedestrian senses;
    /// this keeps the call: who it is about, the crimes seen, where the robber was last seen, and whether it goes
    /// through, is dropped, or is still on. Server only, plain C# so EditMode tests drive it.
    /// </summary>
    public sealed class Witness
    {
        public const ulong NoOne = ulong.MaxValue;

        /// <summary>Civilians phone crimes in. Tests that are not about them turn this off, so a passer-by cannot
        /// change a robber's heat in the middle of them; pedestrians then panic at any drawn gun, as before M7.3.</summary>
        public static bool Enabled = true;

        public enum Outcome : byte { Calling, Through, Dropped }

        readonly List<ReportedCrime> _crimes = new List<ReportedCrime>(4);

        /// <summary>Client id of the robber the call is about; <see cref="NoOne"/> when not on the phone.</summary>
        public ulong Robber { get; private set; } = NoOne;
        public float Started { get; private set; }
        public Vector3 LastSeen { get; private set; }
        public bool Calling => Robber != NoOne;
        public IReadOnlyList<ReportedCrime> Crimes => _crimes;

        /// <summary>
        /// Saw <paramref name="robber"/> commit <paramref name="crime"/>: starts a call, or adds it to the call about the
        /// same robber. False when already on the phone about someone else, or the robber is busted (GDD §4.5: they come
        /// back with heat 0, so nobody phones them in meanwhile); nothing changes then.
        /// </summary>
        public bool See(ulong robber, bool robberBusted, Crime crime, int id, Vector3 seenAt, float now)
        {
            if (robber == NoOne || robberBusted || (Calling && robber != Robber)) return false;
            if (!Calling)
            {
                Robber = robber;
                Started = now;
                _crimes.Clear();
            }
            LastSeen = seenAt;
            foreach (var c in _crimes)
                if (c.Crime == crime && c.Id == id) return true;
            _crimes.Add(new ReportedCrime(crime, id));
            return true;
        }

        /// <summary>
        /// Check the call now. Dropped the moment the robber is out of sight (or out of range) or busted (GDD §4.5: they
        /// come back with heat 0); through once it has lasted <paramref name="callSeconds"/> with them still in sight
        /// and not busted. The caller ends the call either way.
        /// </summary>
        public Outcome Tick(bool robberInSight, bool robberBusted, Vector3 seenAt, float now, float callSeconds)
        {
            if (!Calling || robberBusted || !robberInSight) return Outcome.Dropped;
            LastSeen = seenAt;
            return now - Started >= callSeconds ? Outcome.Through : Outcome.Calling;
        }

        public void Clear()
        {
            Robber = NoOne;
            _crimes.Clear();
        }

        // ------------------------------------------------------------ rules

        /// <summary>
        /// The hold-up rule (GDD §4.1): someone at <paramref name="from"/> facing <paramref name="forward"/> points a
        /// gun at <paramref name="target"/> when it is within <paramref name="range"/> and <paramref name="angle"/>
        /// degrees of where they face, on the ground plane.
        /// </summary>
        public static bool PointsAt(Vector3 from, Vector3 forward, Vector3 target, float range, float angle)
        {
            Vector3 to = target - from;
            to.y = 0f;
            forward.y = 0f;
            if (to.magnitude > range) return false;
            if (to.sqrMagnitude < 0.0001f) return true;
            return forward.sqrMagnitude > 0.0001f && Vector3.Angle(forward, to) <= angle;
        }

        /// <summary>How bad a crime is, for the one a witness call is shown as on the cops' map.</summary>
        public static int Severity(Crime crime)
        {
            switch (crime)
            {
                case Crime.WeaponSeen: return 1;
                case Crime.HotwireAlarm: return 2;
                case Crime.Carjacking: return 3;
                case Crime.HitAndRun: return 4;
                case Crime.FiredGun: return 5;
                case Crime.ShotAtPolice: return 6;
                case Crime.DownedOfficer: return 7;
                default: return 0;
            }
        }

        /// <summary>
        /// Heat after a call goes through: every crime in it, in the order seen, except those already counted
        /// (<paramref name="counted"/> holds the ids that have, from cops or other callers, and gains these).
        /// <paramref name="worst"/> is the worst crime in the call, counted or not.
        /// </summary>
        public static int AfterCall(int level, IReadOnlyList<ReportedCrime> crimes, HashSet<int> counted, Balance.HeatRules rules, out Crime worst)
        {
            worst = Crime.WeaponSeen;
            int best = -1;
            foreach (var c in crimes)
            {
                if (Severity(c.Crime) > best)
                {
                    best = Severity(c.Crime);
                    worst = c.Crime;
                }
                if (c.Id != 0 && !counted.Add(c.Id)) continue;
                level = HeatMath.AfterCrime(level, c.Crime, 1, rules);
            }
            return level;
        }
    }
}
