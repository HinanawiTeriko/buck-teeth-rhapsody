using Godot;
using Nago.Contracts;
using Nago.Skills;

namespace Nago.Interaction;

/// <summary>乐谱拾取后播放宿舍音乐，并依次触发听到声音和辨认琴声的对白。</summary>
public partial class DormSecret : AudioStreamPlayer
{
    private const string DormAreaId = "room_201";
    private const string SheetMusicId = "item.sheet_music";
    private InteractionContext? _context;
    private bool _foundSheetMusic;
    private bool _musicStarted;
    private bool _heardAtTierTwo;
    private bool _firstLineRead;
    private bool _secondLineRead;
    private bool _presenting;

    internal void Bind(InteractionContext context)
    {
        _context = context;
        context.Game.World.AreaChanged += OnAreaChanged;
        if (Stream is AudioStreamOggVorbis track)
        {
            var loopingTrack = (AudioStreamOggVorbis)track.Duplicate();
            loopingTrack.Loop = true;
            Stream = loopingTrack;
        }
    }

    public override void _ExitTree()
    {
        if (_context is { } context && GodotObject.IsInstanceValid(context.Game.World))
            context.Game.World.AreaChanged -= OnAreaChanged;
    }

    private void OnAreaChanged(string areaId, int floor, string displayName)
    {
        if (areaId != DormAreaId && Playing) Stop();
    }

    public override void _Process(double delta)
    {
        if (_context is not { } context) return;
        _foundSheetMusic |= context.Inventory.Contains(SheetMusicId);
        if (!_foundSheetMusic) return;

        bool inDorm = context.CurrentArea.AreaId == DormAreaId;
        if (inDorm && !_musicStarted)
        {
            _musicStarted = true;
            Play();
        }

        _heardAtTierTwo |= inDorm && context.Game.Skills.Tier == SkillTier.Two;
        if (!inDorm || _presenting || !context.State.CanExplore || GetTree().Paused
            || context.Game.Interactions.IsExecuting) return;
        if (!_firstLineRead || (_heardAtTierTwo && !_secondLineRead))
            _ = PresentAsync(context);
    }

    private async Task PresentAsync(InteractionContext context)
    {
        CancellationToken cancellationToken = context.Lifetime;
        _presenting = true;
        try
        {
            if (!_firstLineRead)
                _firstLineRead = await context.Game.Dialogue.ShowTextAsync("（什么声音？）", cancellationToken: cancellationToken);
            else
                _secondLineRead = await context.Game.Dialogue.ShowTextAsync("（琴声…）", cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            GD.PushError($"Dorm listening dialogue failed: {exception}");
        }
        finally
        {
            _presenting = false;
        }
    }
}
