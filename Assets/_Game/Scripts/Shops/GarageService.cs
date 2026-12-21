using System;
using System.Collections.Generic;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Shops
{
    public enum GarageJob : byte { Respray = 0, Repair = 1 }

    /// <summary>
    /// One service of a garage (GDD §8.2, basic): park a car in the bay, get out, and press Interact at the service's
    /// panel. Respray: the car is no longer hot and everyone in it, and the robber who pays, loses heat. Repair: full
    /// body and tyres. Paid from the robber's wallet through <see cref="MatchManager.ServerSpend"/>. Robbers only, and
    /// not while Spotted. (Doors, storing, upgrades and chopping come later: ROADMAP M22.)
    /// </summary>
    public sealed class GarageService : NetworkBehaviour, IInteractable
    {
        [SerializeField] Balance balance;
        [SerializeField] GarageJob job;
        [Tooltip("Where the robber stands to use this service.")]
        [SerializeField] Transform panel;
        [Tooltip("Centre of the bay; the car whose centre is inside it is the one worked on.")]
        [SerializeField] Transform bay;
        [SerializeField] Vector3 baySize = new Vector3(4.5f, 4f, 7.5f);

        static readonly List<GarageService> s_all = new List<GarageService>();
        public static IReadOnlyList<GarageService> All => s_all;

        /// <summary>Server: (service, who paid, the car, what it cost) after every job done.</summary>
        public static event Action<GarageService, PlayerAvatar, Vehicle, int> Done;

        public GarageJob Job => job;
        public Vector3 PanelPosition => panel.position;
        public Vector3 BayPosition => bay.position;
        public Quaternion BayRotation => bay.rotation;
        public int Cost => job == GarageJob.Respray ? balance.economy.resprayCost : balance.economy.repairCost;

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            Interactables.Register(this);
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            Interactables.Unregister(this);
        }

        public bool InBay(Vector3 position)
        {
            var local = bay.InverseTransformPoint(position);
            return Mathf.Abs(local.x) <= baySize.x * 0.5f && Mathf.Abs(local.z) <= baySize.z * 0.5f
                && Mathf.Abs(local.y) <= baySize.y * 0.5f;
        }

        /// <summary>The car in the bay (never an AI police car, never a wreck).</summary>
        public Vehicle CarInBay()
        {
            foreach (var car in Vehicle.All)
                if (car != null && car.IsSpawned && !car.AiPolice && !car.Health.IsDead && InBay(car.transform.position)) return car;
            return null;
        }

        /// <summary>Is there anything for this service to do for <paramref name="who"/> and that car?</summary>
        public bool Useful(Vehicle car, PlayerAvatar who)
        {
            if (job == GarageJob.Respray) return car.Hot || HeatSystem.LevelOf(who) > 0;
            if (car.Health.Fraction < 0.999f) return true;
            for (int wheel = 0; wheel < 4; wheel++)
                if (car.Health.IsTireFlat(wheel)) return true;
            return false;
        }

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Press;
        public int Priority => InteractPriority.Garage;

        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(who.transform.position, panel.position);
            if (!MatchManager.PlayingNow) return false;
            if (who.CurrentVehicle != null || !who.Health.CanAct || who.Match.Team != Team.Robbers) return false;
            if (distance > balance.economy.counterRange + rangeSlack) return false;
            if (HeatSystem.IsSpotted(who)) return false; // GDD §8.2: not while Spotted
            var car = CarInBay();
            return car != null && Useful(car, who);
        }

        public string Prompt(PlayerAvatar who)
        {
            var car = CarInBay();
            if (car == null) return "";
            string name = car.Def.displayName;
            if (who.Match.Wallet < Cost)
                return job == GarageJob.Respray
                    ? $"Respray the {name}: ${Cost:N0} (you have ${who.Match.Wallet:N0})"
                    : $"Repair the {name}: ${Cost:N0} (you have ${who.Match.Wallet:N0})";
            return job == GarageJob.Respray
                ? $"E — respray the {name} for ${Cost:N0} (not hot any more, −{balance.economy.resprayHeatDrop} heat)"
                : $"E — repair the {name} for ${Cost:N0}";
        }

        public void ServerInteract(PlayerAvatar who)
        {
            var car = CarInBay();
            if (car == null || !Useful(car, who) || MatchManager.Instance == null) return;
            int cost = Cost;
            if (!MatchManager.Instance.ServerSpend(who.Match, cost)) return;
            if (job == GarageJob.Respray)
            {
                if (HeatSystem.Instance != null) HeatSystem.Instance.ServerRespray(car, who, balance.economy.resprayHeatDrop);
            }
            else car.Health.Repair();
            Debug.Log($"[Garage] {who.PlayerName.Value}: {job} of the {car.Def.displayName} for ${cost:N0}");
            Done?.Invoke(this, who, car, cost);
        }

        public void ServerHold(PlayerAvatar who, bool holding) { }
    }
}
