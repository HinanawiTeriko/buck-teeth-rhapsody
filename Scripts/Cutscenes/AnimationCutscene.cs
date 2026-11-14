using Godot;
using Nago.Contracts;

namespace Nago.Cutscenes;

/// <summary>用预置 AnimationPlayer 的非循环轨道实现演出，保留播放结束时的场景状态。</summary>
public partial class AnimationCutscene : CutsceneBase
{
    /// <summary>要播放的动画键，必须已存在且 LoopMode 为 None。</summary>
    [Export] public StringName AnimationName { get; set; } = "";
    /// <summary>场景约定路径 AnimationPlayer 的固定节点。</summary>
    public AnimationPlayer Animations { get; private set; } = null!;

    /// <summary>只缓存已有播放器，不自动生成动画或参与演出的对象。</summary>
    public override void _Ready() => Animations = GetNode<AnimationPlayer>("AnimationPlayer");
    /// <summary>循环动画不会自然结束，因此必须排除，避免永久占用演出输入。</summary>
    public override bool CanPlay => base.CanPlay && Animations != null
        && Animations.HasAnimation(AnimationName)
        && Animations.GetAnimation(AnimationName).LoopMode == Animation.LoopModeEnum.None;

    /// <summary>将指定轨道的结束信号转换为可取消任务；仅中断时主动停止播放器。</summary>
    public override async Task PlayAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (!CanPlay) throw new InvalidOperationException("Author a non-looping AnimationPlayer track before playback.");
        var completion = new TaskCompletionSource<bool>();
        // 只接受本次指定的轨道，防止其他动画的结束信号提前结束等待。
        void OnFinished(StringName animation) { if (animation == AnimationName) completion.TrySetResult(true); }
        Animations.AnimationFinished += OnFinished;
        try
        {
            Animations.Play(AnimationName);
            await completion.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            // 无论如何结束都解绑回调，避免下一次演出复用旧完成源。
            Animations.AnimationFinished -= OnFinished;
            // 正常结束不 Stop，保留末帧结果；取消则终止仍在运行的轨道。
            if (cancellationToken.IsCancellationRequested && GodotObject.IsInstanceValid(Animations)) Animations.Stop();
        }
    }
}
