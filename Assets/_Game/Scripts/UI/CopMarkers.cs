using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.UI
{
    /// <summary>
    /// What the cops know (GDD §4.3, §5), drawn over the world until the map exists (M11.5): a live marker over
    /// every Spotted robber, a search circle around where each Hunted robber was last known to be (shrinking as
    /// their heat cools), every tripped robbery alarm and ringing car alarm, every recent witness call (the area
    /// around the caller, and the worst crime reported), and every hot car (live while a cop sees it, otherwise where
    /// one last did).
    /// Markers off the screen stick to its edge. Cops only;
    /// clean robbers (heat 0) never show. Local presentation only.
    /// </summary>
    public sealed class CopMarkers : MonoBehaviour
    {
        const int RingDots = 64;
        internal static readonly Color SpottedColour = new Color(1f, 0.25f, 0.2f);
        internal static readonly Color HuntedColour = new Color(1f, 0.6f, 0.15f);
        internal static readonly Color AlarmColour = new Color(1f, 0.9f, 0.2f);
        internal static readonly Color HotCarColour = new Color(1f, 0.4f, 0.85f);
        internal static readonly Color WitnessColour = new Color(0.3f, 0.95f, 1f);

        GUIStyle _style;

        void OnGUI()
        {
            var me = PlayerAvatar.Local;
            var camera = Camera.main;
            if (me == null || camera == null || me.Match.Team != Team.Cops) return;
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

            foreach (var target in RobberyTarget.All)
            {
                if (!target.AlarmOn) continue;
                bool flash = Mathf.Repeat(Time.time, 0.8f) < 0.5f;
                Marker(camera, target.transform.position + Vector3.up * 4f,
                    $"ALARM\n{target.Def.displayName} · tier {target.Def.tier}", flash ? AlarmColour : Color.white, me);
            }

            // A parked car is a tier 1 target (GDD §4.1): its alarm shows where the car is while it rings.
            foreach (var theft in CarTheft.All)
            {
                if (!theft.AlarmRinging) continue;
                bool flash = Mathf.Repeat(Time.time, 0.8f) < 0.5f;
                var car = theft.Vehicle;
                Marker(camera, car.transform.position + Vector3.up * (car.Def.size.y + 1.5f),
                    $"CAR ALARM\n{car.Def.displayName} · tier 1", flash ? AlarmColour : Color.white, me);
            }

            var heatSystem = HeatSystem.Instance;
            var network = NetworkManager.Singleton;
            if (heatSystem != null && heatSystem.IsSpawned && network != null)
            {
                double now = network.ServerTime.Time;
                foreach (var report in heatSystem.WitnessReports)
                {
                    if (report.Until <= now) continue;
                    Ring(camera, report.At, report.Radius, WitnessColour);
                    Marker(camera, report.At + Vector3.up * 3f, $"WITNESS CALL\n{Describe((Crime)report.Crime)}", WitnessColour, me);
                }
            }

            foreach (var car in Vehicle.All)
            {
                if (!car.Hot) continue;
                bool seen = car.HotInSight;
                var colour = seen ? HotCarColour : Color.Lerp(HotCarColour, Color.gray, 0.45f);
                Marker(camera, car.HotLastSeen + Vector3.up * (car.Def.size.y + 1.2f),
                    seen ? $"HOT · {car.Def.displayName}" : $"HOT · {car.Def.displayName}\nlast seen here", colour, me);
            }

            foreach (var robber in PlayerAvatar.All)
            {
                var heat = robber.Heat;
                if (robber == me || heat == null || heat.Level <= 0 || robber.Match.Team != Team.Robbers) continue;
                string name = robber.PlayerName.Value.ToString();
                if (heat.Spotted)
                {
                    Marker(camera, robber.transform.position + Vector3.up * 2.4f, $"▼ {name}\nheat {heat.Level}", SpottedColour, me);
                    continue;
                }
                float radius = heat.SearchRadius;
                if (radius <= 0.5f) continue;
                Ring(camera, heat.LastKnown, radius, HuntedColour);
                Marker(camera, heat.LastKnown + Vector3.up * 2f, $"? {name} · heat {heat.Level}\nsearch {radius:0} m", HuntedColour, me);
            }
        }

        /// <summary>What a witness told the police they saw.</summary>
        public static string Describe(Crime crime)
        {
            switch (crime)
            {
                case Crime.WeaponSeen: return "armed person";
                case Crime.FiredGun: return "shots fired";
                case Crime.ShotAtPolice: return "shots at police";
                case Crime.DownedOfficer: return "officer down";
                case Crime.HitAndRun: return "hit-and-run";
                case Crime.Carjacking: return "carjacking";
                case Crime.HotwireAlarm: return "car alarm";
                default: return "crime";
            }
        }

        /// <summary>A label at a world position, held at the screen's edge when it is off the screen.</summary>
        void Marker(Camera camera, Vector3 world, string text, Color colour, PlayerAvatar me)
        {
            float distance = Vector3.Distance(me.transform.position, world);
            text += $"\n{distance:0} m";
            Vector3 screen = camera.WorldToScreenPoint(world);
            const float margin = 60f;
            bool behind = screen.z < 0f;
            if (behind) screen = new Vector3(Screen.width - screen.x, Screen.height - screen.y, 0f);
            bool off = behind || screen.x < margin || screen.x > Screen.width - margin || screen.y < margin || screen.y > Screen.height - margin;
            if (off)
            {
                // Push it along the line from the middle of the screen until it meets the edge.
                var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                var direction = new Vector2(screen.x, screen.y) - centre;
                if (direction.sqrMagnitude < 1f) direction = Vector2.down;
                float scale = Mathf.Min((centre.x - margin) / Mathf.Max(0.001f, Mathf.Abs(direction.x)),
                                        (centre.y - margin) / Mathf.Max(0.001f, Mathf.Abs(direction.y)));
                if (behind || scale < 1f) screen = centre + direction * scale;
            }
            var rect = new Rect(screen.x - 120f, Screen.height - screen.y - 30f, 240f, 60f);
            var saved = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, _style);
            GUI.color = colour;
            GUI.Label(rect, text, _style);
            GUI.color = saved;
        }

        /// <summary>A circle on the ground drawn as dots (only the parts in front of the camera).</summary>
        static void Ring(Camera camera, Vector3 centre, float radius, Color colour)
        {
            var saved = GUI.color;
            GUI.color = colour;
            for (int i = 0; i < RingDots; i++)
            {
                float angle = i * Mathf.PI * 2f / RingDots;
                var world = centre + new Vector3(Mathf.Cos(angle) * radius, 0.3f, Mathf.Sin(angle) * radius);
                var screen = camera.WorldToScreenPoint(world);
                if (screen.z <= 0f) continue;
                GUI.DrawTexture(new Rect(screen.x - 3f, Screen.height - screen.y - 3f, 6f, 6f), Texture2D.whiteTexture);
            }
            GUI.color = saved;
        }
    }
}
