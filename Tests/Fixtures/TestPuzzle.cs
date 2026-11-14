using Nago.Contracts;
using Nago.Puzzles;

namespace Nago.Tests;

/// <summary>
/// 独立测试谜题，不会加入游戏主地图；让测试驱动宿主的开始、完成、取消与清理路径。
/// 不提供具体解谜内容，只暴露确定的“解开”入口。
/// </summary>
public partial class TestPuzzle : PuzzleBase
{
    /// <summary>仅测试使用的活动实例入口，避免测试依赖宿主内部的节点名称。</summary>
    public static TestPuzzle? Current { get; private set; }

    /// <summary>保留基类的会话状态初始化，再登记本次测试实例。</summary>
    public override void Begin(InteractionContext context)
    {
        base.Begin(context);
        Current = this;
    }

    /// <summary>模拟正确答案，使用真实 PuzzleBase 结果分发路径。</summary>
    public void SolveForTest() => CompleteSolved();
    /// <summary>只清除仍指向本对象的静态引用，避免旧实例退出时误清除下一次会话。</summary>
    public override void _ExitTree() { if (Current == this) Current = null; }
}
