using Godot;
using Nago.Monsters;
using Nago.World;

namespace Nago.Audio;

/// <summary>音频与 BGM 共用同层水平距离。跨房间按楼层映射计算，尚未登场的怪物不参与。</summary>
internal static class MonsterProximity
{
    public static bool TryGetOffset(WorldController world, MonsterController monster, out float offset)
    {
        offset = 0;
        if (monster.IsAwaitingScriptedPursuit || !monster.IsInsideTree()
            || !world.Areas.TryGetValue(monster.CurrentAreaId, out WorldAreaBase? area)
            || area.FloorIndex != world.Location.Floor) return false;
        offset = area.ToFloorCoordinate(monster.GlobalPosition.X) - world.Location.HorizontalCoordinate;
        return true;
    }

    public static bool IsPursuing(WorldController world, MonsterController monster) => monster.Target == world.Player
        && (monster.State is MonsterState.Chasing or MonsterState.SearchingHidingSpot || monster.IsPursuitPortalTransitionPending);
}
