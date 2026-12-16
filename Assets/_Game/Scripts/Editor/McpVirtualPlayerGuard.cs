using UnityEditor;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Keeps the Unity MCP bridge (the link an AI coding agent uses to drive this editor) out of the agent's reach in
    /// Multiplayer Play Mode virtual players. The agent's relay connects to the newest discovery file in
    /// %USERPROFILE%/.unity/mcp/connections, so a virtual player's bridge pulled the agent's commands away from the main
    /// editor whenever the main editor reloaded for Play mode, and the virtual player cannot show the bridge's
    /// connection-approval window. In a virtual player the bridge's discovery file goes into the virtual player's own
    /// Temp folder instead (the package's UNITY_MCP_STATUS_DIR, set for this process only, before the package first
    /// starts the bridge on an editor update), and the bridge is stopped whenever the package starts it again.
    /// </summary>
    [InitializeOnLoad]
    static class McpVirtualPlayerGuard
    {
        static McpVirtualPlayerGuard()
        {
#if STEALNRUN_MCP
            if (Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor) return;
            System.Environment.SetEnvironmentVariable("UNITY_MCP_STATUS_DIR", System.IO.Path.GetFullPath("Temp/mcp-connections"));
            EditorApplication.update += KeepBridgeStopped;
#endif
        }

#if STEALNRUN_MCP
        static void KeepBridgeStopped()
        {
            if (Unity.AI.MCP.Editor.UnityMCPBridge.IsRunning) Unity.AI.MCP.Editor.UnityMCPBridge.Stop();
        }
#endif
    }
}
