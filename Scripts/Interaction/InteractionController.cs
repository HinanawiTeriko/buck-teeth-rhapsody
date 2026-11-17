using Godot;
using Nago.Contracts;
using Nago.World;

namespace Nago.Interaction;

/// <summary>
/// 在当前区域筛选最近的有效交互对象，并把未被 UI 消费的 F 键交给它。
/// 同时用控制器级执行状态防止多个对象在同一时段接连启动异步流程。
/// </summary>
public partial class InteractionController : Node
{
    private InteractionContext? _context;
    private readonly List<InteractableBase> _interactables = [];
    /// <summary>最近一次物理帧选中的对象；模式切换、躲藏或开始执行时立即清空。</summary>
    public InteractableBase? Focused { get; private set; }
    /// <summary>从交互启动到其任务结束始终为 true，不依赖具体服务是否申请输入占用。</summary>
    public bool IsExecuting { get; private set; }

    /// <summary>由 GameRoot 注入访问玩家和各服务所需的上下文。</summary>
    public void Bind(InteractionContext context)
    {
        _context = context;
        context.State.ModeChanged += OnModeChanged;
    }

    public override void _ExitTree()
    {
        if (_context != null && GodotObject.IsInstanceValid(_context.State))
            _context.State.ModeChanged -= OnModeChanged;
    }

    private void OnModeChanged(int mode)
    {
        if ((GameplayMode)mode != GameplayMode.Exploration) HidePrompts();
    }

    private void HidePrompts()
    {
        foreach (InteractableBase item in _interactables)
            if (GodotObject.IsInstanceValid(item)) item.SetPromptVisible(false);
    }

    /// <summary>切换区域时替换候选列表；固定交互节点从已编辑的区域树中收集。</summary>
    public void SetArea(WorldAreaBase area)
    {
        ClearFocus();
        HidePrompts();
        _interactables.Clear();
        _interactables.AddRange(area.GetInteractables());
    }

    /// <summary>安全撤销旧对象高亮；对象若已释放，也能直接清空引用。</summary>
    public void ClearFocus()
    {
        if (GodotObject.IsInstanceValid(Focused)) Focused!.SetFocused(false);
        Focused = null;
    }

    /// <summary>物理帧中使用最新重叠信息，选取满足业务条件及距离限制的最近对象。</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (_context == null) return;
        bool canExplore = _context.State.CanExplore && !_context.Player.IsHidden && !IsExecuting;
        if (!canExplore)
        {
            HidePrompts();
            ClearFocus();
            return;
        }

        InteractableBase? nearest = null;
        float nearestDistance = float.PositiveInfinity;
        foreach (InteractableBase item in _interactables)
        {
            if (!GodotObject.IsInstanceValid(item)) continue;
            bool inRange = item.CanDisplayPrompt(_context) && item.IsPlayerInRange(_context);
            item.SetPromptVisible(inRange);
            if (!inRange || item.IsCoolingDown) continue;
            // 比较平方距离即可，无需对每个候选执行平方根。
            float distance = item.InteractionPosition.DistanceSquaredTo(_context.Player.GlobalPosition);
            if (distance >= nearestDistance) continue;
            nearest = item;
            nearestDistance = distance;
        }

        // 焦点没有变化时不反复更新表现；同距离时保留列表中先找到的候选。
        if (Focused == nearest) return;
        ClearFocus();
        Focused = nearest;
        Focused?.SetFocused(true);
    }

    /// <summary>只响应单次 interact 按下，忽略长按重复；UI 先获得处理输入的机会。</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsEcho() || !@event.IsActionPressed("interact") || _context == null
            || !_context.State.CanExplore || _context.Player.IsHidden || IsExecuting
            || !GodotObject.IsInstanceValid(Focused) || !Focused!.CanInteract(_context) || !Focused.IsPlayerInRange(_context)) return;
        GetViewport().SetInputAsHandled();
        // Godot 输入回调不等待 Task；任务内部必须自行捕获和报告异常。
        _ = ExecuteAsync(Focused);
    }

    /// <summary>连接异步业务与输入回调，确保所有退出路径都会解除控制器执行锁。</summary>
    private async Task ExecuteAsync(InteractableBase interactable)
    {
        IsExecuting = true;
        HidePrompts();
        ClearFocus();
        try
        {
            await interactable.InteractAsync(_context!, _context!.Lifetime);
        }
        // 场景退出导致的正常取消无需当作游戏错误记录。
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            GD.PushError($"Interaction '{interactable.InteractionId}' failed: {exception}");
        }
        finally
        {
            IsExecuting = false;
        }
    }
}
