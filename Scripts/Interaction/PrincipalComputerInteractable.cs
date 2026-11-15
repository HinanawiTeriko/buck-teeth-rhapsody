using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Interaction;

public partial class PrincipalComputerInteractable : PuzzleInteractable
{
    [Export] public DialogueData InspectDialogue { get; set; } = null!;
    [Export] public DialogueData ReadDialogue { get; set; } = null!;
    [Export] public DialogueData FindKeyDialogue { get; set; } = null!;

    [Export] public DialogueData SchoolRules { get; set; } = null!;

    protected override bool CanReopenSolvedPuzzle => true;

    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (context.State.HasFlag(SolvedFlag)) return await context.Dialogue.ShowAsync(SchoolRules, cancellationToken);
        if (!await context.Dialogue.ShowAsync(InspectDialogue, cancellationToken)) return false;
        if (!await base.PerformInteractionAsync(context, cancellationToken)) return false;
        await context.Dialogue.ShowAsync(ReadDialogue, cancellationToken);
        await context.Dialogue.ShowAsync(FindKeyDialogue, cancellationToken);
        return true;
    }
}
