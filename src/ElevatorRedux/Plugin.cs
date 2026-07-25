using BepInEx;
using ElevatorRedux.Net;
using HarmonyLib;
using UnityEngine;

namespace ElevatorRedux
{
    [BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        private Harmony _harmony;

        internal static Harmony HarmonyInstance { get; private set; }

        private void Awake()
        {
            Log.Init(Logger);
            ModConfig.Bind(Config);

            // turning the mod off mid session has to hand the world back or hidden floors and
            // teammates stay frozen hidden
            ModConfig.Enabled.SettingChanged += (_, __) =>
            {
                if (!ModConfig.Enabled.Value)
                {
                    Visibility.LocalFloorState.RestoreAll();
                    Patches.ItemPatches.Reset();
                }
            };

            // visibility toggles apply now instead of at the next elevator event
            ModConfig.HideRemotePlayersOnOtherFloors.SettingChanged += (_, __) => Visibility.LocalFloorState.Apply();
            ModConfig.HiddenFloorColliders.SettingChanged += (_, __) => Visibility.LocalFloorState.Apply();

            ModConfig.UnmoddedClients.SettingChanged += (_, __) => Net.ClientGate.OnPolicyChanged();

            FloorSyncSerializer.Register();

            var host = new GameObject("ElevatorReduxRuntime");
            host.AddComponent<ModRuntime>();
            DontDestroyOnLoad(host);

            _harmony = new Harmony(PluginInfo.Guid);
            HarmonyInstance = _harmony;
            _harmony.PatchAll();

            Compat.CompatManager.Initialize(_harmony);

            Log.Info($"{PluginInfo.Name} {PluginInfo.Version} loaded.");
        }

        private void OnDestroy()
        {
            Visibility.LocalFloorState.RestoreAll();
            _harmony?.UnpatchSelf();
        }
    }
}
