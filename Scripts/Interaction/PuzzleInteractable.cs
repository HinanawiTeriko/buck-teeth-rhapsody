using Godot;
using Nago.Contracts;

namespace Nago.Interaction;

/// <summary>从世界交互打开临时谜题会话，只在解开正确谜题后记录完成剧情状态。</summary>
public partial class PuzzleInteractable : InteractableBase
{
    /// <summary>编辑器中已搭好节点树的谜题场景，由 PuzzleHost 在会话期间实例化。</summary>
    [Export] public PackedScene? PuzzleScene { get; set; }
    /// <summary>预期结果的谜题 ID；留空则只要求结果为 Solved。</summary>
    [Export] public string PuzzleId { get; set; } = "";
    /// <summary>解开后设置的标记，已设置则不再打开；留空不提供此层重复限制。</summary>
    [Export] public string SolvedFlag { get; set; } = "";

    protected virtual bool CanReopenSolvedPuzzle => false;

    /// <summary>检查基础交互条件、场景资源和谜题是否已经解开。</summary>
    public override bool CanInteract(InteractionContext context) => base.CanInteract(context)
        && PuzzleScene != null && (CanReopenSolvedPuzzle || !context.State.HasFlag(SolvedFlag));

    /// <summary>等待宿主返回结果；主动退出、启动失败或结果 ID 不匹配均不视为解开。</summary>
    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (PuzzleScene == null) return false;
        PuzzleResult result = await context.Puzzles.OpenAsync(PuzzleScene, context, cancellationToken);
        bool solved = result.Outcome == PuzzleOutcome.Solved
            && (string.IsNullOrEmpty(PuzzleId) || result.PuzzleId == PuzzleId);
        if (solved) context.State.SetFlag(SolvedFlag);
        return solved;
    }
}
