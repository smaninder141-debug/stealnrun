using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>Greybox HUD for the owner: prompt, stamina, vehicle speed and health. Replaced in M5.8.</summary>
    public sealed class DevHud : MonoBehaviour
    {
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] PlayerVehicleControl vehicleControl;

        GUIStyle _big, _small;

        void OnGUI()
        {
            _big ??= new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
            _small ??= new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.LowerCenter };

            float w = Screen.width, h = Screen.height;
            var vehicle = avatar.CurrentVehicle;
            if (vehicle != null)
            {
                string seat = avatar.SeatIndex == 0 ? "Driver" : $"Passenger {avatar.SeatIndex}";
                string state = vehicle.Health.IsDead ? "WRECKED" : vehicle.Health.IsSmoking ? "SMOKING" : "";
                GUI.Label(new Rect(w - 320, h - 110, 300, 40), $"{vehicle.Motor.SpeedKmh:0} km/h", _big);
                GUI.Label(new Rect(w - 320, h - 70, 300, 30),
                    $"{vehicle.Def.displayName} · {seat} · {vehicle.Health.Current:0}/{vehicle.Health.Max:0} {state}",
                    new GUIStyle(_small) { alignment = TextAnchor.LowerRight });
                GUI.Label(new Rect(0, h - 40, w, 30), "E exit · Space handbrake · R (hold) flip", _small);
            }
            else
            {
                if (vehicleControl.Candidate != null)
                    GUI.Label(new Rect(0, h * 0.62f, w, 30), $"E — get in {vehicleControl.Candidate.Def.displayName}", _small);
                float stamina = avatar.Motor.StaminaNormalized;
                if (stamina < 0.999f)
                {
                    GUI.Box(new Rect(w * 0.5f - 100, h - 40, 200, 12), GUIContent.none);
                    GUI.Box(new Rect(w * 0.5f - 100, h - 40, 200 * stamina, 12), GUIContent.none);
                }
            }
        }
    }
}
