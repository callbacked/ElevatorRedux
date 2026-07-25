using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ElevatorRedux.Compat
{
    // caseopening hands each machine a render layer by counting 31 down to 15 and wrapping with
    // no collision check, and keeping more floors loaded makes clashes likelier. park the counter
    // on a genuinely free layer before its method runs and let its own code do the assigning
    internal static class CaseOpeningCompat
    {
        private const string TypeName = "MoreGamesBase.CaseOpening";
        private const string IsolateMethod = "IsolateCameraAndAssets";
        private const string LayerCounterField = "nextAvailableLayer";
        private const string InstanceLayerField = "instanceLayer";

        private static FieldInfo _layerCounter;
        private static FieldInfo _instanceLayer;
        private static bool _installed;
        private static bool _exhaustedWarned;

        private static readonly Dictionary<int, Component> Owners = new Dictionary<int, Component>();

        public static void TryInstall(Harmony harmony)
        {
            if (_installed || !ModConfig.FixCaseOpeningLayers.Value) return;

            var type = AccessTools.TypeByName(TypeName);
            if (type == null) return;

            try
            {
                var target = AccessTools.Method(type, IsolateMethod);
                _layerCounter = AccessTools.Field(type, LayerCounterField);
                _instanceLayer = AccessTools.Field(type, InstanceLayerField);

                // shape check too, a future caseopening keeping the names but changing the fields
                // would otherwise throw on every case opened instead of cleanly bowing out
                if (target == null || _layerCounter == null || _instanceLayer == null ||
                    !_layerCounter.IsStatic || _layerCounter.FieldType != typeof(int) ||
                    _instanceLayer.FieldType != typeof(int))
                {
                    Log.Info("CaseOpening found but its layer isolation looks different to what this " +
                             "build knows about - leaving it alone.");
                    _installed = true;
                    return;
                }

                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(CaseOpeningCompat), nameof(BeforeIsolate)),
                    postfix: new HarmonyMethod(typeof(CaseOpeningCompat), nameof(AfterIsolate)));

                _installed = true;
                Log.Info("CaseOpening detected - its per-machine render layers will be kept distinct.");
            }
            catch (Exception e)
            {
                _installed = true;
                Log.Warn($"Could not install the CaseOpening compatibility patch: {e.Message}");
            }
        }

        private static void BeforeIsolate()
        {
            try
            {
                int layer = PickFreeLayer();
                if (layer < 0)
                {
                    if (!_exhaustedWarned)
                    {
                        _exhaustedWarned = true;
                        Log.Warn("No unused Unity layer is available for a CaseOpening machine. " +
                                 "Letting it choose for itself; two machines may render into each other.");
                    }

                    return;
                }

                _layerCounter.SetValue(null, layer);
            }
            catch (Exception e)
            {
                Log.Warn($"CaseOpening layer pre-selection failed, deferring to its own choice: {e.Message}");
            }
        }

        private static void AfterIsolate(object __instance)
        {
            try
            {
                if (!(__instance is Component component)) return;

                int layer = (int)_instanceLayer.GetValue(__instance);
                if (layer < 0 || layer > 31) return;

                // release this machine's previous layer if it re-isolated, or the pool leaks
                List<int> previous = null;
                foreach (var kvp in Owners)
                {
                    if (ReferenceEquals(kvp.Value, component)) (previous ??= new List<int>()).Add(kvp.Key);
                }

                if (previous != null)
                {
                    foreach (var old in previous) Owners.Remove(old);
                }

                Owners[layer] = component;
            }
            catch (Exception e)
            {
                // bookkeeping only, a miss just means the layer pool is less precise
                Log.Debug($"CaseOpening layer bookkeeping failed: {e.Message}");
            }
        }

        // a layer with no name is one the game doesnt use, it reaches for layers via NameToLayer
        private static int PickFreeLayer()
        {
            PruneOwners();

            for (int layer = 31; layer >= 8; layer--)
            {
                if (!string.IsNullOrEmpty(LayerMask.LayerToName(layer))) continue;
                if (Owners.ContainsKey(layer)) continue;
                return layer;
            }

            return -1;
        }

        private static void PruneOwners()
        {
            if (Owners.Count == 0) return;

            List<int> dead = null;
            foreach (var kvp in Owners)
            {
                if (kvp.Value == null) (dead ??= new List<int>()).Add(kvp.Key);
            }

            if (dead == null) return;
            foreach (var layer in dead) Owners.Remove(layer);
        }

        public static void Reset()
        {
            Owners.Clear();
            _exhaustedWarned = false;
        }
    }
}
