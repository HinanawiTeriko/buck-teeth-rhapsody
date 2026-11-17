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
    private readonly Dictionary<MonsterController, MonsterController.DisengagedEventHandler> _monsterDisengageHandlers = [];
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
        BindMonsterSignals();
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

    internal void EnterAtCabinet(WorldAreaBase area, HidingSpot cabinet) => Activate(area, cabinet.InteractionPosition);

    /// <summary>只验证目标区域和到达点存在，不改变输入模式或世界状态。</summary>
    public bool HasDestination(string areaId, string spawnId) =>
        _areas.TryGetValue(areaId, out WorldAreaBase? area) && area.TryGetSpawn(spawnId, out _);

    /// <summary>前往指定落点；玩家站在通往该落点的门口时，该门可作为怪物追击的路径。</summary>
    public Task<bool> TravelAsync(string areaId, string spawnId, CancellationToken cancellationToken = default)
    {
        PortalInteractable? sourcePortal = CurrentArea?.GetInteractables().OfType<PortalInteractable>()
            .Where(portal => portal.InteractionEnabled && portal.TargetAreaId == areaId
                && portal.TargetSpawnId == spawnId && IsPlayerAtPortal(portal))
            .MinBy(portal => portal.InteractionPosition.DistanceSquaredTo(Player.GlobalPosition));
        return TravelAsync(areaId, spawnId, sourcePortal, cancellationToken);
    }

    /// <summary>保留玩家实际使用的门，支持同一区域内有多扇门通往同一落点。</summary>
    internal Task<bool> TravelThroughPortalAsync(PortalInteractable portal, CancellationToken cancellationToken) =>
        TravelAsync(portal.TargetAreaId, portal.TargetSpawnId, IsPlayerAtPortal(portal) ? portal : null,
            cancellationToken);

    private bool IsPlayerAtPortal(PortalInteractable portal) =>
        Player.GlobalPosition.DistanceTo(portal.InteractionPosition) <= portal.InteractionRadius;

    private async Task<bool> TravelAsync(string areaId, string spawnId, PortalInteractable? sourcePortal,
        CancellationToken cancellationToken)
    {
        if (!_areas.TryGetValue(areaId, out WorldAreaBase? destination)
            || !destination.TryGetSpawn(spawnId, out Vector2 destinationSpawn)
            || !_state.TryAcquire(GameplayMode.Transition, out IDisposable? lease)) return false;

        using (lease)
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            SceneTree tree = GetTree();
            bool wasPaused = tree.Paused;
            _interactions.ClearFocus();
            try
            {
                // 遮罩播放期间冻结玩家和怪物。追击的走门和倒计时随探索一起恢复。
                tree.Paused = true;
                await _transition.FadeToAsync(1, linked.Token);
                linked.Token.ThrowIfCancellationRequested();
                UpdateMonsterPursuit(destination, spawnId, sourcePortal);
                Activate(destination, destinationSpawn);
                // 区域碰撞通过 SetDeferred 修改；等待物理帧再恢复探索。
                await ToSignal(tree, SceneTree.SignalName.PhysicsFrame);
                linked.Token.ThrowIfCancellationRequested();
                await _transition.FadeToAsync(0, linked.Token);
                return true;
            }
            finally
            {
                // 玩家切区前取消时保持原追击，切区后取消时保留已激活的区域及对应追击。
                _transition.Clear();
                tree.Paused = wasPaused;
            }
        }
    }

    private void UpdateMonsterPursuit(WorldAreaBase destination, string spawnId, PortalInteractable? sourcePortal)
    {
        if (CurrentArea == null || CurrentArea == destination) return;
        PortalInteractable? arrivalPortal = destination.GetInteractables().OfType<PortalInteractable>()
            .FirstOrDefault(portal => portal.ArrivalId == spawnId);

        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
        {
            if (node is not MonsterController monster || monster.Target != Player) continue;
            if (monster.IsPursuitPortalTransitionPending)
            {
                // 玩家可能在怪物抵达前折返或继续切区，旧的追击入口此时已失效。
                monster.CancelPortalPursuit(destination.AreaId);
                continue;
            }
            if (monster.State != MonsterState.Chasing || monster.CurrentAreaId != CurrentArea.AreaId) continue;
            if (sourcePortal is not { AllowsMonsterTravel: true } || arrivalPortal is not { AllowsMonsterTravel: true }
                || !IsMonsterOnScreen(monster)
                || !monster.BeginPortalTransition(sourcePortal.InteractionPosition, arrivalPortal.InteractionPosition,
                    destination.AreaId))
                monster.Disengage();
        }
    }

    private bool IsMonsterOnScreen(MonsterController monster)
    {
        if (!monster.IsVisibleInTree()) return false;
        Vector2 screenPosition = monster.GetGlobalTransformWithCanvas() * Vector2.Zero;
        if (GetViewport().GetVisibleRect().Grow(64).HasPoint(screenPosition)) return true;

        // 门交互可能发生在镜头刚完成跟随的帧；用当前玩家镜头的世界范围补一次判断，
        // 避免把同屏近处的怪物误判成屏幕外而丢失追击。
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        float zoom = Mathf.Max(0.1f, Player.Camera.Zoom.X);
        float worldRadius = viewportSize.Length() / zoom * 0.5f + 128f;
        return monster.GlobalPosition.DistanceTo(Player.GlobalPosition) <= worldRadius;
    }

    private void BindMonsterSignals()
    {
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
        {
            if (node is not MonsterController monster || _monsterDisengageHandlers.ContainsKey(monster)) continue;
            MonsterController.DisengagedEventHandler handler = () => OnMonsterDisengaged(monster);
            _monsterDisengageHandlers[monster] = handler;
            monster.Disengaged += handler;
        }
    }

    /// <summary>房间内丢失仇恨后停顿一秒，经有效出口回到走廊并恢复巡逻。</summary>
    private void OnMonsterDisengaged(MonsterController monster)
    {
        if (monster.IsPortalTransitionPending) return;
        if (!_areas.TryGetValue(monster.CurrentAreaId, out WorldAreaBase? current) || current is not RoomArea room) return;
        PortalInteractable? exit = room.GetInteractables().OfType<PortalInteractable>()
            .FirstOrDefault(portal => portal.InteractionEnabled && portal.AllowsMonsterTravel
                && _areas.TryGetValue(portal.TargetAreaId, out WorldAreaBase? target)
                && target is CorridorArea);
        if (exit == null || !_areas.TryGetValue(exit.TargetAreaId, out WorldAreaBase? corridor)
            || !corridor.TryGetSpawn(exit.TargetSpawnId, out Vector2 arrival)) return;
        monster.BeginPortalTransition(exit.InteractionPosition, arrival, corridor.AreaId,
            resumePatrol: true, delayOverride: 1f);
    }

    /// <summary>将跨区域巡逻标记接入区域图，逐段走门/楼梯，不允许世界直线跨楼层。</summary>
    public bool TryBeginMonsterPatrolTransition(MonsterController monster, MonsterPatrolMarker marker)
    {
        string markerAreaId = ResolveMarkerAreaId(marker);
        if (string.IsNullOrWhiteSpace(markerAreaId) || markerAreaId == monster.CurrentAreaId) return false;
        if (!TryGetPortalStep(monster.CurrentAreaId, markerAreaId, out PortalInteractable? source,
                out WorldAreaBase? nextArea) || source == null || nextArea == null) return false;
        if (!nextArea.TryGetSpawn(source.TargetSpawnId, out Vector2 arrival)) return false;
        return monster.BeginPortalTransition(source.InteractionPosition, arrival, nextArea.AreaId,
            resumePatrol: true, keepPatrolTarget: true);
    }

    internal string ResolveMarkerAreaId(MonsterPatrolMarker marker)
    {
        if (!string.IsNullOrWhiteSpace(marker.AreaId)) return marker.AreaId.Trim();
        for (Node? parent = marker.GetParent(); parent != null; parent = parent.GetParent())
            if (parent is WorldAreaBase authoredArea) return authoredArea.AreaId;
        // 房间布局与走廊在世界坐标中重叠。全局标记只按位置推断楼层走廊；
        // 室内标记通过父区域或显式 AreaId 指定，避免靠近房门就误走入房间。
        CorridorArea? corridor = _areas.Values.OfType<CorridorArea>()
            .FirstOrDefault(area => area.WorldBounds.HasPoint(marker.GlobalPosition));
        return corridor?.AreaId ?? "";
    }

    private bool TryGetPortalStep(string startAreaId, string goalAreaId,
        out PortalInteractable? sourcePortal, out WorldAreaBase? nextArea)
    {
        sourcePortal = null;
        nextArea = null;
        if (string.IsNullOrWhiteSpace(startAreaId) || !_areas.ContainsKey(startAreaId) || startAreaId == goalAreaId) return false;
        var previous = new Dictionary<string, (string AreaId, PortalInteractable Portal)> { [startAreaId] = ("", null!) };
        var pending = new Queue<string>();
        pending.Enqueue(startAreaId);
        while (pending.Count > 0)
        {
            string areaId = pending.Dequeue();
            foreach (PortalInteractable portal in _areas[areaId].GetInteractables().OfType<PortalInteractable>())
            {
                if (!portal.InteractionEnabled || !portal.AllowsMonsterTravel || !_areas.ContainsKey(portal.TargetAreaId)
                    || !_areas[portal.TargetAreaId].TryGetSpawn(portal.TargetSpawnId, out _)
                    || previous.ContainsKey(portal.TargetAreaId)) continue;
                previous[portal.TargetAreaId] = (areaId, portal);
                if (portal.TargetAreaId == goalAreaId)
                {
                    string cursor = goalAreaId;
                    while (previous[cursor].AreaId != startAreaId) cursor = previous[cursor].AreaId;
                    sourcePortal = previous[cursor].Portal;
                    nextArea = _areas[cursor];
                    return true;
                }
                pending.Enqueue(portal.TargetAreaId);
            }
        }
        return false;
    }

    /// <summary>按固定顺序激活目标；保持区域对象与其道具、剧情交互状态不变。</summary>
    private void Activate(WorldAreaBase area, Vector2 spawn)
    {
        if (CurrentArea != null) CurrentArea.SetActive(false);
        CurrentArea = area;
        if (area is RoomArea room) ConfigureRoomForeground(room);
        CurrentArea.SetActive(true);
        Player.EnterArea(area, spawn);
        UpdateMonsterAreaContexts(area.AreaId);
        // 清除旧区域焦点并登记新区域交互物，防止离开房间后还选中之前的物品。
        _interactions.SetArea(area);
        EmitSignal(SignalName.AreaChanged, area.AreaId, area.FloorIndex, area.DisplayName);
    }

    private void UpdateMonsterAreaContexts(string areaId)
    {
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
        {
            if (node is not MonsterController monster || !GodotObject.IsInstanceValid(monster)) continue;
            if (string.IsNullOrWhiteSpace(monster.CurrentAreaId)) monster.SetAreaContext(areaId);
            monster.SetTargetAreaContext(areaId);
        }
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
