using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Inventory;

namespace Nago.Interaction;

/// <summary>展示场景物件的特写并在上方显示对白。</summary>
public partial class CloseUpDialogueInteractable : InteractableBase
{
    [Export] public ItemDefinition Artwork { get; set; } = null!;
    [Export] public DialogueData Dialogue { get; set; } = null!;

    internal async Task<bool> ReadAsync(InteractionContext context, CancellationToken cancellationToken) =>
        await context.Game.ItemCloseUp.ShowOverlayAsync(Artwork,
            token => context.Game.Dialogue.ShowOverItemAsync(Dialogue, token), cancellationToken) == true;

    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        ReadAsync(context, cancellationToken);
}
