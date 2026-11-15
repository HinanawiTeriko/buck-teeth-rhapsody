using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Interaction;

public partial class PrincipalOfficeExit : PortalInteractable
{
    [Export] public DialogueData AfterExit { get; set; } = null!;

    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (!await base.PerformInteractionAsync(context, cancellationToken)) return false;
        if (!context.State.HasFlag(CompletionFlag))
            await context.Dialogue.ShowAsync(AfterExit, cancellationToken);
        return true;
    }
}
