using System.Collections.Generic;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// Server: keeps the traffic count on the lane network (GDD §9.1). Cars appear on free road, away from
    /// players once a session is under way; a wreck is cleared, and a stuck car put back on the road, once
    /// nobody is near enough to see it happen.
    /// </summary>
    public sealed class TrafficSpawner : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] LaneGraph graph;
        [Tooltip("Civilian car prefabs traffic is drawn from, each equally likely.")]
        [SerializeField] GameObject[] prefabs;

        /// <summary>PlayMode tests that are not about traffic switch it off before the scene loads.</summary>
        public static bool Enabled = true;

        public static TrafficSpawner Instance { get; private set; }

        readonly List<TrafficCar> _cars = new List<TrafficCar>();
        System.Random _rng = new System.Random(20260);
        bool _started;
        float _nextCheck;
        int _seed = 1;

        public IReadOnlyList<TrafficCar> Cars => _cars;

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        void Update()
        {
            var network = NetworkManager.Singleton;
            bool serverRunning = network != null && network.IsServer && network.IsListening;
            if (!serverRunning)
            {
                _started = false;
                _cars.Clear();
                return;
            }
            if (!Enabled || graph == null || prefabs == null || prefabs.Length == 0) return;
            if (!_started)
            {
                _started = true;
                FillUp(false);
            }
            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + 1f;
            Maintain();
        }

        /// <summary>Server, match reset: the cars were cleared with the rest; spread a new lot over the roads.</summary>
        public void ServerRespawnAll()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsServer || !_started) return;
            foreach (var car in _cars)
                if (car != null && car.IsSpawned) car.NetworkObject.Despawn(true);
            _cars.Clear();
            FillUp(false);
        }

        void Maintain()
        {
            // A carjacked car has no AI driver any more: it is an ordinary car now, and another takes its place.
            _cars.RemoveAll(c => c == null || !c.IsSpawned || c.Mode == TrafficMode.None);
            float away = balance.traffic.replaceMinDistance;
            for (int i = _cars.Count - 1; i >= 0; i--)
            {
                var car = _cars[i];
                bool wreck = car.Mode == TrafficMode.Wrecked;
                bool lost = car.Mode == TrafficMode.Driving && car.Lost;
                if (!wreck && !lost) continue;
                if (NearestPlayer(car.transform.position) < away) continue;
                if (wreck)
                {
                    car.NetworkObject.Despawn(true);
                    _cars.RemoveAt(i);
                }
                else if (FindSpot(true, out int link, out float along)) car.ServerPlace(link, along);
            }
            FillUp(true);
        }

        void FillUp(bool awayFromPlayers)
        {
            int want = balance.traffic.carCount;
            int guard = 0;
            while (Driving() < want && guard++ < want * 2)
            {
                if (!FindSpot(awayFromPlayers, out int link, out float along)) break;
                Spawn(link, along);
            }
        }

        int Driving()
        {
            int n = 0;
            foreach (var car in _cars)
                if (car != null && car.IsSpawned && car.Mode != TrafficMode.Wrecked) n++;
            return n;
        }

        void Spawn(int link, float along) => ServerSpawn(link, along);

        /// <summary>Server: a traffic car on <paramref name="link"/>, <paramref name="along"/> metres in, driving away at once (also for tests and the dev bots).</summary>
        public TrafficCar ServerSpawn(int link, float along)
        {
            var prefab = prefabs[_rng.Next(prefabs.Length)];
            Vector3 p = graph.PointOn(link, along) + Vector3.up * 0.2f;
            var instance = Instantiate(prefab, p, Quaternion.LookRotation(graph.Direction(link)));
            instance.GetComponent<NetworkObject>().Spawn(true);
            var car = instance.GetComponent<TrafficCar>();
            car.ServerBegin(graph, link, along, _seed++ * 7919);
            _cars.Add(car);
            return car;
        }

        /// <summary>
        /// A free stretch of straight road: no car within 10 m, nobody on foot within 5 m, and (when asked) at
        /// least the replacement distance from every player, or as far as the roads allow.
        /// </summary>
        bool FindSpot(bool awayFromPlayers, out int link, out float along)
        {
            float minDistance = balance.traffic.replaceMinDistance;
            float best = -1f;
            link = -1;
            along = 0f;
            if (_straights == null) FindStraights();
            if (_straightTotal <= 0f) return false;
            for (int attempt = 0; attempt < 80; attempt++)
            {
                // Anywhere along the straights, each metre as likely as any other.
                float pick = (float)_rng.NextDouble() * _straightTotal;
                int l = _straights[_straights.Count - 1];
                foreach (int s in _straights)
                {
                    float usable = graph.Length(s) - 9f;
                    if (pick < usable) { l = s; break; }
                    pick -= usable;
                }
                float length = graph.Length(l);
                float a = 3f + Mathf.Clamp(pick, 0f, length - 9f); // not right at a stop line
                Vector3 p = graph.PointOn(l, a);
                if (!Free(p)) continue;
                float score = awayFromPlayers ? NearestPlayer(p) : float.MaxValue;
                if (score >= minDistance)
                {
                    link = l;
                    along = a;
                    return true;
                }
                if (score > best)
                {
                    best = score;
                    link = l;
                    along = a;
                }
            }
            return link >= 0;
        }

        List<int> _straights;
        float _straightTotal;

        /// <summary>Road links long enough to start a car on (not bends, not inside junctions).</summary>
        void FindStraights()
        {
            _straights = new List<int>();
            _straightTotal = 0f;
            for (int l = 0; l < graph.LinkCount; l++)
            {
                if (!graph.IsRoad(l) || graph.Length(l) < 12f) continue;
                _straights.Add(l);
                _straightTotal += graph.Length(l) - 9f;
            }
        }

        static bool Free(Vector3 p)
        {
            foreach (var v in Vehicle.All)
                if (Flat(v.transform.position - p) < 10f) return false;
            foreach (var a in PlayerAvatar.All)
                if (Flat(a.transform.position - p) < 5f) return false;
            foreach (var officer in PoliceUnit.All)
                if (officer != null && Flat(officer.transform.position - p) < 5f) return false;
            return true;
        }

        static float Flat(Vector3 d) => new Vector2(d.x, d.z).magnitude;

        static float NearestPlayer(Vector3 p)
        {
            float nearest = float.MaxValue;
            foreach (var a in PlayerAvatar.All) nearest = Mathf.Min(nearest, Flat(a.transform.position - p));
            return nearest;
        }
    }
}
