using System.Collections;
using NUnit.Framework;
using StealAndRun.AI;
using StealAndRun.Match;
using StealAndRun.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// The police dispatcher (GDD §9.3) on the host: units by the response table, the roadblock from heat 4, and
    /// standing down. The heat it answers is set directly (<see cref="PoliceDispatcher.TestHeat"/>) while the robber
    /// stays clean, so the officers only patrol and nothing they do changes the count.
    /// </summary>
    public class DispatchTests : SandboxTestBase
    {
        protected override bool WithPolice => true;
        protected override bool WithCruisers => true;
        protected override bool WithDispatcher => true;

        Balance _rules;
        float _dispatch, _standDown, _retire;

        [TearDown]
        public void Restore()
        {
            PoliceDispatcher.TestHeat = null;
            if (_rules == null) return;
            _rules.police.dispatchSeconds = _dispatch;
            _rules.police.standDownSeconds = _standDown;
            _rules.police.retireRange = _retire;
            _rules = null;
        }

        IEnumerator StartPlay()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && PlayerAvatar.Local != null
                && PlayerAvatar.Local.Match.Team != Team.None && PoliceDispatcher.Instance != null, 10f);
            _rules = MatchManager.Instance.Balance;
            _dispatch = _rules.police.dispatchSeconds;
            _standDown = _rules.police.standDownSeconds;
            _retire = _rules.police.retireRange;
            _rules.police.dispatchSeconds = 0.6f; // the test does not wait 4 s for each unit
            int patrols = _rules.police.footUnits + _rules.police.cruiserUnits;
            yield return WaitUntil(() => PoliceUnit.All.Count >= patrols, 10f);
            var match = MatchManager.Instance;
            PlayerAvatar.Local.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            yield return new WaitForSeconds(0.5f);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(patrols, PoliceUnit.All.Count, "only the patrols with no heat");
        }

        [UnityTest]
        public IEnumerator More_units_come_as_the_heat_rises_and_leave_when_it_falls()
        {
            yield return StartPlay();
            var dispatcher = PoliceDispatcher.Instance;
            int patrols = PoliceUnit.All.Count;

            // Short stand-down, set before the heat rises: the dispatcher fixes when it may stand down while the
            // heat is up, so a wait shortened afterwards would come too late. Extra units leave once nobody can
            // see them (here: at once).
            _rules.police.standDownSeconds = 1f;
            _rules.police.retireRange = 0f;

            PoliceDispatcher.TestHeat = 3;
            yield return WaitUntil(() => PoliceUnit.All.Count >= 4, 15f);
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(4, PoliceUnit.All.Count, "heat 3: four units");
            Assert.AreEqual(12, dispatcher.Cap, "a robber alone: no human cops");
            Assert.AreEqual(-1, dispatcher.RoadblockPlace, "no roadblock below heat 4");
            foreach (var unit in dispatcher.Extras) Assert.IsNotNull(unit.Cruiser, "sent by car");

            // Heat gone: after the stand-down wait, the extra units leave.
            PoliceDispatcher.TestHeat = 0;
            yield return WaitUntil(() => PoliceUnit.All.Count == patrols, 15f);
            Assert.AreEqual(patrols, PoliceUnit.All.Count, "back to the patrols");
            // Only cruisers with an AI officer: the dev lot also parks one for cop players.
            int manned = 0;
            foreach (var cruiser in PoliceCruiser.All) if (cruiser.Officer != null) manned++;
            Assert.AreEqual(patrols, manned + _rules.police.footUnits, "their cruisers went with them");
        }

        [UnityTest]
        public IEnumerator Heat_four_puts_up_a_roadblock_ahead_of_the_robber()
        {
            yield return StartPlay();
            var dispatcher = PoliceDispatcher.Instance;
            var robber = PlayerAvatar.Local;

            PoliceDispatcher.TestHeat = 4;
            yield return WaitUntil(() => dispatcher.RoadblockPlace >= 0 && PoliceUnit.All.Count >= 6, 25f);
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(6, PoliceUnit.All.Count, "heat 4: six units");
            Assert.GreaterOrEqual(dispatcher.RoadblockPlace, 0, "a roadblock is up");
            Assert.AreEqual(2, dispatcher.RoadblockCrew.Count, "one cruiser across each lane");

            var place = dispatcher.RoadblockPoint(dispatcher.RoadblockPlace);
            Assert.GreaterOrEqual(PoliceMath.Flat(place.position, robber.transform.position), _rules.police.roadblockMinDistance - 1f,
                "ahead of the robber, not on top of them");
            int i = 0;
            foreach (var unit in dispatcher.RoadblockCrew)
            {
                var car = place.GetChild(i++);
                Assert.IsFalse(unit.InCar, "the crew stands by its car");
                Assert.IsTrue(unit.Posted);
                Assert.Less(PoliceMath.Flat(unit.Cruiser.transform.position, car.position), 1.5f, "the cruiser stands on its lane");
                Assert.Less(Quaternion.Angle(unit.Cruiser.transform.rotation, car.rotation), 15f, "across the road");
                Assert.Less(PoliceMath.Flat(unit.transform.position, car.position), 6f, "its officer beside it");
            }

            // A match reset leaves only the patrols.
            MatchManager.Instance.ServerSkipPhase(); // Results
            yield return new WaitForSeconds(0.5f);
            MatchManager.Instance.ServerSkipPhase(); // Lobby: the world is reset
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(_rules.police.footUnits + _rules.police.cruiserUnits, PoliceUnit.All.Count, "the lobby has only the patrols");
            Assert.AreEqual(-1, dispatcher.RoadblockPlace);
        }
    }
}
