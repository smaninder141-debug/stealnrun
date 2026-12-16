using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>What a car with this component is doing. None: an ordinary car (parked, or a player's).</summary>
    public enum TrafficMode : byte { None, Driving, Wrecked }

    /// <summary>Why a traffic car is slowing or stopped (server; for tests and the dev bots).</summary>
    public enum TrafficHold : byte { None, Bend, Light, Yield, Vehicle, Person, Siren, Carjack }

    /// <summary>
    /// A car's pose in 20 bytes: position, rotation in steps of 0.0055°, and the network clock in milliseconds
    /// (it wraps every 65 s; a pose is never that old when it arrives).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CarPose : INetworkSerializeByMemcpy, IEquatable<CarPose>
    {
        const float AngleScale = 32767f / 180f;

        public Vector3 position;
        public short pitch, yaw, roll;
        public ushort ms;

        public static CarPose From(Transform t, double time)
        {
            Vector3 e = t.rotation.eulerAngles;
            return new CarPose { position = t.position, pitch = Pack(e.x), yaw = Pack(e.y), roll = Pack(e.z), ms = Clock(time) };
        }

        public Quaternion Rotation => Quaternion.Euler(pitch / AngleScale, yaw / AngleScale, roll / AngleScale);

        public static ushort Clock(double time) => (ushort)((long)Math.Floor(time * 1000.0) & 0xFFFF);

        /// <summary>When this pose was taken, given the network clock now.</summary>
        public double TimeFrom(double now) => now - (short)(ushort)(Clock(now) - ms) / 1000.0;

        static short Pack(float degrees) => (short)Mathf.Clamp(Mathf.RoundToInt(Mathf.DeltaAngle(0f, degrees) * AngleScale), -32767, 32767);

        public bool Equals(CarPose o) =>
            position == o.position && pitch == o.pitch && yaw == o.yaw && roll == o.roll && ms == o.ms;
    }

    /// <summary>
    /// An AI driver at the wheel of an ordinary car (GDD §9.1): it follows its lane, slows for bends, keeps its
    /// distance, stops for red lights and people in the road, gives way when turning across traffic, and pulls
    /// over for a siren. The server drives the car through the same <see cref="VehicleMotor"/> players use.
    /// <para>While an AI drives, the car's pose goes out 10 times a second in a NetworkVariable and clients
    /// interpolate it (TECH §2); the car's own NetworkTransform stays quiet until a player owns the car.</para>
    /// </summary>
    [RequireComponent(typeof(Vehicle))]
    public sealed class TrafficCar : NetworkBehaviour
    {
        // Steering and pedal feel: how the driver handles the car, not gameplay numbers.
        const float LookAheadMin = 4f, LookAheadPerSpeed = 0.35f, LookAheadMax = 14f;
        const float ThrottleGain = 0.6f, BrakeGain = 0.5f;
        const float SpawnHeight = 0.2f;
        const float PersonMargin = 1.2f;       // people near the lane may step into it: give them room
        const float StopLineMargin = 1f;       // where the front bumper waits, short of a stop line (m)
        const float PersonLeadSeconds = 1f;    // someone heading into the lane counts from where they will be by then
        const float MaxExtrapolation = 0.25f;  // clients: how far past the newest pose they guess (s)

        [SerializeField] Balance balance;
        [SerializeField] Vehicle vehicle;
        [SerializeField] VehicleMotor motor;
        [SerializeField] VehicleHealth health;

        readonly NetworkVariable<TrafficMode> _mode = new NetworkVariable<TrafficMode>(TrafficMode.None);
        readonly NetworkVariable<CarPose> _pose = new NetworkVariable<CarPose>();

        static readonly List<TrafficCar> s_all = new List<TrafficCar>();
        public static IReadOnlyList<TrafficCar> All => s_all;

        NetworkTransform _netTransform;
        float _positionThreshold, _rotationThreshold;

        // ---- server: where it is on the road
        LaneGraph _graph;
        readonly List<int> _route = new List<int>(24); // [0] is the link it is on
        float _along, _linkStart;                       // metres along _route[0]; odometer at its start
        System.Random _rng;
        float _cruise;

        // ---- server: what it saw at its last look ahead
        readonly List<Vector3> _path = new List<Vector3>(48);
        readonly List<float> _pathOdo = new List<float>(48);
        readonly List<int> _pathNode = new List<int>(48);
        readonly List<int> _pathLinkOut = new List<int>(48);
        readonly List<Vector2> _bends = new List<Vector2>(16); // (odometer, speed)
        float _stopOdo = float.PositiveInfinity, _stopSpeed;
        TrafficHold _stopWhy;
        float _obstacleOdo = float.PositiveInfinity, _obstacleSpeed;
        float _nextSense, _nextFarCheck, _nextPose;
        CarPose _lastSent;
        float _lastSentAt;

        // ---- server: junctions
        int _approachMovement = -1;
        bool _approachGo;
        float _approachEta = float.PositiveInfinity;
        int _insideMovement = -1;
        float _insideExit;
        float _passedStop = float.NegativeInfinity;

        // ---- server: sirens
        float _sirenUntil;
        bool _pullingOver;
        bool _heldStill; // someone is carjacking it
        float _pullStop, _offset;

        // ---- server: trouble and far mode
        float _stuckFor, _offRoadFor, _flippedFor;
        float _farSpeed, _rideHeight;

        // ---- clients: following the server's poses
        struct Snapshot { public double time; public Vector3 position; public Quaternion rotation; }
        readonly List<Snapshot> _snaps = new List<Snapshot>(10);

        /// <summary>
        /// Server: another driver has the wheel (an AI cruiser's chase, GDD §9.3): this component neither senses nor
        /// steers, but still keeps the car's poses going out and wrecks it at 0 health.
        /// </summary>
        public bool Piloted { get; private set; }
        /// <summary>Server: siren on (an AI cruiser, GDD §9.3): it drives through red lights and gives way to nobody, but
        /// still stops for whatever is in its lane.</summary>
        public bool Emergency { get; set; }

        public TrafficMode Mode => _mode.Value;
        /// <summary>An AI is at the wheel: the car is not free to get into.</summary>
        public bool Driving => IsSpawned && _mode.Value == TrafficMode.Driving;
        public Vehicle Vehicle => vehicle;

        // Server only.
        public bool IsFar { get; private set; }
        public TrafficHold Hold { get; private set; }
        public bool PullingOver => _pullingOver;
        public float CruiseSpeed => _cruise;
        /// <summary>The speed it is aiming for right now (m/s).</summary>
        public float WantedSpeed { get; private set; }
        public int CurrentLink => _route.Count > 0 ? _route[0] : -1;
        public float Odometer => _linkStart + _along;
        /// <summary>How far the car is from its lane's line (m).</summary>
        public float OffLane { get; private set; }
        /// <summary>The next stop line on its route within sight, and the front bumper's distance to it.</summary>
        public int NextStop { get; private set; } = -1;
        public float ToStopLine { get; private set; } = float.PositiveInfinity;
        public int InsideMovement => _insideMovement;
        /// <summary>The junction movement it is lined up for at the next stop line, or -1.</summary>
        public int ApproachMovement => _approachMovement;
        /// <summary>It cannot get going, is off the road, or is on its roof: the spawner puts it back when nobody is near.</summary>
        public bool Lost
        {
            get
            {
                float limit = balance.traffic.stuckSeconds;
                return _stuckFor > limit || _offRoadFor > limit || _flippedFor > balance.traffic.flippedSeconds;
            }
        }

        // Clients only.
        public int PosesReceived { get; private set; }

        float HalfLength => vehicle.Def.size.z * 0.5f;

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            _netTransform = GetComponent<NetworkTransform>();
            if (_netTransform != null)
            {
                _positionThreshold = _netTransform.PositionThreshold;
                _rotationThreshold = _netTransform.RotAngleThreshold;
            }
            _mode.OnValueChanged += OnModeChanged;
            if (!IsServer)
            {
                _pose.OnValueChanged += OnPose;
                if (_mode.Value != TrafficMode.None) Snap(_pose.Value);
            }
            ApplyMode();
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            _mode.OnValueChanged -= OnModeChanged;
            _pose.OnValueChanged -= OnPose;
        }

        void OnModeChanged(TrafficMode previous, TrafficMode current)
        {
            ApplyMode();
            if (!IsServer && current != TrafficMode.None && _snaps.Count == 0) Snap(_pose.Value);
        }

        /// <summary>
        /// Every machine: hand the car's sync between this component and the NetworkTransform (the server stops
        /// it sending; clients stop it applying).
        /// </summary>
        void ApplyMode()
        {
            var mode = _mode.Value;
            bool posed = mode != TrafficMode.None;
            if (_netTransform != null)
            {
                if (IsServer)
                {
                    _netTransform.PositionThreshold = posed ? 1e9f : _positionThreshold;
                    _netTransform.RotAngleThreshold = posed ? 1e9f : _rotationThreshold;
                }
                else _netTransform.enabled = !posed;
            }
        }

        // ------------------------------------------------------------ server: starting

        /// <summary>Server: an AI driver takes the wheel on <paramref name="link"/>, <paramref name="along"/> metres in.</summary>
        public void ServerBegin(LaneGraph graph, int link, float along, int seed)
        {
            if (!IsServer) return;
            _graph = graph;
            _rng = new System.Random(seed);
            var t = balance.traffic;
            float variation = ((float)_rng.NextDouble() * 2f - 1f) * t.cruiseVariation;
            _cruise = t.cruiseKmh / 3.6f * (1f + variation);
            _rideHeight = SpawnHeight;
            ServerPlace(link, along);
            _mode.Value = TrafficMode.Driving;
            ApplyMode();
        }

        /// <summary>Server: puts the car at rest on its lane, facing along it (spawning, or back on the road after trouble).</summary>
        public void ServerPlace(int link, float along)
        {
            if (!IsServer || _graph == null) return;
            _route.Clear();
            _route.Add(link);
            _along = along;
            _linkStart = 0f;
            _passedStop = float.NegativeInfinity;
            _insideMovement = _approachMovement = -1;
            _approachGo = false;
            _pullingOver = false;
            _heldStill = false;
            _sirenUntil = _offset = 0f;
            _stuckFor = _offRoadFor = _flippedFor = 0f;
            _stopOdo = _obstacleOdo = float.PositiveInfinity;
            _bends.Clear();
            _nextSense = _nextFarCheck = 0f;

            Vector3 p = _graph.PointOn(link, along) + Vector3.up * SpawnHeight;
            Quaternion r = Quaternion.LookRotation(_graph.Direction(link));
            var body = motor.Body;
            body.position = p;
            body.rotation = r;
            transform.SetPositionAndRotation(p, r);
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            _farSpeed = 0f;
            motor.ClearInput();
            EnsureRoute(60f);
            SendPose(Time.time, true);
        }

        /// <summary>
        /// Server: at the end of its current link, take <paramref name="link"/> (which must leave from there)
        /// instead of a random way (tests, and later AI police).
        /// </summary>
        public void ServerRouteVia(int link)
        {
            if (!IsServer || _route.Count == 0 || _graph.Link(_route[0]).y != _graph.Link(link).x) return;
            _route.RemoveRange(1, _route.Count - 1);
            _route.Add(link);
            EnsureRoute(60f);
            _nextSense = 0f;
        }

        /// <summary>
        /// Server: drive on along <paramref name="link"/> from <paramref name="along"/> metres in, from wherever the car is
        /// now and at its speed now (an AI cruiser back on the road after a chase), without moving it there.
        /// </summary>
        public void ServerJoin(int link, float along)
        {
            if (!IsServer || _graph == null) return;
            _route.Clear();
            _route.Add(link);
            _along = along;
            _linkStart = 0f;
            _passedStop = float.NegativeInfinity;
            _insideMovement = _approachMovement = -1;
            _approachGo = false;
            _pullingOver = false;
            _heldStill = false;
            _sirenUntil = _offset = 0f;
            _stuckFor = _offRoadFor = _flippedFor = 0f;
            _stopOdo = _obstacleOdo = float.PositiveInfinity;
            _bends.Clear();
            _nextSense = 0f;
            EnsureRoute(60f);
        }

        /// <summary>Server: hand the wheel to another driver, or take it back (<see cref="Piloted"/>).</summary>
        public void ServerSetPiloted(bool piloted)
        {
            if (!IsServer || Piloted == piloted) return;
            Piloted = piloted;
            if (piloted)
            {
                SetFar(false);
                _insideMovement = _approachMovement = -1;
            }
            motor.ClearInput();
        }

        // ------------------------------------------------------------ server: every frame

        void Update()
        {
            if (!IsSpawned) return;
            if (!IsServer)
            {
                Follow();
                return;
            }
            if (_mode.Value == TrafficMode.None || _graph == null) return;

            float now = Time.time;
            if (_mode.Value == TrafficMode.Driving)
            {
                if (health != null && health.IsDead) Wreck();
                else if (Piloted) SetFar(false); // its pilot drives with physics, near or not
                else
                {
                    if (now >= _nextFarCheck)
                    {
                        _nextFarCheck = now + 0.5f;
                        SetFar(NearestPlayer(transform.position) > balance.civilians.farRange);
                    }
                    if (now >= _nextSense)
                    {
                        _nextSense = now + (IsFar ? 0.5f : balance.traffic.senseInterval);
                        Sense(now);
                    }
                    WatchForTrouble(Time.deltaTime);
                }
            }
            SendPose(now, false);
        }

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || _mode.Value != TrafficMode.Driving || _graph == null || Piloted) return;
            if (IsFar)
            {
                FarStep(Time.fixedDeltaTime);
                return;
            }
            Track(motor.Body.position);
            Drive(Time.fixedDeltaTime);
        }

        void Wreck()
        {
            SetFar(false);
            motor.ClearInput();
            _insideMovement = _approachMovement = -1;
            _mode.Value = TrafficMode.Wrecked;
            ApplyMode();
        }

        /// <summary>Server: someone is pulling the driver out, so stop and stay; false lets the driver go on.</summary>
        public void ServerHoldStill(bool hold)
        {
            if (IsServer) _heldStill = hold;
        }

        /// <summary>
        /// Server, while an AI still drives it: tell every machine where the car is now, as a jump. While an AI drives,
        /// the other machines place the car from its poses and their NetworkTransform sits idle, still holding where the
        /// car was when they first saw it; once the car is handed over (<see cref="ServerTakeOver"/>) it takes over again
        /// and would start from there. Hand it over on a later network tick, once this has gone out.
        /// </summary>
        public void ServerSendPose()
        {
            if (!IsServer || _netTransform == null || !_netTransform.CanCommitToTransform) return;
            _netTransform.Teleport(transform.position, transform.rotation, transform.localScale);
        }

        /// <summary>
        /// Server: the driver was pulled out (carjacking). No AI drives it any more: it is an ordinary car, synced by
        /// its NetworkTransform like any other, and the spawner puts a new car on the roads in its place. Call
        /// <see cref="ServerSendPose"/> a network tick before.
        /// </summary>
        public void ServerTakeOver()
        {
            if (!IsServer || _mode.Value == TrafficMode.None) return;
            _heldStill = false;
            SetFar(false);
            motor.ClearInput();
            _insideMovement = _approachMovement = -1;
            _mode.Value = TrafficMode.None;
            ApplyMode();
        }

        // ------------------------------------------------------------ server: route

        Vector3 From(int link) => _graph.Point(_graph.Link(link).x);
        Vector3 To(int link) => _graph.Point(_graph.Link(link).y);

        /// <summary>Picks the way on at each fork, at random, until the route reaches <paramref name="ahead"/> metres.</summary>
        void EnsureRoute(float ahead)
        {
            float total = _graph.Length(_route[0]) - _along;
            for (int i = 1; i < _route.Count; i++) total += _graph.Length(_route[i]);
            int guard = 0;
            while (total < ahead && guard++ < 128)
            {
                var outs = _graph.OutLinks(_graph.Link(_route[_route.Count - 1]).y);
                if (outs.Count == 0) break;
                int next = outs[outs.Count == 1 ? 0 : _rng.Next(outs.Count)];
                _route.Add(next);
                total += _graph.Length(next);
            }
        }

        /// <summary>Works out where along its route the car is now (it never drives exactly on the line).</summary>
        void Track(Vector3 position)
        {
            EnsureRoute(30f);
            int link = _route[0];
            float t = TrafficMath.ProjectOnSegment(position, From(link), To(link), out float off);
            _along = t * _graph.Length(link);
            while (_route.Count > 1)
            {
                int next = _route[1];
                float tn = TrafficMath.ProjectOnSegment(position, From(next), To(next), out float offNext);
                bool passed = t >= 0.9999f;
                bool nearer = tn > 0f && offNext < off;
                if (!passed && !nearer) break;
                _linkStart += _graph.Length(_route[0]);
                _route.RemoveAt(0);
                t = tn;
                off = offNext;
                _along = tn * _graph.Length(next);
                EnsureRoute(30f);
            }
            OffLane = off;
            if (_insideMovement >= 0 && Odometer - HalfLength > _insideExit) _insideMovement = -1;
        }

        Vector3 PointAhead(float distance, out Vector3 tangent)
        {
            float d = _along + distance;
            for (int i = 0; i < _route.Count; i++)
            {
                int link = _route[i];
                float length = _graph.Length(link);
                if (d <= length || i == _route.Count - 1)
                {
                    tangent = _graph.Direction(link);
                    return _graph.PointOn(link, d);
                }
                d -= length;
            }
            tangent = transform.forward;
            return transform.position;
        }

        Vector3 TangentAt(float odometer)
        {
            for (int i = 0; i + 1 < _path.Count; i++)
                if (odometer <= _pathOdo[i + 1])
                {
                    Vector3 d = _path[i + 1] - _path[i];
                    d.y = 0f;
                    if (d.sqrMagnitude > 1e-6f) return d.normalized;
                }
            return transform.forward;
        }

        // ------------------------------------------------------------ server: driving

        void Drive(float dt)
        {
            var t = balance.traffic;
            float v = motor.ForwardSpeed;
            float want = AllowedSpeed();
            WantedSpeed = want;

            float throttle = 0f;
            bool handbrake = false;
            float error = want - v;
            if (want < 0.3f && v < 1.5f) handbrake = true;              // stopped, or as good as: hold it there
            else if (error > 0f) throttle = Mathf.Clamp01(error * ThrottleGain);
            else if (error < -0.3f && v > 1.2f) throttle = Mathf.Clamp(error * BrakeGain, -1f, 0f);

            // Aim at a point ahead on the lane (pure pursuit), moved to the right while pulling over.
            _offset = Mathf.MoveTowards(_offset, _pullingOver ? t.pullOverOffset : 0f, 1.5f * dt);
            float lookAhead = Mathf.Clamp(LookAheadMin + LookAheadPerSpeed * Mathf.Abs(v), LookAheadMin, LookAheadMax);
            Vector3 aim = PointAhead(lookAhead, out Vector3 tangent);
            if (_offset > 0.01f) aim += Vector3.Cross(Vector3.up, tangent) * _offset;
            var def = vehicle.Def;
            float maxSteer = VehicleMath.SteerAngle(v, def.TopSpeed, def.steerAngleLowSpeed, def.steerAngleTopSpeed);

            motor.Throttle = throttle;
            motor.Steer = TrafficMath.PursuitSteer(motor.Body.position, transform.forward, aim, def.WheelBase, maxSteer);
            motor.Handbrake = handbrake;
        }

        /// <summary>The fastest it may go now: its own pace, the bends ahead, and whatever it must stop for.</summary>
        float AllowedSpeed()
        {
            float brake = balance.traffic.comfortBrake;
            float odo = Odometer;
            float want = _cruise;
            var hold = TrafficHold.None;
            foreach (var bend in _bends)
            {
                float s = TrafficMath.SpeedToStopIn(bend.x - odo, brake, bend.y);
                if (s < want) { want = s; hold = TrafficHold.Bend; }
            }
            if (!float.IsPositiveInfinity(_stopOdo))
            {
                float s = TrafficMath.SpeedToStopIn(_stopOdo - odo, brake, _stopSpeed);
                if (s <= want) { want = s; hold = _stopWhy; }
            }
            if (_heldStill) { want = 0f; hold = TrafficHold.Carjack; }
            Hold = hold;
            return want;
        }

        // ------------------------------------------------------------ server: looking ahead

        void Sense(float now)
        {
            var t = balance.traffic;
            float v = Mathf.Max(0f, IsFar ? _farSpeed : motor.ForwardSpeed);
            float reach = Mathf.Clamp(v * v / (2f * t.comfortBrake) + 30f, 40f, 110f);
            EnsureRoute(reach + 5f);
            BuildPath(reach);

            _bends.Clear();
            for (int i = 1; i + 1 < _path.Count; i++)
            {
                Vector3 before = i == 1 ? From(_route[0]) : _path[i - 1];
                float speed = TrafficMath.CornerSpeed(before, _path[i], _path[i + 1], t.cornerAccel);
                if (speed < _cruise) _bends.Add(new Vector2(_pathOdo[i], speed));
            }

            _stopOdo = float.PositiveInfinity;
            _stopSpeed = 0f;
            _stopWhy = TrafficHold.None;
            ScanObstacles();
            ScanStops(v);
            ScanSirens(now, v);

            // How high the body rides on its wheels, for far mode.
            if (!IsFar && motor.GroundedWheels == 4 && v < 20f)
                _rideHeight = Mathf.Clamp(transform.position.y - _graph.PointOn(_route[0], _along).y, 0f, 1f);
        }

        void BuildPath(float reach)
        {
            _path.Clear();
            _pathOdo.Clear();
            _pathNode.Clear();
            _pathLinkOut.Clear();
            int first = _route[0];
            _path.Add(_graph.PointOn(first, _along));
            _pathOdo.Add(Odometer);
            _pathNode.Add(-1);
            _pathLinkOut.Add(first);
            float odo = _linkStart;
            for (int i = 0; i < _route.Count; i++)
            {
                int link = _route[i];
                odo += _graph.Length(link);
                int node = _graph.Link(link).y;
                _path.Add(_graph.Point(node));
                _pathOdo.Add(odo);
                _pathNode.Add(node);
                _pathLinkOut.Add(i + 1 < _route.Count ? _route[i + 1] : -1);
                if (odo - Odometer > reach) break;
            }
        }

        /// <summary>Cars, people and bodies in its lane ahead: it plans to stop short of the nearest.</summary>
        void ScanObstacles()
        {
            _obstacleOdo = float.PositiveInfinity;
            _obstacleSpeed = 0f;
            if (_path.Count < 2) return;
            float halfWidth = vehicle.Def.size.x * 0.5f;
            Vector3 me = transform.position;
            float reach = _pathOdo[_pathOdo.Count - 1] - Odometer + 6f;
            float reach2 = reach * reach;

            foreach (var other in Vehicle.All)
            {
                if (other == vehicle || !other.IsSpawned) continue;
                Vector3 c = other.transform.position;
                if (Flat2(c - me) > reach2) continue;
                var od = other.Def;
                float r = od.size.x * 0.5f;
                Vector3 f = other.transform.forward;
                f.y = 0f;
                f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
                float spread = Mathf.Max(0f, od.size.z * 0.5f - r);
                float nearest = float.PositiveInfinity;
                for (int k = -1; k <= 1; k++)
                {
                    if (!TrafficMath.ProjectOnPath(c + f * (k * spread), _path, _pathOdo, out float s, out float off)) continue;
                    if (off > halfWidth + r + 0.3f) continue;
                    nearest = Mathf.Min(nearest, s - r);
                }
                if (float.IsPositiveInfinity(nearest)) continue;
                float u = Mathf.Max(0f, Vector3.Dot(other.Motor.GroundVelocity, TangentAt(nearest)));
                Obstacle(nearest, u, TrafficHold.Vehicle);
            }

            if (IsFar) return; // nobody on foot is near a car in far mode
            foreach (var p in Pedestrian.All)
            {
                float radius = p.IsDown ? 1f : 0.4f;
                Person(p.transform.position, radius, me, reach2, halfWidth);
                Vector3 heading = p.Velocity;
                if (heading.sqrMagnitude > 0.25f) Person(p.transform.position + heading * PersonLeadSeconds, radius, me, reach2, halfWidth);
            }
            foreach (var officer in PoliceUnit.All)
            {
                if (officer == null || officer.InCar) continue; // in a car: that car is in Vehicle.All
                float radius = officer.IsDown ? 1f : 0.4f;
                Person(officer.transform.position, radius, me, reach2, halfWidth);
                Vector3 heading = officer.Velocity;
                if (heading.sqrMagnitude > 0.25f) Person(officer.transform.position + heading * PersonLeadSeconds, radius, me, reach2, halfWidth);
            }
            foreach (var a in PlayerAvatar.All)
                if (a.CurrentVehicle == null) Person(a.transform.position, 0.4f, me, reach2, halfWidth);
        }

        void Person(Vector3 at, float radius, Vector3 me, float reach2, float halfWidth)
        {
            if (Flat2(at - me) > reach2) return;
            if (!TrafficMath.ProjectOnPath(at, _path, _pathOdo, out float s, out float off)) return;
            if (off > halfWidth + radius + PersonMargin) return;
            Obstacle(s - radius, 0f, TrafficHold.Person);
        }

        void Obstacle(float odometer, float speed, TrafficHold why)
        {
            if (odometer < Odometer + HalfLength * 0.5f) return; // alongside or behind its front: not in the way
            if (odometer < _obstacleOdo)
            {
                _obstacleOdo = odometer;
                _obstacleSpeed = speed;
            }
            Constrain(odometer - HalfLength - balance.traffic.followGap, speed, why);
        }

        /// <summary>Keeps whichever place to stop (or slow to <paramref name="speed"/>) asks for the lower speed now.</summary>
        void Constrain(float stopAt, float speed, TrafficHold why)
        {
            float brake = balance.traffic.comfortBrake;
            float odo = Odometer;
            float asked = TrafficMath.SpeedToStopIn(stopAt - odo, brake, speed);
            float current = float.IsPositiveInfinity(_stopOdo) ? float.PositiveInfinity
                : TrafficMath.SpeedToStopIn(_stopOdo - odo, brake, _stopSpeed);
            if (asked >= current) return;
            _stopOdo = stopAt;
            _stopSpeed = speed;
            _stopWhy = why;
        }

        /// <summary>The next stop line: its light, giving way, and not driving into a junction it cannot leave.</summary>
        void ScanStops(float v)
        {
            var t = balance.traffic;
            _approachMovement = -1;
            _approachGo = false;
            _approachEta = float.PositiveInfinity;
            NextStop = -1;
            ToStopLine = float.PositiveInfinity;
            float front = Odometer + HalfLength;
            for (int i = 1; i < _path.Count; i++)
            {
                int stop = _graph.StopAtNode(_pathNode[i]);
                if (stop < 0) continue;
                float line = _pathOdo[i];
                if (line <= _passedStop + 0.01f) continue;
                float toLine = line - front;
                int movement = _graph.MovementFrom(stop, _pathLinkOut[i]);
                NextStop = stop;
                ToStopLine = toLine;
                if (toLine < -HalfLength)
                {
                    Commit(line, movement); // well over the line: drive on through
                    continue;
                }
                toLine = Mathf.Max(0f, toLine); // only nosed over it: still waiting at it

                var light = _graph.LightAt(stop);
                bool go = Emergency || light == TrafficLight.Green ||
                          (light == TrafficLight.Amber && TrafficMath.GoesOnAmber(toLine, v, t.comfortBrake));
                var why = TrafficHold.Light;
                _approachMovement = movement;
                _approachEta = toLine / Mathf.Max(v, 2f);
                bool close = toLine < v * v / (2f * t.comfortBrake) + 15f;
                if (go && close && movement >= 0)
                {
                    float exit = line + _graph.Movements[movement].length;
                    if (!Emergency && MustYield(movement)) { go = false; why = TrafficHold.Yield; }
                    else if (_obstacleOdo < exit + HalfLength * 2f + t.followGap && _obstacleSpeed < 2f)
                    {
                        go = false; // the road beyond is full: do not stop inside the junction
                        why = TrafficHold.Vehicle;
                    }
                }
                _approachGo = go;
                if (!go)
                {
                    Constrain(line - HalfLength - StopLineMargin, 0f, why);
                    return;
                }
                if (toLine < Mathf.Max(1f, v * 0.15f)) Commit(line, movement);
                return;
            }
        }

        void Commit(float line, int movement)
        {
            _passedStop = line;
            _approachMovement = -1;
            _approachGo = false;
            _approachEta = float.PositiveInfinity;
            if (movement < 0) return;
            _insideMovement = movement;
            _insideExit = line + _graph.Movements[movement].length;
        }

        /// <summary>
        /// Gives way to any car in the junction on a path that crosses or joins its own, and to any car with right
        /// of way (going straight on, or turning right when it turns left) that will be there within the yield time.
        /// </summary>
        bool MustYield(int mine)
        {
            float soon = balance.traffic.yieldSeconds;
            foreach (var other in s_all)
            {
                if (other == this || other._mode.Value != TrafficMode.Driving) continue;
                if (other._insideMovement >= 0 && _graph.Conflicts(mine, other._insideMovement)) return true;
                if (other._approachMovement >= 0 && other._approachGo && other._approachEta < soon &&
                    _graph.Yields(mine, other._approachMovement)) return true;
            }
            return false;
        }

        /// <summary>A siren closing in: pull over to the right and stop until it has gone by (GDD §5).</summary>
        void ScanSirens(float now, float v)
        {
            var t = balance.traffic;
            if (vehicle.Def.police) { _pullingOver = false; return; } // a police car does not pull over for another
            Vector3 me = transform.position;
            foreach (var siren in Siren.All)
            {
                if (!siren.IsOn || siren.Vehicle == null || siren.Vehicle == vehicle) continue;
                var car = siren.Vehicle;
                if (!TrafficMath.SirenWantsWay(me, transform.forward, car.transform.position, car.Motor.GroundVelocity, t.sirenRange)) continue;
                _sirenUntil = now + t.pullOverHoldSeconds;
                break;
            }
            bool heard = now < _sirenUntil;
            bool onOpenRoad = _graph.IsRoad(_route[0]) && _insideMovement < 0;
            if (heard && onOpenRoad && !_pullingOver)
            {
                _pullingOver = true;
                _pullStop = Odometer + Mathf.Max(8f, v * v / (2f * t.comfortBrake));
            }
            else if (!heard) _pullingOver = false;
            if (_pullingOver) Constrain(_pullStop, 0f, TrafficHold.Siren);
        }

        void WatchForTrouble(float dt)
        {
            if (IsFar)
            {
                _stuckFor = _offRoadFor = _flippedFor = 0f;
                return;
            }
            float speed = motor.Body.linearVelocity.magnitude;
            _stuckFor = WantedSpeed > 2f && speed < 0.5f ? _stuckFor + dt : 0f;
            _offRoadFor = OffLane > 6f ? _offRoadFor + dt : 0f;
            _flippedFor = transform.up.y < 0.3f ? _flippedFor + dt : 0f;
        }

        static float Flat2(Vector3 d) => d.x * d.x + d.z * d.z;

        static float NearestPlayer(Vector3 me)
        {
            float nearest = float.PositiveInfinity;
            foreach (var p in PlayerAvatar.All) nearest = Mathf.Min(nearest, Flat2(p.transform.position - me));
            return Mathf.Sqrt(nearest);
        }

        // ------------------------------------------------------------ server: far mode

        /// <summary>
        /// Far from every player the car leaves physics and slides along its route at its speed, still stopping
        /// for lights and queues (TECH §2).
        /// </summary>
        void SetFar(bool far)
        {
            if (far == IsFar) return;
            IsFar = far;
            var body = motor.Body;
            if (far)
            {
                _farSpeed = Mathf.Max(0f, motor.ForwardSpeed);
                motor.ClearInput();
                body.isKinematic = true;
                return;
            }
            body.isKinematic = false;
            body.linearVelocity = transform.forward * _farSpeed;
            body.angularVelocity = Vector3.zero;
        }

        void FarStep(float dt)
        {
            float want = AllowedSpeed();
            WantedSpeed = want;
            float rate = want > _farSpeed ? vehicle.Def.acceleration : balance.traffic.comfortBrake * 1.5f;
            _farSpeed = Mathf.MoveTowards(_farSpeed, want, rate * dt);
            _along += _farSpeed * dt;
            while (_route.Count > 1 && _along > _graph.Length(_route[0]))
            {
                float length = _graph.Length(_route[0]);
                _along -= length;
                _linkStart += length;
                _route.RemoveAt(0);
                EnsureRoute(30f);
            }
            if (_insideMovement >= 0 && Odometer - HalfLength > _insideExit) _insideMovement = -1;
            OffLane = 0f;

            Vector3 ahead = PointAhead(1.5f, out Vector3 tangent);
            Vector3 behind = _graph.PointOn(_route[0], _along - 1.5f);
            Vector3 heading = ahead - behind;
            if (heading.sqrMagnitude < 1e-4f) heading = tangent;
            var body = motor.Body;
            body.MovePosition(_graph.PointOn(_route[0], _along) + Vector3.up * _rideHeight);
            body.MoveRotation(Quaternion.LookRotation(heading.normalized));
        }

        // ------------------------------------------------------------ sync

        void SendPose(float now, bool force)
        {
            if (!force && now < _nextPose) return;
            var n = balance.network;
            _nextPose = now + 1f / Mathf.Max(0.5f, IsFar ? n.aiFarSendRate : n.aiSendRate);
            var pose = CarPose.From(transform, LaneGraph.Now);
            // A car standing still sends nothing new, but says so once a second.
            bool still = (pose.position - _lastSent.position).sqrMagnitude < 0.0001f && pose.yaw == _lastSent.yaw &&
                         pose.pitch == _lastSent.pitch && pose.roll == _lastSent.roll;
            if (!force && still && now - _lastSentAt < 1f) return;
            _lastSent = pose;
            _lastSentAt = now;
            _pose.Value = pose;
        }

        void OnPose(CarPose previous, CarPose current)
        {
            PosesReceived++;
            var snap = new Snapshot { time = current.TimeFrom(LaneGraph.Now), position = current.position, rotation = current.Rotation };
            if (_snaps.Count > 0)
            {
                var last = _snaps[_snaps.Count - 1];
                if (snap.time <= last.time) return;
                if ((snap.position - last.position).sqrMagnitude > 15f * 15f) _snaps.Clear(); // put back on the road
            }
            _snaps.Add(snap);
            if (_snaps.Count > 10) _snaps.RemoveAt(0);
        }

        void Snap(CarPose pose)
        {
            _snaps.Clear();
            if (pose.Equals(default)) return;
            _snaps.Add(new Snapshot { time = pose.TimeFrom(LaneGraph.Now), position = pose.position, rotation = pose.Rotation });
            transform.SetPositionAndRotation(pose.position, pose.Rotation);
        }

        /// <summary>Clients: show the car where the server had it a moment ago, between the two poses either side.</summary>
        void Follow()
        {
            if (_mode.Value == TrafficMode.None || _snaps.Count == 0) return;
            double render = LaneGraph.Now - 1.5 / Mathf.Max(1f, balance.network.aiSendRate);
            int n = _snaps.Count;
            Vector3 p;
            Quaternion r;
            if (n == 1 || render <= _snaps[0].time)
            {
                p = _snaps[0].position;
                r = _snaps[0].rotation;
            }
            else if (render >= _snaps[n - 1].time)
            {
                var a = _snaps[n - 2];
                var b = _snaps[n - 1];
                double span = b.time - a.time;
                float over = (float)Math.Min(render - b.time, MaxExtrapolation);
                p = span > 0.001 && span < 0.6 ? b.position + (b.position - a.position) * (float)(over / span) : b.position;
                r = b.rotation;
            }
            else
            {
                int i = n - 2;
                while (i > 0 && _snaps[i].time > render) i--;
                var a = _snaps[i];
                var b = _snaps[i + 1];
                float k = (float)((render - a.time) / Math.Max(1e-6, b.time - a.time));
                p = Vector3.Lerp(a.position, b.position, k);
                r = Quaternion.Slerp(a.rotation, b.rotation, k);
            }
            transform.SetPositionAndRotation(p, r);
        }
    }
}
