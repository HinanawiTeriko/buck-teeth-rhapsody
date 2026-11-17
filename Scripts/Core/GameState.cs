using Godot;
using Nago.Contracts;

namespace Nago.Core;

/// <summary>
/// 保存会话内剧情标记，并通过独占句柄控制当前输入归属。
/// 剧情标记会随柜子自动存档保留。
/// </summary>
public partial class GameState : Node
{
    /// <summary>模式变更通知；参数为 GameplayMode 的整数值，便于通过 Godot 信号传递。</summary>
    [Signal] public delegate void ModeChangedEventHandler(int mode);
    /// <summary>仅在某个剧情标记的布尔状态实际改变时发出。</summary>
    [Signal] public delegate void FlagChangedEventHandler(string flag, bool value);

    // 集合中存在表示 true；不存在表示 false，不额外存储 false 项。
    private readonly HashSet<string> _flags = [];
    private readonly CancellationTokenSource _lifetime = new();
    private ModeLease? _lease;

    /// <summary>当前操作流程，未被任何服务占用时为探索。</summary>
    public GameplayMode Mode { get; private set; } = GameplayMode.Exploration;
    /// <summary>同时检查模式与生命周期，退出过程不能再启动新的探索操作。</summary>
    public bool CanExplore => Mode == GameplayMode.Exploration && !_lifetime.IsCancellationRequested;
    /// <summary>退出场景树时取消的共享令牌，所有长时间异步流程都应与其关联。</summary>
    public CancellationToken Lifetime => _lifetime.Token;

    internal string[] CaptureFlags() => [.. _flags];

    /// <summary>查询剧情标记；空标识始终视为未设置。</summary>
    public bool HasFlag(string flag) => !string.IsNullOrWhiteSpace(flag) && _flags.Contains(flag);

    /// <summary>设置或清除剧情标记；空标识直接忽略，以便交互对象将可选完成标记留空。</summary>
    public void SetFlag(string flag, bool value = true)
    {
        if (string.IsNullOrWhiteSpace(flag)) return;
        bool changed = value ? _flags.Add(flag) : _flags.Remove(flag);
        if (changed) EmitSignal(SignalName.FlagChanged, flag, value);
    }

    /// <summary>
    /// 从探索模式进入一个独占流程。成功时，调用方必须用 using/finally 释放输出句柄。
    /// 不允许嵌套占用，也不能为 Exploration 本身申请句柄；失败时状态保持原样。
    /// </summary>
    public bool TryAcquire(GameplayMode mode, out IDisposable? lease)
    {
        lease = null;
        if (!CanExplore || mode == GameplayMode.Exploration) return false;
        _lease = new ModeLease(this);
        lease = _lease;
        Mode = mode;
        EmitSignal(SignalName.ModeChanged, (int)Mode);
        return true;
    }

    /// <summary>只有当前持有者可以归还输入，旧句柄不会结束之后启动的新流程。</summary>
    private void Release(ModeLease lease)
    {
        if (_lease != lease) return;
        _lease = null;
        Mode = GameplayMode.Exploration;
        if (IsInsideTree()) EmitSignal(SignalName.ModeChanged, (int)Mode);
    }

    /// <summary>先通知所有异步任务取消，再释放输入句柄和令牌源。</summary>
    public override void _ExitTree()
    {
        _lifetime.Cancel();
        _lease?.Dispose();
        _lifetime.Dispose();
    }

    /// <summary>一次性输入占用凭证；先清空自身引用，使重复 Dispose 无副作用。</summary>
    private sealed class ModeLease(GameState state) : IDisposable
    {
        private GameState? _state = state;
        public void Dispose()
        {
            GameState? owner = _state;
            _state = null;
            owner?.Release(this);
        }
    }
}
