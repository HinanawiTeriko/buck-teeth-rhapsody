using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.World;

namespace Nago.Skills;

/// <summary>第一次在走廊保持二档聆听时播放警告，每局只播放一次。</summary>
public partial class ListeningCorridorWarning : Node
{
    internal const string SeenFlag = "story.listening.corridor_warning";

    [Export] public DialogueData? Dialogue { get; set; }

    private InteractionContext? _context;
    private bool _pending;
    private bool _presenting;

    internal void Bind(InteractionContext context)
    {
        _context = context;
        context.Game.Skills.TierChanged += OnTierChanged;
        context.Game.World.AreaChanged += OnAreaChanged;
        QueueIfListeningInCorridor();
    }

    public override void _ExitTree()
    {
        if (_context is not { } context) return;
        if (GodotObject.IsInstanceValid(context.Game.Skills)) context.Game.Skills.TierChanged -= OnTierChanged;
        if (GodotObject.IsInstanceValid(context.Game.World)) context.Game.World.AreaChanged -= OnAreaChanged;
    }

    private void OnTierChanged(int tier) => QueueIfListeningInCorridor();

    private void OnAreaChanged(string areaId, int floor, string displayName) => QueueIfListeningInCorridor();

    private void QueueIfListeningInCorridor()
    {
        if (_context is { } context && !context.State.HasFlag(SeenFlag)
            && context.CurrentArea is CorridorArea && context.Game.Skills.Tier == SkillTier.Two)
            _pending = true;
    }

    public override void _Process(double delta)
    {
        if (!_pending || _presenting || _context is not { } context || Dialogue is not { } dialogue
            || !context.State.CanExplore || context.Game.Interactions.IsExecuting || context.Game.PrincipalChase.IsRunning
            || context.State.HasFlag(SeenFlag) || context.CurrentArea is not CorridorArea) return;

        _ = PresentAsync(context, dialogue);
    }

    private async Task PresentAsync(InteractionContext context, DialogueData dialogue)
    {
        _presenting = true;
        try
        {
            if (await context.Dialogue.ShowAsync(dialogue, context.Lifetime))
            {
                _pending = false;
                context.State.SetFlag(SeenFlag);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            GD.PushError($"Listening corridor warning failed: {exception}");
        }
        finally { _presenting = false; }
    }
}
