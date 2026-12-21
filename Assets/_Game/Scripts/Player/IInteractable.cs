using System.Collections.Generic;
using Unity.Netcode;

namespace StealAndRun.Player
{
    /// <summary>
    /// Tap Interact once, or keep it held (GDD §6.1: "E (tap or hold)"); or <see cref="Aim"/>: keep a gun
    /// aimed at it, like the clerk of a store (GDD §4.1). An aim works like a hold, started by aiming
    /// instead of by E, and is never offered as an E prompt.
    /// </summary>
    public enum InteractKind : byte { Press, Hold, Aim }

    /// <summary>
    /// Anything a player can use with Interact (TECH §6.3): a loot bag, a trunk, a car door, a downed
    /// team-mate, a robber to cuff; later hotwiring, fences and garages. <see cref="PlayerInteractor"/>
    /// picks the best one, shows its prompt and sends one RPC; the server asks the interactable again
    /// and only then lets it act.
    ///
    /// Implementers are <see cref="NetworkBehaviour"/>s (the RPC names them by reference) and register
    /// themselves in <see cref="Interactables"/> while spawned.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>The behaviour itself, so the RPC can name it.</summary>
        NetworkBehaviour Behaviour { get; }

        InteractKind Kind { get; }

        /// <summary>Lower wins when several are in reach; distance breaks ties.</summary>
        int Priority { get; }

        /// <summary>
        /// Could <paramref name="who"/> use this right now? Same answer on every machine. The server
        /// passes some range slack because it sees the player a moment late.
        /// </summary>
        bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance);

        /// <summary>Owner only: what the HUD says, e.g. "E — pick up the Cash bag ($1,200)".</summary>
        string Prompt(PlayerAvatar who);

        /// <summary>Server, <see cref="InteractKind.Press"/>: do it. Already validated.</summary>
        void ServerInteract(PlayerAvatar who);

        /// <summary>
        /// Server, <see cref="InteractKind.Hold"/>: <paramref name="who"/> started (validated) or stopped
        /// (not validated: letting go is always allowed) holding Interact on this.
        /// </summary>
        void ServerHold(PlayerAvatar who, bool holding);
    }

    /// <summary>
    /// An interactable that offers a choice before it is used (the Safehouse wardrobe's outfits, GDD §4.3): while it is
    /// the one offered and not being held, next / previous (scroll, D-pad left / right) steps through the choice instead
    /// of switching weapons (<see cref="PlayerInteractor.TakesNextPrevious"/>).
    /// </summary>
    public interface IChoice
    {
        /// <summary>Owner only: move the choice one step (+1 next, -1 previous) for <paramref name="who"/>.</summary>
        void Step(PlayerAvatar who, int step);
    }

    /// <summary>Every interactable that is spawned on this machine.</summary>
    public static class Interactables
    {
        static readonly List<IInteractable> s_all = new List<IInteractable>();
        public static IReadOnlyList<IInteractable> All => s_all;

        public static void Register(IInteractable interactable)
        {
            if (!s_all.Contains(interactable)) s_all.Add(interactable);
        }

        public static void Unregister(IInteractable interactable) => s_all.Remove(interactable);

        /// <summary>The one <paramref name="who"/> would use: lowest priority, then nearest.</summary>
        public static IInteractable Best(PlayerAvatar who)
        {
            IInteractable best = null;
            int bestPriority = int.MaxValue;
            float bestDistance = float.MaxValue;
            foreach (var candidate in s_all)
            {
                if (candidate.Kind == InteractKind.Aim) continue;
                if (!candidate.CanInteract(who, 0f, out float distance)) continue;
                int priority = candidate.Priority;
                if (priority > bestPriority || (priority == bestPriority && distance >= bestDistance)) continue;
                best = candidate;
                bestPriority = priority;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>The nearest <see cref="InteractKind.Aim"/> interactable that <paramref name="who"/> has a gun on.</summary>
        public static IInteractable BestAimed(PlayerAvatar who)
        {
            IInteractable best = null;
            float bestDistance = float.MaxValue;
            foreach (var candidate in s_all)
            {
                if (candidate.Kind != InteractKind.Aim) continue;
                if (!candidate.CanInteract(who, 0f, out float distance) || distance >= bestDistance) continue;
                best = candidate;
                bestDistance = distance;
            }
            return best;
        }
    }

    /// <summary>Priorities of the interactions that exist so far, in one place so their order is visible.</summary>
    public static class InteractPriority
    {
        public const int Player = 0;   // revive a team-mate, cuff a robber
        public const int LootBag = 10;
        public const int Fence = 15;   // sell at the counter: before the trunk of the car in its bay
        public const int Wardrobe = 15; // change clothes at the Safehouse
        public const int Garage = 15;   // respray or repair the car in the bay
        public const int Shop = 15;     // the gun shop's or the armory's counter
        public const int Smash = 15;    // a display case in the jewelry store
        public const int Trunk = 20;
        public const int CarDoor = 30;
        public const int HoldUp = 40;  // aim at a clerk (never competes with E)
    }
}
