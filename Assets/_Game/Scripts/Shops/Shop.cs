using System;
using System.Collections.Generic;
using StealAndRun.Combat;
using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Shops
{
    /// <summary>
    /// A gun shop (robbers, paid from the wallet) or the Station armory (cops, paid from the department budget), GDD
    /// §8.1, basic: press Interact at the counter for a small menu of the paid weapons and the armor vest. The owner
    /// asks, the server checks reach, team, price and money, and hands the thing over. A bought weapon is kept until the
    /// next match starts. (Crowbar, charge and spike strips come later: ROADMAP M22.)
    /// </summary>
    public sealed class Shop : NetworkBehaviour, IInteractable
    {
        /// <summary>Item number of the armor vest; weapons use their catalog index.</summary>
        public const byte ArmorItem = 200;

        [SerializeField] Balance balance;
        [SerializeField] WeaponCatalog catalog;
        [SerializeField] string displayName = "Gun shop";
        [Tooltip("Who may buy here: robbers pay from their wallet, cops from the department budget.")]
        [SerializeField] Team team = Team.Robbers;
        [Tooltip("Where a customer stands.")]
        [SerializeField] Transform counter;

        public struct Item
        {
            public byte id;
            public string name;
            public int price;
            public bool owned;
        }

        static readonly List<Shop> s_all = new List<Shop>();
        public static IReadOnlyList<Shop> All => s_all;

        /// <summary>Server: (shop, buyer, item, price) after every sale.</summary>
        public static event Action<Shop, PlayerAvatar, byte, int> Bought;

        readonly List<Item> _items = new List<Item>();
        bool _open;
        string _message = "";
        float _messageUntil;
        GUIStyle _title, _line;

        public string DisplayName => displayName;
        public Team Team => team;
        public Vector3 CounterPosition => counter.position;
        /// <summary>Owner: the menu is on screen (tests and bots), and the server's last answer.</summary>
        public bool IsOpen => _open;
        public string Message => _message;

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            Interactables.Register(this);
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            Interactables.Unregister(this);
            if (_open) SetOpen(false);
        }

        // ------------------------------------------------------------ what is for sale

        /// <summary>What this shop sells <paramref name="who"/>: the weapons their team pays for, then the armor vest.</summary>
        public IReadOnlyList<Item> ItemsFor(PlayerAvatar who)
        {
            _items.Clear();
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.weapons[i];
                if (!def.AvailableTo(team) || def.PriceFor(team) <= 0) continue;
                _items.Add(new Item { id = (byte)i, name = def.displayName, price = def.PriceFor(team), owned = who.Weapons.Owns(i) });
            }
            _items.Add(new Item
            {
                id = ArmorItem, name = "Armor vest",
                price = team == Team.Cops ? balance.combat.armorCopPrice : balance.combat.armorRobberPrice,
                owned = who.Health.Armor >= balance.combat.armorVest,
            });
            return _items;
        }

        /// <summary>The money <paramref name="who"/> pays with here.</summary>
        public int MoneyOf(PlayerAvatar who) =>
            team == Team.Cops ? (MatchManager.Instance != null ? MatchManager.Instance.DepartmentBudget : 0) : who.Match.Wallet;

        // ------------------------------------------------------------ IInteractable

        public NetworkBehaviour Behaviour => this;
        public InteractKind Kind => InteractKind.Press;
        public int Priority => InteractPriority.Shop;

        public bool CanInteract(PlayerAvatar who, float rangeSlack, out float distance)
        {
            distance = Vector3.Distance(who.transform.position, counter.position);
            if (!MatchManager.PlayingNow) return false;
            if (who.CurrentVehicle != null || !who.Health.CanAct || who.Match.Team != team) return false;
            return distance <= balance.economy.counterRange + rangeSlack;
        }

        public string Prompt(PlayerAvatar who) => _open ? "" : $"E — {displayName}";

        public void ServerInteract(PlayerAvatar who) =>
            ToggleRpc(RpcTarget.Single(who.OwnerClientId, RpcTargetUse.Temp));

        public void ServerHold(PlayerAvatar who, bool holding) { }

        [Rpc(SendTo.SpecifiedInParams)]
        void ToggleRpc(RpcParams target) => SetOpen(!_open);

        // ------------------------------------------------------------ buying

        /// <summary>Owner: ask to buy (the menu's buttons, bots and tests).</summary>
        public void Buy(byte item) => RequestBuyRpc(item);

        [Rpc(SendTo.Server)]
        void RequestBuyRpc(byte item, RpcParams rpc = default)
        {
            ulong sender = rpc.Receive.SenderClientId;
            var who = PlayerAvatar.Find(sender);
            if (who == null) return;
            string answer = ServerBuy(who, item);
            AnswerRpc(answer, RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        /// <summary>Server: sell <paramref name="item"/> to <paramref name="who"/> if everything allows it. The answer is one line for their menu.</summary>
        public string ServerBuy(PlayerAvatar who, byte item)
        {
            if (!IsServer) return "";
            if (!CanInteract(who, balance.network.interactRangeSlack, out _)) return "Come to the counter";
            foreach (var entry in ItemsFor(who))
            {
                if (entry.id != item) continue;
                if (entry.owned) return $"You already have the {entry.name}";
                var match = MatchManager.Instance;
                bool paid = match != null && (team == Team.Cops ? match.ServerSpendBudget(entry.price) : match.ServerSpend(who.Match, entry.price));
                if (!paid) return $"Not enough money for the {entry.name}";
                if (item == ArmorItem) who.Health.GiveArmor();
                else who.Weapons.ServerGive(item);
                Debug.Log($"[Shop] {displayName}: {who.PlayerName.Value} bought the {entry.name} for ${entry.price:N0}");
                Bought?.Invoke(this, who, item, entry.price);
                return $"Bought the {entry.name}";
            }
            return "Not sold here";
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void AnswerRpc(string answer, RpcParams target)
        {
            _message = answer;
            _messageUntil = Time.time + 4f;
        }

        // ------------------------------------------------------------ owner: the menu

        void SetOpen(bool open)
        {
            _open = open;
            var me = PlayerAvatar.Local;
            if (me == null) return;
            if (open) me.Weapons.Equip(-1); // hands free: a click on the menu is not a shot
            if (me.View.enabled) me.View.SetPanelOpen(open);
        }

        void Update()
        {
            if (!_open) return;
            var me = PlayerAvatar.Local;
            // Walk away, go down or the match moves on: the menu closes.
            if (me == null || !CanInteract(me, 1f, out _)) SetOpen(false);
        }

        void OnGUI()
        {
            if (!_open) return;
            var me = PlayerAvatar.Local;
            if (me == null) return;
            _title ??= new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _line ??= new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter };

            var items = ItemsFor(me);
            int money = MoneyOf(me);
            float w = 380f, h = 130f + items.Count * 40f;
            var box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
            GUI.Box(box, GUIContent.none);
            GUI.Label(new Rect(box.x, box.y + 8f, w, 28f), displayName.ToUpperInvariant(), _title);
            GUI.Label(new Rect(box.x, box.y + 38f, w, 22f),
                (team == Team.Cops ? "Department budget  " : "Wallet  ") + MoneyMath.Dollars(money), _line);

            float y = box.y + 70f;
            foreach (var item in items)
            {
                bool can = !item.owned && money >= item.price;
                GUI.enabled = can;
                string label = item.owned ? $"{item.name} — owned" : $"{item.name} — ${item.price:N0}";
                if (GUI.Button(new Rect(box.x + 30f, y, w - 60f, 32f), label) && StealAndRun.Audio.Sfx.Click()) Buy(item.id);
                GUI.enabled = true;
                y += 40f;
            }
            if (Time.time < _messageUntil) GUI.Label(new Rect(box.x, y, w, 22f), _message, _line);
            GUI.Label(new Rect(box.x, box.yMax - 28f, w, 22f), "E — close", _line);
        }
    }
}
