using System.Collections.Generic;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// Server: sends AI police by the response table (GDD §9.3). The <see cref="PoliceSpawner"/>'s units are the patrols
    /// that are always there; when the highest heat among the robbers calls for more, the dispatcher sends more from the
    /// Station, one cruiser at a time, up to the global cap (12 − 2 × human cops). From heat 4 it also puts up a
    /// roadblock ahead of the hottest robber: cruisers parked across the road, their officers standing by them. When
    /// the heat has been lower for a while, the units no longer needed leave once no player can see them go. It only
    /// decides how many there are and where the roadblock stands; every officer still picks its own job.
    /// </summary>
    public sealed class PoliceDispatcher : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] PoliceSpawner spawner;
        [Tooltip("Places for a roadblock. Each child of a place is where one cruiser parks, across the road.")]
        [SerializeField] Transform[] roadblockPoints;

        // How often it looks at the heat (s), how far beside its car a roadblock officer stands (m), and how near
        // another car may be to a roadblock car's place (m).
        const float LookSeconds = 0.5f, PostGap = 3f, CarClearance = 5f;

        /// <summary>PlayMode tests and dev checks written for the fixed patrols switch it off before the scene loads.</summary>
        public static bool Enabled = true;
        /// <summary>Tests: answer this heat whatever the robbers have (null: the robbers' heat).</summary>
        public static int? TestHeat;

        public static PoliceDispatcher Instance { get; private set; }
        /// <summary>The response table is in force: officers also keep to its number per robber.</summary>
        public static bool Active => Enabled && Instance != null;

        readonly List<PoliceUnit> _extras = new List<PoliceUnit>();
        readonly List<PoliceUnit> _crew = new List<PoliceUnit>();
        readonly List<Vector3> _places = new List<Vector3>();
        int _roadblock = -1, _heldHeat;
        float _nextLook, _nextDispatch, _heldUntil;
        // A cop player's request (GDD §5): the roadblock stands until then, and the next request is taken from then.
        float _requestUntil = -1f, _requestReadyAt;

        /// <summary>Server: the heat it answers now (a fall is followed late).</summary>
        public int Heat => _heldHeat;
        /// <summary>Server: how many AI units it wants alive, and how many the cap allows.</summary>
        public int Wanted { get; private set; }
        public int Cap { get; private set; }
        /// <summary>Server: the units it sent on top of the patrols.</summary>
        public IReadOnlyList<PoliceUnit> Extras => _extras;
        /// <summary>Server: the officers at the roadblock, and which place it stands at (-1: none).</summary>
        public IReadOnlyList<PoliceUnit> RoadblockCrew => _crew;
        public int RoadblockPlace => _roadblock;
        public int RoadblockPlaces => roadblockPoints != null ? roadblockPoints.Length : 0;
        public Transform RoadblockPoint(int place) => roadblockPoints[place];

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        void Update()
        {
            var network = NetworkManager.Singleton;
            bool serverRunning = network != null && network.IsServer && network.IsListening && !network.ShutdownInProgress;
            if (!serverRunning)
            {
                _extras.Clear();
                _crew.Clear();
                _roadblock = -1;
                _heldHeat = 0;
                return;
            }
            if (!Enabled || balance == null || spawner == null || !PoliceSpawner.Enabled) return;
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + LookSeconds;
            Look(Time.time);
        }

        void Look(float now)
        {
            _extras.RemoveAll(u => u == null || !u.IsSpawned);
            _crew.RemoveAll(u => u == null || !u.IsSpawned);
            if (!MatchManager.PlayingNow)
            {
                if (_extras.Count > 0 || _roadblock >= 0) ServerStandDown();
                return;
            }
            var p = balance.police;

            int highest = 0;
            PlayerAvatar hottest = null;
            foreach (var robber in PlayerAvatar.All)
            {
                if (robber == null || !robber.IsSpawned || robber.Match.Team != Team.Robbers || robber.Health.IsBusted) continue;
                int level = TestHeat ?? HeatSystem.LevelOf(robber);
                if (level > highest) { highest = level; hottest = robber; }
            }

            int held = DispatchMath.HeldHeat(_heldHeat, highest, now, _heldUntil);
            if (highest >= _heldHeat || held != _heldHeat) _heldUntil = now + p.standDownSeconds;
            if (held != _heldHeat) Debug.Log($"[Dispatch] heat {_heldHeat} -> {held}");
            _heldHeat = held;

            int patrols = spawner.Units.Count - _extras.Count;
            Cap = DispatchMath.Cap(TeamManager.Count(Team.Cops), p.unitCap, p.capPerHumanCop);
            Wanted = DispatchMath.Wanted(_heldHeat, p.unitsByHeat, patrols, Cap);

            int crew = CrewAt(0);
            bool block = DispatchMath.Roadblock(_heldHeat, p.roadblockFromHeat, Wanted, patrols, crew, RoadblockPlaces);
            bool asked = now < _requestUntil; // a cop's roadblock stands its time whatever the heat
            if (!block && !asked && _roadblock >= 0) LiftRoadblock();
            if (block && _roadblock < 0 && hottest != null && spawner.Units.Count + crew <= Wanted) PutUpRoadblock(hottest);

            int alive = spawner.Units.Count;
            int kept = block && _roadblock < 0 ? crew : 0; // room kept for the roadblock's crew until it is up
            if (alive + kept < Wanted)
            {
                if (now < _nextDispatch) return;
                var unit = spawner.ServerAddCruiserUnit();
                if (unit == null) return; // no room on the Station road yet
                _extras.Add(unit);
                _nextDispatch = now + p.dispatchSeconds;
                Debug.Log($"[Dispatch] {unit.OfficerName} sent from the Station: {spawner.Units.Count} of {Wanted} units (heat {_heldHeat}, cap {Cap})");
            }
            else if (alive > Wanted) RetireOne();
        }

        int CrewAt(int place) =>
            roadblockPoints != null && place < roadblockPoints.Length && roadblockPoints[place] != null ? roadblockPoints[place].childCount : 0;

        // ------------------------------------------------------------ roadblock

        /// <summary>
        /// Server: a cop player asks for a roadblock (GDD §5). It goes up at the place nearest them and stands
        /// <c>roadblockRequestSeconds</c>; the next request is taken <c>roadblockRequestCooldown</c> after this one.
        /// The answer is one line for the cop's screen.
        /// </summary>
        public string ServerRequestRoadblock(PlayerAvatar cop)
        {
            var p = balance.police;
            float now = Time.time;
            if (!MatchManager.PlayingNow || !PoliceSpawner.Enabled) return "No units on duty";
            if (RoadblockPlaces == 0) return "No place for a roadblock here";
            if (_roadblock >= 0) return $"A roadblock is already up at {PlaceName(_roadblock)}";
            if (now < _requestReadyAt) return $"Next roadblock in {Mathf.CeilToInt(_requestReadyAt - now)} s";
            Cap = DispatchMath.Cap(TeamManager.Count(Team.Cops), p.unitCap, p.capPerHumanCop);
            if (spawner.Units.Count + CrewAt(0) > Cap) return "No units free";
            if (!PutUpRoadblock(cop.transform.position, 0f, cop.PlayerName.Value.ToString())) return "The road is not clear: try again";
            _requestUntil = now + p.roadblockRequestSeconds;
            _requestReadyAt = now + p.roadblockRequestCooldown;
            return $"Roadblock at {PlaceName(_roadblock)} for {p.roadblockRequestSeconds:0} s";
        }

        string PlaceName(int place) => roadblockPoints[place].name.Replace("Roadblock_", "");

        void PutUpRoadblock(PlayerAvatar robber)
        {
            var heat = robber.Heat;
            Vector3 at = heat == null || heat.Spotted || heat.Level <= 0 ? robber.transform.position : heat.LastKnown;
            PutUpRoadblock(at, balance.police.roadblockMinDistance, robber.PlayerName.Value.ToString());
        }

        /// <summary>The roadblock at the place nearest <paramref name="at"/> that is at least <paramref name="minDistance"/> from it.</summary>
        bool PutUpRoadblock(Vector3 at, float minDistance, string who)
        {
            _places.Clear();
            foreach (var point in roadblockPoints) _places.Add(point != null ? point.position : at);
            int place = DispatchMath.PickRoadblock(_places, at, minDistance);
            if (place < 0) return false;
            var root = roadblockPoints[place];
            for (int i = 0; i < root.childCount; i++)
                if (!Clear(root.GetChild(i).position)) return false; // someone is parked or driving there: look again shortly

            for (int i = 0; i < root.childCount; i++)
            {
                var car = root.GetChild(i);
                // Behind its car as the robber comes: the car is cover, and the officer faces the way the robber comes from.
                float side = Vector3.Dot(car.position - at, car.right) >= 0f ? 1f : -1f;
                Vector3 post = car.position + car.right * (side * PostGap);
                Vector3 look = car.position - car.right * (side * 10f);
                var unit = spawner.ServerAddRoadblockUnit(car.position, car.rotation, post, look);
                if (unit == null) continue;
                _extras.Add(unit);
                _crew.Add(unit);
            }
            if (_crew.Count == 0) return false;
            _roadblock = place;
            Debug.Log($"[Dispatch] roadblock up at {root.name} with {_crew.Count} unit(s), {PoliceMath.Flat(root.position, at):0} m from {who}");
            return true;
        }

        void LiftRoadblock()
        {
            foreach (var unit in _crew)
                if (unit != null && unit.IsSpawned) unit.ServerUnpost();
            Debug.Log($"[Dispatch] roadblock lifted ({_crew.Count} unit(s) back on patrol)");
            _crew.Clear();
            _roadblock = -1;
        }

        static bool Clear(Vector3 at)
        {
            foreach (var car in Vehicle.All)
                if (car != null && car.IsSpawned && PoliceMath.Flat(car.transform.position, at) < CarClearance) return false;
            return true;
        }

        // ------------------------------------------------------------ standing down

        /// <summary>One unit too many leaves: the newest that is on patrol (or down) and that no player can see go.</summary>
        void RetireOne()
        {
            for (int i = _extras.Count - 1; i >= 0; i--)
            {
                var unit = _extras[i];
                if (_crew.Contains(unit)) continue;
                if (unit.State != PoliceState.Patrol && unit.State != PoliceState.Down) continue;
                if (!Unseen(unit)) continue;
                _extras.RemoveAt(i);
                Debug.Log($"[Dispatch] {unit.OfficerName} stood down: {spawner.Units.Count - 1} of {Wanted} units (heat {_heldHeat})");
                spawner.ServerRemove(unit);
                return;
            }
        }

        bool Unseen(PoliceUnit unit)
        {
            float range = balance.police.retireRange;
            var car = unit.Cruiser != null && unit.Cruiser.IsSpawned ? unit.Cruiser.Vehicle : null;
            Vector3 body = unit.transform.position + Vector3.up;
            foreach (var player in PlayerAvatar.All)
            {
                if (player == null || !player.IsSpawned) continue;
                Vector3 eye = player.EyePosition;
                if (!unit.InCar && PoliceMath.Flat(eye, body) <= range && HeatSystem.ClearView(eye, body, range)) return false;
                if (car != null && PoliceMath.Flat(eye, car.transform.position) <= range && HeatSystem.CanSeeCar(eye, car, range)) return false;
            }
            return true;
        }

        /// <summary>Server, match reset (Prep, Lobby): only the patrols are left, and no roadblock.</summary>
        public void ServerStandDown()
        {
            foreach (var unit in _extras)
                if (unit != null && unit.IsSpawned) spawner.ServerRemove(unit);
            if (_extras.Count > 0 || _roadblock >= 0) Debug.Log($"[Dispatch] stood down: {_extras.Count} unit(s) sent home");
            _extras.Clear();
            _crew.Clear();
            _roadblock = -1;
            _heldHeat = 0;
            _heldUntil = _nextDispatch = _requestReadyAt = 0f;
            _requestUntil = -1f;
            Wanted = spawner != null ? spawner.Units.Count : 0;
        }

        void OnDrawGizmos()
        {
            if (roadblockPoints == null) return;
            Gizmos.color = new Color(0.25f, 0.5f, 0.95f);
            foreach (var point in roadblockPoints)
            {
                if (point == null) continue;
                for (int i = 0; i < point.childCount; i++)
                {
                    var car = point.GetChild(i);
                    Gizmos.matrix = Matrix4x4.TRS(car.position + Vector3.up * 0.7f, car.rotation, Vector3.one);
                    Gizmos.DrawWireCube(Vector3.zero, new Vector3(1.9f, 1.4f, 4.6f));
                }
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
