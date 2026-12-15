using System.Collections.Generic;
using StealAndRun.Combat;
using StealAndRun.Loot;
using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// Greybox HUD for the owner: crosshair, health, ammo, prompts, vehicle speed. Replaced in M5.8.
    /// </summary>
    public sealed class DevHud : MonoBehaviour
    {
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] PlayerVehicleControl vehicleControl;
        [SerializeField] Balance balance;

        GUIStyle _big, _small, _right, _left, _centerBig;

        void OnGUI()
        {
            _big ??= new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
            _small ??= new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.LowerCenter };
            _right ??= new GUIStyle(_small) { alignment = TextAnchor.LowerRight };
            _left ??= new GUIStyle(_small) { alignment = TextAnchor.LowerLeft };
            _centerBig ??= new GUIStyle(_big) { alignment = TextAnchor.MiddleCenter };

            float w = Screen.width, h = Screen.height;
            var health = avatar.Health;
            var weapons = avatar.Weapons;
            var vehicle = avatar.CurrentVehicle;

            // ---- health and armor, bottom left
            Bar(new Rect(20, h - 34, 220, 14), health.Current / health.Max, new Color(0.85f, 0.2f, 0.2f));
            if (health.Armor > 0f) Bar(new Rect(20, h - 50, 220, 10), health.Armor / balance.combat.armorVest, new Color(0.3f, 0.6f, 0.95f));
            string numbers = Mathf.CeilToInt(health.Current).ToString();
            if (health.Armor > 0f) numbers += " +" + Mathf.CeilToInt(health.Armor);
            GUI.Label(new Rect(250, h - 46, 200, 26), numbers, _left);

            // ---- weapon, above the speed read-out
            var def = weapons.Equipped;
            if (def != null)
            {
                string ammo = weapons.IsReloading ? "reloading" : $"{weapons.Ammo} / {def.magazine}";
                GUI.Label(new Rect(w - 320, h - 170, 300, 30), $"{def.displayName} · {ammo}", _right);
                DrawCrosshair(w, h, weapons);
            }
            else if (avatar.SeatIndex != 0 && health.CanAct)
                GUI.Label(new Rect(w - 320, h - 170, 300, 30), "1–5 draw a weapon", _right);

            // ---- downed, stunned, cuffed, busted
            string state = null;
            if (health.IsBusted) state = $"BUSTED — back in {health.BustedSecondsLeft:0} s";
            else if (health.BeingCuffed) state = $"Being cuffed… {health.HoldProgress * 100f:0}%";
            else if (health.BeingRevived) state = $"Being revived… {health.HoldProgress * 100f:0}%";
            else if (health.IsDowned) state = $"DOWNED — {health.DownedSecondsLeft:0} s";
            else if (health.IsStunned) state = "STUNNED";
            if (state != null) GUI.Label(new Rect(0, h * 0.3f, w, 50), state, _centerBig);

            if (vehicle != null)
            {
                string seat = avatar.SeatIndex == 0 ? "Driver" : $"Passenger {avatar.SeatIndex}";
                string wear = vehicle.Health.IsDead ? "WRECKED" : vehicle.Health.IsSmoking ? "SMOKING" : "";
                GUI.Label(new Rect(w - 320, h - 110, 300, 40), $"{vehicle.Motor.SpeedKmh:0} km/h", _big);
                GUI.Label(new Rect(w - 320, h - 70, 300, 30),
                    $"{vehicle.Def.displayName} · {seat} · {vehicle.Health.Current:0}/{vehicle.Health.Max:0} {wear}", _right);
                if (vehicle.Trunk != null)
                    GUI.Label(new Rect(w - 420, h - 140, 400, 30), TrunkLine(vehicle.Trunk), _right);
                string keys = avatar.SeatIndex == 0
                    ? "E exit · Space handbrake · R (hold) flip"
                    : "E exit · 1–2 weapon · Mouse fire · R reload";
                GUI.Label(new Rect(0, h - 40, w, 30), keys, _small);
                return;
            }

            var held = health.HoldCandidate;
            if (held != null)
            {
                bool cuff = health.HoldCandidateKind == PlayerHealth.HoldKind.Cuff;
                string text = held.BeingHeld != PlayerHealth.HoldKind.None
                    ? $"{(cuff ? "Cuffing" : "Reviving")}… {held.HoldProgress * 100f:0}%"
                    : $"Hold E — {(cuff ? "cuff" : "revive")} {held.Avatar.PlayerName.Value}";
                GUI.Label(new Rect(0, h * 0.62f, w, 30), text, _small);
            }
            else if (avatar.Carry.Candidate != null)
            {
                var bag = avatar.Carry.Candidate;
                GUI.Label(new Rect(0, h * 0.62f, w, 30), $"E — pick up the {bag.Category} bag (${bag.Value:N0})", _small);
            }
            else if (avatar.Carry.TrunkCandidate != null)
            {
                var trunk = avatar.Carry.TrunkCandidate;
                string what = avatar.Carry.IsCarrying ? "put the bag in the trunk" : "take a bag out of the trunk";
                GUI.Label(new Rect(0, h * 0.62f, w, 30), $"E — {what} · {TrunkLine(trunk)}", _small);
            }
            else if (vehicleControl.Candidate != null)
            {
                string extra = avatar.Carry.IsCarrying ? " (the bag goes in the trunk)" : "";
                GUI.Label(new Rect(0, h * 0.62f, w, 30), $"E — get in {vehicleControl.Candidate.Def.displayName}{extra}", _small);
            }
            if (avatar.Carry.IsCarrying)
            {
                var bag = avatar.Carry.Bag;
                GUI.Label(new Rect(0, h * 0.62f + 26, w, 30), $"Carrying {bag.Category} ${bag.Value:N0} · G drop · aim + G throw", _small);
            }

            float stamina = avatar.Motor.StaminaNormalized;
            if (stamina < 0.999f) Bar(new Rect(w * 0.5f - 100, h - 40, 200, 10), stamina, new Color(0.9f, 0.85f, 0.3f));
        }

        readonly List<LootBag> _trunkBags = new List<LootBag>();

        /// <summary>"Trunk 2/3: Cash $1,200, Jewelry $3,500" (GDD §11: vehicle HUD shows trunk contents).</summary>
        string TrunkLine(Trunk trunk)
        {
            var bags = trunk.Bags(_trunkBags);
            string line = $"Trunk {bags.Count}/{trunk.Capacity}";
            for (int i = 0; i < bags.Count; i++)
                line += (i == 0 ? ": " : ", ") + $"{bags[i].Category} ${bags[i].Value:N0}";
            return line;
        }

        void DrawCrosshair(float w, float h, WeaponHandler weapons)
        {
            var cam = avatar.View.Camera;
            if (cam == null) return;
            // The gap matches the real cone: pixels for the spread half-angle at this field of view.
            float pixelsPerDegree = h / cam.fieldOfView;
            float gap = Mathf.Max(4f, weapons.CurrentSpread * pixelsPerDegree);
            float cx = w * 0.5f, cy = h * 0.5f;

            bool hit = Time.time - weapons.LastHitTime < 0.2f;
            Color color = Color.white;
            if (hit && weapons.LastHitDowned) color = new Color(1f, 0.25f, 0.2f);
            else if (hit && weapons.LastHitCritical) color = new Color(1f, 0.8f, 0.2f);

            Fill(new Rect(cx - 1, cy - 1, 2, 2), color);
            Fill(new Rect(cx - gap - 8, cy - 1, 8, 2), color);
            Fill(new Rect(cx + gap, cy - 1, 8, 2), color);
            Fill(new Rect(cx - 1, cy - gap - 8, 2, 8), color);
            Fill(new Rect(cx - 1, cy + gap, 2, 8), color);

            if (!hit) return;
            // Hit marker: four short diagonal ticks.
            var saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));
            Fill(new Rect(cx - 14, cy - 1, 8, 2), color);
            Fill(new Rect(cx + 6, cy - 1, 8, 2), color);
            Fill(new Rect(cx - 1, cy - 14, 2, 8), color);
            Fill(new Rect(cx - 1, cy + 6, 2, 8), color);
            GUI.matrix = saved;
        }

        static void Bar(Rect rect, float fraction, Color color)
        {
            Fill(rect, new Color(0f, 0f, 0f, 0.55f));
            rect.width *= Mathf.Clamp01(fraction);
            Fill(rect, color);
        }

        static void Fill(Rect rect, Color color)
        {
            var saved = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = saved;
        }
    }
}
