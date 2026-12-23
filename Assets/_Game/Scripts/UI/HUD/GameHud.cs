using StealAndRun.Match;
using StealAndRun.Player;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace StealAndRun.UI
{
    /// <summary>
    /// The in-match HUD (GDD §11), uGUI + TextMeshPro, greybox look. Top centre: the clock and the Crew Take bar
    /// with its target, for both teams. Top right: a robber's heat (five marks, Spotted / Hunted and the step
    /// timer) and wallet, or a cop's department budget. Lower middle: the one interaction prompt. Bottom left: health
    /// and armor. Bottom right: the weapon in hand and its ammo. Built in code
    /// when the match object appears on a client; local presentation only.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        const int Marks = 5;
        static readonly Color Gold = ReservedColours.Gold;
        static readonly Color HeatRed = ReservedColours.HeatRed;
        static readonly Color HuntedOrange = new Color(1f, 0.6f, 0.2f);
        static readonly Color Dim = new Color(1f, 1f, 1f, 0.18f);
        static readonly Color Backing = new Color(0f, 0f, 0f, 0.55f);

        [SerializeField] MatchManager match;

        Canvas _canvas;
        TextMeshProUGUI _clock, _take, _heatState, _money, _prompt, _healthText, _weaponText, _ammoText;
        GameObject _takeBar, _heatPanel, _promptBox, _armorBar, _weaponPanel;
        RectTransform _takeFill, _healthFill, _armorFill;
        Image[] _marks;

        /// <summary>For tests: what the HUD shows right now.</summary>
        public string ClockText => _clock != null ? _clock.text : "";
        public string TakeText => _take != null && _takeBar.activeSelf ? _take.text : "";
        public float TakeFill => _takeFill != null ? _takeFill.anchorMax.x : 0f;
        public string HeatText => _heatState != null && _heatPanel.activeSelf ? _heatState.text : "";
        public int HeatMarksLit { get; private set; }
        public string MoneyText => _money != null && _money.gameObject.activeSelf ? _money.text : "";
        public string PromptText => _prompt != null && _promptBox.activeSelf ? _prompt.text : "";
        public string HealthText => _healthText != null ? _healthText.text : "";
        public string AmmoText => _ammoText != null && _weaponPanel.activeSelf ? _ammoText.text : "";

        void Start()
        {
            var network = NetworkManager.Singleton;
            if (Application.isBatchMode || network == null || !network.IsClient) return;
            Build();
        }

        void OnDestroy()
        {
            if (_canvas != null) Destroy(_canvas.gameObject);
        }

        // ------------------------------------------------------------ building

        void Build()
        {
            var root = new GameObject("GameHud", typeof(RectTransform));
            _canvas = root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var canvas = (RectTransform)root.transform;

            // Top centre: clock, then the Crew Take bar.
            _clock = Text(canvas, "Clock", new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(600f, 56f), 46f, TextAlignmentOptions.Top);
            _clock.fontStyle = FontStyles.Bold;

            _takeBar = Panel(canvas, "CrewTake", new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(520f, 30f), Backing);
            var fill = Panel((RectTransform)_takeBar.transform, "Fill", Vector2.zero, Vector2.zero, Vector2.zero, Gold);
            _takeFill = (RectTransform)fill.transform;
            _takeFill.anchorMin = Vector2.zero;
            _takeFill.anchorMax = new Vector2(0f, 1f);
            _takeFill.pivot = new Vector2(0f, 0.5f);
            _takeFill.offsetMin = _takeFill.offsetMax = Vector2.zero;
            _take = Text((RectTransform)_takeBar.transform, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 30f), 20f, TextAlignmentOptions.Center);
            _take.fontStyle = FontStyles.Bold;
            _take.outlineWidth = 0.2f;
            _take.outlineColor = new Color32(0, 0, 0, 255);

            // Top right: heat and money.
            _heatPanel = Panel(canvas, "Heat", new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(340f, 110f), Backing);
            var heat = (RectTransform)_heatPanel.transform;
            ((RectTransform)_heatPanel.transform).pivot = new Vector2(1f, 1f);
            var heatLabel = Text(heat, "Label", new Vector2(0f, 1f), new Vector2(14f, -8f), new Vector2(90f, 30f), 20f, TextAlignmentOptions.Left);
            heatLabel.rectTransform.pivot = new Vector2(0f, 1f);
            heatLabel.text = "HEAT";
            heatLabel.fontStyle = FontStyles.Bold;
            _marks = new Image[Marks];
            for (int i = 0; i < Marks; i++)
            {
                var mark = Panel(heat, "Mark" + i, new Vector2(0f, 1f), new Vector2(110f + i * 42f, -23f), new Vector2(22f, 22f), Dim);
                mark.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                _marks[i] = mark.GetComponent<Image>();
            }
            _heatState = Text(heat, "State", new Vector2(0f, 1f), new Vector2(14f, -44f), new Vector2(312f, 26f), 18f, TextAlignmentOptions.Left);
            _heatState.rectTransform.pivot = new Vector2(0f, 1f);
            _money = Text(heat, "Money", new Vector2(0f, 1f), new Vector2(14f, -74f), new Vector2(312f, 28f), 22f, TextAlignmentOptions.Left);
            _money.rectTransform.pivot = new Vector2(0f, 1f);
            _money.fontStyle = FontStyles.Bold;

            // Bottom left: health (red) with armor (blue) above it, and the numbers.
            var vitals = (RectTransform)Panel(canvas, "Vitals", Vector2.zero, Vector2.zero, new Vector2(400f, 74f), Backing).transform;
            vitals.pivot = Vector2.zero;
            vitals.anchoredPosition = new Vector2(24f, 24f);
            _armorBar = Panel(vitals, "Armor", new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(236f, 12f), Dim);
            ((RectTransform)_armorBar.transform).pivot = new Vector2(0f, 1f);
            _armorFill = Fill((RectTransform)_armorBar.transform, new Color(0.3f, 0.6f, 0.95f));
            var healthBar = Panel(vitals, "Health", new Vector2(0f, 1f), new Vector2(12f, -32f), new Vector2(236f, 28f), Dim);
            ((RectTransform)healthBar.transform).pivot = new Vector2(0f, 1f);
            _healthFill = Fill((RectTransform)healthBar.transform, new Color(0.85f, 0.2f, 0.2f));
            _healthText = Text(vitals, "Numbers", new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(136f, 60f), 26f, TextAlignmentOptions.Right);
            _healthText.rectTransform.pivot = new Vector2(1f, 0.5f);
            _healthText.fontStyle = FontStyles.Bold;

            // Bottom right: weapon and ammo.
            _weaponPanel = Panel(canvas, "Weapon", new Vector2(1f, 0f), Vector2.zero, new Vector2(320f, 74f), Backing);
            var weapon = (RectTransform)_weaponPanel.transform;
            weapon.pivot = new Vector2(1f, 0f);
            weapon.anchoredPosition = new Vector2(-24f, 24f);
            _weaponText = Text(weapon, "Name", new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(150f, 60f), 22f, TextAlignmentOptions.Left);
            _weaponText.rectTransform.pivot = new Vector2(0f, 0.5f);
            _ammoText = Text(weapon, "Ammo", new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(160f, 60f), 34f, TextAlignmentOptions.Right);
            _ammoText.rectTransform.pivot = new Vector2(1f, 0.5f);
            _ammoText.fontStyle = FontStyles.Bold;

            // Lower middle: the interaction prompt.
            _promptBox = Panel(canvas, "Prompt", new Vector2(0.5f, 0.38f), Vector2.zero, new Vector2(900f, 40f), Backing);
            _prompt = Text((RectTransform)_promptBox.transform, "Text", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880f, 40f), 22f, TextAlignmentOptions.Center);
            // Long prompts (the wardrobe names an outfit) shrink to fit the box rather than spill out of it.
            _prompt.enableAutoSizing = true;
            _prompt.fontSizeMin = 14f;
            _prompt.fontSizeMax = 22f;
        }

        /// <summary>A bar's fill: stretches over its bar from the left; its width is set by anchorMax.x.</summary>
        static RectTransform Fill(RectTransform bar, Color colour)
        {
            var fill = (RectTransform)Panel(bar, "Fill", Vector2.zero, Vector2.zero, Vector2.zero, colour).transform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.pivot = new Vector2(0f, 0.5f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            return fill;
        }

        static GameObject Panel(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size, Color colour)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, anchor.y >= 1f ? 1f : 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = colour;
            image.raycastTarget = false;
            return go;
        }

        static TextMeshProUGUI Text(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size, float fontSize, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, anchor.y >= 1f ? 1f : 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        // ------------------------------------------------------------ every frame

        void LateUpdate()
        {
            if (_canvas == null) return;
            var me = PlayerAvatar.Local;
            bool show = me != null && match != null && match.IsSpawned;
            _canvas.enabled = show;
            if (!show) return;

            var phase = match.Phase;
            var team = me.Match.Team;
            Clock(phase);
            Take(phase);
            HeatAndMoney(me, team);
            Prompt(me);
            Vitals(me);
            Weapon(me);
        }

        void Vitals(PlayerAvatar me)
        {
            var health = me.Health;
            if (health == null) return;
            _healthFill.anchorMax = new Vector2(Mathf.Clamp01(health.Current / health.Max), 1f);
            float armorMax = match.Balance.combat.armorVest;
            _armorBar.SetActive(health.Armor > 0f);
            if (armorMax > 0f) _armorFill.anchorMax = new Vector2(Mathf.Clamp01(health.Armor / armorMax), 1f);
            _healthText.text = health.Armor > 0f
                ? $"{Mathf.CeilToInt(health.Current)} <size=70%><color=#5A9CF2>+{Mathf.CeilToInt(health.Armor)}</color></size>"
                : Mathf.CeilToInt(health.Current).ToString();
        }

        void Weapon(PlayerAvatar me)
        {
            var weapons = me.Weapons;
            var def = weapons != null ? weapons.Equipped : null;
            _weaponPanel.SetActive(def != null);
            if (def == null) return;
            _weaponText.text = def.displayName.ToUpperInvariant();
            _ammoText.text = weapons.IsReloading ? "<size=60%>RELOADING</size>" : $"{weapons.Ammo}<size=55%> / {def.magazine}</size>";
            _ammoText.color = !weapons.IsReloading && weapons.Ammo == 0 ? HeatRed : Color.white;
        }

        void Clock(MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.Lobby: _clock.text = "LOBBY"; _clock.color = Color.white; break;
                case MatchPhase.Prep: _clock.text = "GET READY  " + TeamMath.Clock(match.SecondsLeft); _clock.color = Color.white; break;
                case MatchPhase.Play:
                    _clock.text = TeamMath.Clock(match.SecondsLeft);
                    _clock.color = match.SecondsLeft <= 60f ? HeatRed : Color.white; // the last minute
                    break;
                default:
                    _clock.text = match.Winner == Team.None ? "MATCH OVER" : TeamColors.Name(match.Winner).ToUpperInvariant() + " WIN";
                    _clock.color = match.Winner == Team.None ? Color.white : TeamColors.Of(match.Winner);
                    break;
            }
        }

        void Take(MatchPhase phase)
        {
            bool show = phase == MatchPhase.Play || phase == MatchPhase.Results;
            _takeBar.SetActive(show);
            if (!show) return;
            float share = match.TakeTarget > 0 ? Mathf.Clamp01((float)match.CrewTake / match.TakeTarget) : 0f;
            _takeFill.anchorMax = new Vector2(share, 1f);
            _take.text = $"CREW TAKE  ${match.CrewTake:N0} / ${match.TakeTarget:N0}";
        }

        void HeatAndMoney(PlayerAvatar me, Team team)
        {
            bool robber = team == Team.Robbers, cop = team == Team.Cops;
            _heatPanel.SetActive(robber || cop);
            if (!robber && !cop) return;

            if (cop)
            {
                SetMarksVisible(false);
                var weapons = me.Weapons;
                bool locked = weapons != null && weapons.IsLocked;
                _heatState.text = locked ? $"WEAPONS LOCKED {Mathf.CeilToInt(weapons.LockedSecondsLeft)} s · hit a clean target" : "";
                _heatState.color = HeatRed;
                _money.text = $"DEPARTMENT  {MoneyMath.Dollars(match.DepartmentBudget)}";
                _money.color = TeamColors.Of(Team.Cops);
                return;
            }

            SetMarksVisible(true);
            var heat = me.Heat;
            int level = heat != null ? heat.Level : 0;
            HeatMarksLit = level;
            bool flash = heat != null && heat.Spotted && Mathf.Repeat(Time.time, 0.6f) < 0.3f;
            for (int i = 0; i < Marks; i++)
                _marks[i].color = i < level ? (flash ? Color.white : HeatRed) : Dim;

            bool refused = heat != null && (heat.Spotted || level >= match.Balance.economy.refuseAtHeat);
            if (level <= 0) { _heatState.text = "clean"; _heatState.color = Color.white; }
            else if (heat.Spotted) { _heatState.text = "SPOTTED" + (refused ? " · fences won't deal" : ""); _heatState.color = HeatRed; }
            else
            {
                _heatState.text = $"hunted · next drop in {Mathf.CeilToInt(heat.SecondsToNextStep)} s" + (refused ? " · no fences" : "");
                _heatState.color = HuntedOrange;
            }
            _money.text = $"WALLET  ${me.Match.Wallet:N0}";
            _money.color = Gold;
        }

        void SetMarksVisible(bool visible)
        {
            foreach (var mark in _marks) mark.enabled = visible;
            if (!visible) HeatMarksLit = 0;
            // The "HEAT" label sits beside the marks.
            var label = _heatPanel.transform.Find("Label");
            if (label != null) label.gameObject.SetActive(visible);
        }

        void Prompt(PlayerAvatar me)
        {
            var interactor = me.Interactor;
            var target = interactor != null ? interactor.Holding ?? interactor.Current : null;
            string text = target != null && me.Health.CanAct ? target.Prompt(me) : "";
            _promptBox.SetActive(!string.IsNullOrEmpty(text));
            _prompt.text = text;
        }
    }
}
