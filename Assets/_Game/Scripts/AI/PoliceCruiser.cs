using System.Collections.Generic;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace StealAndRun.AI
{
    /// <summary>What an AI officer has its cruiser do (server).</summary>
    public enum CruiserOrder : byte { Park = 0, Patrol = 1, Head = 2, Follow = 3, Ram = 4 }

    /// <summary>
    /// An AI police cruiser (GDD §9.3): one officer's own car, which nobody else gets into. The server drives it. On patrol
    /// its <see cref="TrafficCar"/> drives the lanes as traffic does; for anything else this component takes the wheel
    /// (<see cref="TrafficCar.ServerSetPiloted"/>) and drives it straight at where the officer wants to go, round buildings
    /// by a NavMesh path, braking for people and cars in its way: to a place (stopping short of it), behind a robber's car
    /// (heat 1), or into one (a PIT alongside its rear quarter, else head on). Its officer gives the order every think
    /// (<see cref="ServerOrder"/>). Everyone else sees the car through the TrafficCar's poses and the siren through
    /// <see cref="Siren"/>. A ram on a car the server does not simulate is passed on to whoever does
    /// (<see cref="Vehicle.ServerShove"/>), with its crash damage.
    /// </summary>
    [RequireComponent(typeof(Vehicle))]
    public sealed class PoliceCruiser : NetworkBehaviour
    {
        // Driving feel: how the officer handles the car, not gameplay numbers.
        const float HardBrake = 8f;                 // m/s²: how hard it plans to brake in a chase
        const float LookAheadMin = 5f, LookAheadPerSpeed = 0.35f, LookAheadMax = 16f;
        const float ThrottleGain = 0.6f, BrakeGain = 0.5f;
        const float StuckSeconds = 1.5f, ReverseSeconds = 1.2f;
        const float JoinRoadOff = 3f, JoinRoadAngle = 40f, RoadSearchAngle = 100f;
        const float PathSeconds = 0.5f;
        const float PersonGap = 3f;                 // it stops this far short of anyone on foot in its way (m)
        const float CarGap = 2.5f;                  // and of a car (bumper to bumper, m)
        const float PitSeconds = 1f;                // how long it keeps steering in once a PIT starts (s)
        const float PushSeconds = 0.25f;            // a ram on a car simulated elsewhere: a blow at most this often (s)
        const float Restitution = 0.2f;             // how much two cars bounce apart (0: not at all)
        const float PitAgainSeconds = 3f;           // after a PIT, the next one waits this long (s)
        const float PressSeconds = 0.05f;           // a press on a car simulated elsewhere goes out at most this often (s)
        const float BackOffSeconds = 1.5f;          // after hitting a slow car head on it holds back this long (s)

        [SerializeField] Balance balance;
        [SerializeField] Vehicle vehicle;
        [SerializeField] VehicleMotor motor;
        [SerializeField] VehicleHealth health;
        [SerializeField] TrafficCar traffic;
        [SerializeField] Siren siren;

        readonly NetworkVariable<bool> _ai = new NetworkVariable<bool>(false);
        // The NetworkObjectId of the car it rams, else NoCar: the driver's machine leaves those crashes to the server.
        readonly NetworkVariable<ulong> _ramming = new NetworkVariable<ulong>(NoCar);
        const ulong NoCar = ulong.MaxValue;

        static readonly List<PoliceCruiser> s_all = new List<PoliceCruiser>();
        /// <summary>Every police car with this component, on every machine (AI ones: <see cref="IsAI"/>).</summary>
        public static IReadOnlyList<PoliceCruiser> All => s_all;

        // ---- server: the order
        Vector3 _goal;
        Vehicle _quarry;
        float _stopShort, _followDistance;
        bool _emergency;

        // ---- server: driving
        NavMeshPath _path;
        Vector3[] _corners = new Vector3[0];
        int _corner;
        Vector3 _pathFor;
        float _nextPath;
        float _stuckFor, _reverseUntil, _reverseSteer, _flippedFor;
        float _pitUntil;

        // ---- server: rams
        Vector3 _velocityBefore, _pressDir, _pressPoint;
        float _nextPush, _press, _nextPress, _nextPit, _lastCrash, _lastContact = -10f;

        /// <summary>An AI officer's own car, on every machine: nobody else gets in or uses its trunk (GDD §9.3).</summary>
        public bool IsAI => IsSpawned && _ai.Value;
        /// <summary>Every machine: ramming <paramref name="car"/> now.</summary>
        public bool Rams(Vehicle car) => IsAI && car != null && car.IsSpawned && _ramming.Value == car.NetworkObjectId;
        public Vehicle Vehicle => vehicle;
        public Siren Siren => siren;
        /// <summary>Server: the officer whose car this is.</summary>
        public PoliceUnit Officer { get; private set; }
        /// <summary>Server: what its officer last told it to do.</summary>
        public CruiserOrder Order { get; private set; }
        /// <summary>Server: the robber's car it follows or rams.</summary>
        public Vehicle Quarry => _quarry;
        /// <summary>Server: how fast it goes (m/s).</summary>
        public float Speed => motor.Body.linearVelocity.magnitude;
        /// <summary>Server: standing still (an officer gets out only then).</summary>
        public bool Stopped => Speed < 1f;
        /// <summary>Server: dead (burning): its officer gets out and works on foot (GDD §9.3).</summary>
        public bool Wrecked => health != null && health.IsDead;
        /// <summary>Server: the speed it is aiming for now (m/s).</summary>
        public float WantedSpeed { get; private set; }
        /// <summary>Server: a PIT under way: steering into the robber's car's rear quarter.</summary>
        public bool Pitting => Order == CruiserOrder.Ram && Time.time < _pitUntil;
        /// <summary>Server: how many times it has touched the car it rams (tests and bots).</summary>
        public int RamContacts { get; private set; }
        /// <summary>PITs it has landed (GDD §9.3).</summary>
        public int PitsLanded { get; private set; }

        public override void OnNetworkSpawn() => s_all.Add(this);

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            if (IsServer && Officer != null) Officer.ServerCarGone(this);
        }

        // ------------------------------------------------------------ server: owner

        /// <summary>
        /// Server, once spawned: <paramref name="officer"/>'s car, at rest on <paramref name="link"/>,
        /// <paramref name="along"/> metres in, and driven by its TrafficCar until told otherwise.
        /// </summary>
        public void ServerClaim(PoliceUnit officer, int link, float along)
        {
            if (!IsServer) return;
            Officer = officer;
            _ai.Value = true;
            Order = CruiserOrder.Patrol;
            var graph = LaneGraph.Instance;
            if (graph != null) traffic.ServerBegin(graph, link, along, 7919 * (officer.Index + 1));
            traffic.ServerSetPiloted(false);
            traffic.Emergency = false;
            if (siren != null) siren.ServerSet(false);
        }

        /// <summary>
        /// Server, once spawned: <paramref name="officer"/>'s car, parked at <paramref name="at"/> facing
        /// <paramref name="facing"/> (a roadblock car stands across the road), until its officer drives it away.
        /// </summary>
        public void ServerClaimParked(PoliceUnit officer, int link, float along, Vector3 at, Quaternion facing)
        {
            if (!IsServer) return;
            ServerClaim(officer, link, along);
            var body = motor.Body;
            at.y = body.position.y; // the height ServerPlace gave it on its lane
            body.position = at;
            body.rotation = facing;
            transform.SetPositionAndRotation(at, facing);
            ServerOrder(CruiserOrder.Park);
        }

        /// <summary>Server: at rest on <paramref name="link"/>, <paramref name="along"/> metres in (its officer is back at the Station).</summary>
        public void ServerPlaceOn(int link, float along)
        {
            if (!IsServer || Wrecked) return;
            traffic.ServerSetPiloted(false);
            traffic.ServerPlace(link, along);
            Order = CruiserOrder.Patrol;
            _quarry = null;
            _ramming.Value = NoCar;
            _stuckFor = _reverseUntil = _pitUntil = _flippedFor = 0f;
            traffic.Emergency = false;
            if (siren != null) siren.ServerSet(false);
        }

        /// <summary>Server: a shot that hurt this car (GDD §9.3): with its officer in it, that is shooting at police.</summary>
        public void ServerShotAt(ulong attackerClientId)
        {
            if (!IsServer || !IsAI || Officer == null || !Officer.IsSpawned) return;
            Officer.ServerShotInCar(this, attackerClientId);
        }

        // ------------------------------------------------------------ server: orders

        /// <summary>
        /// Server, every think of its officer (GDD §9.3). Park: stop and stand. Patrol: drive the lanes (back to the
        /// nearest one first). Head: drive to <paramref name="goal"/>, stopping <paramref name="stopShort"/> metres short.
        /// Follow: keep <paramref name="distance"/> behind <paramref name="quarry"/>. Ram: PIT or ram it. The siren goes
        /// with <paramref name="emergency"/>.
        /// </summary>
        public void ServerOrder(CruiserOrder order, Vector3 goal = default, Vehicle quarry = null, float stopShort = 0f,
            float distance = 0f, bool emergency = false)
        {
            if (!IsServer || !IsAI) return;
            if (order != CruiserOrder.Ram) _pitUntil = 0f;
            Order = order;
            _goal = goal;
            _quarry = quarry;
            _stopShort = stopShort;
            _followDistance = distance;
            _emergency = emergency;
            ulong ramming = order == CruiserOrder.Ram && quarry != null && quarry.IsSpawned ? quarry.NetworkObjectId : NoCar;
            if (_ramming.Value != ramming) _ramming.Value = ramming;
            if (siren != null && siren.IsOn != emergency) siren.ServerSet(emergency);
            traffic.Emergency = emergency;

            if (order == CruiserOrder.Patrol)
            {
                if (traffic.Piloted) TryJoinRoad();
                return;
            }
            traffic.ServerSetPiloted(true);
        }

        /// <summary>Back on the lanes once it is on one, going its way: else it drives to the nearest one first.</summary>
        void TryJoinRoad()
        {
            var graph = LaneGraph.Instance;
            if (graph == null) return;
            Vector3 heading = Heading(transform.forward);
            if (graph.NearestOnRoad(transform.position, heading, JoinRoadAngle, out int link, out float along, out float off) && off <= JoinRoadOff)
            {
                traffic.ServerJoin(link, along);
                traffic.ServerSetPiloted(false);
                return;
            }
            if (graph.NearestOnRoad(transform.position, heading, RoadSearchAngle, out link, out along, out _)
                || graph.NearestOnRoad(transform.position, out link, out along, out _))
                // A point some way along the lane, so it comes onto it going its way.
                _goal = graph.PointOn(link, Mathf.Min(along + 12f, graph.Length(link)));
        }

        // ------------------------------------------------------------ server: driving

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || !_ai.Value) return;
            _velocityBefore = motor.Body.linearVelocity; // before this step's contacts change it
            if (!traffic.Piloted) return;
            float dt = Time.fixedDeltaTime;
            if (Wrecked)
            {
                motor.ClearInput();
                return;
            }

            Vector3 position = motor.Body.position;
            Vector3 forward = Heading(transform.forward);
            float v = motor.ForwardSpeed;
            var def = vehicle.Def;

            Vector3 aim;
            float want;
            Plan(position, forward, v, out aim, out want);

            // Slow for a sharp turn, then for anything in its way.
            Vector3 to = Flat(aim - position);
            float angle = to.sqrMagnitude > 0.01f ? Mathf.Abs(Vector3.SignedAngle(forward, to, Vector3.up)) : 0f;
            want *= Mathf.Lerp(1f, 0.3f, Mathf.InverseLerp(20f, 100f, angle));
            want = Mathf.Min(want, ClearSpeed(position, forward, Mathf.Max(0f, v)));
            WantedSpeed = want;

            // Stuck against something (a wall, a car across its way): back off turning the other way, then try again.
            float now = Time.time;
            _stuckFor = want > 2f && Mathf.Abs(v) < 0.7f && now >= _reverseUntil ? _stuckFor + dt : 0f;
            if (_stuckFor > StuckSeconds)
            {
                _stuckFor = 0f;
                _reverseUntil = now + ReverseSeconds;
                _reverseSteer = -Mathf.Sign(Vector3.SignedAngle(forward, to.sqrMagnitude > 0.01f ? to : forward, Vector3.up) + 0.01f);
            }
            _flippedFor = transform.up.y < 0.3f ? _flippedFor + dt : 0f;
            if (_flippedFor > 3f)
            {
                _flippedFor = 0f;
                motor.FlipUpright();
            }

            if (now < _reverseUntil)
            {
                motor.Throttle = -0.7f;
                motor.Steer = _reverseSteer;
                motor.Handbrake = false;
                return;
            }

            float throttle = 0f;
            bool handbrake = false;
            float error = want - v;
            if (want < 0.3f && Mathf.Abs(v) < 1.5f) handbrake = true;
            else if (error > 0f) throttle = Mathf.Clamp01(error * ThrottleGain);
            else if (error < -0.3f && v > 1.2f) throttle = Mathf.Clamp(error * BrakeGain, -1f, 0f);

            float maxSteer = VehicleMath.SteerAngle(v, def.TopSpeed, def.steerAngleLowSpeed, def.steerAngleTopSpeed);
            motor.Throttle = throttle;
            motor.Steer = TrafficMath.PursuitSteer(position, forward, aim, def.WheelBase, maxSteer);
            motor.Handbrake = handbrake;
        }

        /// <summary>Where to steer for and how fast to go, by the order.</summary>
        void Plan(Vector3 position, Vector3 forward, float v, out Vector3 aim, out float want)
        {
            var p = balance.police;
            float top = vehicle.Def.TopSpeed;
            float cruise = balance.traffic.cruiseKmh / 3.6f;
            float lookAhead = Mathf.Clamp(LookAheadMin + LookAheadPerSpeed * Mathf.Abs(v), LookAheadMin, LookAheadMax);
            switch (Order)
            {
                case CruiserOrder.Patrol:
                    // Back to the road (TryJoinRoad set the goal; the officer's thinks keep trying to join).
                    aim = Waypoint(position, _goal, lookAhead);
                    want = cruise;
                    return;
                case CruiserOrder.Head:
                {
                    aim = Waypoint(position, _goal, lookAhead);
                    float left = Flat(_goal - position).magnitude - _stopShort;
                    want = Mathf.Min(_emergency ? top : cruise, TrafficMath.SpeedToStopIn(left, HardBrake * 0.5f));
                    return;
                }
                case CruiserOrder.Follow when _quarry != null:
                {
                    Vector3 at = _quarry.transform.position;
                    Vector3 qv = Flat(_quarry.Motor.GroundVelocity);
                    float gap = Flat(at - position).magnitude;
                    aim = Waypoint(position, at + qv * 0.5f, lookAhead);
                    want = gap < _followDistance * 0.6f ? 0f : Mathf.Clamp(qv.magnitude + (gap - _followDistance) * 0.6f, 0f, top);
                    return;
                }
                case CruiserOrder.Ram when _quarry != null:
                    Ram(position, forward, v, lookAhead, out aim, out want);
                    return;
                default:
                    aim = position + forward * 10f;
                    want = 0f;
                    return;
            }
        }

        /// <summary>
        /// GDD §9.3: at a robber's car from taser heat. Far off: straight at where it will be. Going at pitMinKmh or more:
        /// line up beside its rear quarter and, once there, steer into it (a PIT). Slower: into it head on at
        /// ramClosingKmh more than its speed.
        /// </summary>
        void Ram(Vector3 position, Vector3 forward, float v, float lookAhead, out Vector3 aim, out float want)
        {
            var p = balance.police;
            float top = vehicle.Def.TopSpeed;
            var q = _quarry;
            Vector3 qPos = q.transform.position;
            Vector3 qVel = Flat(q.Motor.GroundVelocity);
            float qSpeed = qVel.magnitude;
            Vector3 qFwd = Heading(q.transform.forward);
            Vector3 qRight = Vector3.Cross(Vector3.up, qFwd);
            float qHalfLength = q.Def.size.z * 0.5f, qHalfWidth = q.Def.size.x * 0.5f;
            float myHalfLength = vehicle.Def.size.z * 0.5f, myHalfWidth = vehicle.Def.size.x * 0.5f;
            float gap = Flat(qPos - position).magnitude;

            if (!PoliceMath.Pits(qSpeed * 3.6f, p.pitMinKmh))
            {
                // Slow or stopped: into it head on, a little faster than it goes; once it is hit, hold back a moment
                // rather than push it along (a car that then stands still gets the officer out).
                // A car standing still close by is waited out: once it has stood still long enough the officer gets out.
                _pitUntil = 0f;
                aim = qPos + qVel * 0.3f;
                bool waits = Time.time - _lastContact < BackOffSeconds || (qSpeed < 1f && gap <= p.dismountRange);
                want = waits ? 0f : Mathf.Min(top, qSpeed + p.ramClosingKmh / 3.6f);
                if (gap > 30f) want = top;
                return;
            }

            Vector3 front = position + forward * myHalfLength;
            Vector3 rel = front - qPos;
            float x = Vector3.Dot(rel, qRight), z = Vector3.Dot(rel, qFwd);
            float side = x >= 0f ? 1f : -1f;
            if (Pitting || (gap < 15f && PoliceMath.InPitWindow(x, z, qHalfLength, qHalfWidth, myHalfWidth) && Vector3.Dot(forward, qFwd) > 0.85f))
            {
                // Steer into its rear quarter, at a point a little ahead of where it is, a little faster than it goes.
                if (!Pitting) _pitUntil = Time.time + PitSeconds;
                aim = qPos - qFwd * (qHalfLength * 0.3f) + qVel * 0.25f;
                want = qSpeed + 2.5f;
                return;
            }
            if (gap > 30f)
            {
                // Catch up first: at where it will be.
                float lead = Mathf.Clamp(gap / Mathf.Max(5f, top - qSpeed), 0f, 1.5f);
                aim = Waypoint(position, qPos + qVel * lead, lookAhead);
                want = top;
                return;
            }
            // Close: line up beside its rear quarter, on the side we are on, and match its speed there.
            float lateral = qHalfWidth + myHalfWidth + 0.6f;
            Vector3 slot = qPos + qRight * side * lateral - qFwd * (qHalfLength * 0.6f);
            aim = slot + qFwd * Mathf.Max(lookAhead, 6f);
            float behind = Vector3.Dot(slot - front, qFwd);
            want = Mathf.Clamp(qSpeed + behind * 0.8f, 0f, top);
        }

        /// <summary>
        /// Where to steer for to reach <paramref name="goal"/>: straight at it when nothing solid is in the way, else along
        /// a NavMesh path round what is (buildings, walls), at the first corner a little way ahead.
        /// </summary>
        Vector3 Waypoint(Vector3 position, Vector3 goal, float lookAhead)
        {
            if (StraightClear(position, goal)) return goal;
            float now = Time.time;
            if (now >= _nextPath || (goal - _pathFor).sqrMagnitude > 25f)
            {
                _nextPath = now + PathSeconds;
                _pathFor = goal;
                _path ??= new NavMeshPath();
                _corners = NavMesh.SamplePosition(position, out var from, 5f, NavMesh.AllAreas)
                           && NavMesh.SamplePosition(goal, out var to, 5f, NavMesh.AllAreas)
                           && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, _path)
                           && _path.status != NavMeshPathStatus.PathInvalid
                    ? _path.corners
                    : new Vector3[0];
                _corner = 1;
            }
            while (_corner < _corners.Length && Flat(_corners[_corner] - position).magnitude < lookAhead * 0.5f) _corner++;
            return _corner < _corners.Length ? _corners[_corner] : goal;
        }

        /// <summary>Nothing of the world (buildings, walls) between the car and <paramref name="goal"/>, at body height and width.</summary>
        bool StraightClear(Vector3 position, Vector3 goal)
        {
            Vector3 from = position + Vector3.up * 0.8f;
            Vector3 d = Flat(goal - position);
            float distance = d.magnitude;
            if (distance < 1f) return true;
            const int world = (1 << 0) | (1 << Layers.World) | (1 << Layers.VisionBlocker);
            return !Physics.SphereCast(from, vehicle.Def.size.x * 0.4f, d / distance, out _, distance, world, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// The fastest it may go and still stop short of whatever is ahead in its way: anyone on foot (pedestrians, players,
        /// officers on foot, the robber too: it never runs anyone over on purpose), cars (but the one it rams), and the world.
        /// </summary>
        float ClearSpeed(Vector3 position, Vector3 forward, float v)
        {
            float reach = v * v / (2f * HardBrake) + 12f;
            float halfWidth = vehicle.Def.size.x * 0.5f;
            float halfLength = vehicle.Def.size.z * 0.5f;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float nearest = float.PositiveInfinity;

            void Person(Vector3 at, float radius)
            {
                Vector3 d = at - position;
                float along = Vector3.Dot(d, forward) - halfLength;
                if (along < 0f || along > reach) return;
                if (Mathf.Abs(Vector3.Dot(d, right)) > halfWidth + radius + 0.8f) return;
                nearest = Mathf.Min(nearest, along - radius - PersonGap);
            }

            foreach (var p in Pedestrian.All) if (p != null && !p.IsFar) Person(p.transform.position, p.IsDown ? 1f : 0.4f);
            foreach (var o in PoliceUnit.All) if (o != null && !o.InCar) Person(o.transform.position, o.IsDown ? 1f : 0.4f);
            foreach (var a in PlayerAvatar.All) if (a != null && a.CurrentVehicle == null) Person(a.transform.position, 0.5f);

            foreach (var car in Vehicle.All)
            {
                if (car == null || car == vehicle || (Order == CruiserOrder.Ram && car == _quarry)) continue;
                Vector3 d = car.transform.position - position;
                float r = car.Def.size.x * 0.5f;
                float along = Vector3.Dot(d, forward) - halfLength - car.Def.size.z * 0.5f;
                if (along < -1f || along > reach) continue;
                if (Mathf.Abs(Vector3.Dot(d, right)) > halfWidth + r + 0.3f) continue;
                // A car going our way at our speed is no reason to stop: only what we would close on.
                float closing = v - Vector3.Dot(car.Motor.GroundVelocity, forward);
                if (closing <= 0.5f) continue;
                nearest = Mathf.Min(nearest, along - CarGap);
            }

            const int world = (1 << 0) | (1 << Layers.World) | (1 << Layers.VisionBlocker);
            if (Physics.SphereCast(position + Vector3.up * 0.8f + forward * (halfLength - 0.5f), halfWidth * 0.8f, forward, out var hit, reach,
                    world, QueryTriggerInteraction.Ignore))
                nearest = Mathf.Min(nearest, hit.distance - 1.5f);

            return float.IsPositiveInfinity(nearest) ? float.PositiveInfinity : TrafficMath.SpeedToStopIn(nearest, HardBrake * 0.8f);
        }

        // ------------------------------------------------------------ server: rams

        void OnCollisionEnter(Collision collision) => Contact(collision, true);
        void OnCollisionStay(Collision collision) => Contact(collision, false);

        /// <summary>
        /// Server: touching the car it rams. Where the server simulates that car too, physics did it all. Where its driver's
        /// machine does, the server's copy of it is only a picture of it that the engine treats as a wall: the blow is worked
        /// out from both cars' real speeds and masses (<see cref="PoliceMath.RamImpulse"/>), passed on to the driver's
        /// machine at the contact (<see cref="Vehicle.ServerShove"/>), and this car keeps the speed it would have after
        /// hitting a car; both take crash damage from it (GDD §7, §9.3). The copy lags, so the next blow waits a moment.
        /// Between blows this car keeps pressing on it (a PIT is a press on the rear corner): the engine's push on the
        /// copy, of which a free car would take its share by mass (<see cref="PoliceMath.PressShare"/>), goes out too.
        /// </summary>
        void Contact(Collision collision, bool first)
        {
            if (!IsServer || !IsSpawned || !_ai.Value || Order != CruiserOrder.Ram || _quarry == null) return;
            var other = collision.collider.GetComponentInParent<Vehicle>();
            if (other != _quarry) return;
            if (first) RamContacts++;
            _lastContact = Time.time;
            if (collision.contactCount == 0) return;
            TryPit(other, collision.GetContact(0).point);
            if (!other.Motor.Body.isKinematic) return;

            var contact = collision.GetContact(0);
            Vector3 n = Flat(contact.normal);
            if (n.sqrMagnitude < 1e-4f) n = Flat(other.Centre - vehicle.Centre);
            if (n.sqrMagnitude < 1e-4f) return;
            n.Normalize();
            if (Vector3.Dot(n, other.Centre - vehicle.Centre) < 0f) n = -n; // from this car into that one
            float mine = vehicle.Def.mass, theirs = other.Def.mass;
            float closing = Vector3.Dot(_velocityBefore - other.Motor.GroundVelocity, n);
            float j = Time.time < _nextPush ? 0f : PoliceMath.RamImpulse(mine, theirs, closing, Restitution);
            if (j <= 0f)
            {
                Press(Mathf.Abs(Vector3.Dot(collision.impulse, n)) * PoliceMath.PressShare(mine, theirs), n, contact.point);
                return;
            }
            _nextPush = Time.time + PushSeconds;

            var body = motor.Body;
            Vector3 after = _velocityBefore - n * (j / mine);
            body.linearVelocity = new Vector3(after.x, body.linearVelocity.y, after.z);
            other.ServerShove(n * j, contact.point);
            if (Time.time - _lastCrash >= 0.2f)
            {
                _lastCrash = Time.time;
                if (other.Health != null) other.Health.ServerCrash(j / theirs);
                if (health != null) health.ServerCrash(j / mine);
            }
        }

        /// <summary>
        /// Server: a PIT (GDD §9.3). Touching the side of the rear quarter of a car going at PIT speed while steering into
        /// it sets that car turning, tail away from this one: one push at that rear corner, made where the car is
        /// simulated (<see cref="Vehicle.ServerPit"/>). Physics alone would do it only where the server simulates the car:
        /// elsewhere the server's copy of it is ~0.3 s late, and a press on it lands behind the real car, as a shove.
        /// </summary>
        void TryPit(Vehicle other, Vector3 touch)
        {
            if (!Pitting || Time.time < _nextPit || !PoliceMath.Pits(other.Motor.GroundSpeedKmh, balance.police.pitMinKmh)) return;
            Vector3 fwd = Flat(other.transform.forward).normalized, right = Vector3.Cross(Vector3.up, fwd);
            float halfLength = other.Def.size.z * 0.5f, halfWidth = other.Def.size.x * 0.5f;
            Vector3 rel = touch - other.Centre;
            float x = Vector3.Dot(rel, right), z = Vector3.Dot(rel, fwd);
            if (!PoliceMath.IsPitTouch(x, z, halfLength, halfWidth)) return;
            _nextPit = Time.time + PitAgainSeconds;
            float side = x >= 0f ? 1f : -1f;
            Vector3 corner = other.Centre + right * (side * halfWidth) - fwd * (halfLength * 0.8f);
            other.ServerPit(corner, -right * side, balance.police.pitSpin);
            PitsLanded++;
        }

        /// <summary>Server: gathers a press on the car it rams and sends it on at most every <see cref="PressSeconds"/>.</summary>
        void Press(float impulse, Vector3 n, Vector3 point)
        {
            if (impulse > 0f)
            {
                _pressPoint = _press > 0f ? Vector3.Lerp(_pressPoint, point, impulse / (_press + impulse)) : point;
                _pressDir += n * impulse;
                _press += impulse;
            }
            if (_press <= 0f || Time.time < _nextPress || _quarry == null) return;
            _nextPress = Time.time + PressSeconds;
            _quarry.ServerShove(_pressDir, _pressPoint);
            _press = 0f;
            _pressDir = Vector3.zero;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        /// <summary>A direction flattened onto the ground, of length 1 (north when it points straight up or down).</summary>
        static Vector3 Heading(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward;
        }
    }
}
