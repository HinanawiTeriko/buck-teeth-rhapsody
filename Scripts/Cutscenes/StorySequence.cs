using Godot;
using Nago.Contracts;

namespace Nago.Cutscenes;

/// <summary>按子节点顺序播放演出段，或在探索中等待剧情标记。</summary>
[GlobalClass]
public partial class StorySequence : Node
{
    /// <summary>由进入区域、对话或交互写入的启动标记。</summary>
    [Export] public string TriggerFlag { get; set; } = "";
    private InteractionContext? _context;
    private bool _started;

    internal void Bind(InteractionContext context) => _context = context;

    public override void _Process(double delta)
    {
        if (_started || _context is not { } context || !context.State.CanExplore
            || string.IsNullOrWhiteSpace(TriggerFlag) || !context.State.HasFlag(TriggerFlag)) return;
        _started = true;
        _ = StartAsync(context);
    }

    private async Task StartAsync(InteractionContext context)
    {
        try { await RunAsync(context, context.Lifetime); }
        catch (OperationCanceledException) { }
        catch (Exception exception) { GD.PushError($"Story sequence {Name}: {exception}"); }
    }

    /// <summary>流程完成后写入的会话标记。</summary>
    [Export] public string CompletionFlag { get; set; } = "";
    private bool _running;

    /// <summary>由触发器启动。调用方可等待流程结束，玩家在等待标记期间可自由交互。</summary>
    public async Task<bool> RunAsync(InteractionContext context, CancellationToken cancellationToken = default)
    {
        if (_running || string.IsNullOrWhiteSpace(CompletionFlag) || context.State.HasFlag(CompletionFlag)) return false;
        Node[] steps = GetChildren().ToArray();
        if (steps.Length == 0 || steps.Any(step => step is not ICutscene
            && (step is not StoryFlagWait wait || string.IsNullOrWhiteSpace(wait.Flag))))
            throw new InvalidOperationException("A story sequence needs cutscene or flag-wait steps.");

        _running = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.Lifetime, cancellationToken);
        try
        {
            foreach (Node step in steps)
            {
                linked.Token.ThrowIfCancellationRequested();
                if (step is StoryFlagWait wait)
                {
                    // 交互仍由原服务执行。门的完成标记在成功切区后写入。
                    while (!context.State.HasFlag(wait.Flag))
                    {
                        linked.Token.ThrowIfCancellationRequested();
                        if (context.State.Mode == GameplayMode.Death) return false;
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                }
                else
                {
                    while (!context.State.CanExplore)
                    {
                        linked.Token.ThrowIfCancellationRequested();
                        if (context.State.Mode == GameplayMode.Death) return false;
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }
                    if (!await context.Cutscenes.PlayAsync((ICutscene)step, context, linked.Token)) return false;
                }
            }
            linked.Token.ThrowIfCancellationRequested();
            context.State.SetFlag(CompletionFlag);
            return true;
        }
        finally { _running = false; }
    }
}
