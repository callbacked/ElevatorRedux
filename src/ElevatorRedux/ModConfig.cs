using BepInEx.Configuration;

namespace ElevatorRedux
{
    internal static class ModConfig
    {
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<bool> ShowStatusDisplay;
        public static ConfigEntry<bool> KeepHeldItemsOfStayingPlayers;
        public static ConfigEntry<HiddenColliderMode> HiddenFloorColliders;
        public static ConfigEntry<bool> HideRemotePlayersOnOtherFloors;
        public static ConfigEntry<bool> LocalMusicFollowsLocalFloor;
        public static ConfigEntry<bool> RepairMissingGameFeedbacks;
        public static ConfigEntry<bool> FloorAwareGoHomeZone;
        public static ConfigEntry<bool> AnnounceToHost;
        public static ConfigEntry<UnmoddedClientPolicy> UnmoddedClients;
        public static ConfigEntry<bool> FixCaseOpeningLayers;
        public static ConfigEntry<bool> VerboseLogging;

        public enum UnmoddedClientPolicy
        {
            Kick,
            VanillaFallback,
            Ignore,
        }

        public enum HiddenColliderMode
        {
            Auto,
            ExemptLocalPlayer,
            DisableColliders,
            Never,
        }

        public static void Bind(ConfigFile cfg)
        {
            Enabled = cfg.Bind(
                "General", "Enabled", true,
                "Master switch. When false the elevator behaves exactly like vanilla.");

            ShowStatusDisplay = cfg.Bind(
                "General", "ShowStatusDisplay", true,
                "Show the READY / BUSY elevator indicator when you are near the elevator.");

            LocalMusicFollowsLocalFloor = cfg.Bind(
                "General", "LocalMusicFollowsLocalFloor", true,
                "Music playlist follows the floor YOU are on rather than wherever the elevator went.");

            KeepHeldItemsOfStayingPlayers = cfg.Bind(
                "Fixes", "KeepHeldItemsOfStayingPlayers", true,
                "Vanilla disables (and force-drops) every item outside the elevator on each trip. " +
                "With this on, items held by players who are staying behind are left alone.");

            HiddenFloorColliders = cfg.Bind(
                "Fixes", "HiddenFloorColliders", HiddenColliderMode.Auto,
                "What to do about colliders on a floor kept loaded for networking but hidden from you " +
                "(only ever happens on the host). Auto measures the floor layout and, if floors overlap, " +
                "exempts just your own body from them so the floor stays solid for the items and NPCs of " +
                "whoever is on it. DisableColliders is cheaper but drops that floor's items through the world.");

            HideRemotePlayersOnOtherFloors = cfg.Bind(
                "Fixes", "HideRemotePlayersOnOtherFloors", true,
                "Hide players who are on a different floor, and stop them colliding with you.");

            RepairMissingGameFeedbacks = cfg.Bind(
                "Compatibility", "RepairMissingGameFeedbacks", true,
                "Unrelated to the elevator: fixes the NullReferenceException storm from custom gambling " +
                "machines (CaseOpening) that have no CasinoGameFeedbacks component. The game tries to " +
                "self-heal this but its null check is inverted, so it never does. Also restores the " +
                "win/loss events those machines were losing, because the crash happened before they fired.");

            FloorAwareGoHomeZone = cfg.Bind(
                "Fixes", "FloorAwareGoHomeZone", false,
                "The end-of-run vehicle waits for EVERY player to stand in it, including anyone on " +
                "another floor. Turning this on makes it only wait for people on its own floor. Off " +
                "by default: a straggler can always call the elevator down, and letting the vehicle " +
                "leave without them ends the run for them too.");

            UnmoddedClients = cfg.Bind(
                "Compatibility", "UnmoddedClients", UnmoddedClientPolicy.Kick,
                "Host only: what to do when someone joins without ElevatorRedux. They cannot be " +
                "sent floor updates (Mirror drops clients that receive a message they cannot read), " +
                "and vanilla's floor RPC will move their world to the elevator's destination even " +
                "when they stayed behind - so they end up standing in the wrong floor. Kick turns " +
                "them away. VanillaFallback lets them stay and makes the elevator behave like the " +
                "base game for everyone until they leave. Ignore lets them stay and be broken.");

            AnnounceToHost = cfg.Bind(
                "Compatibility", "AnnounceToHost", true,
                "Tell the host you have the mod, so it knows it may send you floor updates. If the " +
                "host does NOT have the mod, Mirror will disconnect you for sending a message it " +
                "cannot read - turn this off to sit quietly in unmodded lobbies with vanilla " +
                "elevator behaviour. Has no effect when you are the host.");

            FixCaseOpeningLayers = cfg.Bind(
                "Compatibility", "FixCaseOpeningLayers", true,
                "CaseOpening gives each machine its own render layer by counting down from 31 and " +
                "wrapping, without checking whether a layer is already taken or is one the game uses " +
                "by name. Keeping more floors loaded makes a collision more likely, so this steers it " +
                "onto layers that are genuinely free. No effect if CaseOpening is not installed.");

            VerboseLogging = cfg.Bind(
                "Debug", "VerboseLogging", false,
                "Log every floor transition and visibility change. Useful when reporting a bug.");
        }
    }
}
