using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// If scripts recompile while the editor is hosting, the domain reload abandons the transport's UDP
    /// socket: the port stays bound until the editor restarts and the next host attempt fails with
    /// "Server failed to bind". This closes the transport before every reload.
    /// </summary>
    [InitializeOnLoad]
    static class NetworkReloadGuard
    {
        static NetworkReloadGuard()
        {
            AssemblyReloadEvents.beforeAssemblyReload += CloseTransport;
        }

        static void CloseTransport()
        {
            if (!Application.isPlaying) return;
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsListening) return;
            var transport = network.NetworkConfig.NetworkTransport;
            Debug.LogWarning("[Net] Scripts changed during play: closing the network transport so the port is released.");
            network.Shutdown(true);
            if (transport != null) transport.Shutdown();
        }
    }
}
