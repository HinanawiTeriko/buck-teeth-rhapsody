using Nago.Contracts;
using Nago.Puzzles;

namespace Nago.Interaction;

public partial class MusicRoomExit : PortalInteractable
{
    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (!await base.PerformInteractionAsync(context, cancellationToken)) return false;
        if (context.State.HasFlag(MusicRoomPuzzle.SolvedFlag) && !context.State.HasFlag(PrincipalOfficeStory.EnteredFlag))
            await context.Game.PrincipalChase.BeginAsync(cancellationToken);
        return true;
    }
}
