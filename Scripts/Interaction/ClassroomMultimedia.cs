using Godot;
using Nago.Contracts;
using Nago.Cutscenes;
using Nago.Inventory;

namespace Nago.Interaction;

/// <summary>106 的视频备份：先解音符锁，再播放录音；中断后保留解锁状态并允许重看。</summary>
public partial class ClassroomMultimedia : PuzzleInteractable
{
    public const string UnlockedFlag = "story.classroom_106.multimedia_unlocked";
    public const string WatchedFlag = "story.classroom_106.recording_watched";
    public const string RightPassageOpenFlag = "story.floor_1.right_open";

    /// <summary>进入音符密码界面之前展示的多媒体特写。</summary>
    [Export] public ItemDefinition BackupArtwork { get; set; } = null!;
    /// <summary>房间中预置的录音演出节点。</summary>
    [Export] public NodePath RecordingPath { get; set; } = new("../Recording");
    protected override bool CanReopenSolvedPuzzle => true;

    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (!context.State.HasFlag(UnlockedFlag))
        {
            await context.Game.ItemCloseUp.ShowAsync(BackupArtwork, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!await base.PerformInteractionAsync(context, cancellationToken)) return false;
            context.State.SetFlag(UnlockedFlag);
        }
        bool played = await context.Cutscenes.PlayAsync(GetNode<ClassroomRecording>(RecordingPath), context, cancellationToken);
        if (played)
        {
            context.State.SetFlag(WatchedFlag);
            context.State.SetFlag(RightPassageOpenFlag);
        }
        return played;
    }
}
