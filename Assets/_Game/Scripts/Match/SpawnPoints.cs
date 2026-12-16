using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// Where players appear in a scene. One per gameplay scene: a shared set for the lobby, the
    /// Safehouse for robbers and the Station for cops (GDD §8.3).
    /// </summary>
    public sealed class SpawnPoints : MonoBehaviour
    {
        [SerializeField] Transform[] points;
        [SerializeField] Transform[] robberPoints;
        [SerializeField] Transform[] copPoints;

        public static SpawnPoints Instance { get; private set; }
        public int Count => points == null ? 0 : points.Length;

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        /// <summary>A shared (lobby) spawn point.</summary>
        public void Get(int index, out Vector3 position, out Quaternion rotation) => Get(Team.None, index, out position, out rotation);

        /// <summary>A spawn point at a team's base; falls back to the shared set if the scene has none.</summary>
        public void Get(Team team, int index, out Vector3 position, out Quaternion rotation)
        {
            var set = team == Team.Robbers ? robberPoints : team == Team.Cops ? copPoints : points;
            if (set == null || set.Length == 0) set = points;
            if (set == null || set.Length == 0)
            {
                position = transform.position;
                rotation = transform.rotation;
                return;
            }
            var t = set[((index % set.Length) + set.Length) % set.Length];
            position = t.position;
            rotation = t.rotation;
        }

        /// <summary>
        /// Whether <paramref name="position"/> is within <paramref name="radius"/> (on the flat) of one of
        /// <paramref name="team"/>'s own spawn points: at their base (GDD §8.3). Never the shared set: false for a team
        /// without base points in this scene.
        /// </summary>
        public bool NearBase(Team team, Vector3 position, float radius)
        {
            var set = team == Team.Robbers ? robberPoints : team == Team.Cops ? copPoints : null;
            if (set == null) return false;
            foreach (var t in set)
            {
                if (t == null) continue;
                Vector3 d = t.position - position;
                if (new Vector2(d.x, d.z).magnitude <= radius) return true;
            }
            return false;
        }

        void OnDrawGizmos()
        {
            Draw(points, Color.green);
            Draw(robberPoints, TeamColors.Robbers);
            Draw(copPoints, TeamColors.Cops);
        }

        static void Draw(Transform[] set, Color color)
        {
            if (set == null) return;
            Gizmos.color = color;
            foreach (var t in set)
            {
                if (t == null) continue;
                Gizmos.DrawWireSphere(t.position + Vector3.up * 0.9f, 0.4f);
                Gizmos.DrawRay(t.position + Vector3.up * 0.9f, t.forward);
            }
        }
    }
}
