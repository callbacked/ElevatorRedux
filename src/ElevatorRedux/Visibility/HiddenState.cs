using System;
using System.Collections.Generic;
using UnityEngine;

namespace ElevatorRedux.Visibility
{
    // remembers the original value of everything it turns off and restores it exactly
    internal sealed class HiddenState
    {
        // one closure per overridden component, each puts its own original value back
        private readonly List<Action> _restore = new List<Action>();

        // lets CaptureAndHide re-run over the same tree (late spawned npcs) without recording
        // our own "off" values as originals
        private readonly HashSet<UnityEngine.Object> _seen = new HashSet<UnityEngine.Object>();

        public bool IsCaptured { get; private set; }

        public void CaptureAndHide(GameObject root, bool includeColliders)
        {
            if (root == null) return;
            IsCaptured = true;

            Capture<Renderer>(root, r => r.enabled, (r, v) => r.enabled = v, false);
            Capture<Light>(root, l => l.enabled, (l, v) => l.enabled = v, false);
            Capture<Canvas>(root, c => c.enabled, (c, v) => c.enabled = v, false);
            Capture<Camera>(root, c => c.enabled, (c, v) => c.enabled = v, false);

            // mute instead of disable, the game restarts some loops from OnEnable
            Capture<AudioSource>(root, a => a.mute, (a, v) => a.mute = v, true);

            if (includeColliders)
                Capture<Collider>(root, c => c.enabled, (c, v) => c.enabled = v, false);
        }

        private void Capture<T>(GameObject root, Func<T, bool> get, Action<T, bool> set, bool hiddenValue)
            where T : Component
        {
            foreach (var component in root.GetComponentsInChildren<T>(true))
            {
                // cast forces unity's destroyed-object comparison, a generic T null check can
                // bind to plain reference equality and miss destroyed components
                if ((UnityEngine.Object)component == null || !_seen.Add(component)) continue;

                bool original = get(component);
                set(component, hiddenValue);

                var captured = component;
                _restore.Add(() =>
                {
                    if ((UnityEngine.Object)captured != null) set(captured, original);
                });
            }
        }

        public void Restore()
        {
            if (!IsCaptured) return;

            foreach (var restore in _restore) restore();

            _restore.Clear();
            _seen.Clear();
            IsCaptured = false;
        }
    }
}
