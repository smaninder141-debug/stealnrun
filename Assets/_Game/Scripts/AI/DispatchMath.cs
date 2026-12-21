using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// The pure rules behind the police dispatcher (GDD §9.3): how many AI units may be alive, how many the highest heat
    /// calls for, how many go after one robber, and where a roadblock goes. No scene and no clock, so EditMode tests
    /// cover them.
    /// </summary>
    public static class DispatchMath
    {
        /// <summary>GDD §9.3, the global cap: <paramref name="unitCap"/> − <paramref name="perHumanCop"/> × human cops, never below 0.</summary>
        public static int Cap(int humanCops, int unitCap, int perHumanCop) =>
            Mathf.Max(0, unitCap - perHumanCop * Mathf.Max(0, humanCops));

        /// <summary>
        /// GDD §9.3, the response table: the AI units that answer <paramref name="heat"/>. <paramref name="unitsByHeat"/>
        /// is indexed by heat; heat past its end uses the last entry, no heat is 0.
        /// </summary>
        public static int UnitsFor(int heat, IReadOnlyList<int> unitsByHeat)
        {
            if (heat <= 0 || unitsByHeat == null || unitsByHeat.Count == 0) return 0;
            return Mathf.Max(0, unitsByHeat[Mathf.Min(heat, unitsByHeat.Count - 1)]);
        }

        /// <summary>
        /// How many AI units should be alive: the units on patrol anyway, or the table's number for the highest heat if
        /// that is more, and never more than the cap leaves room for.
        /// </summary>
        public static int Wanted(int highestHeat, IReadOnlyList<int> unitsByHeat, int patrolUnits, int cap) =>
            Mathf.Min(Mathf.Max(0, cap), Mathf.Max(Mathf.Max(0, patrolUnits), UnitsFor(highestHeat, unitsByHeat)));

        /// <summary>
        /// The heat the dispatcher answers: it follows a rise at once and a fall only once <paramref name="now"/> has
        /// reached <paramref name="heldUntil"/> (the stand-down wait, restarted by the caller at each rise).
        /// </summary>
        public static int HeldHeat(int held, int highest, float now, float heldUntil) =>
            highest >= held || now >= heldUntil ? highest : held;

        /// <summary>
        /// GDD §9.3: a roadblock goes up from <paramref name="fromHeat"/>, when there is a place for one and the units
        /// wanted leave room for its <paramref name="crew"/> beside the patrols.
        /// </summary>
        public static bool Roadblock(int heat, int fromHeat, int wanted, int patrolUnits, int crew, int places) =>
            places > 0 && crew > 0 && heat >= fromHeat && wanted - Mathf.Max(0, patrolUnits) >= crew;

        /// <summary>
        /// Where the roadblock goes: the place nearest the robber that is at least <paramref name="minDistance"/> away
        /// (measured flat), so it is ahead of them and not on top of them. -1 when every place is nearer than that.
        /// </summary>
        public static int PickRoadblock(IReadOnlyList<Vector3> places, Vector3 robber, float minDistance)
        {
            if (places == null) return -1;
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < places.Count; i++)
            {
                float d = PoliceMath.Flat(places[i], robber);
                if (d < minDistance || d >= bestDistance) continue;
                best = i;
                bestDistance = d;
            }
            return best;
        }

        /// <summary>
        /// GDD §9.3: enough units are after this robber already (the table's number for their heat), so another officer
        /// who does not see them himself leaves them to those.
        /// </summary>
        public static bool EnoughAfter(int othersAfter, int heat, IReadOnlyList<int> unitsByHeat) =>
            othersAfter >= Mathf.Max(1, UnitsFor(heat, unitsByHeat));
    }
}
