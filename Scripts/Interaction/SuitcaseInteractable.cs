using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Inventory;

namespace Nago.Interaction;

/// <summary>解开行李箱后依次展示日记、对白和宿舍钥匙。</summary>
public partial class SuitcaseInteractable : PuzzleInteractable
{
    [Export] public ItemDefinition Diary { get; set; } = null!;
    [Export] public DialogueData DiaryText { get; set; } = null!;
    [Export] public DialogueData ChildhoodDream { get; set; } = null!;
    [Export] public ItemDefinition Key { get; set; } = null!;

    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (!await base.PerformInteractionAsync(context, cancellationToken)) return false;

        if (!context.Inventory.TryAdd(Diary) || !context.Inventory.TryAdd(Key))
            throw new InvalidOperationException("The suitcase rewards must be valid inventory items.");
        await context.Game.ItemCloseUp.ShowAsync(Diary, cancellationToken);
        await context.Dialogue.ShowAsync(DiaryText, cancellationToken);
        await context.Dialogue.ShowAsync(ChildhoodDream, cancellationToken);
        await context.Game.ItemCloseUp.ShowAsync(Key, cancellationToken);
        return true;
    }
}
