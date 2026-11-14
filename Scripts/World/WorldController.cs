using Godot;
using Nago.Actors;
using Nago.Contracts;
using Nago.Core;
using Nago.Interaction;
using Nago.Monsters;
using Nago.UI;

namespace Nago.World;

/// <summary>
/// 登记 World.tscn 内的所有预置区域，并调度同一个玩家在区域之间移动。
/// 房间切换是“显示／碰撞切换 + 玩家传送”，不更换 SceneTree 的主场景。
/// </summary>
public partial class WorldController : Node2D, IWorldService
{
    /// <summary>区域激活完毕后的通知；此时玩家位置、镜头和交互列表已经更新。</summary>
    [Signal] public delegate void AreaChangedEventHandler(string areaId, int floor, string displayName);
    /// <summary>启动时进入的区域，必须已经存在于 Floors 的预置节点树中。</summary>
    [Export] public string InitialAreaId { get; set; } = "corridor_1";
    /// <summary>初始入口或出生标记的标识。</summary>
    [Export] public string InitialSpawnId { get; set; } = "Initial";

    private readonly Dictionary<string, WorldAreaBase> _areas = [];
    private GameState _state = null!;
    private TransitionOverlay _transition = null!;
    private InteractionController _interactions = null!;
    private readonly List<MonsterController> _transitionMonsters = [];
    /// <summary>按唯一 AreaId 索引的区域，只读暴露给内容查询与验证工具。</summary>
    public IReadOnlyDictionary<string, WorldAreaBase> Areas => _areas;
    /// <summary>世界场景中预置的玩家，跨区域重复使用。</summary>
    public PlayerController Player { get; private set; } = null!;
    /// <summary>由 EnterInitialArea 或 TravelAsync 激活的当前区域。</summary>
    public WorldAreaBase CurrentArea { get; private set; } = null!;
    /// <summary>实时计算的位置快照；调用前必须已经进入初始区域。</summary>
    public WorldLocation Location => new(CurrentArea.AreaId, CurrentArea.FloorIndex,
        CurrentArea.ToFloorCoordinate(Player.GlobalPosition.X));

    /// <summary>登记 Floors/Floor*/区域节点，先停用所有区域，等待 GameRoot 完成依赖绑定。</summary>
    public override void _Ready()
    {
        Player = GetNode<PlayerController>("Player");
        foreach (Node floor in GetNode("Floors").GetChildren())
            foreach (Node child in floor.GetChildren())
                if (child is WorldAreaBase area)
                {
                    // 重复键会让门的目标产生歧义，作为场景配置错误立即报告。
                    if (!_areas.TryAdd(area.AreaId, area))
                        throw new InvalidOperationException($"Duplicate area id: {area.AreaId}");
                    area.SetActive(false);
                }
        // 所有区域都已登记，再根据房间前门的 TargetAreaId / TargetSpawnId 找到实际走廊门。
        foreach (RoomArea room in _areas.Values.OfType<RoomArea>()) ConfigureRoomForeground(room);
    }

    /// <summary>由 GameRoot 注入公共状态、切换遮罩及交互控制器。</summary>
    public void Bind(GameState state, TransitionOverlay transition, InteractionController interactions)
    {
        _state = state;
        _transition = transition;
        _interactions = interactions;
    }

    /// <summary>无需过场地进入起点；配置缺失时抛出异常，避免无活动区域却允许游玩。</summary>
    public void EnterInitialArea()
    {
        if (!_areas.TryGetValue(InitialAreaId, out WorldAreaBase? area) || !area.TryGetSpawn(InitialSpawnId, out Vector2 spawn))
            throw new InvalidOperationException("Initial area or spawn is missing from the authored world scene.");
        Activate(area, spawn);
    }

    /// <summary>只验证目标区域和到达点存在，不改变输入模式或世界状态。</summary>
    public bool HasDestination(string areaId, string spawnId) =>
        _areas.TryGetValue(areaId, out WorldAreaBase? area) && area.TryGetSpawn(spawnId, out _);

    /// <summary>
    /// 验证目标、占用输入、淡出、激活区域、等待物理刷新、淡入，最后归还输入。
    /// 取消不会回滚已经完成的区域激活，但 finally 会清除切换遮罩，using 会释放输入占用。
    /// </summary>
    public async Task<bool> TravelAsync(string areaId, string spawnId, CancellationToken cancellationToken = default)
    {
        if (!HasDestination(areaId, spawnId) || !_state.TryAcquire(GameplayMode.Transition, out IDisposable? lease)) return false;
        using (lease)
        // 外部请求取消或整个游戏退出，任一条件都能中断本次切换。
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            _interactions.ClearFocus();
            PrepareMonsterTransitions();
            bool completed = false;
            try
            {
                await _transition.FadeToAsync(1, linked.Token);
                WorldAreaBase destination = _areas[areaId];
                destination.TryGetSpawn(spawnId, out Vector2 spawn);
                Activate(destination, spawn);
                // 区域碰撞通过 SetDeferred 修改；等物理帧刷新后再恢复探索，避免旧重叠数据误选门。
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                linked.Token.ThrowIfCancellationRequested();
                ScheduleMonsterTransitions();
                await _transition.FadeToAsync(0, linked.Token);
                completed = true;
                return true;
            }
            finally
            {
                if (!completed) CancelPendingMonsterTransitions();
                // 无论完成、取消或异常，都不能留下全屏遮挡。
                _transition.Clear();
            }
        }
    }

    /// <summary>
    /// 在区域切换开始前按最终画布位置判断怪物是否仍在屏幕内。
    /// 只消费场景中已经存在的 MonsterController，不创建或移动任何正式内容节点。
    /// </summary>
    private void PrepareMonsterTransitions()
    {
        _transitionMonsters.Clear();
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
        {
            if (node is not MonsterController monster || !GodotObject.IsInstanceValid(monster)) continue;
            bool visible = IsMonsterOnScreen(monster);
            monster.NotifyAreaTransition(visible);
            if (visible && monster.IsTransitionFollowPending) _transitionMonsters.Add(monster);
        }
    }

    /// <summary>区域激活和物理刷新完成后开始各怪物自己的追入延迟。</summary>
    private void ScheduleMonsterTransitions()
    {
        foreach (MonsterController monster in _transitionMonsters.ToArray())
        {
            if (!GodotObject.IsInstanceValid(monster)) continue;
            float delay = Mathf.Max(0, monster.TransitionFollowDelay);
            if (delay <= 0)
            {
                monster.ForceLockToTarget(true);
                continue;
            }

            SceneTreeTimer timer = GetTree().CreateTimer(delay);
            timer.Timeout += () =>
            {
                if (GodotObject.IsInstanceValid(monster) && monster.IsTransitionFollowPending)
                    monster.ForceLockToTarget(true);
            };
        }
        _transitionMonsters.Clear();
    }

    /// <summary>切换取消或异常时恢复仍在等待的怪物，避免残留 TransitionWaiting 状态。</summary>
    private void CancelPendingMonsterTransitions()
    {
        foreach (MonsterController monster in _transitionMonsters.ToArray())
            if (GodotObject.IsInstanceValid(monster)) monster.NotifyAreaTransition(false);
        _transitionMonsters.Clear();
    }

    private bool IsMonsterOnScreen(MonsterController monster)
    {
        if (!monster.IsInsideTree()) return false;
        Vector2 screenPosition = monster.GetGlobalTransformWithCanvas() * Vector2.Zero;
        return GetViewport().GetVisibleRect().Grow(64).HasPoint(screenPosition);
    }

    /// <summary>按固定顺序激活目标；保持区域对象与其道具、剧情交互状态不变。</summary>
    private void Activate(WorldAreaBase area, Vector2 spawn)
    {
        if (CurrentArea != null) CurrentArea.SetActive(false);
        CurrentArea = area;
        if (area is RoomArea room) ConfigureRoomForeground(room);
        CurrentArea.SetActive(true);
        Player.EnterArea(area, spawn);
        // 清除旧区域焦点并登记新区域交互物，防止离开房间后还选中之前的物品。
        _interactions.SetArea(area);
        EmitSignal(SignalName.AreaChanged, area.AreaId, area.FloorIndex, area.DisplayName);
    }

    /// <summary>连接未确认时隐藏前景；补齐前门配置后，启动或再次进入房间会自动解析并启用。</summary>
    private void ConfigureRoomForeground(RoomArea room)
    {
        PortalInteractable? front = room.GetNodeOrNull<PortalInteractable>("Exits/FrontDoor");
        if (front != null && _areas.TryGetValue(front.TargetAreaId, out WorldAreaBase? source)
            && source is CorridorArea corridor && !string.IsNullOrWhiteSpace(front.TargetSpawnId))
        {
            PortalInteractable? door = corridor.GetInteractables().OfType<PortalInteractable>()
                .FirstOrDefault(portal => portal.ArrivalId == front.TargetSpawnId);
            if (door != null)
            {
                room.BindForeground(corridor, door, front);
                return;
            }
        }
        room.ClearForegroundBinding();
    }
}
