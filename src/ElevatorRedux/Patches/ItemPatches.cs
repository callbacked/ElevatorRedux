using System;
using HarmonyLib;

namespace ElevatorRedux.Patches
{
    // every trip the elevator disables all items outside the car, and ServerSetEnabled(false)
    // starts with ServerDrop(), so stay-behind players got their held stuff yanked. the guard
    // window is narrow (trip accepted -> item pass done) so other legit disables arent touched
    [HarmonyPatch(typeof(Item), nameof(Item.ServerSetEnabled))]
    internal static class ItemPatches
    {
        public static bool TripInProgress;

        private static bool Prefix(Item __instance, bool isEnabled)
        {
            if (!ModConfig.Enabled.Value) return true;
            if (!ModConfig.KeepHeldItemsOfStayingPlayers.Value) return true;
            if (!Net.ClientGate.PartialTravelAllowed) return true; // fallback trips are pure vanilla
            if (isEnabled) return true;
            if (!TripInProgress) return true;
            if (__instance == null) return true;

            try
            {
                var holder = __instance.NetworkHolder;
                if (holder == null) return true;

                var collider = ElevatorAccess.CheckCollider(ElevatorAccess.FindInstance());
                if (collider == null) return true;

                // holder in the car is travelling and vanilla wouldnt disable it anyway
                if (collider.bounds.Contains(holder.transform.position)) return true;

                Log.Debug($"Kept '{__instance.name}' held by a player staying behind.");
                return false;
            }
            catch (Exception e)
            {
                Log.Warn($"Item guard failed, deferring to vanilla: {e.Message}");
                return true;
            }
        }

        public static void Reset() => TripInProgress = false;
    }
}
