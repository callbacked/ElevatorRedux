using System;
using System.Collections.Generic;
using Extensions;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace ElevatorRedux.Patches
{
    // the go-home vehicle waits for every player and someone on another floor can never be in a
    // lobby zone. when enabled, narrow the players list to the zone's floor for the call and
    // restore it in a finalizer. off by default, leaving without someone ends their run too
    [HarmonyPatch(typeof(AllPlayersTriggerZone), "CheckPlayers")]
    internal static class GoHomeZonePatch
    {
        private static readonly AccessTools.FieldRef<AllPlayersTriggerZone, Collider> CheckColliderRef =
            AccessTools.FieldRefAccess<AllPlayersTriggerZone, Collider>("checkCollider");

        private static void Prefix(AllPlayersTriggerZone __instance, out List<PlayerReferences> __state)
        {
            __state = null;

            if (!ModConfig.Enabled.Value || !ModConfig.FloorAwareGoHomeZone.Value) return;
            if (!NetworkServer.active) return;
            if (__instance == null) return;

            var localManager = MonoSingleton<LocalManager>.Instance;
            var players = localManager?.players;
            if (players == null || players.Count == 0) return;

            var collider = CheckColliderRef(__instance);
            if (collider == null) return;

            var bounds = collider.bounds;

            // whoever is already in the zone tells us which floor it belongs to
            int zoneFloor = -1;
            foreach (var player in players)
            {
                if (player?.transform == null || player.identity == null) continue;
                if (!bounds.Contains(player.transform.position)) continue;
                zoneFloor = FloorTracker.FloorOf(player.identity.netId);
                break;
            }

            if (zoneFloor < 0) return;

            var sameFloor = new List<PlayerReferences>(players.Count);
            foreach (var player in players)
            {
                if (player?.identity == null) continue;
                if (FloorTracker.FloorOf(player.identity.netId) == zoneFloor) sameFloor.Add(player);
            }

            if (sameFloor.Count == players.Count) return;

            __state = players;
            localManager.players = sameFloor;
            Log.Debug($"Go-home zone: ignoring {players.Count - sameFloor.Count} player(s) on other floors.");
        }

        private static Exception Finalizer(Exception __exception, List<PlayerReferences> __state)
        {
            if (__state != null)
            {
                var localManager = MonoSingleton<LocalManager>.Instance;
                if (localManager != null) localManager.players = __state;
            }

            return __exception;
        }
    }
}
