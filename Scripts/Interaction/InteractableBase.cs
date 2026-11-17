using Godot;
using Nago.Actors;
using Nago.Contracts;

namespace Nago.Interaction;

/// <summary>
/// 所有可交互场景的共同入口：集中检查条件、防止重入，并在业务成功后记录完成状态。
/// 派生类只需实现 PerformInteractionAsync；固定碰撞形状由场景编辑，基类不改门位或形状。
/// </summary>
[Tool]
public partial class InteractableBase : Area2D, IInteractable
{
    /// <summary>业务开始前发送，参数用于关联具体交互对象。</summary>
    [Signal] public delegate void InteractionStartedEventHandler(string interactionId);
    /// <summary>仅业务返回成功时发送；取消或返回 false 均不视为完成。</summary>
    [Signal] public delegate void InteractionCompletedEventHandler(string interactionId);
    /// <summary>交互对象标识，建议在同一世界中保持唯一，便于调试和事件关联。</summary>
    [Export] public string InteractionId { get; set; } = "";
    /// <summary>可选内容名称；当前探索画面不自动生成名称标签。</summary>
    [Export] public string DisplayName { get; set; } = "";
    /// <summary>提示数据接口，默认留空；当前没有探索提示 UI。</summary>
    [Export] public string PromptText { get; set; } = "";
    /// <summary>兼容旧配置的占位名称数据，不再写入或生成文字节点。</summary>
    [Export] public string PlaceholderLabel { get; set; } = "";
    /// <summary>内容总开关；待配置门连接可先禁用并保留编辑器内碰撞体。</summary>
    [Export] public bool InteractionEnabled { get; set; } = true;
    /// <summary>玩家脚底锚点到交互锚点的最大世界距离，同时还须满足 Area2D 重叠。</summary>
    [Export] public float InteractionRadius { get; set; } = 110;
    /// <summary>开启后，同一实例成功完成一次就不再可交互。</summary>
    [Export] public bool OneShot { get; set; }
    /// <summary>开始前必须已设置的剧情标记；留空表示不限制。</summary>
    [Export] public string RequiredFlag { get; set; } = "";
    /// <summary>开始前必须持有的道具 ID；这里只检查存在，不自动消耗。</summary>
    [Export] public string RequiredItemId { get; set; } = "";
    /// <summary>业务成功后设置为 true 的剧情标记；留空时忽略。</summary>
    [Export] public string CompletionFlag { get; set; } = "";
    /// <summary>是否显示场景中已有的 FocusOutline；默认关闭，不额外添加画面元素。</summary>
    [Export] public bool ShowFocusOutline { get; set; }
    /// <summary>每次交互结束后，同一物件暂时忽略 F 的秒数；提示显示为灰色。</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public double InteractionCooldownSeconds { get; set; } = 0.5;

    /// <summary>有 InteractionPrompt 节点时，显示提示并允许交互的最大水平距离。</summary>
    [Export(PropertyHint.Range, "1,1500,1,or_greater")] public float InteractionPromptDistance { get; set; } = 160f;

    /// <summary>距离判定使用的世界锚点；普通物品沿用节点位置，门／楼梯可随地板投影。</summary>
    public virtual Vector2 InteractionPosition => GlobalPosition;

    internal bool IsCompleted => _completed;
    internal void RestoreCompleted() => _completed = true;

    // _busy 防同一对象重入。
    private bool _busy;
    private bool _completed;
    private Line2D? _outline;
    private Sprite2D? _interactionPrompt;
    private ulong _cooldownUntil;
    private bool _promptAvailabilityProbe;
    private bool _focused;
    /// <summary>只作用于本物件，按实时时间计时，不冻结其他交互物。</summary>
    public bool IsCoolingDown => Time.GetTicksMsec() < _cooldownUntil;

    /// <summary>缓存可选描边，初始关闭焦点；可在编辑器中执行而不依赖游戏上下文。</summary>
    public override void _Ready()
    {
        _outline = GetNodeOrNull<Line2D>("FocusOutline");
        _interactionPrompt = GetNodeOrNull<Sprite2D>("InteractionPrompt");
        SetPromptVisible(false);
        SetFocused(false);
    }

    /// <summary>业务可用性检查；距离和物理重叠由 IsPlayerInRange 单独检查。</summary>
    public virtual bool CanInteract(InteractionContext context) =>
        InteractionEnabled && !_busy && (_promptAvailabilityProbe || !IsCoolingDown) && !(OneShot && _completed) && IsInsideTree() && IsVisibleInTree()
        && (string.IsNullOrEmpty(RequiredFlag) || context.State.HasFlag(RequiredFlag))
        && (string.IsNullOrEmpty(RequiredItemId) || context.Inventory.Contains(RequiredItemId));

    /// <summary>配置了 F 提示的物体按提示范围交互，其余沿用碰撞与距离规则。</summary>
    internal virtual bool IsPlayerInRange(InteractionContext context)
    {
        if (_interactionPrompt == null) return IsPlayerInCollisionRange(context.Player);
        Vector2 prompt = _interactionPrompt.GlobalPosition;
        return Mathf.Abs(context.Player.GlobalPosition.X - prompt.X) <= InteractionPromptDistance
            && context.Game.VisibilityMask.IsWorldPointInOpening("min", prompt);
    }

    internal virtual bool IsPlayerInCollisionRange(PlayerController player) => OverlapsBody(player)
        && InteractionPosition.DistanceSquaredTo(player.GlobalPosition) <= InteractionRadius * InteractionRadius;

    internal void SetPromptVisible(bool visible)
    {
        if (_interactionPrompt == null) return;
        _interactionPrompt.Visible = visible;
        UpdatePromptTint();
    }

    // 同一派生类的条件仍需用于提示显示，冷却只令提示置灰。同步探测不执行交互或产生异步等待。
    internal bool CanDisplayPrompt(InteractionContext context)
    {
        _promptAvailabilityProbe = true;
        try { return CanInteract(context); }
        finally { _promptAvailabilityProbe = false; }
    }

    internal void BeginCooldown()
    {
        _cooldownUntil = Time.GetTicksMsec() + (ulong)(Math.Max(0, InteractionCooldownSeconds) * 1000);
        UpdatePromptTint();
    }

    private void UpdatePromptTint()
    {
        if (_interactionPrompt == null) return;
        _interactionPrompt.SelfModulate = IsCoolingDown ? new Color(.4f, .4f, .4f, .65f)
            : new Color(1, 1, 1, _focused ? 1f : .5f);
    }

    /// <summary>默认返回静态提示，派生类可根据上下文生成内容。</summary>
    public virtual string GetPrompt(InteractionContext context) => PromptText;

    /// <summary>仅切换可选描边的可见性；不影响物理检测或交互条件。</summary>
    public void SetFocused(bool focused)
    {
        _focused = focused;
        if (GodotObject.IsInstanceValid(_outline)) _outline!.Visible = ShowFocusOutline && focused;
        UpdatePromptTint();
    }

    /// <summary>保留旧内容调用入口，仅更新数据，不恢复已移除的占位文字。</summary>
    public void UpdatePlaceholder(string label)
    {
        PlaceholderLabel = label;
    }

    /// <summary>
    /// 统一执行包装：再次校验 → 标记忙碌 → 调用派生业务 → 成功后标记完成。
    /// 输入模式由具体服务申请；这里的对象锁只负责防止同一个交互实例同时运行两次。
    /// </summary>
    public async Task InteractAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (!CanInteract(context)) return;
        _busy = true;
        SetFocused(false);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmitSignal(SignalName.InteractionStarted, InteractionId);
            bool completed = await PerformInteractionAsync(context, cancellationToken);
            // 退出谜题、无法启动服务等情况不会消耗一次性交互，也不会设置完成标记。
            if (!completed) return;
            _completed = true;
            context.State.SetFlag(CompletionFlag);
            EmitSignal(SignalName.InteractionCompleted, InteractionId);
        }
        finally
        {
            // 异常或取消也须复位，避免该对象永久停留在忙碌状态。
            _busy = false;
            BeginCooldown();
        }
    }

    /// <summary>
    /// 自定义交互的扩展点；只有业务真正完成才返回 true。
    /// 基础模板无实际业务，默认返回 false；异步实现应传递 cancellationToken。
    /// </summary>
    protected virtual Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        Task.FromResult(false);
}
