using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace ElevatorRedux.Compat
{
    // retried because plugin load order isnt guaranteed, caseopening may chainload after our Awake
    internal static class CompatManager
    {
        private static bool _reported;

        public static void Initialize(Harmony harmony)
        {
            Report();
            CaseOpeningCompat.TryInstall(harmony);
        }

        public static void Retry(Harmony harmony)
        {
            Report();
            CaseOpeningCompat.TryInstall(harmony);
        }

        private static void Report()
        {
            if (_reported) return;

            try
            {
                var infos = Chainloader.PluginInfos;
                if (infos == null || infos.Count == 0) return;

                var others = new List<string>();
                foreach (var kvp in infos)
                {
                    if (kvp.Key == PluginInfo.Guid) continue;
                    var metadata = kvp.Value?.Metadata;
                    if (metadata == null) continue;
                    others.Add($"{metadata.Name} {metadata.Version}");
                }

                _reported = true;

                Log.Info(others.Count == 0
                    ? "No other plugins loaded."
                    : $"Alongside: {string.Join(", ", others.ToArray())}");
            }
            catch (Exception e)
            {
                _reported = true;
                Log.Debug($"Could not enumerate loaded plugins: {e.Message}");
            }
        }

        public static void Reset() => CaseOpeningCompat.Reset();
    }
}
