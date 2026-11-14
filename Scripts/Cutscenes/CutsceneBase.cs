using Godot;
using Nago.Contracts;

namespace Nago.Cutscenes;

/// <summary>
/// 原地演出的扩展基类；演出节点及长期参与对象应先保存在场景中。
/// 派生实现只控制本次播放，不负责替换世界；输入占用交给 CutsceneDirector。
/// </summary>
public abstract partial class CutsceneBase : Node, ICutscene
{
    /// <summary>基础要求是节点已经进入场景树；派生类可增加轨道、资源等就绪检查。</summary>
    public virtual bool CanPlay => IsInsideTree();
    /// <summary>执行到演出结束，异步等待时响应取消令牌；需要清理的播放状态由实现自行收尾。</summary>
    public abstract Task PlayAsync(InteractionContext context, CancellationToken cancellationToken);
}
