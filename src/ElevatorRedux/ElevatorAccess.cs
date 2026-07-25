using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ElevatorRedux
{
    internal static class ElevatorAccess
    {
        private static readonly AccessTools.FieldRef<ElevatorManager, Collider> CheckColliderRef =
            AccessTools.FieldRefAccess<ElevatorManager, Collider>("checkCollider");

        private static readonly AccessTools.FieldRef<ElevatorManager, List<CasinoFloor>> AllFloorsRef =
            AccessTools.FieldRefAccess<ElevatorManager, List<CasinoFloor>>("allFloors");

        private static readonly AccessTools.FieldRef<ElevatorManager, int> CurrentFloorIndexRef =
            AccessTools.FieldRefAccess<ElevatorManager, int>("_currentFloorIndex");

        private static ElevatorManager _cached;

        // not NetworkSingleton<T>.Instance, that logs an error per call in scenes without an elevator
        public static ElevatorManager FindInstance()
        {
            if (_cached != null) return _cached;
            _cached = UnityEngine.Object.FindAnyObjectByType<ElevatorManager>();
            return _cached;
        }

        public static void InvalidateInstance() => _cached = null;

        public static Collider CheckCollider(ElevatorManager instance)
            => instance == null ? null : CheckColliderRef(instance);

        public static List<CasinoFloor> AllFloors(ElevatorManager instance)
            => instance == null ? null : AllFloorsRef(instance);

        public static int CurrentFloorIndex(ElevatorManager instance)
            => instance == null ? 0 : CurrentFloorIndexRef(instance);

        public static void SetCurrentFloorIndex(ElevatorManager instance, int value)
        {
            if (instance == null) return;
            CurrentFloorIndexRef(instance) = value;
        }
    }
}
