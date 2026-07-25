using ElevatorRedux.Net;
using ElevatorRedux.Patches;
using ElevatorRedux.Visibility;
using Extensions;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ElevatorRedux
{
    internal sealed class ModRuntime : MonoBehaviour
    {
        private const float DisplayDistance = 15f;
        private const float RediscoverInterval = 1f;

        private const float CompatRetryInterval = 3f;
        private const float CompatRetryWindow = 60f;

        private ElevatorManager _elevator;
        private float _nextDiscover;
        private float _nextCompatRetry;
        private bool _handlersRegistered;
        private bool _wasConnected;
        private bool _announced;
        private float _announcedAt;
        private bool _wasTeleporting;

        private GUIStyle _boxStyle;
        private GUIStyle _labelStyle;
        private bool _stylesReady;

        // cached each Update, OnGUI runs multiple times a frame and should only draw
        private bool _shouldDraw;
        private bool _busy;
        private int _shownFloor;

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        // scene load clears LocalManager's players and mirror restarts netIds from 1, drop
        // everything or a recycled id reads as a live player
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Log.Debug($"Scene '{scene.name}' loaded - dropping cached world state.");

            LocalFloorState.RestoreAll();
            FloorTracker.Reset();
            FloorGeometry.Reset();
            ItemPatches.Reset();
            LimoDoorFix.Reset();
            ElevatorAccess.InvalidateInstance();
            _elevator = null;
            _announced = false;
        }

        private void Update()
        {
            RetryCompatShims();

            bool connected = NetworkClient.active;

            if (connected && !_wasConnected) OnSessionStart();
            else if (!connected && _wasConnected) OnSessionEnd();
            _wasConnected = connected;

            if (!connected)
            {
                _shouldDraw = false;
                return;
            }

            if (!_handlersRegistered) RegisterHandlers();
            AnnounceIfNeeded();
            if (NetworkServer.active) ClientGate.Tick();

            if (_elevator == null && Time.unscaledTime >= _nextDiscover)
            {
                _nextDiscover = Time.unscaledTime + RediscoverInterval;
                _elevator = ElevatorAccess.FindInstance();
            }

            WatchTripEnd();
            UpdateHudState();
        }

        private void WatchTripEnd()
        {
            // per-frame poll because isTeleporting is server only and never flips on a client,
            // and clients are exactly who get the stuck limo door
            LimoDoorFix.Tick();

            if (_elevator == null) return;

            // isTeleporting falling edge = trip settled, npcs have spawned, re-hide them.
            // host only by nature and thats fine, only the host keeps other floors loaded
            bool teleporting = _elevator.isTeleporting;
            if (_wasTeleporting && !teleporting && ModConfig.Enabled.Value)
                LocalFloorState.Apply();

            _wasTeleporting = teleporting;
        }

        private void UpdateHudState()
        {
            _shouldDraw = false;

            if (!ModConfig.Enabled.Value || !ModConfig.ShowStatusDisplay.Value) return;
            if (_elevator == null) return;

            var localPlayer = NetworkClient.localPlayer;
            if (localPlayer == null) return;

            float sqrDistance =
                (localPlayer.transform.position - _elevator.transform.position).sqrMagnitude;
            if (sqrDistance > DisplayDistance * DisplayDistance) return;

            _shouldDraw = true;
            _busy = _elevator.isTeleporting;
            _shownFloor = FloorTracker.LocalFloor;
        }

        // plugin load order isnt guaranteed, retry shims that need another mod's assembly
        private void RetryCompatShims()
        {
            if (Time.unscaledTime > CompatRetryWindow) return;
            if (Time.unscaledTime < _nextCompatRetry) return;

            _nextCompatRetry = Time.unscaledTime + CompatRetryInterval;
            if (Plugin.HarmonyInstance != null) Compat.CompatManager.Retry(Plugin.HarmonyInstance);
        }

        private void OnSessionStart()
        {
            Log.Debug("Session started.");
            RegisterHandlers();
        }

        private void OnSessionEnd()
        {
            // dropped right after announcing almost always means the host doesnt have the mod
            if (_announced && !NetworkServer.active && Time.unscaledTime - _announcedAt < 5f)
            {
                Log.Warn(
                    "Disconnected right after announcing ElevatorRedux. The host most likely does " +
                    "not have it installed - Mirror drops clients that send a message it has no " +
                    "handler for. Everyone in the lobby needs the mod. To join unmodded lobbies " +
                    "anyway, set AnnounceToHost = false in the config (the elevator will then " +
                    "behave like vanilla).");
            }

            Log.Debug("Session ended - restoring everything we touched.");
            LocalFloorState.RestoreAll();
            FloorTracker.Reset();
            FloorGeometry.Reset();
            ItemPatches.Reset();
            LimoDoorFix.Reset();
            ElevatorAccess.InvalidateInstance();
            Compat.CompatManager.Reset();
            _elevator = null;
            _handlersRegistered = false;
            _announced = false;
        }

        private void RegisterHandlers()
        {
            if (!NetworkClient.active) return;

            // ReplaceHandler, rejoining in the same process would keep a stale delegate
            NetworkClient.ReplaceHandler<FloorSyncMsg>(OnFloorSync);

            if (NetworkServer.active)
                NetworkServer.ReplaceHandler<HelloMsg>(OnHello);

            _handlersRegistered = true;
            _announced = false;
            Log.Debug("Network handlers registered.");
        }

        private static void OnHello(NetworkConnectionToClient conn, HelloMsg msg)
        {
            if (msg.version != FloorSyncSerializer.ProtocolVersion)
            {
                Log.Warn($"A client announced ElevatorRedux protocol v{msg.version} but this host " +
                         $"speaks v{FloorSyncSerializer.ProtocolVersion}. Mod versions do not match.");
                return;
            }

            ClientGate.MarkModded(conn);
        }

        private void AnnounceIfNeeded()
        {
            if (_announced || NetworkServer.active) return;
            if (!NetworkClient.active || !NetworkClient.isConnected) return;
            if (!ModConfig.AnnounceToHost.Value) return;

            _announced = true;
            _announcedAt = Time.unscaledTime;
            NetworkClient.Send(new HelloMsg { version = FloorSyncSerializer.ProtocolVersion });
            Log.Debug("Announced ElevatorRedux to the host.");
        }

        private static void OnFloorSync(FloorSyncMsg msg)
        {
            FloorTracker.ApplySnapshot(msg);
            LocalFloorState.Apply();
        }

        private void OnGUI()
        {
            if (!_shouldDraw) return;

            EnsureStyles();

            var rect = new Rect(Screen.width / 2f - 130f, 20f, 260f, 52f);
            var previous = GUI.backgroundColor;
            GUI.backgroundColor = _busy
                ? new Color(0.80f, 0.15f, 0.10f, 0.85f)
                : new Color(0.10f, 0.65f, 0.15f, 0.85f);
            GUI.Box(rect, GUIContent.none, _boxStyle);
            GUI.backgroundColor = previous;

            string status = _busy ? "ELEVATOR - BUSY" : "ELEVATOR - READY";
            GUI.Label(rect, $"{status}\nYou are on floor {_shownFloor}", _labelStyle);
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;

            _boxStyle = new GUIStyle(GUI.skin.box);

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
            };
            _labelStyle.normal.textColor = Color.white;

            _stylesReady = true;
        }

        private void OnDestroy() => LocalFloorState.RestoreAll();
    }
}
