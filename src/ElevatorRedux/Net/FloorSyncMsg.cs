using Mirror;

namespace ElevatorRedux.Net
{
    // the one server -> client message, the full netId -> floor map on every change
    public struct FloorSyncMsg : NetworkMessage
    {
        public uint[] netIds;
        public int[] floors;
    }

    // client -> server "i have the mod". the server only sends snapshots to announced peers,
    // mirror disconnects anyone who receives a message id they have no handler for
    public struct HelloMsg : NetworkMessage
    {
        public int version;
    }

    internal static class FloorSyncSerializer
    {
        private const int MaxEntries = 512;

        private static bool _registered;

        // bepinex plugins dont go through mirror's il weaver, register serializers by hand
        public static void Register()
        {
            if (_registered) return;
            _registered = true;

            Writer<FloorSyncMsg>.write = (writer, msg) =>
            {
                int count = msg.netIds == null ? 0 : msg.netIds.Length;
                if (msg.floors == null || msg.floors.Length < count) count = 0;

                writer.WriteInt(count);
                for (int i = 0; i < count; i++)
                {
                    writer.WriteUInt(msg.netIds[i]);
                    writer.WriteInt(msg.floors[i]);
                }
            };

            Reader<FloorSyncMsg>.read = reader =>
            {
                int count = reader.ReadInt();
                if (count < 0 || count > MaxEntries)
                {
                    Log.Warn($"Ignoring FloorSyncMsg with implausible entry count {count}.");
                    return new FloorSyncMsg { netIds = new uint[0], floors = new int[0] };
                }

                var ids = new uint[count];
                var floors = new int[count];
                for (int i = 0; i < count; i++)
                {
                    ids[i] = reader.ReadUInt();
                    floors[i] = reader.ReadInt();
                }

                return new FloorSyncMsg { netIds = ids, floors = floors };
            };

            Writer<HelloMsg>.write = (writer, msg) => writer.WriteInt(msg.version);
            Reader<HelloMsg>.read = reader => new HelloMsg { version = reader.ReadInt() };
        }

        public const int ProtocolVersion = 1;
    }
}
