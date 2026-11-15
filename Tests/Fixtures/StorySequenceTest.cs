using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Inventory;

namespace Nago.Tests;

public partial class StorySequenceTest : Node
{
    public override async void _Ready()
    {
        try
        {
            await CheckInteractiveStoryAsync();
            GD.Print("STORY SEQUENCE PASSED");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"STORY SEQUENCE FAILED: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task CheckInteractiveStoryAsync()
    {
        GameRoot game = GetNode<GameRoot>("Game");
        Assert(await game.World.TravelAsync("room_201", "Initial"), "Return to the dorm for the story.");
        var door = game.World.CurrentArea.GetNode<PortalInteractable>("Exits/FrontDoor");
        door.RequiredItemId = "test.dorm_key";
        door.CompletionFlag = "test.door";
        var cabinet = GD.Load<PackedScene>("res://Scenes/Interaction/PickupInteractable.tscn")
            .Instantiate<PickupInteractable>();
        cabinet.Item = new ItemDefinition { ItemId = "test.dorm_key" };
        cabinet.CompletionFlag = "test.key";
        game.World.CurrentArea.AddChild(cabinet);
        cabinet.GlobalPosition = game.World.Player.GlobalPosition;
        var story = new StorySequence { CompletionFlag = "test.story_complete", TriggerFlag = "test.story_started" };
        game.Cutscenes.AddChild(story);
        story.AddChild(Dialogue("先找钥匙"));
        story.AddChild(new StoryFlagWait { Flag = "test.key" });
        story.AddChild(Dialogue("去开门"));
        story.AddChild(new StoryFlagWait { Flag = "test.door" });
        story.AddChild(Dialogue("走吧"));

        story.Bind(game.Context);
        game.State.SetFlag(story.TriggerFlag);
        await UntilAsync(() => game.Dialogue.IsActive);
        game.Dialogue.Advance();
        await UntilAsync(() => game.State.CanExplore);
        Assert(!door.CanInteract(game.Context), "The door waits for the key.");
        Task pickup = cabinet.InteractAsync(game.Context, game.Context.Lifetime);
        Assert(game.ItemCloseUp.Visible && GetTree().Paused && !game.Dialogue.IsActive,
            "The item close-up completes before the next story dialogue.");
        game.ItemCloseUp.Dismiss();
        await pickup;
        await UntilAsync(() => game.Dialogue.IsActive);
        Assert(game.Inventory.Contains("test.dorm_key"), "The key dialogue follows successful pickup.");
        game.Dialogue.Advance();
        await UntilAsync(() => game.State.CanExplore);
        game.World.Player.WarpTo(door.InteractionPosition);
        await door.InteractAsync(game.Context, game.Context.Lifetime);
        await UntilAsync(() => game.Dialogue.IsActive);
        Assert(game.World.CurrentArea.AreaId == "corridor_2", "The third dialogue starts after the door transfer.");
        game.Dialogue.Advance();
        await UntilAsync(() => game.State.HasFlag(story.CompletionFlag));
    }

    private static DialogueCutscene Dialogue(string text) =>
        new() { Dialogue = new DialogueData { Lines = [new DialogueLine { Text = text }] } };

    private async Task UntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 1100 && !condition(); i++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(condition(), "Timed out waiting for the next story beat.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
