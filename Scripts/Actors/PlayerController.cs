using Godot;
using Nago.Core;
using Nago.World;

namespace Nago.Actors;

/// <summary>
/// 镜头初始取景策略：保持 WorldZoom、至少放大到区域宽度、或按宽高中较大倍率覆盖区域。
/// 三种策略之后仍会经过完整角色可见性的缩放上限约束。
/// </summary>
public enum RoomCameraFraming { KeepScale, FitWidth, CoverArea }

/// <summary>
/// 以脚底为位置锚点的横向角色控制器，负责位移、朝向、预置动画、躲藏状态与区域镜头。
/// AnimatedSprite2D 的帧资源、缩放和碰撞尺寸均在 Player.tscn 中保存，不在运行时生成长期节点。
/// </summary>
public partial class PlayerController : CharacterBody2D
{
    private const double SpecialIdleDelay = 2;
    private const float SprintSpeedMultiplier = 2;
    /// <summary>水平移动速度，单位为世界像素／秒，交给 MoveAndSlide 在物理帧内应用。</summary>
    [Export] public float MoveSpeed { get; set; } = 420f;
    /// <summary>SpriteFrames 中的待机动画键；尚未配置时，以行走动画的第 1 帧作为静止姿态。</summary>
    [Export] public StringName IdleAnimation { get; set; } = "idle";
    /// <summary>实际发生位移时播放的序列帧动画键，对应 SpriteFrames 中的 walk。</summary>
    [Export] public StringName WalkAnimation { get; set; } = "walk";
    /// <summary>按住冲刺键并实际移动时播放的动画键。</summary>
    [Export] public StringName RunAnimation { get; set; } = "run";
    /// <summary>持续静止两秒后播放一次的动画键；跑过后方可再次触发。</summary>
    [Export] public StringName SpecialIdleAnimation { get; set; } = "special_idle";
    /// <summary>进入区域或逻辑视口尺寸改变时使用的取景策略。</summary>
    [Export] public RoomCameraFraming CameraFraming { get; set; } = RoomCameraFraming.CoverArea;
    /// <summary>基础倍率参数，使用正数；CoverArea 模式将其乘在覆盖区域所需倍率上。</summary>
    [Export] public float WorldZoom { get; set; } = 1;
    /// <summary>镜头避裁切计算所用的站立高度包络；不用于修改精灵或碰撞尺寸。</summary>
    [Export] public float StandingHeight { get; set; } = 600;

    /// <summary>调试时免疫怪物索敌、强制锁定和接触死亡。</summary>
    [Export] public bool DebugInvincible { get; set; }

    private GameState? _state;
    private CollisionShape2D _collision = null!;
    private double _idleElapsed;
    private bool _specialIdlePlayed;
    /// <summary>场景中预置的序列帧精灵；动画帧、帧率和循环方式在 SpriteFrames 资源中编辑。</summary>
    public AnimatedSprite2D Sprite { get; private set; } = null!;
    /// <summary>随玩家移动的固定 Camera2D，区域边界由 ConfigureCamera 设置。</summary>
    public Camera2D Camera { get; private set; } = null!;
    /// <summary>躲藏状态；隐藏视觉、停用角色碰撞并禁止自由移动和目标聚焦。</summary>
    public bool IsHidden { get; private set; }
    /// <summary>依据实际水平位移判断，顶住墙体时即使有方向输入也不视为移动。</summary>
    public bool IsMoving { get; private set; }
    /// <summary>最近一次非零方向输入确定的朝向；停止时保留。</summary>
    public bool FacingRight { get; private set; } = true;
    private WorldAreaBase? _cameraArea;
    private Vector2 _lastViewportSize;
    private float _lastWalkY;

    /// <summary>缓存固定节点；素材默认朝右，初始姿态使用待机动画或行走动画的第 1 帧。</summary>
    public override void _Ready()
    {
        Sprite = GetNode<AnimatedSprite2D>("AnimatedSprite2D");
        _collision = GetNode<CollisionShape2D>("CollisionShape2D");
        Camera = GetNode<Camera2D>("Camera2D");
        FacingRight = true;
        Sprite.FlipH = false;
        PlayIdleAnimation();
    }

    /// <summary>由 GameRoot 绑定输入模式；未绑定前物理处理直接返回。</summary>
    public void Bind(GameState state) => _state = state;

    /// <summary>视口或地板高度变化时重新计算镜头，避免每帧重置平滑跟随。</summary>
    public override void _Process(double delta)
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        if (_cameraArea != null && (size != _lastViewportSize || !Mathf.IsEqualApprox(_cameraArea.WalkY, _lastWalkY)))
            ConfigureCamera(_cameraArea);
    }

    /// <summary>探索模式下读取水平轴并移动；任何独占流程或躲藏都会阻止自由操作。</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (_state == null) return;
        if (!_state.CanExplore || IsHidden)
        {
            Velocity = Vector2.Zero;
            IsMoving = false;
            _idleElapsed = 0;
            // 演出期间不抢回待机动画，动画轨道可能正在控制角色姿态或可视节点。
            if (_state.Mode != Contracts.GameplayMode.Cutscene) PlayIdleAnimation();
            return;
        }

        float direction = Input.GetAxis("move_left", "move_right");
        bool sprinting = Input.IsActionPressed("sprint");
        // 横向探索没有重力或跳跃，直接把脚底约束在当前地板。演出／躲藏分支不会执行此约束。
        AlignWithGround();
        Vector2 previous = GlobalPosition;
        // 速度本身不乘 delta：MoveAndSlide 已按当前物理帧的时间步长处理。
        float speed = sprinting ? MoveSpeed * SprintSpeedMultiplier : MoveSpeed;
        Velocity = new Vector2(direction * speed, 0);
        MoveAndSlide();
        // 消除物理安全间距引起的竖向恢复偏移；站立高度始终由地板上边缘给出。
        AlignWithGround();
        IsMoving = Mathf.Abs(GlobalPosition.X - previous.X) > 0.01f;
        UpdateFacing(direction);

        if (IsMoving)
        {
            _idleElapsed = 0;
            if (sprinting) _specialIdlePlayed = false;
            if (sprinting && PlayAnimation(RunAnimation)) return;
            if (!PlayAnimation(WalkAnimation)) Sprite.Pause();
        }
        else
        {
            UpdateIdleAnimation(delta);
        }
    }

    private void UpdateFacing(float horizontalDirection)
    {
        if (Mathf.IsZeroApprox(horizontalDirection)) return;
        FacingRight = horizontalDirection > 0;
        Sprite.FlipH = FacingRight;
    }

    /// <summary>演出开始时停在原地，从普通待机切入演出。</summary>
    internal void HoldIdleForCutscene()
    {
        Velocity = Vector2.Zero;
        IsMoving = false;
        _idleElapsed = 0;
        PlayIdleAnimation();
    }

    internal async Task WalkToForCutsceneAsync(Vector2 destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        float distance = GlobalPosition.DistanceTo(destination);
        if (distance < 0.01f) return;

        UpdateFacing(destination.X - GlobalPosition.X);
        PlayAnimation(WalkAnimation);
        Tween movement = CreateTween();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        movement.Finished += OnFinished;
        void OnFinished() => finished.TrySetResult();

        try
        {
            movement.TweenProperty(this, "global_position", destination, distance / Mathf.Max(1f, MoveSpeed));
            await finished.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            if (GodotObject.IsInstanceValid(movement)) movement.Kill();
            if (IsInsideTree()) HoldIdleForCutscene();
        }
    }

    /// <summary>传送到世界位置并清空移动状态；镜头边界由世界控制器随后单独配置。</summary>
    public void WarpTo(Vector2 position)
    {
        GlobalPosition = position;
        Velocity = Vector2.Zero;
        IsMoving = false;
        _idleElapsed = 0;
        PlayIdleAnimation();
    }

    /// <summary>切换区域时先绑定新地板，再设置落点与镜头，避免短暂套用上一房间的站立高度。</summary>
    public void EnterArea(WorldAreaBase area, Vector2 spawn)
    {
        _cameraArea = area;
        WarpTo(area.ProjectToGround(spawn));
        ConfigureCamera(area);
    }

    /// <summary>只改变世界 Y，保留横向坐标、精灵变换、碰撞尺寸以及当前动画。</summary>
    private void AlignWithGround()
    {
        if (_cameraArea != null) GlobalPosition = _cameraArea.ProjectToGround(GlobalPosition);
    }

    /// <summary>原地躲藏／现身接口，不切场景也不自动触发演出；物理形状延迟更新。</summary>
    public void SetHiddenState(bool hidden)
    {
        IsHidden = hidden;
        Sprite.Visible = !hidden;
        _collision.SetDeferred(CollisionShape2D.PropertyName.Disabled, hidden);
        Velocity = Vector2.Zero;
    }

    /// <summary>
    /// 根据区域边界和逻辑视口配置镜头。优先满足取景策略，再限制放大以容纳完整站立角色。
    /// 对过窄区域允许增加边界留白；不改玩家根节点或精灵的尺寸。
    /// </summary>
    public void ConfigureCamera(WorldAreaBase area)
    {
        _cameraArea = area;
        _lastViewportSize = GetViewport().GetVisibleRect().Size;
        _lastWalkY = area.WalkY;
        Rect2 bounds = area.WorldBounds;
        // visible_world_size = viewport_size / zoom，倍率越大，能看到的世界范围越小。
        float zoom = Mathf.Max(.1f, WorldZoom);
        if (CameraFraming == RoomCameraFraming.FitWidth)
            zoom = Mathf.Max(zoom, _lastViewportSize.X / bounds.Size.X);
        if (CameraFraming == RoomCameraFraming.CoverArea)
            zoom = Mathf.Max(_lastViewportSize.X / bounds.Size.X, _lastViewportSize.Y / bounds.Size.Y) * WorldZoom;
        // 为角色头顶、脚底各留 actorMargin 世界单位，避免小房间覆盖取景把 600px 身体裁掉。
        const float actorMargin = 40;
        zoom = Mathf.Min(zoom, _lastViewportSize.Y / (StandingHeight + actorMargin * 2));
        Camera.Zoom = Vector2.One * zoom;
        // 先沿用原图中行走线的纵向比例，再保证头和脚都在当前视口范围内。
        float walkScreenRatio = Mathf.Clamp(area.WalkY / area.Height, 0.1f, 0.9f);
        float minimumWalkRatio = (StandingHeight + actorMargin) * zoom / _lastViewportSize.Y;
        // 极限倍率下两者理论相等；Max 消除浮点误差，防止 Clamp 的下限大于上限。
        float maximumWalkRatio = Mathf.Max(minimumWalkRatio, 1 - actorMargin * zoom / _lastViewportSize.Y);
        walkScreenRatio = Mathf.Clamp(walkScreenRatio, minimumWalkRatio, maximumWalkRatio);
        // Camera2D 是玩家子节点；相对脚底的偏移决定玩家在屏幕里的纵向位置。
        Camera.Position = new Vector2(0, (0.5f - walkScreenRatio) * _lastViewportSize.Y / zoom);
        Vector2 padding = new(Mathf.Max(0, (_lastViewportSize.X / zoom - bounds.Size.X) / 2),
            Mathf.Max(0, (_lastViewportSize.Y / zoom - bounds.Size.Y) / 2));
        // 区域小于镜头可见世界范围时，对称外扩限制框，将窄房间放在画面中央。
        Camera.LimitLeft = Mathf.RoundToInt(bounds.Position.X - padding.X);
        Camera.LimitRight = Mathf.RoundToInt(bounds.End.X + padding.X);
        Camera.LimitTop = Mathf.RoundToInt(bounds.Position.Y - padding.Y);
        Camera.LimitBottom = Mathf.RoundToInt(bounds.End.Y + padding.Y);
        // 进入新区域时立即对齐，避免从旧房间拖着镜头平滑经过无关世界位置。
        Camera.ResetSmoothing();
        Camera.ForceUpdateScroll();
    }

    private void UpdateIdleAnimation(double delta)
    {
        if (_specialIdlePlayed && Sprite.Animation == SpecialIdleAnimation && Sprite.IsPlaying()) return;

        _idleElapsed += delta;
        if (!_specialIdlePlayed && _idleElapsed >= SpecialIdleDelay && HasFrames(SpecialIdleAnimation))
        {
            // 只修改当前精灵的资源副本。即使美术配置了循环，这次待机动作也只播放一轮。
            if (Sprite.SpriteFrames.GetAnimationLoopMode(SpecialIdleAnimation) != SpriteFrames.LoopMode.None)
            {
                var frames = (SpriteFrames)Sprite.SpriteFrames.Duplicate();
                frames.SetAnimationLoopMode(SpecialIdleAnimation, SpriteFrames.LoopMode.None);
                Sprite.SpriteFrames = frames;
            }
            _specialIdlePlayed = true;
            Sprite.Play(SpecialIdleAnimation);
            return;
        }

        PlayIdleAnimation();
    }

    private bool HasFrames(StringName animation) => Sprite.SpriteFrames != null
        && Sprite.SpriteFrames.HasAnimation(animation) && Sprite.SpriteFrames.GetFrameCount(animation) > 0;

    /// <summary>只在动画有可播放帧且需要切换／恢复时调用 Play。</summary>
    private bool PlayAnimation(StringName animation)
    {
        if (!HasFrames(animation)) return false;
        if (Sprite.Animation != animation || !Sprite.IsPlaying()) Sprite.Play(animation);
        return true;
    }

    /// <summary>播放预置 idle 序列并保留朝向；缺少待机资源时回退到行走序列的第 1 帧。</summary>
    private void PlayIdleAnimation()
    {
        if (PlayAnimation(IdleAnimation)) return;

        if (HasFrames(WalkAnimation)) Sprite.Animation = WalkAnimation;
        Sprite.Stop();
    }
}
