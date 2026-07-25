using System.Collections.Generic;
using Extensions;
using Mirror;
using UnityEngine;

namespace ElevatorRedux.Visibility
{
    internal static class PlayerVisibility
    {
        private static readonly Dictionary<uint, HiddenState> Hidden = new Dictionary<uint, HiddenState>();

        private static readonly Dictionary<uint, Collider[]> IgnoredColliders =
            new Dictionary<uint, Collider[]>();

        public static bool IsHidden(uint netId)
            => Hidden.TryGetValue(netId, out var state) && state.IsCaptured;

        public static void Apply(int localFloor)
        {
            if (!ModConfig.HideRemotePlayersOnOtherFloors.Value)
            {
                RestoreAll();
                return;
            }

            // no snapshot yet means an empty floor map and everyone would get hidden
            if (!FloorTracker.HasSnapshot)
            {
                RestoreAll();
                return;
            }

            var localManager = MonoSingleton<LocalManager>.Instance;
            if (localManager?.players == null) return;

            var localPlayer = NetworkClient.localPlayer;

            foreach (var player in localManager.players)
            {
                var identity = player?.identity;
                if (identity == null) continue;
                if (localPlayer != null && identity == localPlayer) continue;

                bool sameFloor = FloorTracker.FloorOf(identity.netId) == localFloor;
                if (sameFloor) Show(identity);
                else Hide(identity);
            }

            PruneDeparted(localManager);
        }

        private static void Hide(NetworkIdentity identity)
        {
            SetCollisionIgnored(identity, true);

            if (Hidden.TryGetValue(identity.netId, out var state) && state.IsCaptured) return;

            if (state == null)
            {
                state = new HiddenState();
                Hidden[identity.netId] = state;
            }

            // colliders stay enabled and get IgnoreCollision instead, disabling them would pull
            // the player out of server side physics queries (drinks etc find targets that way)
            state.CaptureAndHide(identity.gameObject, includeColliders: false);
            Log.Debug($"Hid player {identity.netId} (different floor).");
        }

        private static void Show(NetworkIdentity identity)
        {
            SetCollisionIgnored(identity, false);

            if (!Hidden.TryGetValue(identity.netId, out var state)) return;
            state.Restore();
            Hidden.Remove(identity.netId);
            Log.Debug($"Revealed player {identity.netId} (same floor).");
        }

        private static void SetCollisionIgnored(NetworkIdentity identity, bool ignored)
        {
            if (!IgnoredColliders.TryGetValue(identity.netId, out var remote))
            {
                remote = identity.GetComponentsInChildren<Collider>(true);
                IgnoredColliders[identity.netId] = remote;
            }

            LocalPlayerColliders.SetIgnored(remote, ignored);
        }

        private static void PruneDeparted(LocalManager localManager)
        {
            if (Hidden.Count == 0 && IgnoredColliders.Count == 0) return;

            var live = new HashSet<uint>();
            foreach (var player in localManager.players)
            {
                if (player?.identity != null) live.Add(player.identity.netId);
            }

            Prune(Hidden, live);
            Prune(IgnoredColliders, live);
        }

        private static void Prune<T>(Dictionary<uint, T> map, HashSet<uint> live)
        {
            List<uint> gone = null;
            foreach (var key in map.Keys)
            {
                if (!live.Contains(key)) (gone ?? (gone = new List<uint>())).Add(key);
            }

            if (gone == null) return;
            foreach (var key in gone) map.Remove(key);
        }

        public static void RestoreAll()
        {
            foreach (var kvp in IgnoredColliders) LocalPlayerColliders.SetIgnored(kvp.Value, false);
            IgnoredColliders.Clear();

            foreach (var state in Hidden.Values) state.Restore();
            Hidden.Clear();
        }
    }
}
