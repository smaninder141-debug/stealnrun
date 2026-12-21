using System;
using UnityEngine;

namespace StealAndRun
{
    /// <summary>
    /// Every tunable gameplay number. Mirrors the tables in Docs/GDD.md — change both together.
    /// </summary>
    [CreateAssetMenu(menuName = "Steal and Run/Balance", fileName = "Balance")]
    public sealed class Balance : ScriptableObject
    {
        [Serializable]
        public sealed class OnFoot
        {
            [Header("Speeds (m/s) — GDD §6.2")]
            public float walkSpeed = 2.2f;
            public float runSpeed = 5.0f;
            public float sprintSpeed = 7.2f;
            [Tooltip("Seconds to reach full speed from standing.")]
            public float accelerationTime = 0.15f;
            public float turnSpeedDegrees = 720f;

            [Header("Jump")]
            public float jumpHeight = 1.1f;
            public float gravity = 25f;

            [Header("Stamina")]
            public float staminaSeconds = 8f;
            public float staminaRefillSeconds = 5f;
            public float staminaRefillDelay = 1f;

            [Header("Body")]
            public float standHeight = 1.8f;
            public float crouchHeight = 1.1f;
            public float radius = 0.35f;

            [Header("Carrying a loot bag — GDD §4.2")]
            public float carrySpeedMultiplier = 0.75f;
        }

        [Serializable]
        public sealed class ThirdPersonCamera
        {
            public float distance = 3.2f;
            public float aimDistance = 1.6f;
            public float shoulderOffset = 0.55f;
            public float pivotHeight = 1.55f;
            public float minPitch = -35f;
            public float maxPitch = 70f;
            [Tooltip("Degrees per pixel of mouse movement.")]
            public float mouseSensitivity = 0.12f;
            [Tooltip("Degrees per second at full stick.")]
            public float stickSensitivity = 180f;
            public float collisionRadius = 0.2f;
        }

        [Serializable]
        public sealed class Vehicles
        {
            [Header("Getting in and out")]
            public float enterRange = 3.5f;
            public float flipHoldSeconds = 0.6f;

            [Header("Stealing cars - GDD 7")]
            [Tooltip("Hold Interact this long at a locked parked car to hotwire it.")]
            public float hotwireSeconds = 4f;
            [Tooltip("Share of parked cars whose alarm goes off when hotwiring starts.")]
            [Range(0f, 1f)] public float alarmChance = 0.4f;
            [Tooltip("How long a car alarm rings.")]
            public float alarmSeconds = 30f;
            [Tooltip("Hold Interact this long at an AI-driven car to pull the driver out.")]
            public float carjackSeconds = 1.5f;
            [Tooltip("An AI-driven car going faster than this (m/s) cannot be carjacked.")]
            public float carjackMaxSpeed = 3f;

            [Header("Handling shared by all cars")]
            [Tooltip("Rear tyre grip multiplier while the handbrake is held.")]
            public float handbrakeRearGrip = 0.35f;
            public float reverseSpeedFactor = 0.3f;
            [Tooltip("m/s2 lost when coasting with no throttle.")]
            public float coastDeceleration = 1.5f;

            [Header("Damage - GDD 7")]
            [Tooltip("Crashes that change speed by less than this (m/s) do no damage.")]
            public float crashMinDeltaV = 3f;
            public float crashDamagePerMs = 25f;
            public float crashMaxDamage = 600f;
            public float smokeHealthFraction = 0.3f;
            public float smokeSpeedFactor = 0.7f;
            public float flatTireGrip = 0.45f;

            [Header("Chase camera")]
            public float cameraDistance = 7.5f;
            public float cameraPivotHeight = 1.6f;
            public float cameraRecenterDelay = 1.2f;
            public float cameraRecenterSpeed = 3f;
        }

        [Serializable]
        public sealed class Combat
        {
            [Header("Health - GDD 6.3")]
            public float maxHealth = 100f;
            public float regenTo = 50f;
            public float regenDelay = 6f;
            [Tooltip("Health per second once regeneration starts.")]
            public float regenPerSecond = 10f;
            public float armorVest = 50f;
            [Tooltip("An armor vest at a gun shop (robbers, from the wallet).")]
            public int armorRobberPrice = 1500;
            [Tooltip("An armor vest at the Station armory (cops, from the department budget).")]
            public int armorCopPrice = 1000;
            public float headshotMultiplier = 1.5f;
            [Tooltip("Hits this far below the top of the body count as the head (m).")]
            public float headZone = 0.32f;

            [Header("Downed - GDD 4.5")]
            public float downedSeconds = 20f;
            public float crawlSpeed = 1.0f;
            public float reviveSeconds = 4f;
            public float reviveHealth = 40f;
            public float reviveRange = 2.2f;

            [Header("Hit by a car - GDD 6.3")]
            [Tooltip("Slower than this (km/h) a car just nudges.")]
            public float carHitMinKmh = 8f;
            [Tooltip("At or above this speed the victim is downed outright.")]
            public float carHitDownKmh = 60f;
            [Tooltip("Damage just below the downing speed; scales linearly from zero.")]
            public float carHitMaxDamage = 95f;
            public float knockdownSeconds = 1.5f;
            [Tooltip("Share of the car's speed given to the victim as a shove.")]
            public float carHitShove = 0.6f;

            [Header("Development")]
            [Tooltip("Hand every weapon to every player. Switch off when the gun shop exists (milestone 7).")]
            public bool devAllWeapons = false;

            [Header("Aiming")]
            public float aimFov = 48f;
            [Tooltip("Seconds the body keeps facing the camera after a hip shot.")]
            public float faceViewAfterShot = 0.8f;
            public float eyeHeightFraction = 0.86f;

            [Header("Server hit checks - TECH 2")]
            [Tooltip("Shots may arrive this much faster than the weapon's interval (network jitter).")]
            public float fireRateSlack = 0.75f;
            [Tooltip("How far (m) the claimed muzzle may be from where the server sees the shooter.")]
            public float originTolerance = 2.5f;
            [Tooltip("How far (m) the shot line may pass from where the server sees the target.")]
            public float targetTolerance = 3f;
            [Tooltip("Extra tolerance per m/s of shooter or target speed (seconds of lag allowed).")]
            public float lagAllowance = 0.25f;
        }

        [Serializable]
        public sealed class Loot
        {
            [Header("Loot bags - GDD 4.2")]
            public float pickupRange = 2f;
            [Tooltip("A dropped bag goes back to where it came from after this long. Nobody is paid.")]
            public float groundSeconds = 90f;
            [Tooltip("Speed (m/s) of a thrown bag along the ground.")]
            public float throwSpeed = 8f;
            [Tooltip("Upward speed (m/s) given to a thrown bag.")]
            public float throwLift = 3.5f;
            [Tooltip("How close (m) to the middle of a car's back you must stand to load or unload its trunk.")]
            public float trunkRange = 1.8f;
            [Tooltip("A thrown bag that hits this rear fraction of a car's length lands in its trunk.")]
            [Range(0.1f, 1f)] public float trunkCatchFraction = 0.33f;
        }

        [Serializable]
        public sealed class MatchRules
        {
            [Header("Flow - GDD 3.1")]
            public float prepSeconds = 30f;
            public float playSeconds = 900f;
            public float resultsSeconds = 20f;
            [Tooltip("Players needed before the host can start. 1 while developing; the game is designed for 2-8.")]
            public int minPlayers = 1;

            [Header("Teams - GDD 3.2")]
            [Tooltip("Number of cops, indexed by the number of players in the match (0..8).")]
            public int[] copsByPlayerCount = { 0, 0, 1, 1, 1, 2, 2, 3, 3 };

            [Header("Arrests and respawns - GDD 4.5, 5")]
            public float cuffSeconds = 2f;
            public float cuffRange = 2.2f;
            [Tooltip("A busted robber is back at the Safehouse after this long.")]
            public float robberRespawnSeconds = 15f;
            [Tooltip("A downed cop who is not revived is back at the Station after this long.")]
            public float copDownedSeconds = 10f;

            [Header("Rules of engagement - GDD 5")]
            [Tooltip("Taken from the department budget when a cop hurts a clean player. The budget may go below $0.")]
            public int roeFine = 500;
            [Tooltip("How long that cop cannot use any weapon.")]
            public float roeWeaponLockSeconds = 5f;
        }

        [Serializable]
        public sealed class Network
        {
            public ushort port = 7777;
            public int maxPlayers = 8;
            [Tooltip("Seconds of silence before a player is dropped.")]
            public float disconnectTimeoutSeconds = 10f;
            [Tooltip("Transport packet queue size. Kept large on purpose: see TECH, 'crashed client on the same network'.")]
            public int packetQueueSize = 4096;
            [Tooltip("Extra angle (degrees) the server allows on aiming at a clerk, because it sees the player turn a moment late.")]
            public float aimAngleSlack = 10f;
            [Tooltip("Extra reach (m) the server allows on Interact, because it sees the player a moment late.")]
            public float interactRangeSlack = 1.5f;
            [Tooltip("How often a second the server sends each AI's position (TECH 2: AI transforms at 10 Hz).")]
            public float aiSendRate = 10f;
            [Tooltip("The same for a traffic car in far mode, which no player is near enough to watch.")]
            public float aiFarSendRate = 2f;
        }

        [Serializable]
        public sealed class Economy
        {
            [Header("Crew Take - GDD 3.3")]
            [Tooltip("The robbers win when the Crew Take reaches this times the number of robbers.")]
            public int takeTargetPerRobber = 24000;
            [Tooltip("An arrest takes this times the robber's heat level (at least once) off the Crew Take.")]
            public int bailPerHeat = 1500;

            [Header("Busted - GDD 4.5")]
            [Tooltip("Share of the wallet a busted robber loses.")]
            public float bustWalletLoss = 0.3f;

            [Header("Fences - GDD 4.4")]
            [Tooltip("Seconds of holding Interact per bag sold.")]
            public float sellSeconds = 3f;
            [Tooltip("How close (m) to the counter you stand to sell.")]
            public float counterRange = 2.5f;
            [Tooltip("A robber smashes a display case from this close to its front (m).")]
            public float smashRange = 1.6f;
            [Tooltip("Robbers this close to a bank being robbed see the vault's countdown (m).")]
            public float bankCountdownRange = 30f;

            [Header("Garage - GDD 8.2")]
            [Tooltip("A respray: the car is no longer hot.")]
            public int resprayCost = 500;
            [Tooltip("A respray takes this much heat off everyone in the car and the robber who pays.")]
            public int resprayHeatDrop = 2;
            [Tooltip("A repair: full body and tyres.")]
            public int repairCost = 300;
            [Tooltip("Extra pay on a fence's favourite categories.")]
            public float favouriteBonus = 0.25f;
            [Tooltip("Each bag sold lowers that fence's price by this much (0.08 = 8 points).")]
            public float demandDropPerSale = 0.08f;
            public float demandFloor = 0.6f;
            [Tooltip("Demand comes back by this much...")]
            public float demandRecovery = 0.02f;
            [Tooltip("...every this many seconds.")]
            public float demandRecoverySeconds = 10f;
            [Tooltip("A robber at heat 1 is paid this share.")]
            public float heatOnePay = 0.8f;
            [Tooltip("Fences refuse robbers at this heat or more.")]
            public int refuseAtHeat = 2;

            [Header("Department budget - GDD 4.2, 5")]
            [Tooltip("Seconds a cop holds Interact on a loose bag to recover it.")]
            public float recoverSeconds = 2f;
            [Tooltip("Share of a recovered bag's value paid to the department.")]
            public float recoverShare = 0.25f;
            [Tooltip("Arrest pay: this...")]
            public int arrestPayBase = 500;
            [Tooltip("...plus this times the robber's heat.")]
            public int arrestPayPerHeat = 300;
        }

        [Serializable]
        public sealed class Civilians
        {
            [Header("Pedestrians - GDD 9.1")]
            [Tooltip("Pedestrians in the world at once. They walk at the players' walk speed and flee at their run speed.")]
            public int pedestrianCount = 40;
            public float health = 100f;

            [Header("Panic - GDD 9.1")]
            [Tooltip("A shot anywhere within this range panics a pedestrian (m).")]
            public float hearGunfireRange = 40f;
            [Tooltip("A drawn weapon a pedestrian can see within this range panics them (m).")]
            public float seeWeaponRange = 20f;
            public float panicSeconds = 8f;
            [Tooltip("How far a panicked pedestrian runs before choosing a new spot further from the danger (m).")]
            public float fleeDistance = 25f;

            [Header("Dodging cars - GDD 9.1")]
            public float dodgeMinKmh = 15f;
            [Tooltip("A car whose path passes this close (m) within the look-ahead makes a pedestrian step aside.")]
            public float dodgeRadius = 2.5f;
            public float dodgeLookAheadSeconds = 2f;
            public float dodgeStep = 3.5f;
            public float dodgeSeconds = 1.2f;

            [Header("Witnesses - GDD 9.1")]
            [Tooltip("A pedestrian sees a robber's crime within this range, with nothing solid between their eyes (m).")]
            public float witnessRange = 25f;
            [Tooltip("A witness phones it in after this long, if the robber stays in sight and nobody scares them off (s).")]
            public float callSeconds = 4f;
            [Tooltip("A robber with a weapon out this close, facing a pedestrian, scares them off (m). As the store hold-up.")]
            public float threatRange = 8f;
            [Tooltip("...facing them within this angle (degrees).")]
            public float threatAngle = 25f;
            [Tooltip("How long a witness call stays on the cops' map (s).")]
            public float callMarkerSeconds = 30f;

            [Header("Down")]
            [Tooltip("A pedestrian at 0 health lies down this long, then walks on elsewhere, out of every player's way.")]
            public float downSeconds = 20f;
            [Tooltip("Where they come back: at least this far from every player (m).")]
            public float replaceMinDistance = 60f;

            [Header("Simulation - TECH 2")]
            [Tooltip("Beyond this distance from every player a pedestrian moves in the cheap far mode (m).")]
            public float farRange = 120f;
            [Tooltip("How often a pedestrian near players looks for weapons and cars (s).")]
            public float senseInterval = 0.25f;
        }

        [Serializable]
        public sealed class Traffic
        {
            [Header("Traffic - GDD 9.1")]
            [Tooltip("AI cars on the lane network at once.")]
            public int carCount = 25;
            [Tooltip("How fast traffic drives on an open road (km/h). Each car keeps its own pace within the variation either side.")]
            public float cruiseKmh = 50f;
            public float cruiseVariation = 0.1f;
            [Tooltip("Sideways grip traffic allows itself in a bend (m/s²): it slows for corners to stay under this.")]
            public float cornerAccel = 3.5f;
            [Tooltip("How hard traffic plans to brake for lights and queues (m/s²).")]
            public float comfortBrake = 4f;
            [Tooltip("Gap traffic leaves to whatever is ahead when it stops (m, bumper to bumper).")]
            public float followGap = 2.5f;

            [Header("Lights - GDD 9.1")]
            [Tooltip("Green on the main road at a junction (s).")]
            public float mainGreenSeconds = 14f;
            [Tooltip("Green for each side road (s).")]
            public float sideGreenSeconds = 8f;
            public float amberSeconds = 3f;
            [Tooltip("Every light red between phases, so the junction empties (s).")]
            public float allRedSeconds = 1.5f;
            [Tooltip("A car turning across or into other traffic waits while a car with right of way will reach the junction within this time (s).")]
            public float yieldSeconds = 3f;

            [Header("Sirens - GDD 5")]
            [Tooltip("Traffic pulls over for a siren closing in within this range (m).")]
            public float sirenRange = 40f;
            [Tooltip("How far right of its lane a car pulls over (m).")]
            public float pullOverOffset = 1.6f;
            [Tooltip("Once the siren has gone by, a pulled-over car waits this long before driving on (s).")]
            public float pullOverHoldSeconds = 2f;

            [Header("Simulation - TECH 2")]
            [Tooltip("How often a car near players looks at the road ahead (s).")]
            public float senseInterval = 0.1f;
            [Tooltip("New cars, and stuck cars put back on the road, appear at least this far from every player (m).")]
            public float replaceMinDistance = 60f;
            [Tooltip("A car that cannot move though it wants to, or is knocked off the road, this long is put back on the road out of sight (s).")]
            public float stuckSeconds = 10f;
            [Tooltip("A car on its side or roof this long is put back on the road the same way (s).")]
            public float flippedSeconds = 3f;
        }

        [Serializable]
        public sealed class Police
        {
            [Header("AI police on foot - GDD 9.3")]
            [Tooltip("AI officers on foot, from the Station (until the dispatcher, M8.3, sets the numbers).")]
            [Range(0, 12)] public int footUnits = 2;
            [Tooltip("An officer's health.")]
            public float health = 100f;
            [Tooltip("How fast an officer runs to a search or after a robber (m/s); they never sprint. Patrols and searches walk at onFoot.walkSpeed.")]
            public float runSpeed = 5f;
            [Tooltip("How often an officer looks around and decides (s).")]
            public float thinkSeconds = 0.2f;

            [Header("Force by heat - GDD 9.3")]
            [Tooltip("From this heat officers use the taser and tackle.")]
            [Range(1, 5)] public int taserFromHeat = 2;
            [Tooltip("From this heat officers shoot.")]
            [Range(1, 5)] public int gunsFromHeat = 3;
            [Tooltip("Below taser heat, an officer who has the robber in sight keeps this far behind them (m).")]
            public float followDistance = 12f;
            [Tooltip("A following officer walks until the robber is this much farther than followDistance, then runs (m).")]
            public float followSlack = 3f;
            [Tooltip("From seeing a robber, or from their heat reaching a new force, to the first dart, shot or tackle (s).")]
            public float reactionSeconds = 0.5f;

            [Header("Weapons - GDD 9.3")]
            [Tooltip("An officer fires the taser from this close (m; the taser itself reaches 12 m).")]
            public float taseRange = 6f;
            [Tooltip("An officer opens fire from this close (m).")]
            public float shootRange = 25f;
            [Tooltip("An officer with a gun out stops closing in this close, if they can see the robber (m).")]
            public float holdRange = 10f;
            [Tooltip("Seconds between an officer's shots.")]
            public float shotSeconds = 0.7f;
            [Tooltip("How far an officer's shots and darts stray: half-angle of the cone (degrees).")]
            public float aimSpread = 2.5f;
            [Tooltip("Where an officer aims on a robber on foot, as a fraction of their body height (chest).")]
            [Range(0f, 1f)] public float aimHeightFraction = 0.6f;

            [Header("Tackle - GDD 9.3")]
            [Tooltip("How far a tackle reaches (m).")]
            public float tackleRange = 1.5f;
            [Tooltip("A tackled robber is knocked over this long (s): cuffable, like the taser.")]
            public float tackleStunSeconds = 3f;
            [Tooltip("Before the same officer can tackle again (s).")]
            public float tackleCooldownSeconds = 5f;

            [Header("Bags and the robbers' base - GDD 9.3, 8.3")]
            [Tooltip("An officer goes to recover a loose bag it can see within this distance (m).")]
            public float bagSightRange = 30f;
            [Tooltip("GDD 8.3: officers use no force on a robber this close to a robbers' spawn point, and do not patrol there (m).")]
            public float baseNoForceRadius = 20f;

            [Header("AI police in cruisers - GDD 9.3")]
            [Tooltip("Cruisers, each with one officer at the wheel, from the road by the Station (until the dispatcher, M8.3).")]
            [Range(0, 12)] public int cruiserUnits = 1;
            [Tooltip("An officer in a cruiser stops and gets out this close to a robber on foot, a robber to cuff, a bag to recover or a robber's car standing still (m).")]
            public float dismountRange = 15f;
            [Tooltip("At heat 1 a cruiser follows a robber's car this far behind, siren off (m).")]
            public float carFollowDistance = 25f;
            [Tooltip("From taser heat, a cruiser alongside a robber's car going faster than this steers into its rear quarter (a PIT); a slower car it rams head on (km/h).")]
            public float pitMinKmh = 30f;
            [Tooltip("A PIT: a cruiser's touch on the side of a robber's car's rear quarter sets that car turning this fast, its tail away from the cruiser (deg/s).")]
            public float pitSpin = 120f;
            [Tooltip("A cruiser rams a slower robber's car head on at this much more than that car's speed (km/h).")]
            public float ramClosingKmh = 15f;
            [Tooltip("A robber's car standing still this long within dismountRange: the officer gets out (s).")]
            public float stoppedCarSeconds = 2f;
            [Tooltip("On foot, an officer with a cruiser walks back to it once the robber it is after, or its search, is farther than this, the robber is in a car, or it has nothing to do (m).")]
            public float remountRange = 40f;

            [Header("Dispatcher - GDD 9.3")]
            [Tooltip("The response table: AI units that answer the highest heat among the robbers, indexed by heat (0 to 5). The patrols (footUnits + cruiserUnits) are there whatever the heat.")]
            public int[] unitsByHeat = { 0, 1, 2, 4, 6, 8 };
            [Tooltip("Most AI units alive at once with no human cops.")]
            public int unitCap = 12;
            [Tooltip("Each human cop takes this many off the cap.")]
            public int capPerHumanCop = 2;
            [Tooltip("Seconds between units leaving the Station.")]
            public float dispatchSeconds = 4f;
            [Tooltip("The heat must have been lower this long before units stand down (s).")]
            public float standDownSeconds = 30f;
            [Tooltip("A unit that stands down leaves once no player within this distance can see it (m).")]
            public float retireRange = 60f;
            [Tooltip("From this heat a roadblock goes up ahead of the hottest robber.")]
            [Range(1, 5)] public int roadblockFromHeat = 4;
            [Tooltip("A roadblock goes up at the place nearest the robber that is at least this far from them (m).")]
            public float roadblockMinDistance = 50f;
            [Tooltip("A roadblock a cop player asked for stands this long (s).")]
            public float roadblockRequestSeconds = 45f;
            [Tooltip("After a cop's request, the next one is taken this much later (s), whoever asks.")]
            public float roadblockRequestCooldown = 90f;
        }

        [Serializable]
        public sealed class HeatRules
        {
            [Header("Heat - GDD 4.3")]
            [Tooltip("Highest heat level.")]
            public int maxHeat = 5;
            [Tooltip("A robbery alarm raises everyone who worked the target to at least this, by target tier (1, 2, 3).")]
            public int[] alarmHeatByTier = { 2, 3, 4 };
            [Header("The crime table - GDD 4.3")]
            [Tooltip("A weapon out in public, seen and phoned in: heat at least this.")]
            public int weaponSeenHeat = 1;
            [Tooltip("Carjacking, a hotwire that sets off the alarm, or a hit-and-run: heat goes up by this.")]
            public int vehicleCrimeAdd = 1;
            [Tooltip("Firing a gun where it is witnessed: heat at least this.")]
            public int firedGunHeat = 2;
            [Tooltip("Hitting a police officer with a shot: heat at least this.")]
            public int shotAtPoliceHeat = 3;
            [Tooltip("Downing a police officer: heat goes up by this.")]
            public int downedOfficerAdd = 1;
            [Tooltip("Getting into a hot car while a cop sees it: heat at least this, and Spotted.")]
            public int hotVehicleHeat = 1;

            [Header("Changing clothes at the Safehouse - GDD 4.3, 8.3")]
            [Tooltip("Hold Interact this long at the wardrobe to clear all heat.")]
            public float changeClothesSeconds = 3f;
            [Tooltip("How close to the wardrobe's front a robber must stand (m).")]
            public float wardrobeRange = 1.8f;

            [Header("Exposing clean robbers - GDD 5")]
            [Tooltip("A cop who sees a clean robber with a weapon out or a bag on their back for this long spots them.")]
            public float evidenceSeconds = 1f;
            [Tooltip("Seeing the evidence: heat at least this.")]
            public int evidenceHeat = 1;
            [Tooltip("A cop holds Interact on a stopped car's trunk this long to search it.")]
            public float searchSeconds = 3f;
            [Tooltip("Bags found in a searched trunk: everyone in the car gets heat at least this.")]
            public int searchHeat = 3;
            [Tooltip("A car counts as stopped below this speed (km/h).")]
            public float searchMaxSpeedKmh = 5f;

            [Header("Cooling down - GDD 4.3")]
            [Tooltip("Hunted, heat drops one level every this many seconds times the current level.")]
            public float stepSecondsPerLevel = 12f;

            [Header("Being seen - GDD 4.3")]
            [Tooltip("A cop with a clear line to a robber within this many metres sees them (Spotted).")]
            public float spotRange = 60f;
            [Tooltip("Seconds between line-of-sight checks on the server.")]
            public float spotCheckSeconds = 0.2f;
            [Tooltip("Radius of a Hunted robber's search circle when they are lost; it shrinks to nothing as their heat cools.")]
            public float searchRadius = 50f;
        }

        public OnFoot onFoot = new OnFoot();
        public ThirdPersonCamera camera = new ThirdPersonCamera();
        public Vehicles vehicles = new Vehicles();
        public Combat combat = new Combat();
        public MatchRules match = new MatchRules();
        public Loot loot = new Loot();
        public Economy economy = new Economy();
        public HeatRules heat = new HeatRules();
        public Civilians civilians = new Civilians();
        public Traffic traffic = new Traffic();
        public Police police = new Police();
        public Network network = new Network();
    }
}
