using HarmonyLib;
using Mirror;
using UnityEngine;

namespace ElevatorRedux.Patches
{
    // mirror skips syncvar hooks for values that arrive in a client's initial state, and the limo
    // spawns mid return-trip with doors already open, so clients never ran the open animation and
    // got a shut solid door while the host's was open. the floor 0 rpc opens a window and we
    // re-assert the door once the vehicle shows up open
    internal static class LimoDoorFix
    {
        private static readonly AccessTools.FieldRef<VehicleDoors, Animator> AnimatorRef =
            AccessTools.FieldRefAccess<VehicleDoors, Animator>("animator");

        // the game's animator trigger name, not checkable by the build verifier
        private const string OpenDoorsTrigger = "openDoors";

        private const float WindowSeconds = 10f;
        private const float ScanInterval = 0.25f;

        private static VehicleDoors _cached;
        private static float _windowUntil;
        private static float _nextScan;
        private static bool _assertedThisWindow;

        public static void BeginWindow()
        {
            _windowUntil = Time.unscaledTime + WindowSeconds;
            _nextScan = 0f;
            _assertedThisWindow = false;
            _cached = null;
        }

        public static void Tick()
        {
            if (_assertedThisWindow || !NetworkClient.active) return;
            if (Time.unscaledTime > _windowUntil) return;

            if (_cached == null)
            {
                if (Time.unscaledTime < _nextScan) return;
                _nextScan = Time.unscaledTime + ScanInterval;
                _cached = Object.FindFirstObjectByType<VehicleDoors>(FindObjectsInactive.Include);
                if (_cached == null) return;
            }

            if (!_cached.Network_doorsOpen) return;

            var animator = AnimatorRef(_cached);
            if (animator == null || !animator.isActiveAndEnabled) return;

            animator.SetTrigger(OpenDoorsTrigger);
            _assertedThisWindow = true;
            Log.Debug("Re-asserted go-home vehicle doors open (client-side; SyncVar hook skips initial state).");
        }

        public static void Reset()
        {
            _cached = null;
            _windowUntil = 0f;
            _nextScan = 0f;
            _assertedThisWindow = false;
        }
    }
}
