using Godot;
using Nago.Contracts;
using Nago.Core;

namespace Nago.Cutscenes;

/// <summary>演出服务的统一调度入口，负责模式互斥、生命周期关联及开始／结束通知。</summary>
public partial class CutsceneDirector : Node, ICutsceneService
{
    /// <summary>成功取得演出输入占用后发送。</summary>
    [Signal] public delegate void CutsceneStartedEventHandler();
    /// <summary>播放收尾时发送；completed 仅在演出任务正常返回后为 true。</summary>
    [Signal] public delegate void CutsceneFinishedEventHandler(bool completed);
    private GameState _state = null!;

    /// <summary>由 GameRoot 注入公共游戏状态。</summary>
    public void Bind(GameState state) => _state = state;

    /// <summary>
    /// 运行已有演出并等待；失败或取消不吞掉异常，输入占用通过 using 保证释放。
    /// 返回 false 表示演出尚未就绪或已有其他流程占用输入，未开始播放。
    /// </summary>
    public async Task<bool> PlayAsync(ICutscene cutscene, InteractionContext context,
        CancellationToken cancellationToken = default)
    {
        if (!cutscene.CanPlay || !_state.TryAcquire(GameplayMode.Cutscene, out IDisposable? lease)) return false;
        using (lease)
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            bool completed = false;
            EmitSignal(SignalName.CutsceneStarted);
            try
            {
                await cutscene.PlayAsync(context, linked.Token);
                completed = true;
                return true;
            }
            finally
            {
                // 整个场景退出后不再向场景树发送结束信号，但仍会由 using 释放占用。
                if (IsInsideTree()) EmitSignal(SignalName.CutsceneFinished, completed);
            }
        }
    }
}
