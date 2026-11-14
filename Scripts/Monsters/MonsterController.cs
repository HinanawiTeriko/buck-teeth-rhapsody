using Godot;
using Nago.Actors;
using Nago.World;

namespace Nago.Monsters;

/// <summary>
/// 可集成到世界场景的基础怪物控制器。
/// 巡逻标记从 SceneTree 的 MonsterPatrolMarker 类型组动态发现，追击和脱战距离、速度、
/// 区域切换延迟均由 Inspector 配置。WorldController 会把房间门和楼梯统一接成“走到源入口→目标入口进入”的追击流程。
/// </summary>
[GlobalClass]
public partial class MonsterController : CharacterBody2D
{
    public const string GroupName = "monsters";

    [Signal] public delegate void StateChangedEventHandler(int state);
    /// <summary>怪物抵达目标入口时发出。</summary>
    [Signal] public delegate void TransitionFollowRequestedEventHandler();
    [Signal] public delegate void DisengagedEventHandler();

    /// <summary>巡逻速度；默认低于玩家的 420 像素／秒。</summary>
    [Export] public float PatrolSpeed { get; set; } = 160f;
    /// <summary>追击速度；默认仍低于玩家速度，具体值可在 Inspector 调整。</summary>
    [Export] public float ChaseSpeed { get; set; } = 280f;
    /// <summary>发现玩家的距离；后续技能或难度策略可覆盖 CanDetectTarget。</summary>
    [Export] public float AggroDistance { get; set; } = 700f;
    /// <summary>脱战距离；运行时至少比 AggroDistance 大 1 像素。</summary>
    [Export] public float DisengageDistance { get; set; } = 1050f;
    /// <summary>目标到达巡逻点的容差，避免浮点误差导致点位无法切换。</summary>
    [Export] public float MarkerArrivalDistance { get; set; } = 14f;
    /// <summary>区域切换时怪物仍在屏幕内，追上/进入前的等待时间。</summary>
    [Export] public float TransitionFollowDelay { get; set; } = 2f;
    /// <summary>技能或难度系统使用的索敌倍率；1 表示使用基础仇恨距离。</summary>
    [Export(PropertyHint.Range, "0.1,10,0.05")] public float DetectionDistanceMultiplier { get; set; } = 1f;
    /// <summary>可选的目标节点路径；为空时尝试按 player 组或 Player 节点自动发现。</summary>
    [Export] public NodePath TargetPath { get; set; } = new();
    /// <summary>出生区域 ID；为空时沿用世界服务提供的初始区域。</summary>
    [Export] public string InitialAreaId { get; set; } = "";
    /// <summary>为空时使用世界中所有已启用标记；填写后只消费同名路线。</summary>
    [Export] public string PatrolRouteId { get; set; } = "";
    /// <summary>巡逻点的顺序策略；点位由场景作者自由增删。</summary>
    [Export] public MonsterPatrolMode PatrolMode { get; set; } = MonsterPatrolMode.OrderedLoop;
    /// <summary>启动时没有标记也保留 Idle，待场景或代码调用 RefreshPatrolMarkers 后可恢复巡逻。</summary>
    [Export] public bool StartPatrolling { get; set; } = true;
    /// <summary>动画资源的待机键；后续可在 Monster.tscn 中替换 SpriteFrames。</summary>
    [Export] public StringName IdleAnimation { get; set; } = "idle";
    /// <summary>动画资源的移动键；后续可在 Monster.tscn 中替换 SpriteFrames。</summary>
    [Export] public StringName WalkAnimation { get; set; } = "walk";
    /// <summary>动画资源的奔跑键；后续可在 Monster.tscn 中替换 SpriteFrames。</summary>
    [Export] public StringName RunAnimation { get; set; } = "run";

    public MonsterState State { get; private set; } = MonsterState.Idle;
    public AnimatedSprite2D Sprite { get; private set; } = null!;
    public PlayerController? Target { get; private set; }
    public int PatrolMarkerCount => _markers.Count;
    public bool IsTransitionFollowPending => State == MonsterState.TransitionWaiting;
    /// <summary>是否仍在执行“走到源入口并进入目标区域”的转移流程。</summary>
    public bool IsPortalTransitionPending => State is MonsterState.TransitionToPortal or MonsterState.TransitionWaiting;
    internal bool IsPursuitPortalTransitionPending => IsPortalTransitionPending && !_transitionResumePatrol;
    /// <summary>怪物当前所在的 authored 区域；空值表示尚未由世界服务绑定。</summary>
    public string CurrentAreaId { get; private set; } = "";
    /// <summary>玩家当前所在区域，由 WorldController 在区域激活时更新。</summary>
    public string TargetAreaId { get; private set; } = "";
    /// <summary>三档技能等外部规则设置的强制锁定；开启时距离不会触发普通脱战。</summary>
    public bool IsForceLocked { get; private set; }

    private readonly List<MonsterPatrolMarker> _markers = [];
    private readonly RandomNumberGenerator _random = new();
    private int _markerIndex = -1;
    private int _patrolDirection = 1;
    private float _transitionRemaining;
    private Vector2 _transitionPortalPosition;
    private Vector2 _transitionArrivalPosition;
    private string _transitionDestinationAreaId = "";
    private bool _transitionResumePatrol;
    private bool _transitionKeepPatrolTarget;
    private CollisionShape2D? _collision;
    private WorldController? _world;

    public override void _Ready()
    {
        Sprite = GetNode<AnimatedSprite2D>("AnimatedSprite2D");
        _collision = GetNodeOrNull<CollisionShape2D>("CollisionShape2D");
        _random.Randomize();
        Target = ResolveTarget();
        SetAreaContext(InitialAreaId);
        _world = GetTree().Root.FindChild("World", true, false) as WorldController;
        CallDeferred(MethodName.RefreshPatrolMarkers);
        SetState(StartPatrolling ? MonsterState.Patrolling : MonsterState.Idle);
        PlayIdleAnimation();
    }

    public override void _EnterTree() => AddToGroup(GroupName);

    /// <summary>由技能或难度系统调整索敌范围，不改变怪物自身的基础 Inspector 配置。</summary>
    public void SetDetectionDistanceMultiplier(float multiplier) =>
        DetectionDistanceMultiplier = Mathf.Max(0.1f, multiplier);

    /// <summary>
    /// 将怪物放到目标周围的有效索敌边缘并立即锁定。
    /// 这是三档技能的集成入口；真正的传送时机仍由技能控制器决定。
    /// </summary>
    public bool ForceLockToTarget(bool useMaxDetectionDistance = true)
    {
        Target ??= ResolveTarget();
        if (Target == null || !GodotObject.IsInstanceValid(Target) || !Target.IsInsideTree()) return false;
        Vector2 offset = GlobalPosition - Target.GlobalPosition;
        Vector2 direction = offset.LengthSquared() > 0.001f ? offset.Normalized() : Vector2.Right;
        if (useMaxDetectionDistance)
            GlobalPosition = Target.GlobalPosition + direction * EffectiveAggroDistance;
        IsForceLocked = true;
        SetState(MonsterState.Chasing);
        return true;
    }

    public override void _PhysicsProcess(double delta)
    {
        float step = Mathf.Max(0, (float)delta);
        if (State == MonsterState.TransitionToPortal)
        {
            if (GlobalPosition.DistanceTo(_transitionPortalPosition) <= Mathf.Max(0, MarkerArrivalDistance))
            {
                Velocity = Vector2.Zero;
                PlayIdleAnimation();
                if (_transitionRemaining <= 0)
                {
                    CompletePortalTransition();
                }
                else
                {
                    SetState(MonsterState.TransitionWaiting);
                }
            }
            else
            {
                MoveTowards(_transitionPortalPosition, Mathf.Max(0, ChaseSpeed));
            }
            return;
        }

        if (State == MonsterState.TransitionWaiting)
        {
            Velocity = Vector2.Zero;
            _transitionRemaining -= step;
            PlayIdleAnimation();
            if (_transitionRemaining <= 0)
            {
                CompletePortalTransition();
            }
            return;
        }

        Target ??= ResolveTarget();
        if (Target != null && ShouldAcquireTarget(Target))
            SetState(MonsterState.Chasing);

        switch (State)
        {
            case MonsterState.Chasing:
                if (Target == null || ShouldDisengage(Target))
                {
                    Disengage();
                    break;
                }
                MoveTowards(Target.GlobalPosition, Mathf.Max(0, ChaseSpeed));
                break;
            case MonsterState.Patrolling:
                Patrol();
                break;
            default:
                Velocity = Vector2.Zero;
                PlayIdleAnimation();
                break;
        }
    }

    /// <summary>
    /// 重新扫描全场标记。区域场景进入树后会自动发现；运行时增删标记后也可由集成层显式调用。
    /// </summary>
    public void RefreshPatrolMarkers()
    {
        _markers.Clear();
        foreach (Node node in GetTree().GetNodesInGroup(MonsterPatrolMarker.GroupName))
        {
            if (node is not MonsterPatrolMarker marker || !GodotObject.IsInstanceValid(marker) || !marker.Enabled)
                continue;
            if (!string.IsNullOrWhiteSpace(PatrolRouteId) && marker.RouteId != PatrolRouteId)
                continue;
            _markers.Add(marker);
        }

        _markers.Sort(static (left, right) =>
        {
            int order = left.Order.CompareTo(right.Order);
            return order != 0 ? order : left.GetPath().ToString().CompareTo(right.GetPath().ToString(), StringComparison.Ordinal);
        });
        _markerIndex = _markers.Count == 0 ? -1 : Mathf.Clamp(_markerIndex, 0, _markers.Count - 1);
        if (_markers.Count > 0 && State == MonsterState.Idle && StartPatrolling)
            SetState(MonsterState.Patrolling);
    }

    /// <summary>取消已过期的追击路径；玩家折返时继续在当前区域追击。</summary>
    internal void CancelPortalPursuit(string playerAreaId)
    {
        if (!IsPursuitPortalTransitionPending || _transitionDestinationAreaId == playerAreaId) return;

        ClearPortalTransition();
        if (CurrentAreaId == playerAreaId) SetState(MonsterState.Chasing);
        else Disengage();
    }

    /// <summary>
    /// 让仍在追击的怪物沿当前区域走到本次使用的门或楼梯，再从目标入口进入。
    /// 房间门、楼梯和跨楼层入口共用这条流程；不会把怪物直接放到玩家附近。
    /// </summary>
    public bool BeginPortalTransition(Vector2 portalPosition, Vector2 arrivalPosition, string destinationAreaId,
        bool resumePatrol = false, bool keepPatrolTarget = false, float? delayOverride = null)
    {
        if ((!resumePatrol && State != MonsterState.Chasing) || (!resumePatrol && Target == null)) return false;
        _transitionPortalPosition = portalPosition;
        _transitionArrivalPosition = arrivalPosition;
        _transitionDestinationAreaId = destinationAreaId ?? "";
        _transitionResumePatrol = resumePatrol;
        _transitionKeepPatrolTarget = keepPatrolTarget;
        _transitionRemaining = Mathf.Max(0, delayOverride ?? TransitionFollowDelay);
        SetState(MonsterState.TransitionToPortal);
        return true;
    }

    private void CompletePortalTransition()
    {
        GlobalPosition = _transitionArrivalPosition;
        Velocity = Vector2.Zero;
        if (!string.IsNullOrWhiteSpace(_transitionDestinationAreaId))
            CurrentAreaId = _transitionDestinationAreaId;
        bool resumePatrol = _transitionResumePatrol;
        bool keepPatrolTarget = _transitionKeepPatrolTarget;
        ClearPortalTransition();
        // 进门后按新的区域与索敌范围重新确认仇恨。三档锁定沿用追击中的脱战规则。
        if (!resumePatrol)
        {
            if (Target != null && (IsForceLocked ? !ShouldDisengageFromTarget(Target) : CanDetectTarget(Target)))
                SetState(MonsterState.Chasing);
            else
                Disengage();
        }
        else if (keepPatrolTarget) SetState(MonsterState.Patrolling);
        else ResumePatrolFromNearestMarker();
        EmitSignal(SignalName.TransitionFollowRequested);
    }

    private void ClearPortalTransition()
    {
        _transitionDestinationAreaId = "";
        _transitionRemaining = 0;
        _transitionResumePatrol = false;
        _transitionKeepPatrolTarget = false;
    }

    /// <summary>显式指定目标，供 WorldController 或怪物管理器在场景集成时注入。</summary>
    public void SetTarget(PlayerController? target) => Target = target;

    /// <summary>设置怪物当前所属区域；区域转移完成前不会提前更新。</summary>
    public void SetAreaContext(string areaId)
    {
        if (!string.IsNullOrWhiteSpace(areaId)) CurrentAreaId = areaId.Trim();
    }

    /// <summary>更新玩家当前区域，用于阻止旧区域怪物仅凭全局距离重新索敌。</summary>
    public void SetTargetAreaContext(string areaId)
    {
        if (!string.IsNullOrWhiteSpace(areaId)) TargetAreaId = areaId.Trim();
    }

    /// <summary>立即清除锁定并回到巡逻；区域外停用时不销毁怪物实例。</summary>
    public void Disengage()
    {
        ClearPortalTransition();
        IsForceLocked = false;
        Velocity = Vector2.Zero;
        ResumePatrolFromNearestMarker();
        EmitSignal(SignalName.Disengaged);
    }

    /// <summary>解除外部强制锁定并恢复普通仇恨/脱战规则。</summary>
    public void ClearForceLock() => IsForceLocked = false;

    /// <summary>选择离当前位置最近的巡逻点，沿当前方向继续巡逻，允许跳过已经错过的点。</summary>
    public void ResumePatrolFromNearestMarker()
    {
        if (_markers.Count == 0 || !StartPatrolling)
        {
            SetState(MonsterState.Idle);
            return;
        }

        int nearest = 0;
        float distance = float.PositiveInfinity;
        for (int i = 0; i < _markers.Count; i++)
        {
            if (!GodotObject.IsInstanceValid(_markers[i]) || !_markers[i].Enabled) continue;
            float candidate = GlobalPosition.DistanceSquaredTo(_markers[i].GlobalPosition);
            if (candidate < distance)
            {
                nearest = i;
                distance = candidate;
            }
        }
        _markerIndex = nearest;
        SetState(MonsterState.Patrolling);
    }

    /// <summary>保留给不同怪物或技能覆盖的发现规则；基础实现只检查目标、躲藏和距离。</summary>
    protected virtual bool CanDetectTarget(PlayerController target)
    {
        if (!GodotObject.IsInstanceValid(target) || !target.IsInsideTree() || target.IsHidden) return false;
        if (!string.IsNullOrWhiteSpace(CurrentAreaId) && !string.IsNullOrWhiteSpace(TargetAreaId)
            && !string.Equals(CurrentAreaId, TargetAreaId, StringComparison.Ordinal)) return false;
        return GlobalPosition.DistanceTo(target.GlobalPosition) <= EffectiveAggroDistance;
    }

    /// <summary>保留给不同怪物或技能覆盖的脱战规则，默认脱战距离严格大于仇恨距离。</summary>
    protected virtual bool ShouldDisengageFromTarget(PlayerController target)
    {
        if (!GodotObject.IsInstanceValid(target) || !target.IsInsideTree() || target.IsHidden) return true;
        if (!string.IsNullOrWhiteSpace(CurrentAreaId) && !string.IsNullOrWhiteSpace(TargetAreaId)
            && !string.Equals(CurrentAreaId, TargetAreaId, StringComparison.Ordinal)) return true;
        if (IsForceLocked) return false;
        float distance = GlobalPosition.DistanceTo(target.GlobalPosition);
        return distance >= EffectiveDisengageDistance;
    }

    protected float EffectiveAggroDistance => Mathf.Max(0, AggroDistance) * Mathf.Max(0.1f, DetectionDistanceMultiplier);

    protected float EffectiveDisengageDistance => Mathf.Max(DisengageDistance, EffectiveAggroDistance + 1f);

    private bool ShouldAcquireTarget(PlayerController target) => State != MonsterState.Chasing && CanDetectTarget(target);

    private bool ShouldDisengage(PlayerController target) => ShouldDisengageFromTarget(target);

    private void Patrol()
    {
        if (_markers.Count == 0)
        {
            Velocity = Vector2.Zero;
            SetState(MonsterState.Idle);
            PlayIdleAnimation();
            return;
        }

        _markers.RemoveAll(marker => !GodotObject.IsInstanceValid(marker) || !marker.Enabled);
        if (_markers.Count == 0)
        {
            Velocity = Vector2.Zero;
            SetState(MonsterState.Idle);
            PlayIdleAnimation();
            return;
        }

        if (_markerIndex < 0 || _markerIndex >= _markers.Count) _markerIndex = 0;
        MonsterPatrolMarker marker = _markers[_markerIndex];
        _world ??= GetTree().Root.FindChild("World", true, false) as WorldController;
        if (_world != null && _world.TryBeginMonsterPatrolTransition(this, marker)) return;
        if (GlobalPosition.DistanceTo(marker.GlobalPosition) <= Mathf.Max(0, MarkerArrivalDistance))
        {
            AdvanceMarker();
            // 下一帧先解析新目标的区域，跨层时首步就朝源楼梯移动。
            return;
        }

        MoveTowards(marker.GlobalPosition, Mathf.Max(0, PatrolSpeed));
    }

    private void AdvanceMarker()
    {
        if (_markers.Count <= 1) return;
        switch (PatrolMode)
        {
            case MonsterPatrolMode.Random:
                _markerIndex = _random.RandiRange(0, _markers.Count - 1);
                break;
            case MonsterPatrolMode.OrderedPingPong:
                if (_markerIndex == 0) _patrolDirection = 1;
                else if (_markerIndex == _markers.Count - 1) _patrolDirection = -1;
                _markerIndex = Mathf.Clamp(_markerIndex + _patrolDirection, 0, _markers.Count - 1);
                break;
            default:
                _markerIndex = (_markerIndex + 1) % _markers.Count;
                break;
        }
    }

    private void MoveTowards(Vector2 destination, float speed)
    {
        Vector2 offset = destination - GlobalPosition;
        if (offset.LengthSquared() <= 0.0001f)
        {
            Velocity = Vector2.Zero;
            PlayIdleAnimation();
            return;
        }

        Velocity = offset.Normalized() * speed;
        MoveAndSlide();
        bool moving = Velocity.LengthSquared() > 0.01f;
        if (moving && Sprite != null)
        {
            Sprite.FlipH = Velocity.X > 0;
            PlayAnimation(RunAnimation);
        }
        else PlayIdleAnimation();
    }

    private void SetState(MonsterState state)
    {
        if (State == state) return;
        State = state;
        EmitSignal(SignalName.StateChanged, (int)State);
    }

    private PlayerController? ResolveTarget()
    {
        if (!TargetPath.IsEmpty)
            return GetNodeOrNull<PlayerController>(TargetPath);
        foreach (Node node in GetTree().GetNodesInGroup("player"))
            if (node is PlayerController player) return player;
        return GetTree().Root.FindChild("Player", true, false) as PlayerController;
    }

    private void PlayAnimation(StringName animation)
    {
        if (Sprite?.SpriteFrames == null || !Sprite.SpriteFrames.HasAnimation(animation)) return;
        if (Sprite.Animation != animation || !Sprite.IsPlaying()) Sprite.Play(animation);
    }

    private void PlayIdleAnimation()
    {
        if (Sprite?.SpriteFrames == null) return;
        if (Sprite.SpriteFrames.HasAnimation(IdleAnimation))
        {
            PlayAnimation(IdleAnimation);
            return;
        }
        Sprite.Stop();
    }
}
