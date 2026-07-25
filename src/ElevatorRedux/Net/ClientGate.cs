using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ElevatorRedux.Net
{
    // what the host does about players without the mod. they cant be sent floor updates and
    // vanilla's floor rpc still moves their world when they stay behind, so there is no version
    // of quietly coexisting. kick, or vanilla travel for everyone while they are here
    internal static class ClientGate
    {
        private static readonly HashSet<int> Modded = new HashSet<int>();

        private static readonly Dictionary<int, float> FirstSeen = new Dictionary<int, float>();

        private static readonly HashSet<int> Reported = new HashSet<int>();

        private const float AnnounceGrace = 15f;

        public static bool PartialTravelAllowed { get; private set; } = true;

        public static bool IsModded(int connectionId) => Modded.Contains(connectionId);

        public static void MarkModded(NetworkConnectionToClient conn)
        {
            if (conn == null) return;
            if (!Modded.Add(conn.connectionId)) return;

            Reported.Remove(conn.connectionId);
            Log.Debug($"Connection {conn.connectionId} has ElevatorRedux.");
            FloorTracker.SendSnapshotTo(conn);
            Reevaluate();
        }

        public static void Forget(int connectionId)
        {
            Modded.Remove(connectionId);
            FirstSeen.Remove(connectionId);
            Reported.Remove(connectionId);
            Reevaluate();
        }

        // a mid-session policy change must re-judge everyone: a connection already in Reported is
        // never re-run through the verdict switch, but Reevaluate reads the policy live, so
        // flipping VanillaFallback -> Kick would re-enable split travel with the unmodded client
        // still connected. clearing Reported makes the next Tick re-verdict under the new policy
        public static void OnPolicyChanged() => Reported.Clear();

        public static void Tick()
        {
            if (!NetworkServer.active) return;

            PruneDeadConnections();

            var policy = ModConfig.UnmoddedClients.Value;
            float now = Time.unscaledTime;
            List<NetworkConnectionToClient> toKick = null;

            foreach (var conn in NetworkServer.connections.Values)
            {
                if (conn == null || IsHost(conn)) continue;
                if (Modded.Contains(conn.connectionId)) continue;

                if (!FirstSeen.TryGetValue(conn.connectionId, out var seen))
                {
                    FirstSeen[conn.connectionId] = now;
                    continue;
                }

                if (now - seen < AnnounceGrace) continue;

                if (!Reported.Add(conn.connectionId)) continue;

                switch (policy)
                {
                    case ModConfig.UnmoddedClientPolicy.Kick:
                        Log.Warn($"Disconnecting connection {conn.connectionId}: no ElevatorRedux. " +
                                 "Everyone in the lobby needs it. Set UnmoddedClients to " +
                                 "VanillaFallback to let them stay with the elevator behaving like " +
                                 "the base game instead.");
                        (toKick ?? (toKick = new List<NetworkConnectionToClient>())).Add(conn);
                        break;

                    case ModConfig.UnmoddedClientPolicy.VanillaFallback:
                        Log.Warn($"Connection {conn.connectionId} does not have ElevatorRedux. " +
                                 "The elevator will behave like the base game until they leave.");
                        break;

                    default:
                        Log.Warn($"Connection {conn.connectionId} does not have ElevatorRedux and " +
                                 "will get a broken view of any split floors. This is what " +
                                 "UnmoddedClients = Ignore means.");
                        break;
                }
            }

            Reevaluate();

            if (toKick == null) return;
            foreach (var conn in toKick)
            {
                Forget(conn.connectionId);
                conn.Disconnect();
            }
        }

        // only counts clients past the grace so a modded client mid-handshake never trips it
        private static void Reevaluate()
        {
            if (ModConfig.UnmoddedClients.Value != ModConfig.UnmoddedClientPolicy.VanillaFallback)
            {
                PartialTravelAllowed = true;
                return;
            }

            bool anyUnmodded = false;
            foreach (var conn in NetworkServer.connections.Values)
            {
                if (conn == null || IsHost(conn)) continue;
                if (Modded.Contains(conn.connectionId)) continue;
                if (!Reported.Contains(conn.connectionId)) continue;
                anyUnmodded = true;
                break;
            }

            if (PartialTravelAllowed == !anyUnmodded) return;

            PartialTravelAllowed = !anyUnmodded;
            Log.Info(PartialTravelAllowed
                ? "Everyone has ElevatorRedux - partial elevator travel enabled."
                : "Someone in the lobby is missing ElevatorRedux - falling back to vanilla travel.");
        }

        // mirror recycles connection ids, dont let a new player inherit an old verdict
        private static void PruneDeadConnections()
        {
            if (Modded.Count == 0 && FirstSeen.Count == 0 && Reported.Count == 0) return;

            var live = NetworkServer.connections;
            Prune(Modded, live);
            Prune(Reported, live);

            List<int> gone = null;
            foreach (var id in FirstSeen.Keys)
            {
                if (!live.ContainsKey(id)) (gone ?? (gone = new List<int>())).Add(id);
            }

            if (gone == null) return;
            foreach (var id in gone) FirstSeen.Remove(id);
        }

        private static void Prune(HashSet<int> set, Dictionary<int, NetworkConnectionToClient> live)
        {
            if (set.Count == 0) return;

            List<int> gone = null;
            foreach (var id in set)
            {
                if (!live.ContainsKey(id)) (gone ?? (gone = new List<int>())).Add(id);
            }

            if (gone == null) return;
            foreach (var id in gone) set.Remove(id);
        }

        internal static bool IsHost(NetworkConnectionToClient conn) => conn is LocalConnectionToClient;

        public static void Reset()
        {
            Modded.Clear();
            FirstSeen.Clear();
            Reported.Clear();
            PartialTravelAllowed = true;
        }
    }
}
