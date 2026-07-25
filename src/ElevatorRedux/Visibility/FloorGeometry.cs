using System.Collections.Generic;
using UnityEngine;

namespace ElevatorRedux.Visibility
{
    // measures whether the floors share the same world space instead of assuming it
    internal static class FloorGeometry
    {
        private static bool _measured;
        private static bool _overlaps;

        private const int SampleLimit = 400;

        public static bool FloorsOverlap(List<CasinoFloor> floors)
        {
            if (_measured) return _overlaps;
            if (floors == null || floors.Count < 2) return false;

            var bounds = new List<Bounds>();
            foreach (var floor in floors)
            {
                if (floor == null) continue;
                if (TryMeasure(floor, out var b)) bounds.Add(b);
            }

            _overlaps = false;
            for (int i = 0; i < bounds.Count && !_overlaps; i++)
            {
                for (int j = i + 1; j < bounds.Count; j++)
                {
                    if (!bounds[i].Intersects(bounds[j])) continue;
                    _overlaps = true;
                    break;
                }
            }

            _measured = true;
            Log.Info(_overlaps
                ? "Floors share the same physical space, so background floors will be hidden from you locally."
                : "Floors are physically separate, so background floors can be left alone.");
            return _overlaps;
        }

        // transform positions, inactive renderers report stale bounds
        private static bool TryMeasure(CasinoFloor floor, out Bounds bounds)
        {
            bounds = default;
            var transforms = floor.GetComponentsInChildren<Transform>(true);
            if (transforms == null || transforms.Length == 0) return false;

            int step = Mathf.Max(1, transforms.Length / SampleLimit);
            bool started = false;

            for (int i = 0; i < transforms.Length; i += step)
            {
                var t = transforms[i];
                if (t == null) continue;

                if (!started)
                {
                    bounds = new Bounds(t.position, Vector3.zero);
                    started = true;
                }
                else
                {
                    bounds.Encapsulate(t.position);
                }
            }

            return started;
        }

        public static void Reset()
        {
            _measured = false;
            _overlaps = false;
        }
    }
}
