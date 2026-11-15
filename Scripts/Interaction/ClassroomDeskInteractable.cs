using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Inventory;

namespace Nago.Interaction;

/// <summary>课桌可以反复查看，抽屉里的乐谱仅可领取一次。</summary>
public partial class ClassroomDeskInteractable : PuzzleInteractable
{
    internal const string SheetMusicTakenFlag = "story.classroom_105.sheet_music_taken";

    [Export] public ItemDefinition SheetMusic { get; set; } = null!;
    [Export] public DialogueData FoundSheetMusic { get; set; } = null!;
    [Export] public DialogueData AfterPickup { get; set; } = null!;

    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (!await base.PerformInteractionAsync(context, cancellationToken)
            || context.State.HasFlag(SheetMusicTakenFlag) || !context.Inventory.TryAdd(SheetMusic)) return false;

        context.State.SetFlag(SheetMusicTakenFlag);
        await context.Game.ItemCloseUp.ShowOverlayAsync(SheetMusic,
            token => context.Game.Dialogue.ShowOverItemAsync(FoundSheetMusic, token), cancellationToken);
        await context.Dialogue.ShowAsync(AfterPickup, cancellationToken);
        return true;
    }
}
