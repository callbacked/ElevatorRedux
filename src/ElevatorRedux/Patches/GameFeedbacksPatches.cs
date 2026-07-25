using System;
using HarmonyLib;
using UnityEngine.Events;

namespace ElevatorRedux.Patches
{
    // not an elevator fix. the game's self-heal for a missing gameFeedbacks has an inverted null
    // check so it never repairs, and caseopening ships without the component, so every finished
    // round threw before the win/loss events fired. do the fetch the game meant to do, and if
    // there is truly nothing still run the events
    [HarmonyPatch(typeof(GameBase), "UserCode_RpcEndGameFeedBacks__Double")]
    internal static class EndGameFeedbacksRepair
    {
        private static readonly AccessTools.FieldRef<GameBase, CasinoGameFeedbacks> FeedbacksRef =
            AccessTools.FieldRefAccess<GameBase, CasinoGameFeedbacks>("gameFeedbacks");

        private static readonly AccessTools.FieldRef<GameBase, UnityEvent> ProfitRef =
            AccessTools.FieldRefAccess<GameBase, UnityEvent>("onProfitEvent");

        private static readonly AccessTools.FieldRef<GameBase, UnityEvent> LossRef =
            AccessTools.FieldRefAccess<GameBase, UnityEvent>("onLossEvent");

        private static readonly AccessTools.FieldRef<GameBase, UnityEvent> TieRef =
            AccessTools.FieldRefAccess<GameBase, UnityEvent>("onTieEvent");

        private static bool _warned;

        private static bool Prefix(GameBase __instance, double multiplier)
        {
            if (!ModConfig.RepairMissingGameFeedbacks.Value) return true;
            if (__instance == null) return true;

            var feedbacks = FeedbacksRef(__instance);

            if (feedbacks == null)
            {
                // unity == not ??, destroyed components are fake-null
                var found = __instance.GetComponent<CasinoGameFeedbacks>();
                if (found == null) found = __instance.GetComponentInChildren<CasinoGameFeedbacks>(true);

                if (found != null)
                {
                    feedbacks = found;
                    FeedbacksRef(__instance) = found;
                }
            }

            if (feedbacks != null)
            {
                return true;
            }

            if (!_warned)
            {
                _warned = true;
                Log.Warn(
                    $"'{__instance.name}' has no CasinoGameFeedbacks component, so its end-of-round " +
                    "feedback cannot play. This is a bug in a custom machine mod, not in ElevatorRedux. " +
                    "Running the round's win/loss events without it - they were being skipped entirely " +
                    "before, because the game threw before reaching them. Reported once per session.");
            }

            try
            {
                if (multiplier > 1.0) ProfitRef(__instance)?.Invoke();
                else if (multiplier < 1.0) LossRef(__instance)?.Invoke();
                else TieRef(__instance)?.Invoke();
            }
            catch (Exception e)
            {
                Log.Warn($"End-of-round event on '{__instance.name}' threw: {e.Message}");
            }

            return false;
        }
    }
}
