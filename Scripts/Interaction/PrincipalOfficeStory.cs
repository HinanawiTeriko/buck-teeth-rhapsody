using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Cutscenes;

namespace Nago.Interaction;

/// <summary>管理校长室入场、设备组合与开门演出。</summary>
public partial class PrincipalOfficeStory : Node
{
    public const string EnteredFlag = "story.hall.entered";
    public const string EmailReadFlag = "story.hall.mail_read";
    public const string UnlockedFlag = "story.hall.door_unlocked";

    [Export] public DialogueData CatchBreath { get; set; } = null!;
    [Export] public DialogueData DoorLocks { get; set; } = null!;

    private InteractionContext? _context;
    private PrincipalDevice _ac = null!;
    private PrincipalDevice _coffee = null!;
    private PrincipalDevice _dehumidifier = null!;
    private PrincipalDoorCutscene _doorCutscene = null!;
    private bool _arrivalPending;
    private bool _presenting;

    public override void _Ready()
    {
        _ac = GetNode<PrincipalDevice>("../Devices/AirConditioner");
        _coffee = GetNode<PrincipalDevice>("../Devices/CoffeeMachine");
        _dehumidifier = GetNode<PrincipalDevice>("../Devices/Dehumidifier");
        _doorCutscene = GetNode<PrincipalDoorCutscene>("DoorCutscene");
    }

    internal void Bind(InteractionContext context)
    {
        _context = context;
        context.Game.World.AreaChanged += OnAreaChanged;
    }

    public override void _ExitTree()
    {
        if (_context is { } context && GodotObject.IsInstanceValid(context.Game.World))
            context.Game.World.AreaChanged -= OnAreaChanged;
    }

    private void OnAreaChanged(string areaId, int floor, string displayName)
    {
        if (areaId != "hall") return;

        var state = _context!.State;
        if (!state.HasFlag(EnteredFlag))
        {
            state.SetFlag(EnteredFlag);
            _arrivalPending = true;
        }
    }

    public override void _Process(double delta)
    {
        if (_presenting || _context is not { } context || !context.State.CanExplore
            || context.Game.Interactions.IsExecuting) return;
        if (_arrivalPending)
            _ = PresentArrivalAsync(context);
        else if (!context.State.HasFlag(UnlockedFlag) && _ac.IsOn && _coffee.IsOn && !_dehumidifier.IsOn)
            _ = PresentDoorAsync(context);
    }

    private async Task PresentArrivalAsync(InteractionContext context)
    {
        CancellationToken token = context.Lifetime;
        _presenting = true;
        try
        {
            await context.Dialogue.ShowAsync(CatchBreath, token);
            await context.Dialogue.ShowAsync(DoorLocks, token);
            _arrivalPending = false;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            _presenting = false;
        }
    }

    private async Task PresentDoorAsync(InteractionContext context)
    {
        CancellationToken token = context.Lifetime;
        _presenting = true;
        try
        {
            await _doorCutscene.PlayMusicAsync(context, token);
            if (await context.Cutscenes.PlayAsync(_doorCutscene, context, token))
                context.State.SetFlag(UnlockedFlag);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { GD.PushError($"Principal office door sequence failed: {error}"); }
        finally
        {
            _presenting = false;
        }
    }
}
