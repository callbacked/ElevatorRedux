using System.Collections.Generic;
using UnityEngine;

namespace ElevatorRedux.Visibility
{
    // cant just disable a hidden floor's colliders, its items and npcs would fall through the
    // world, so only the host's own body gets IgnoreCollision'd against it
    internal static class FloorCollisionExemption
    {
        private static readonly Dictionary<CasinoFloor, HashSet<Collider>> Ignored =
            new Dictionary<CasinoFloor, HashSet<Collider>>();

        public static void Set(CasinoFloor floor, bool exempt)
        {
            if (floor == null) return;

            if (exempt) Refresh(floor);
            else Clear(floor);
        }

        // re-asserts every pair on every call, not just new colliders. unity drops ignore pairs
        // when a collider gets toggled (SetActive does that), and a collider that was inactive at
        // discovery gets its pair the moment it shows up active here
        private static void Refresh(CasinoFloor floor)
        {
            if (!Ignored.TryGetValue(floor, out var handled))
            {
                handled = new HashSet<Collider>();
                Ignored[floor] = handled;
            }

            var colliders = floor.GetComponentsInChildren<Collider>(true);
            foreach (var col in colliders)
            {
                if (col != null) handled.Add(col);
            }

            LocalPlayerColliders.SetIgnored(colliders, true);
        }

        private static void Clear(CasinoFloor floor)
        {
            if (!Ignored.TryGetValue(floor, out var handled)) return;
            foreach (var col in handled)
            {
                if (col != null) LocalPlayerColliders.SetIgnored(new[] { col }, false);
            }

            Ignored.Remove(floor);
        }

        public static void ClearAll()
        {
            foreach (var kvp in Ignored)
            {
                foreach (var col in kvp.Value)
                {
                    if (col != null) LocalPlayerColliders.SetIgnored(new[] { col }, false);
                }
            }

            Ignored.Clear();
        }
    }
}
