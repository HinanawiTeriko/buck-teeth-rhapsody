using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Interaction;

/// <summary>保留门位和 F 提示，调查时只播放对白。</summary>
public partial class DialogueOnlyPortal : PortalInteractable
{
    [Export] public DialogueData Dialogue { get; set; } = null!;

    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        context.Dialogue.ShowAsync(Dialogue, cancellationToken);
}
