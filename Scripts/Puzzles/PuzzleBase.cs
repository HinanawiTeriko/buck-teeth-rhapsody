using Godot;
using Nago.Contracts;

namespace Nago.Puzzles;

/// <summary>
/// 谜题场景根的基础实现：保存上下文并保证一次会话只发送一次结束结果。
/// 具体谜题继承此类；按钮等固定控件必须先编辑在谜题 .tscn 中，再附加派生脚本。
/// </summary>
public partial class PuzzleBase : Control, IPuzzle
{
    /// <summary>供 Godot 场景信号连接使用；solved=false 表示主动退出。</summary>
    [Signal] public delegate void PuzzleFinishedEventHandler(string puzzleId, bool solved);
    /// <summary>稳定内容标识，与 PuzzleInteractable 的预期 ID 对应。</summary>
    [Export] public string PuzzleId { get; set; } = "";
    /// <summary>宿主可选标题，默认留空以避免生成原型说明。</summary>
    [Export] public string DisplayName { get; set; } = "";
    /// <summary>使用整个视口并暂停世界，供场景特写和定制谜题界面使用。</summary>
    [Export] public bool Fullscreen { get; set; }
    /// <summary>供 C# 宿主等待的类型化结果，与 Godot 信号同时发送。</summary>
    public event Action<PuzzleResult>? Finished;
    /// <summary>Begin 后可用；用于读取背包、剧情状态等场景服务。</summary>
    protected InteractionContext Context { get; private set; } = null!;
    /// <summary>是否处于已开始、尚未提交完成／退出结果的会话中。</summary>
    public bool IsRunning { get; private set; }

    /// <summary>由宿主添加节点后调用；派生类覆盖时应调用 base.Begin 并初始化具体谜题状态。</summary>
    public virtual void Begin(InteractionContext context)
    {
        Context = context;
        IsRunning = true;
    }

    /// <summary>派生谜题判定答案正确后调用；本方法不直接修改世界剧情标记。</summary>
    protected void CompleteSolved() => Finish(PuzzleOutcome.Solved);
    /// <summary>主动退出谜题；允许宿主在结果已提交后的清理阶段再次调用。</summary>
    public virtual void Cancel() => Finish(PuzzleOutcome.Cancelled);

    /// <summary>先将运行状态关闭再发事件，避免完成回调重入导致重复结果。</summary>
    private void Finish(PuzzleOutcome outcome)
    {
        if (!IsRunning) return;
        IsRunning = false;
        var result = new PuzzleResult(PuzzleId, outcome);
        EmitSignal(SignalName.PuzzleFinished, PuzzleId, outcome == PuzzleOutcome.Solved);
        Finished?.Invoke(result);
    }
}
