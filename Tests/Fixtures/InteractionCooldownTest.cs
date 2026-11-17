using Godot;
using Nago.Core;
using Nago.Interaction;

namespace Nago.Tests;

/// <summary>真实 F 检查同物件完成后半秒拒绝输入、灰提示与独立物件不受影响。</summary>
public partial class InteractionCooldownTest : Node
{
    private GameRoot _game = null!;
    public override void _Ready() => CallDeferred(nameof(Run));

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.World.Player.DebugInvincible = true;
            _game.Transition.FadeDuration = 0;
            await _game.World.TravelAsync("room_106", "Front");
            var fixtures = GetNode<Node2D>("TestInteractions");
            fixtures.Reparent(_game.World.CurrentArea, false);
            _game.Interactions.SetArea(_game.World.CurrentArea);
            var first = fixtures.GetNode<DialogueInteractable>("First");
            var second = fixtures.GetNode<DialogueInteractable>("Second");
            var prompt = first.GetNode<Sprite2D>("InteractionPrompt");
            _game.World.Player.WarpTo(first.InteractionPosition);
            await Until(() => _game.Interactions.Focused == first);
            PressF();
            await Until(() => _game.Dialogue.IsActive);
            _game.Dialogue.Advance();
            await Until(() => !_game.Interactions.IsExecuting);
            Require(first.IsCoolingDown && !first.CanInteract(_game.Context), "Completion blocks the same object for the authored 0.5 seconds.");
            await Frames(2);
            Require(prompt.Visible && prompt.SelfModulate.R < .5f && _game.Interactions.Focused != first,
                "The cooling-down object retains a gray F prompt and cannot receive focus.");
            PressF();
            await Frames(2);
            Require(!_game.Dialogue.IsActive, "Repeated F during cooldown cannot reopen the completed dialogue.");
            Require(second.CanInteract(_game.Context), "Another object has independent availability during the first object's cooldown.");
            _game.World.Player.WarpTo(second.InteractionPosition);
            await Until(() => _game.Interactions.Focused == second);
            PressF();
            await Until(() => _game.Dialogue.IsActive);
            _game.Dialogue.Advance();
            await Until(() => !_game.Interactions.IsExecuting);
            await Until(() => !first.IsCoolingDown);
            _game.World.Player.WarpTo(first.InteractionPosition);
            await Until(() => _game.Interactions.Focused == first);
            Require(prompt.SelfModulate.R == 1f && first.CanInteract(_game.Context), "The prompt and F response recover automatically after half a second.");
            PressF();
            await Until(() => _game.Dialogue.IsActive);
            _game.Dialogue.Advance();
            await Until(() => !_game.Interactions.IsExecuting);
            GD.Print("INTERACTION COOLDOWN PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"INTERACTION COOLDOWN FAILED: {error}");
            GetTree().Quit(1);
        }
    }
    private void PressF()
    {
        using var press = new InputEventAction { Action = "interact", Pressed = true };
        using var release = new InputEventAction { Action = "interact" };
        GetViewport().PushInput(press, true);
        GetViewport().PushInput(release, true);
    }
    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 240 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for interaction cooldown state.");
    }
    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
