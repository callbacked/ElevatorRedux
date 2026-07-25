using System.Collections.Generic;
using ElevatorRedux.Net;
using Extensions;
using Mirror;

namespace ElevatorRedux
{
    // who is on which floor. server authoritative, full snapshot on every change so ordering
    // can never matter
    internal static class FloorTracker
    {
        private static readonly Dictionary<uint, int> FloorByNetId = new Dictionary<uint, int>();

        private static readonly HashSet<int> InhabitedScratch = new HashSet<int>();

        private static bool _hasSnapshot;

        public static int CarFloor { get; set; }

        // what to believe before any snapshot lands, the index off the game's own floor rpc
        public static int FallbackFloor { get; set; }

        public static int LocalFloor
        {
            get
            {
                var local = NetworkClient.localPlayer;
                if (local == null) return FallbackFloor;
                return FloorByNetId.TryGetValue(local.netId, out var floor) ? floor : FallbackFloor;
            }
        }

        public static int FloorOf(uint netId)
            => FloorByNetId.TryGetValue(netId, out var floor) ? floor : 0;

        public static bool TryGetFloor(uint netId, out int floor)
            => FloorByNetId.TryGetValue(netId, out floor);

        public static void SetFloorServer(uint netId, int floor) => FloorByNetId[netId] = floor;

        public static HashSet<int> InhabitedFloors()
        {
            InhabitedScratch.Clear();

            var localManager = MonoSingleton<LocalManager>.Instance;
            if (localManager?.players == null)
            {
                InhabitedScratch.Add(LocalFloor);
                return InhabitedScratch;
            }

            foreach (var player in localManager.players)
            {
                if (player?.identity == null) continue;
                InhabitedScratch.Add(FloorOf(player.identity.netId));
            }

            if (InhabitedScratch.Count == 0) InhabitedScratch.Add(LocalFloor);
            return InhabitedScratch;
        }

        public static void BroadcastServer()
        {
            if (!NetworkServer.active) return;

            PruneServer();
            var message = BuildSnapshot();

            // not SendToAll, mirror kicks peers that receive a message id they have no handler for
            int sent = 0;
            foreach (var conn in NetworkServer.connections.Values)
            {
                if (conn == null) continue;
                if (!ClientGate.IsModded(conn.connectionId) && !ClientGate.IsHost(conn)) continue;
                conn.Send(message);
                sent++;
            }

            Log.Debug($"Sent floor map for {FloorByNetId.Count} player(s) to {sent} peer(s).");
        }

        public static void SendSnapshotTo(NetworkConnectionToClient conn)
        {
            if (!NetworkServer.active || conn == null) return;
            PruneServer();
            conn.Send(BuildSnapshot());
        }

        private static FloorSyncMsg BuildSnapshot()
        {
            int count = FloorByNetId.Count;
            var ids = new uint[count];
            var floors = new int[count];

            int i = 0;
            foreach (var kvp in FloorByNetId)
            {
                ids[i] = kvp.Key;
                floors[i] = kvp.Value;
                i++;
            }

            return new FloorSyncMsg { netIds = ids, floors = floors };
        }

        // mirror recycles netIds, stale entries could read as a live player's floor
        private static void PruneServer()
        {
            var localManager = MonoSingleton<LocalManager>.Instance;
            if (localManager?.players == null) return;

            var live = new HashSet<uint>();
            foreach (var player in localManager.players)
            {
                if (player?.identity != null) live.Add(player.identity.netId);
            }

            if (live.Count == 0) return;

            List<uint> stale = null;
            foreach (var key in FloorByNetId.Keys)
            {
                if (!live.Contains(key)) (stale ?? (stale = new List<uint>())).Add(key);
            }

            if (stale == null) return;
            foreach (var key in stale) FloorByNetId.Remove(key);
            Log.Debug($"Pruned {stale.Count} disconnected player(s) from the floor map.");
        }

        public static void ApplySnapshot(FloorSyncMsg msg)
        {
            if (msg.netIds == null || msg.floors == null) return;

            // host gets its own broadcast via the local connection, skip it
            if (NetworkServer.active) return;

            FloorByNetId.Clear();
            int count = System.Math.Min(msg.netIds.Length, msg.floors.Length);
            for (int i = 0; i < count; i++) FloorByNetId[msg.netIds[i]] = msg.floors[i];
            _hasSnapshot = true;
        }

        // clients cant trust the map for other players until the first snapshot lands
        public static bool HasSnapshot => NetworkServer.active || _hasSnapshot;

        public static void Reset()
        {
            FloorByNetId.Clear();
            InhabitedScratch.Clear();
            ClientGate.Reset();
            CarFloor = 0;
            FallbackFloor = 0;
            _hasSnapshot = false;
        }
    }
}
