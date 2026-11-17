namespace Nago.Monsters;

/// <summary>怪物的运行状态；区域切换等待独立于追击状态，便于后续接入跨区域追踪。</summary>
public enum MonsterState
{
    Idle,
    Patrolling,
    Chasing,
    TransitionToPortal,
    TransitionWaiting,
    SearchingHidingSpot,
    HiddenTargetLost,
}

/// <summary>巡逻点的选择方式；路线由场景中的 MonsterPatrolMarker 节点决定。</summary>
public enum MonsterPatrolMode
{
    OrderedLoop,
    OrderedPingPong,
    Random,
}
