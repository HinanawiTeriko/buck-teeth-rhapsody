using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Interaction;

namespace Nago.Cutscenes;

/// <summary>首次调查 105 的课桌后，接续撕掉便签的演出。</summary>
public partial class Classroom105Story : CutsceneBase
{
    internal const string DeskApproachedFlag = "story.classroom_105.desk_approached";
    internal const string NotesRemovedFlag = "story.classroom_105.notes_removed";

    [Export] public DialogueData SeeDesk { get; set; } = null!;
    [Export] public DialogueData BeforeRinging { get; set; } = null!;
    [Export] public DialogueData ReadDeskMessages { get; set; } = null!;
    [Export] public DialogueData FindSheetMusic { get; set; } = null!;
    [Export] public AudioStream? TinnitusSound { get; set; }
    [Export] public AudioStream? TearSound { get; set; }
    [Export] public Texture2D? CleanRoomArtwork { get; set; }

    private InteractionContext? _context;
    private PuzzleInteractable _desk = null!;
    private Sprite2D _artwork = null!;
    private Node2D _cleanDeskPatch = null!;
    private AudioStreamPlayer _sound = null!;
    private bool _presenting;

    public override void _Ready()
    {
        _desk = GetNode<PuzzleInteractable>("../Desk");
        _artwork = GetNode<Sprite2D>("../Artwork");
        _cleanDeskPatch = _artwork.GetNode<Node2D>("CleanDeskPatch");
        _sound = GetNode<AudioStreamPlayer>("Sound");
    }

    internal void Bind(InteractionContext context)
    {
        _context = context;
        if (context.State.HasFlag(NotesRemovedFlag)) RemoveNotesFromArtwork();
    }

    public override void _Process(double delta)
    {
        if (_presenting || _context is not { } context || context.CurrentArea.AreaId != "room_105"
            || !context.State.CanExplore || context.Game.Interactions.IsExecuting
            || context.State.HasFlag(NotesRemovedFlag)) return;
        _ = ApproachAndInspectAsync(context);
    }

    private async Task ApproachAndInspectAsync(InteractionContext context)
    {
        CancellationToken token = context.Lifetime;
        _presenting = true;
        try
        {
            if (!context.State.HasFlag(DeskApproachedFlag))
            {
                if (!await context.Cutscenes.PlayAsync(this, context, token)) return;
                context.State.SetFlag(DeskApproachedFlag);
                await _desk.InteractAsync(context, token);
            }
            await context.Cutscenes.PlayAsync(this, context, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { GD.PushError($"Classroom 105 desk scene failed: {exception}"); }
        finally { _presenting = false; }
    }

    public override async Task PlayAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        context.Player.HoldIdleForCutscene();
        if (!context.State.HasFlag(DeskApproachedFlag))
        {
            await ShowAsync(SeeDesk);
            await context.Player.WalkToForCutsceneAsync(context.CurrentArea.ProjectToGround(_desk.GlobalPosition), cancellationToken);
            return;
        }

        await ShowAsync(BeforeRinging);
        PlaySound(TinnitusSound);
        await ShowAsync(ReadDeskMessages);
        PlaySound(TearSound);
        if (TearSound is { } tear)
        {
            await ToSignal(GetTree().CreateTimer(tear.GetLength()), SceneTreeTimer.SignalName.Timeout);
            cancellationToken.ThrowIfCancellationRequested();
        }
        RemoveNotesFromArtwork();
        context.State.SetFlag(NotesRemovedFlag);
        await ShowAsync(FindSheetMusic);

        async Task ShowAsync(DialogueData dialogue)
        {
            if (!await context.Game.Dialogue.ShowDuringCutsceneAsync(dialogue, cancellationToken))
                throw new InvalidOperationException("Cannot open the classroom desk dialogue.");
        }
    }

    private void PlaySound(AudioStream? stream)
    {
        _sound.Stop();
        if (stream == null) return;
        _sound.Stream = stream;
        _sound.Play();
    }

    private void RemoveNotesFromArtwork()
    {
        if (CleanRoomArtwork != null) _artwork.Texture = CleanRoomArtwork;
        else _cleanDeskPatch.Show();
    }
}
