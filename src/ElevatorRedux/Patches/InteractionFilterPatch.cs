using ElevatorRedux.Visibility;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace ElevatorRedux.Patches
{
    // hidden players keep their colliders so the interaction spherecast still hits them, filter
    // the resolved target instead of the cast (the cast also does line of sight blocking)
    [HarmonyPatch(typeof(PlayerInteract), "SetTargetInteractable")]
    internal static class InteractionFilterPatch
    {
        private static void Prefix(ref IInteractable interactable)
        {
            if (!ModConfig.Enabled.Value || interactable == null) return;

            if (!(interactable is Component component) || component == null) return;

            if (IsHiddenPlayer(component) || IsOnConcealedFloor(component)) interactable = null;
        }

        private static bool IsHiddenPlayer(Component component)
        {
            if (!ModConfig.HideRemotePlayersOnOtherFloors.Value) return false;

            var identity = component.GetComponentInParent<NetworkIdentity>();
            return identity != null && PlayerVisibility.IsHidden(identity.netId);
        }

        private static bool IsOnConcealedFloor(Component component)
        {
            var floor = component.GetComponentInParent<CasinoFloor>();
            return floor != null && LocalFloorState.IsConcealed(floor);
        }
    }
}
