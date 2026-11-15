using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Interaction;

/// <summary>追逐事件发生前，校长室外门只播放拒绝进入的对白。</summary>
public partial class PrincipalOfficeEntrance : PortalInteractable
{
    [Export] public DialogueData RefusalDialogue { get; set; } = null!;

    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        context.State.HasFlag(PrincipalOfficeStory.EnteredFlag)
            ? base.PerformInteractionAsync(context, cancellationToken)
            : context.Dialogue.ShowAsync(RefusalDialogue, cancellationToken);
}
