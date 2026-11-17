using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Interaction;

/// <summary>拿到 105 乐谱后，实际出门成功才提示回音乐室；读完后本局不重播。</summary>
public partial class Classroom105Exit : PortalInteractable
{
    public const string AssemblyAvailableFlag = "story.sheet_music.assembly_available";

    /// <summary>走出教室 A 后播放的有序对白。</summary>
    [Export] public DialogueData ReturnToMusicRoom { get; set; } = null!;

    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken token)
    {
        if (!await base.PerformInteractionAsync(context, token)) return false;
        if (context.State.HasFlag(ClassroomDeskInteractable.SheetMusicTakenFlag)
            && !context.State.HasFlag(AssemblyAvailableFlag)
            && await context.Dialogue.ShowAsync(ReturnToMusicRoom, token))
            context.State.SetFlag(AssemblyAvailableFlag);
        return true;
    }
}
