using Godot;
using Nago.Core;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Skills;

namespace Nago.Tests;

public partial class ListeningDialogueTest : Node
{
    private const string Warning = "（感觉再这样听下去…会有不好的事情发生…）";

    public override async void _Ready()
    {
        try
        {
            var game = GetNode<GameRoot>("Game");
            game.World.Player.DebugInvincible = true;
            game.Transition.FadeDuration = 0;
            var profile = (SkillProfile)game.Skills.Profile!.Duplicate();
            profile.TierTwoAfterSeconds = 0.1f;
            game.Skills.Profile = profile;

            await CheckInteractionDialogueAsync(game);
            Require(await game.World.TravelAsync("corridor_2", "Door11"), "Carry tier two into a corridor.");
            await UntilAsync(() => game.Dialogue.IsActive);
            await ReadWarningAsync(game);

            // Re-arm the once-per-session flag to independently exercise the other event order.
            game.Skills.SetActive(false);
            game.State.SetFlag(ListeningCorridorWarning.SeenFlag, false);
            game.Skills.SetActive(true);
            Require(game.Skills.Tier == SkillTier.One && !game.Dialogue.IsActive, "Tier one does not start the warning.");
            await UntilAsync(() => game.Dialogue.IsActive);
            await ReadWarningAsync(game);

            Require(await game.World.TravelAsync("room_201", "Front"), "Leave the corridor after seeing the warning.");
            Require(await game.World.TravelAsync("corridor_2", "Door11"), "Enter the corridor a second time.");
            await FramesAsync(5);
            Require(!game.Dialogue.IsActive && game.Skills.Tier == SkillTier.Two, "The warning plays only once per session.");
            GD.Print("LISTENING DIALOGUE PASSED");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"LISTENING DIALOGUE FAILED: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task CheckInteractionDialogueAsync(GameRoot game)
    {
        var fixture = GD.Load<PackedScene>("res://Scenes/Interaction/DialogueInteractable.tscn")
            .Instantiate<DialogueInteractable>();
        fixture.Dialogue = Line("普通");
        fixture.TierTwoDialogue = Line("聆听二档");
        game.World.CurrentArea.AddChild(fixture);

        await ReadItemAsync("普通");
        game.Skills.SetActive(true);
        await ReadItemAsync("普通");
        await UntilAsync(() => game.Skills.Tier == SkillTier.Two);
        Require(!game.Dialogue.IsActive, "Reaching tier two in a room does not start the corridor warning.");
        await ReadItemAsync("聆听二档");
        fixture.TierTwoDialogue = new DialogueData();
        await ReadItemAsync("普通");
        fixture.QueueFree();

        async Task ReadItemAsync(string expected)
        {
            Task read = fixture.InteractAsync(game.Context, game.State.Lifetime);
            Require(game.Dialogue.IsActive && CurrentText(game) == expected, "The interaction chooses the expected dialogue.");
            game.Dialogue.Advance();
            await read;
        }
    }

    private async Task ReadWarningAsync(GameRoot game)
    {
        var text = game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        Require(text.Text == Warning && GetTree().Paused, "The exact warning appears in the regular paused dialogue.");
        Require(text.GetThemeColor("default_color").IsEqualApprox(new Color(1f, 0.25f, 0.25f)),
            "The corridor warning uses its authored red text.");
        Require(!game.State.HasFlag(ListeningCorridorWarning.SeenFlag), "The warning is not marked complete before reading.");
        game.Dialogue.Advance();
        await UntilAsync(() => game.State.HasFlag(ListeningCorridorWarning.SeenFlag));
        Require(game.State.CanExplore && !GetTree().Paused, "Reading restores exploration.");
        var ordinary = game.Dialogue.ShowTextAsync("普通");
        Require(!text.HasThemeColorOverride("default_color"), "The next ordinary dialogue returns to the default text color.");
        game.Dialogue.Advance();
        Require(await ordinary, "The ordinary dialogue finishes normally.");
    }

    private static DialogueData Line(string text) => new() { Lines = [new DialogueLine { Text = text }] };

    private static string CurrentText(GameRoot game) =>
        game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text").Text;

    private async Task UntilAsync(Func<bool> test)
    {
        for (int i = 0; i < 150 && !test(); i++) await FramesAsync(1);
        Require(test(), "Timed out waiting for listening dialogue state.");
    }

    private async Task FramesAsync(int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
}
