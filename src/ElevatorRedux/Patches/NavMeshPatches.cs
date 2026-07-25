using ElevatorRedux.Visibility;
using HarmonyLib;
using Mirror;

namespace ElevatorRedux.Patches
{
    // the bake collects scene geometry, anything the host hid would get left out and strand
    // that floor's npcs, so un-hide around the bake and re-hide after
    [HarmonyPatch(typeof(NavMeshManager), "UserCode_RpcInitializeNavMesh")]
    internal static class NavMeshRebuildPatch
    {
        private static void Prefix(out bool __state)
        {
            __state = false;
            if (!ModConfig.Enabled.Value || !NetworkServer.active) return;

            __state = true;
            LocalFloorState.RevealAllLoaded();
        }

        private static void Postfix(bool __state)
        {
            if (!__state) return;
            LocalFloorState.Apply();
        }
    }
}
