using System;
using ElevatorRedux.Visibility;
using Extensions;
using HarmonyLib;
using Mirror;

namespace ElevatorRedux.Patches
{
    internal struct ElevatorTripScope
    {
        public bool WasTeleporting;
        public int PreviousFloorIndex;
    }

    // one player aboard is enough, vanilla wants the whole lobby inside
    [HarmonyPatch(typeof(ElevatorManager), "CheckPlayersInside")]
    internal static class CheckPlayersInsidePatch
    {
        private static bool Prefix(ElevatorManager __instance, ref bool __result)
        {
            if (!ModConfig.Enabled.Value) return true;
            if (!Net.ClientGate.PartialTravelAllowed) return true;

            try
            {
                var collider = ElevatorAccess.CheckCollider(__instance);
                var localManager = MonoSingleton<LocalManager>.Instance;
                if (collider == null || localManager?.players == null) return true;

                __result = false;
                foreach (var player in localManager.players)
                {
                    if (player?.transform == null) continue;
                    if (!collider.bounds.Contains(player.transform.position)) continue;
                    __result = true;
                    break;
                }

                return false;
            }
            catch (Exception e)
            {
                Log.Warn($"CheckPlayersInside patch failed, falling back to vanilla: {e.Message}");
                return true;
            }
        }
    }

    // vanilla's _currentFloorIndex means "the floor everyone is on" which breaks once the group
    // splits, someone left behind couldnt ride to a floor the car already visited. rewrite it to
    // the occupants' floor so the "already there" guard asks the right question
    [HarmonyPatch(typeof(ElevatorManager), "ServerTryTeleportPlayers")]
    internal static class ServerTryTeleportPlayersPatch
    {
        private static void Prefix(ElevatorManager __instance, int toIndex,
                                   out ElevatorTripScope __state)
        {
            __state = new ElevatorTripScope
            {
                WasTeleporting = __instance != null && __instance.isTeleporting,
                PreviousFloorIndex = ElevatorAccess.CurrentFloorIndex(__instance),
            };

            if (!ModConfig.Enabled.Value) return;
            if (!Net.ClientGate.PartialTravelAllowed) return; // vanilla runs the whole trip

            try
            {
                int carFloor = ComputeCarFloor(__instance, toIndex);
                FloorTracker.CarFloor = carFloor;
                ElevatorAccess.SetCurrentFloorIndex(__instance, carFloor);
            }
            catch (Exception e)
            {
                // a prefix throw would swallow the button press outright, just run vanilla
                Log.Warn($"Car floor compute failed, vanilla handles this trip: {e.Message}");
            }
        }

        private static void Postfix(ElevatorManager __instance, int toIndex, ElevatorTripScope __state)
        {
            if (!ModConfig.Enabled.Value || __instance == null) return;
            if (!Net.ClientGate.PartialTravelAllowed) return; // prefix didnt rewrite, nothing to do

            bool tripStarted = !__state.WasTeleporting && __instance.isTeleporting;

            if (tripStarted)
            {
                // the routine disables items before it teleports anyone, arm the guard here
                ItemPatches.TripInProgress = true;
                return;
            }

            ElevatorAccess.SetCurrentFloorIndex(__instance, __state.PreviousFloorIndex);
        }

        // the car is one shared volume so people from different floors can be in it at once,
        // pick whichever occupant would actually move or the guard can silently refuse a valid trip
        private static int ComputeCarFloor(ElevatorManager elevator, int toIndex)
        {
            var collider = ElevatorAccess.CheckCollider(elevator);
            var localManager = MonoSingleton<LocalManager>.Instance;
            if (collider == null || localManager?.players == null)
                return ElevatorAccess.CurrentFloorIndex(elevator);

            bool anyoneInCar = false;
            foreach (var player in localManager.players)
            {
                if (player?.transform == null || player.identity == null) continue;
                if (!collider.bounds.Contains(player.transform.position)) continue;

                anyoneInCar = true;
                int floor = FloorTracker.FloorOf(player.identity.netId);
                if (floor != toIndex) return floor;
            }

            return anyoneInCar ? toIndex : ElevatorAccess.CurrentFloorIndex(elevator);
        }
    }

    // decides who travelled. vanilla drags everyone outside into the car, we dont, their floor
    // stays loaded
    [HarmonyPatch(typeof(ElevatorManager), "ServerTeleportPlayersOutside")]
    internal static class ServerTeleportPlayersOutsidePatch
    {
        private static bool Prefix(ElevatorManager __instance)
        {
            if (!ModConfig.Enabled.Value)
            {
                ItemPatches.TripInProgress = false; // dont leave the guard latched across a toggle
                return true;
            }

            // fallback trips move everyone together, let vanilla sweep stragglers into the car
            // like the base game, but keep the floor map truthful so modded peers still resolve
            // the destination correctly
            if (!Net.ClientGate.PartialTravelAllowed)
            {
                ItemPatches.TripInProgress = false;

                try
                {
                    int dest = ElevatorAccess.CurrentFloorIndex(__instance);
                    var lm = MonoSingleton<LocalManager>.Instance;
                    if (lm?.players != null)
                    {
                        foreach (var p in lm.players)
                        {
                            if (p?.identity != null) FloorTracker.SetFloorServer(p.identity.netId, dest);
                        }

                        FloorTracker.CarFloor = dest;
                        FloorTracker.BroadcastServer();
                    }
                }
                catch (Exception e)
                {
                    Log.Warn($"Fallback floor stamp failed: {e.Message}");
                }

                return true;
            }

            // fail open: this runs inside the game's elevator coroutine, an uncaught throw here
            // kills the routine and leaves isTeleporting stuck true = elevator bricked all day
            try
            {
                var collider = ElevatorAccess.CheckCollider(__instance);
                var localManager = MonoSingleton<LocalManager>.Instance;
                if (collider == null || localManager?.players == null) return true;

                ItemPatches.TripInProgress = false;

                // destination comes off _currentFloorIndex, both entry points assign it before the
                // routine starts. a mod side copy went stale on the day-end path once and filed
                // everyone on the wrong floor
                int destination = ElevatorAccess.CurrentFloorIndex(__instance);
                int travelled = 0, stayed = 0;

                foreach (var player in localManager.players)
                {
                    var identity = player?.identity;
                    if (identity == null || player.transform == null) continue;

                    bool inCar = collider.bounds.Contains(player.transform.position);

                    if (inCar)
                    {
                        FloorTracker.SetFloorServer(identity.netId, destination);
                        travelled++;
                    }
                    else
                    {
                        if (!FloorTracker.TryGetFloor(identity.netId, out _))
                            FloorTracker.SetFloorServer(identity.netId, FloorTracker.CarFloor);
                        stayed++;
                    }
                }

                FloorTracker.BroadcastServer();
                Log.Debug($"Trip to floor {destination}: {travelled} travelled, {stayed} stayed behind.");
                return false;
            }
            catch (Exception e)
            {
                ItemPatches.TripInProgress = false;
                Log.Warn($"Teleport patch failed, falling back to vanilla: {e.Message}");
                return true;
            }
        }
    }

    // show this peer its own floor instead of wherever the elevator went
    [HarmonyPatch(typeof(ElevatorManager), "UserCode_RpcSetActiveFloorOnly__Int32")]
    internal static class RpcSetActiveFloorOnlyPatch
    {
        private static bool _logged;

        private static bool Prefix(int index)
        {
            if (!ModConfig.Enabled.Value) return true;

            if (!_logged)
            {
                _logged = true;
                Log.Info($"Floor control active on this peer ({(NetworkServer.active ? "host" : "client")}).");
            }

            try
            {
                FloorTracker.FallbackFloor = index;
                LocalFloorState.BeginFloorControl();
                LocalFloorState.Apply();

                // lobby means the go-home vehicle is about to spawn. this rpc reaches clients, the
                // server-only isTeleporting flag does not, and clients are who get the stuck door
                if (index == 0) LimoDoorFix.BeginWindow();

                return false;
            }
            catch (Exception e)
            {
                // fail open, the vanilla floor switch is a saner world than a half-applied one
                Log.Warn($"Floor apply failed, falling back to vanilla switch: {e.Message}");
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(ElevatorManager), "ServerForceTeleportPlayers")]
    internal static class ServerForceTeleportPlayersPatch
    {
        // vanilla early-returns when _currentFloorIndex == toIndex, which in the base game also
        // means everyone is already there. not true with a split party, the day-end gather did
        // nothing and stranded whoever was upstairs. nudge the field so it runs, vanilla
        // overwrites it with toIndex on its next line
        private static void Prefix(ElevatorManager __instance, int toIndex, out bool __state)
        {
            __state = false;
            if (__instance == null) return;

            int current = ElevatorAccess.CurrentFloorIndex(__instance);
            if (current != toIndex)
            {
                __state = true;
                return;
            }

            if (!ModConfig.Enabled.Value || !NetworkServer.active) return;
            if (!AnyoneAwayFrom(toIndex)) return;

            ElevatorAccess.SetCurrentFloorIndex(__instance, toIndex > 0 ? toIndex - 1 : toIndex + 1);
            __state = true;
            Log.Debug($"Forcing the gather to floor {toIndex} - the party is split.");
        }

        private static bool AnyoneAwayFrom(int floor)
        {
            var localManager = MonoSingleton<LocalManager>.Instance;
            if (localManager?.players == null) return false;

            foreach (var player in localManager.players)
            {
                if (player?.identity == null) continue;
                if (FloorTracker.FloorOf(player.identity.netId) != floor) return true;
            }

            return false;
        }

        private static void Postfix(int toIndex, bool __state)
        {
            // if nothing moved dont record that it did
            if (!__state) return;
            if (!ModConfig.Enabled.Value || !NetworkServer.active) return;

            var localManager = MonoSingleton<LocalManager>.Instance;
            if (localManager?.players == null) return;

            foreach (var player in localManager.players)
            {
                if (player?.identity == null) continue;
                FloorTracker.SetFloorServer(player.identity.netId, toIndex);
            }

            FloorTracker.CarFloor = toIndex;
            FloorTracker.BroadcastServer();
            Log.Debug($"Forced everyone to floor {toIndex}.");
        }
    }

    [HarmonyPatch(typeof(ElevatorManager), "UserCode_RpcSetMusicPlaylistInAdvance__Int32")]
    internal static class RpcSetMusicPlaylistPatch
    {
        private static void Prefix(ref int index)
        {
            if (!ModConfig.Enabled.Value || !ModConfig.LocalMusicFollowsLocalFloor.Value) return;
            index = FloorTracker.LocalFloor;
        }
    }

    [HarmonyPatch(typeof(LocalManager), nameof(LocalManager.RegisterPlayer))]
    internal static class RegisterPlayerPatch
    {
        private static void Postfix(NetworkIdentity identity)
        {
            if (!ModConfig.Enabled.Value || identity == null) return;

            if (NetworkServer.active)
            {
                var elevator = ElevatorAccess.FindInstance();
                int floor = elevator != null ? ElevatorAccess.CurrentFloorIndex(elevator) : 0;
                if (!FloorTracker.TryGetFloor(identity.netId, out _))
                    FloorTracker.SetFloorServer(identity.netId, floor);

                FloorTracker.BroadcastServer();
            }

            LocalFloorState.Apply();
        }
    }

    [HarmonyPatch(typeof(LocalManager), nameof(LocalManager.UnregisterPlayer))]
    internal static class UnregisterPlayerPatch
    {
        private static void Postfix()
        {
            if (!ModConfig.Enabled.Value) return;
            if (NetworkServer.active) FloorTracker.BroadcastServer();
            LocalFloorState.Apply();
        }
    }
}
