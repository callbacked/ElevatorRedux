using Mirror;
using UnityEngine;

namespace ElevatorRedux.Visibility
{
    internal static class LocalPlayerColliders
    {
        private static Collider[] _colliders;
        private static uint _cachedFor;

        public static Collider[] Get()
        {
            var localPlayer = NetworkClient.localPlayer;
            if (localPlayer == null)
            {
                _colliders = null;
                _cachedFor = 0;
                return null;
            }

            if (_colliders != null && _cachedFor == localPlayer.netId) return _colliders;

            _colliders = localPlayer.GetComponentsInChildren<Collider>(true);
            _cachedFor = localPlayer.netId;
            return _colliders;
        }

        public static void Invalidate()
        {
            _colliders = null;
            _cachedFor = 0;
        }

        public static void SetIgnored(Collider[] others, bool ignored)
        {
            var mine = Get();
            if (mine == null || others == null) return;

            foreach (var a in mine)
            {
                if (a == null || !a.enabled || !a.gameObject.activeInHierarchy) continue;

                foreach (var b in others)
                {
                    if (b == null || !b.enabled || !b.gameObject.activeInHierarchy) continue;
                    Physics.IgnoreCollision(a, b, ignored);
                }
            }
        }
    }
}
