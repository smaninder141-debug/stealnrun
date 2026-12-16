using System.Collections.Generic;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    public enum TheftJob : byte { None, Hotwire, Carjack }

    /// <summary>
    /// Stealing a civilian car (GDD §7). A locked parked car is hotwired; a car an AI drives is carjacked. Both are a
    /// hold of Interact by a robber on foot at the car, and when it is done the robber is at the wheel and the car is
    /// an ordinary, unlocked one.
    ///
    /// Hotwiring may set off the car alarm (rolled once per car, when hotwiring first starts). It rings for a while:
    /// the cops' map shows it, and while it rings any robber at the car or in it is committing a hotwire with alarm in
    /// front of whoever can see them (<see cref="HeatSystem.ServerReportOngoingCrime"/> counts it once per robber).
    /// Carjacking stops the car while the driver is pulled out; the driver is then a passer-by on foot beside the car
    /// who has just seen a crime (GDD §9.1).
    ///
    /// The server decides; who is at it, the progress, the lock and the alarm replicate.
    /// </summary>
    public sealed class CarTheft : NetworkBehaviour, IInteractable
    {
        public const ulong NoOne = ulong.MaxValue;
        const float AlarmFlash = 0.6f; // seconds per flash of the lights

        [SerializeField] Balance balance;
        [SerializeField] Vehicle vehicle;
        [SerializeField] TrafficCar traffic;
        [Tooltip("Flashes while the alarm rings.")]
        [SerializeField] GameObject alarmLights;

        /// <summary>Tests and dev tools (server): decide whether alarms go off instead of rolling. Null rolls.</summary>
        public static bool? ForceAlarm;

        /// <summary>Server: (car, thief, how) a car was just stolen; the thief is at the wheel.</summary>
        public static event System.Action<CarTheft, PlayerAvatar, TheftJob> Stolen;

        readonly NetworkVariable<bool> _locked = new NetworkVariable<bool>(false);
        readonly NetworkVariable<ulong> _thief = new NetworkVariable<ulong>(NoOne);
        readonly NetworkVariable<TheftJob> _job = new NetworkVariable<TheftJob>(TheftJob.None);
        readonly NetworkVariable<float> _progress = new NetworkVariable<float>(0f);
        readonly NetworkVariable<double> _alarmUntil = new NetworkVariable<double>(0d);

        // Server only.
        bool _alarmRolled;
        float _nextAlarmReport;
        int _handOverTick = -1; // the network tick a carjacked car's pose went out on, before it changes hands
        readonly Dictionary<ulong, int> _alarmCrimes = new Dictionary<ulong, int>();

        static readonly List<CarTheft> s_all = new List<CarTheft>();
        public static IReadOnlyList<CarTheft> All => s_all;

        public Vehicle Vehicle => vehicle;
        /// <summary>A parked car nobody has hotwired yet: it cannot be got into (GDD §7).</summary>
        public bool Locked => IsSpawned && _locked.Value;
        /// <summary>Who is hotwiring or carjacking it, or <see cref="NoOne"/>.</summary>
        public ulong Thief => _thief.Value;
        public TheftJob Job => _job.Value;
        /// <summary>How far the hotwiring or carjacking has got, 0 to 1.</summary>
        public float Progress => _progress.Value;
        public bool AlarmRinging => IsSpawned && NetworkManager != null && NetworkManager.ServerTime.Time < _alarmUntil.Value;
        /// <summary>Seconds of ringing left (0 when it is quiet).</summary>
        public float AlarmLeft => AlarmRinging ? (float)(_alarmUntil.Value - NetworkManager.ServerTime.Time) : 0f;

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            Interactables.Register(this);
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            Interactables.Unregister(this);
            if (alarmLights != null) alarmLights.SetActive(false);
        }

        /// <summary>Server: lock it as a parked car (or unlock it). A newly locked car rolls for its alarm again.</summary>
        public void ServerSetLocked(bool locked)
        {
            if (!IsServer) return;
            _locked.Value = locked;
            if (locked) _alarmRolled = false;
        }

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Hold;
        public int Priority => InteractPriority.CarDoor;

        /// <summary>What <paramref name="who"/> could do to this car now: hotwire it, carjack it, or nothing.</summary>
        public TheftJob JobFor(PlayerAvatar who)
        {
            if (!IsSpawned || who == null) return TheftJob.None;
            if (traffic != null && traffic.Driving)
            {
                if (_thief.Value == who.OwnerClientId) return TheftJob.Carjack; // already at it: the car is stopping for them
                bool slow = TheftMath.SlowEnoughToCarjack(vehicle.Motor.GroundVelocity.magnitude, balance.vehicles.carjackMaxSpeed);
                return slow ? TheftJob.Carjack : TheftJob.None;
            }
            return _locked.Value ? TheftJob.Hotwire : TheftJob.None;
        }

        /// <summary>
        /// A robber on foot, able to act, within reach of a car that is locked or has an AI driver going slowly, and
        /// nobody else at it. With a bag in hand there must be room in the trunk, as for getting in (GDD §4.2).
        /// Cops cannot: they take their cars from the motor pool (GDD §8.3). Nobody can during Prep or Results, when
        /// robbers commit no crimes (GDD §3.1).
        /// </summary>
        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = float.MaxValue;
            if (!IsSpawned || !MatchManager.CombatAllowedNow) return false;
            if (who.CurrentVehicle != null || !who.Health.CanAct) return false;
            if (who.Match.Team != Team.Robbers) return false;
            if (_thief.Value != NoOne && _thief.Value != who.OwnerClientId) return false;
            if (vehicle.Health != null && vehicle.Health.IsDead) return false;
            if (JobFor(who) == TheftJob.None) return false;
            if (who.Carry.IsCarrying && (vehicle.Trunk == null || !vehicle.Trunk.CanLoad)) return false;
            distance = vehicle.DistanceFrom(who.transform.position + Vector3.up * 0.9f);
            return distance <= balance.vehicles.enterRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who)
        {
            string car = vehicle.Def.displayName;
            string alarm = AlarmRinging ? " · the alarm is going off!" : "";
            bool mine = _thief.Value == who.OwnerClientId;
            if (JobFor(who) == TheftJob.Carjack)
                return mine ? $"Pulling the driver out… {Progress * 100f:0}%" : $"Hold E — carjack the {car} (a crime)";
            string bag = who.Carry.IsCarrying ? " (the bag goes in the trunk)" : "";
            return mine ? $"Hotwiring the {car}… {Progress * 100f:0}%{alarm}" : $"Hold E — hotwire the {car}{bag}{alarm}";
        }

        public void ServerInteract(PlayerAvatar who) { }

        public void ServerHold(PlayerAvatar who, bool holding)
        {
            if (!holding)
            {
                if (_thief.Value == who.OwnerClientId) Stop();
                return;
            }
            if (_thief.Value != NoOne) return;
            var job = JobFor(who);
            if (job == TheftJob.None) return;
            _thief.Value = who.OwnerClientId;
            _job.Value = job;
            _progress.Value = 0f;
            if (job == TheftJob.Carjack)
            {
                traffic.ServerHoldStill(true);
                return;
            }
            if (_alarmRolled) return;
            _alarmRolled = true;
            bool trips = ForceAlarm ?? TheftMath.AlarmTrips(Random.value, balance.vehicles.alarmChance);
            if (trips) StartAlarm();
        }

        void Stop()
        {
            if (_job.Value == TheftJob.Carjack && traffic != null) traffic.ServerHoldStill(false);
            _handOverTick = -1;
            _thief.Value = NoOne;
            _job.Value = TheftJob.None;
            _progress.Value = 0f;
        }

        // ------------------------------------------------------------ every frame

        void Update()
        {
            if (!IsSpawned) return;
            if (alarmLights != null)
            {
                bool lit = AlarmRinging && Mathf.Repeat(Time.time, AlarmFlash) < AlarmFlash * 0.5f;
                if (alarmLights.activeSelf != lit) alarmLights.SetActive(lit);
            }
            if (!IsServer) return;
            if (AlarmRinging && MatchManager.CombatAllowedNow) ReportAlarm(false);
            if (_thief.Value == NoOne) return;

            var thief = PlayerAvatar.Find(_thief.Value);
            if (thief == null || JobFor(thief) != _job.Value || !CanInteract(thief, balance.network.interactRangeSlack, out _))
            {
                Stop();
                return;
            }
            var v = balance.vehicles;
            var job = _job.Value;
            _progress.Value = TheftMath.Advance(_progress.Value, Time.deltaTime, job == TheftJob.Hotwire ? v.hotwireSeconds : v.carjackSeconds);
            if (_progress.Value < 1f) return;
            if (job == TheftJob.Carjack && !PoseSent()) return; // the driver is still held still meanwhile
            Stop();
            if (job == TheftJob.Hotwire) FinishHotwire(thief);
            else FinishCarjack(thief);
        }

        /// <summary>
        /// Server: before a carjacked car changes hands every machine is told where it stands now, and the hand-over
        /// waits for the next network tick so that goes out first (<see cref="TrafficCar.ServerSendPose"/>). Otherwise
        /// the machines that own neither the car nor the robber would show it back where they first saw it.
        /// </summary>
        bool PoseSent()
        {
            int tick = NetworkManager.ServerTime.Tick;
            if (_handOverTick < 0)
            {
                traffic.ServerSendPose();
                _handOverTick = tick;
                return false;
            }
            return tick > _handOverTick;
        }

        // ------------------------------------------------------------ server: done

        void FinishHotwire(PlayerAvatar thief)
        {
            _locked.Value = false;
            Debug.Log($"[Theft] {thief.PlayerName.Value} hotwired the {vehicle.Def.displayName}" + (AlarmRinging ? " with its alarm ringing" : ""));
            vehicle.ServerInteract(thief);
            Stolen?.Invoke(this, thief, TheftJob.Hotwire);
        }

        void FinishCarjack(PlayerAvatar thief)
        {
            traffic.ServerTakeOver();
            vehicle.ServerInteract(thief);
            // The driver: a passer-by from out of everyone's sight, now standing at the driver's door.
            var driver = Pedestrian.ServerBorrow();
            if (driver != null) driver.ServerTeleport(vehicle.ExitPosition(0));
            Debug.Log($"[Theft] {thief.PlayerName.Value} carjacked the {vehicle.Def.displayName}" + (driver != null ? $"; {driver.name} is out on foot" : ""));
            var heat = HeatSystem.Instance;
            if (heat != null) heat.ServerReportCrime(thief, Crime.Carjacking, thief.transform.position);
            // Witnesses off (tests), or they could not see who did it: they just get away from the car.
            if (driver != null && !driver.IsCalling) driver.ServerPanic(vehicle.transform.position);
            Stolen?.Invoke(this, thief, TheftJob.Carjack);
        }

        // ------------------------------------------------------------ server: the alarm

        void StartAlarm()
        {
            _alarmUntil.Value = NetworkManager.ServerTime.Time + balance.vehicles.alarmSeconds;
            _alarmCrimes.Clear();
            Debug.Log($"[Theft] the {vehicle.Def.displayName}'s alarm is going off");
            ReportAlarm(true);
        }

        /// <summary>While it rings, every robber at the car or in it is stealing it in front of whoever can see them.</summary>
        void ReportAlarm(bool now)
        {
            float time = Time.time;
            if (!now && time < _nextAlarmReport) return;
            _nextAlarmReport = time + balance.civilians.senseInterval;
            var heat = HeatSystem.Instance;
            if (heat == null) return;
            foreach (var robber in PlayerAvatar.All)
            {
                if (robber.Match.Team != Team.Robbers) continue;
                bool inside = robber.CurrentVehicle == vehicle;
                float distance = vehicle.DistanceFrom(robber.transform.position + Vector3.up * 0.9f);
                if (!TheftMath.AtTheCar(inside, distance, balance.vehicles.enterRange)) continue;
                _alarmCrimes.TryGetValue(robber.OwnerClientId, out int id);
                heat.ServerReportOngoingCrime(robber, Crime.HotwireAlarm, robber.transform.position, ref id);
                _alarmCrimes[robber.OwnerClientId] = id;
            }
        }
    }
}
