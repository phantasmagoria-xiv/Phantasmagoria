using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Safety;

internal sealed class PlayContextReader(IClientState clientState, ICondition condition)
{
    public PlayContext Read() => new(
        IsLoggedIn: clientState.IsLoggedIn,
        IsChangingZone: condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51),
        IsInCombat: condition[ConditionFlag.InCombat],
        IsInDuty: condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95),
        IsWatchingCutscene: condition.Any(
            ConditionFlag.OccupiedInCutSceneEvent,
            ConditionFlag.WatchingCutscene,
            ConditionFlag.WatchingCutscene78),
        IsInPvP: clientState.IsPvP,
        IsInGPose: clientState.IsGPosing,
        IsArrangingHousing: condition[ConditionFlag.UsingHousingFunctions]);
}
