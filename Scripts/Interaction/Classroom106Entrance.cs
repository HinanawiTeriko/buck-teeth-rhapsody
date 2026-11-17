using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Puzzles;

namespace Nago.Interaction;

/// <summary>保留原门口对白；乐谱拼好后允许进入已接入背景的 106 教室。</summary>
public partial class Classroom106Entrance : PortalInteractable
{
    /// <summary>尚未拼好乐谱时调查门口的已确认对白。</summary>
    [Export] public DialogueData BeforeAssembly { get; set; } = null!;

    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        context.State.HasFlag(SheetMusicAssembly.AssembledFlag)
            ? base.PerformInteractionAsync(context, cancellationToken)
            : context.Dialogue.ShowAsync(BeforeAssembly, cancellationToken);
}
