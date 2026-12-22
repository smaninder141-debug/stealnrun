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
    /// The full-screen map (GDD §11), basic: M opens and closes it. A top-down picture of the city, taken once the
    /// first time it opens (streets and buildings only), with you (an arrow), your team-mates, and what your team
    /// knows: robbers see the fences; cops see the same markers as <see cref="CopMarkers"/> (alarms, witness calls,
    /// Spotted robbers, search circles and hot cars). Local presentation only; gameplay carries on under it.
    /// </summary>
    public sealed class MapScreen : MonoBehaviour
    {
        const int PictureSize = 1024;
        const int CircleDots = 48;
        static readonly Color MeColour = Color.white;
        static readonly Color FenceColour = new Color(0.45f, 1f, 0.45f);

        bool _open;
        RenderTexture _picture;
        Rect _area;          // the world square the picture covers (x, z, side, side)
        GUIStyle _style;

        public bool IsOpen => _open;

        /// <summary>Opens or closes the map (M; also tests and dev tools).</summary>
        public void Toggle() => _open = !_open;

        void Update()
        {
            var me = PlayerAvatar.Local;
            if (me == null || me.Input == null) return;
            if (me.Input.MapPressed) Toggle();
            if (_open && _picture == null) TakePicture();
        }

        void OnDestroy()
        {
            if (_picture != null) _picture.Release();
        }

        /// <summary>Renders the streets and buildings from straight above, once, into a texture.</summary>
        void TakePicture()
        {
            var bounds = new Bounds();
            bool any = false;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (r.gameObject.layer != Layers.World && r.gameObject.layer != Layers.VisionBlocker) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!any) bounds = new Bounds(Vector3.zero, new Vector3(200f, 10f, 200f));
            float side = Mathf.Max(bounds.size.x, bounds.size.z);
            _area = new Rect(bounds.center.x - side * 0.5f, bounds.center.z - side * 0.5f, side, side);

            _picture = new RenderTexture(PictureSize, PictureSize, 24) { name = "Map" };
            var go = new GameObject("MapCamera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = side * 0.5f;
            cam.cullingMask = (1 << 0) | (1 << Layers.World) | (1 << Layers.VisionBlocker);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.14f, 0.18f);
            cam.nearClipPlane = 1f;
            cam.farClipPlane = bounds.size.y + 400f;
            go.transform.SetPositionAndRotation(new Vector3(bounds.center.x, bounds.max.y + 200f, bounds.center.z), Quaternion.Euler(90f, 0f, 0f));
            cam.targetTexture = _picture;
            cam.Render();
            cam.targetTexture = null;
            Destroy(go);
        }

        void OnGUI()
        {
            var me = PlayerAvatar.Local;
            if (!_open || me == null || _picture == null) return;
            GUI.depth = -10; // over the HUD
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };

            float size = Screen.height * 0.9f;
            var frame = new Rect((Screen.width - size) * 0.5f, (Screen.height - size) * 0.5f, size, size);
            var saved = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(frame, _picture);
            GUI.Label(new Rect(frame.x, frame.y - 24f, 400f, 22f), "MAP · M to close · north is up", _style);
            GUI.color = saved;

            var team = me.Match.Team;
            if (team == Team.Robbers)
                foreach (var fence in Fence.All)
                    Dot(frame, fence.transform.position, FenceColour, 12f, "$ " + fence.DisplayName);
            else if (team == Team.Cops)
                CopLayer(frame);

            foreach (var mate in PlayerAvatar.All)
                if (mate != me && mate.Match.Team == team)
                    Dot(frame, mate.transform.position, TeamColors.Of(team), 10f, mate.PlayerName.Value.ToString());

            Arrow(frame, me.transform.position, me.transform.eulerAngles.y);
        }

        /// <summary>What the cops know, as on <see cref="CopMarkers"/>.</summary>
        void CopLayer(Rect frame)
        {
            foreach (var target in RobberyTarget.All)
                if (target.AlarmOn) Dot(frame, target.transform.position, CopMarkers.AlarmColour, 14f, "ALARM " + target.Def.displayName);
            foreach (var theft in CarTheft.All)
                if (theft.AlarmRinging) Dot(frame, theft.Vehicle.transform.position, CopMarkers.AlarmColour, 10f, "CAR ALARM");
            var heatSystem = HeatSystem.Instance;
            var network = NetworkManager.Singleton;
            if (heatSystem != null && heatSystem.IsSpawned && network != null)
            {
                double now = network.ServerTime.Time;
                foreach (var report in heatSystem.WitnessReports)
                {
                    if (report.Until <= now) continue;
                    Circle(frame, report.At, report.Radius, CopMarkers.WitnessColour);
                    Dot(frame, report.At, CopMarkers.WitnessColour, 8f, "WITNESS: " + CopMarkers.Describe((Crime)report.Crime));
                }
            }
            foreach (var car in Vehicle.All)
                if (car.Hot) Dot(frame, car.HotLastSeen, CopMarkers.HotCarColour, 10f, "HOT " + car.Def.displayName);
            foreach (var robber in PlayerAvatar.All)
            {
                var heat = robber.Heat;
                if (heat == null || heat.Level <= 0 || robber.Match.Team != Team.Robbers) continue;
                string name = robber.PlayerName.Value.ToString();
                if (heat.Spotted) { Dot(frame, robber.transform.position, CopMarkers.SpottedColour, 12f, name); continue; }
                if (heat.SearchRadius <= 0.5f) continue;
                Circle(frame, heat.LastKnown, heat.SearchRadius, CopMarkers.HuntedColour);
                Dot(frame, heat.LastKnown, CopMarkers.HuntedColour, 8f, "? " + name);
            }
        }

        Vector2 ToMap(Rect frame, Vector3 world) =>
            new Vector2(frame.x + (world.x - _area.x) / _area.width * frame.width,
                        frame.yMax - (world.z - _area.y) / _area.height * frame.height);

        void Dot(Rect frame, Vector3 world, Color colour, float size, string label)
        {
            var p = ToMap(frame, world);
            var saved = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(p.x - size * 0.5f - 1.5f, p.y - size * 0.5f - 1.5f, size + 3f, size + 3f), Texture2D.whiteTexture);
            GUI.color = colour;
            GUI.DrawTexture(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size), Texture2D.whiteTexture);
            if (!string.IsNullOrEmpty(label))
            {
                GUI.color = Color.black;
                GUI.Label(new Rect(p.x + size * 0.5f + 4f, p.y - 10f, 260f, 20f), label, _style);
                GUI.color = colour;
                GUI.Label(new Rect(p.x + size * 0.5f + 3f, p.y - 11f, 260f, 20f), label, _style);
            }
            GUI.color = saved;
        }

        void Circle(Rect frame, Vector3 centre, float radius, Color colour)
        {
            var saved = GUI.color;
            GUI.color = colour;
            for (int i = 0; i < CircleDots; i++)
            {
                float a = i * Mathf.PI * 2f / CircleDots;
                var p = ToMap(frame, centre + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
                GUI.DrawTexture(new Rect(p.x - 2f, p.y - 2f, 4f, 4f), Texture2D.whiteTexture);
            }
            GUI.color = saved;
        }

        /// <summary>You: an arrow pointing the way you face (yaw 0 is north, up the map).</summary>
        void Arrow(Rect frame, Vector3 world, float yaw)
        {
            var p = ToMap(frame, world);
            var matrix = GUI.matrix;
            var saved = GUI.color;
            GUIUtility.RotateAroundPivot(yaw, p);
            var arrowStyle = new GUIStyle(_style) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
            GUI.color = Color.black;
            GUI.Label(new Rect(p.x - 19f, p.y - 19f, 40f, 40f), "▲", arrowStyle);
            GUI.color = MeColour;
            GUI.Label(new Rect(p.x - 20f, p.y - 20f, 40f, 40f), "▲", arrowStyle);
            GUI.matrix = matrix;
            GUI.color = saved;
            Dot(frame, world, MeColour, 0f, "YOU");
        }
    }
}
