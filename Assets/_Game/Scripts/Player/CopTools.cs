using StealAndRun.AI;
using StealAndRun.Match;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Player
{
    /// <summary>
    /// A cop player's tools (GDD §5), basic: asking the dispatcher for a roadblock. The owner asks, the server decides
    /// and answers with one line that the owner's screen shows for a few seconds.
    /// </summary>
    public sealed class CopTools : NetworkBehaviour
    {
        [SerializeField] PlayerAvatar avatar;
        [SerializeField] InputReader input;

        const float MessageSeconds = 4f;
        float _messageUntil;
        GUIStyle _style;

        /// <summary>Owner: the server's last answer (tests and bots), and how many answers have come.</summary>
        public string Message { get; private set; } = "";
        public int Answers { get; private set; }

        void Update()
        {
            if (!IsSpawned || !IsOwner || !input.enabled) return;
            if (avatar.Match.Team == Team.Cops && input.RoadblockPressed) RequestRoadblockRpc();
        }

        /// <summary>Owner: ask for a roadblock (bots and tests call this directly).</summary>
        public void RequestRoadblock() { if (IsOwner) RequestRoadblockRpc(); }

        [Rpc(SendTo.Server)]
        void RequestRoadblockRpc(RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId) return;
            if (avatar.Match.Team != Team.Cops) return;
            var dispatcher = PoliceDispatcher.Instance;
            string answer = dispatcher != null && PoliceDispatcher.Enabled
                ? dispatcher.ServerRequestRoadblock(avatar)
                : "No dispatcher on duty";
            AnswerRpc(answer);
        }

        [Rpc(SendTo.Owner)]
        void AnswerRpc(string answer)
        {
            Message = answer;
            Answers++;
            _messageUntil = Time.time + MessageSeconds;
        }

        void OnGUI()
        {
            if (!IsSpawned || !IsOwner || Time.time >= _messageUntil || string.IsNullOrEmpty(Message)) return;
            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, fontStyle = FontStyle.Bold };
            var rect = new Rect(0, Screen.height * 0.22f, Screen.width, 30);
            GUI.color = Color.black;
            GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), "DISPATCH · " + Message, _style);
            GUI.color = TeamColors.Cops;
            GUI.Label(rect, "DISPATCH · " + Message, _style);
            GUI.color = Color.white;
        }
    }
}
