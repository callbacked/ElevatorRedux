using System.Collections.Generic;
using Extensions;
using Mirror;
using UnityEngine;

namespace ElevatorRedux.Visibility
{
    internal static class LocalFloorState
    {
        private static readonly Dictionary<CasinoFloor, HiddenState> Hidden =
            new Dictionary<CasinoFloor, HiddenState>();

        private static readonly HashSet<int> Desired = new HashSet<int>();

        // dont touch floor activation until the game's first floor rpc. StampManager spawns the
        // machines via FindObjectsByType (skips inactive) and runs before that rpc, deactivate
        // floors earlier and the casino spawns with zero machines
        public static bool FloorControlStarted { get; private set; }

        public static void BeginFloorControl() => FloorControlStarted = true;

        public static void Apply()
        {
            if (!ModConfig.Enabled.Value) return;

            if (!FloorControlStarted) return;

            var elevator = ElevatorAccess.FindInstance();
            if (elevator == null) return;

            var allFloors = ElevatorAccess.AllFloors(elevator);
            if (allFloors == null || allFloors.Count == 0) return;

            int localFloor = FloorTracker.LocalFloor;

            Desired.Clear();
            Desired.Add(localFloor);

            // host keeps every inhabited floor loaded, machine rounds are server side coroutines
            // and StartCoroutine does nothing on an inactive object
            if (NetworkServer.active)
            {
                foreach (var floor in FloorTracker.InhabitedFloors()) Desired.Add(floor);
            }

            var colliderMode = ResolveColliderMode(allFloors);

            foreach (var floor in allFloors)
            {
                if (floor == null) continue;

                bool shouldLoad = Desired.Contains(floor.floorIndex);
                bool isMine = floor.floorIndex == localFloor;

                if (!shouldLoad)
                {
                    Reveal(floor);
                    if (floor.gameObject.activeSelf) floor.gameObject.SetActive(false);
                    continue;
                }

                bool wasInactive = !floor.gameObject.activeSelf;
                if (wasInactive) floor.gameObject.SetActive(true);

                if (isMine)
                {
                    Reveal(floor);
                }
                else
                {
                    Conceal(floor, colliderMode == ModConfig.HiddenColliderMode.DisableColliders);

                    if (colliderMode == ModConfig.HiddenColliderMode.Auto ||
                        colliderMode == ModConfig.HiddenColliderMode.ExemptLocalPlayer)
                    {
                        // re-asserts all pairs, covers SetActive dropping them and late-activating colliders
                        FloorCollisionExemption.Set(floor, true);
                    }
                }

                floor.SetSfxTrigger(isMine);
            }

            ApplyLightVolume(localFloor);
            PlayerVisibility.Apply(localFloor);

            if (ModConfig.VerboseLogging.Value)
                Log.Debug($"Applied local state: floor {localFloor}, loaded [{string.Join(",", ToStrings(Desired))}].");
        }

        private static ModConfig.HiddenColliderMode ResolveColliderMode(List<CasinoFloor> allFloors)
        {
            var configured = ModConfig.HiddenFloorColliders.Value;
            if (configured != ModConfig.HiddenColliderMode.Auto) return configured;

            return FloorGeometry.FloorsOverlap(allFloors)
                ? ModConfig.HiddenColliderMode.Auto
                : ModConfig.HiddenColliderMode.Never;
        }

        public static bool IsConcealed(CasinoFloor floor)
            => floor != null && Hidden.TryGetValue(floor, out var state) && state.IsCaptured;

        private static void Conceal(CasinoFloor floor, bool includeColliders)
        {
            if (!Hidden.TryGetValue(floor, out var state))
            {
                state = new HiddenState();
                Hidden[floor] = state;
            }

            // re-runs on purpose, catches npcs the game spawns into the floor after it was hidden
            bool firstTime = !state.IsCaptured;
            state.CaptureAndHide(floor.gameObject, includeColliders);

            if (firstTime)
                Log.Debug($"Concealed floor {floor.floorIndex} (loaded for networking, not mine).");
        }

        private static void Reveal(CasinoFloor floor)
        {
            FloorCollisionExemption.Set(floor, false);

            if (!Hidden.TryGetValue(floor, out var state)) return;
            state.Restore();
            Hidden.Remove(floor);
            Log.Debug($"Revealed floor {floor.floorIndex}.");
        }

        private static void ApplyLightVolume(int floorIndex)
        {
            var lightbaker = MonoSingleton<LightbakerManager>.Instance;
            if (lightbaker?.lightVolumes == null) return;
            if (floorIndex < 0 || floorIndex >= lightbaker.lightVolumes.Count) return;

            lightbaker.SetLightVolume(floorIndex);
        }

        public static void RevealAllLoaded()
        {
            foreach (var state in Hidden.Values) state.Restore();
            Hidden.Clear();
        }

        public static void RestoreAll()
        {
            FloorControlStarted = false;
            FloorCollisionExemption.ClearAll();

            foreach (var state in Hidden.Values) state.Restore();
            Hidden.Clear();

            PlayerVisibility.RestoreAll();
            LocalPlayerColliders.Invalidate();
        }

        private static string[] ToStrings(HashSet<int> values)
        {
            var result = new string[values.Count];
            int i = 0;
            foreach (var v in values) result[i++] = v.ToString();
            return result;
        }
    }
}
