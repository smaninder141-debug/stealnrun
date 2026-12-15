using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Lets a gameplay scene be played directly from the editor (TECH §4). If no network session exists,
    /// it creates the NetworkManager and hosts; if the port is taken (a second editor instance from
    /// Multiplayer Play Mode), it joins the local host instead.
    /// </summary>
    public sealed class DevAutoHost : MonoBehaviour
    {
        [SerializeField] GameObject networkPrefab;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        IEnumerator Start()
        {
            if (NetworkManager.Singleton != null) yield break; // arrived here through Boot

            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-bot") >= 0 || DevBot.VirtualPlayerMode != null)
                gameObject.AddComponent<DevBot>();

            Instantiate(networkPrefab);
            yield return null; // let ConnectionManager.Start run

            var connection = ConnectionManager.Instance;
            if (connection.StartHost())
            {
                if (DevHost.Mode != null) gameObject.AddComponent<DevHost>();
                yield break;
            }

            connection.Leave();
            while (connection.IsBusy) yield return null;
            connection.StartClient("127.0.0.1");
        }
#endif
    }
}
