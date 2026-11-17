using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Monsters;
using Nago.Interaction;
using Nago.Inventory;

namespace Nago.Tests;

/// <summary>在主场景中验证致死碰撞、暂停与视频播放顺序。</summary>
public partial class PlayerDeathTest : Node
{
    public override async void _Ready()
    {
        SceneTree tree = GetTree();
        string savePath = $"user://test-cabinet-{Guid.NewGuid():N}.cfg";
        try
        {
            await RunAsync(savePath);
            GD.Print("PLAYER DEATH PASSED");
            tree.Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"PLAYER DEATH FAILED: {exception}");
            tree.Quit(1);
        }
        finally
        {
            Input.ActionRelease("move_right");
            if (Godot.FileAccess.FileExists(savePath)) DirAccess.RemoveAbsolute(savePath);
        }
    }

    private async Task RunAsync(string savePath)
    {
        GameRoot game = GetNode<GameRoot>("Game");
        var player = game.World.Player;
        player.DebugInvincible = false;
        game.Autosave.SavePath = savePath;
        var loadDialog = game.Death.GetNode<ConfirmationDialog>("LoadDialog");
        await PressLoad();
        Assert(loadDialog.Visible && GetTree().Paused && loadDialog.GetOkButton().Disabled,
            "R pauses exploration and explains that there is no save.");
        loadDialog.GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Assert(!loadDialog.Visible && !GetTree().Paused, $"Cancel returns to exploration (visible={loadDialog.Visible}, paused={GetTree().Paused}).");

        var startingPosition = player.GlobalPosition;
        var cabinet = game.World.CurrentArea.GetInteractables().OfType<HidingSpot>().Single(spot => spot.Autosaves);
        Assert(!game.World.Areas["hall"].GetNode<HidingSpot>("DeskHidingSpot").Autosaves,
            "The desk in the principal’s office is excluded.");
        game.State.SetFlag("test.saved");
        var milk = GD.Load<ItemDefinition>("res://Resources/Items/SoyMilk.tres");
        game.Inventory.TryAdd(milk, 2);
        var selected = game.SoyMilkSpawner.SelectedPoints.Select(point => game.World.GetPathTo(point).ToString()).Order().ToArray();
        game.SoyMilkSpawner.SelectedPoints[0].MarkPickedUp();
        player.WarpTo(cabinet.InteractionPosition);
        await Frames(8);
        Assert(game.Autosave.HasSave, "Passing a cabinet saves without pressing F.");
        game.State.SetFlag("test.unsaved");
        game.Inventory.TryRemove(milk.ItemId);
        await Frames(4);
        player.WarpTo(startingPosition);
        await Frames(4);

        var monster = game.World.GetNode<MonsterController>("Monsters/MainMonster");
        monster.RestartPatrolAtSpawn();
        var curtain = game.Death.GetNode<ColorRect>("Curtain");
        var video = game.Death.GetNode<VideoStreamPlayer>("Video");
        var prompt = game.Death.GetNode<Label>("Prompt");
        string? videoPath = OS.GetCmdlineUserArgs().FirstOrDefault();
        if (videoPath != null) game.Death.DeathVideoStream = new VideoStreamTheora { File = videoPath };

        monster.PatrolSpeed = 0;
        monster.ChaseSpeed = 0;
        monster.GlobalPosition = player.GlobalPosition;
        await Frames(4);
        Assert(game.State.CanExplore, "Matching coordinates on different area IDs are harmless.");

        monster.SetAreaContext(game.World.CurrentArea.AreaId);
        player.SetHiddenState(true);
        await Frames(4);
        Assert(game.State.CanExplore, "The hidden player is protected even on overlap.");
        player.SetHiddenState(false);
        var monsterCollision = monster.GetNode<CollisionShape2D>("CollisionShape2D");
        monsterCollision.Disabled = true;
        await Frames(4);
        Assert(game.State.CanExplore, "A disabled shape cannot hit the player.");
        Assert(game.State.TryAcquire(GameplayMode.Puzzle, out IDisposable? lease), "The puzzle can take input.");
        using (lease)
        {
            monsterCollision.Disabled = false;
            await Frames(4);
            Assert(game.State.Mode == GameplayMode.Puzzle, "Overlap cannot interrupt an active modal flow.");
            monster.GlobalPosition = player.GlobalPosition + Vector2.Left * 1500;
        }

        await Frames(4);
        Assert(game.State.CanExplore && !curtain.Visible && !video.IsPlaying(), "Separated bodies leave gameplay running.");
        Assert(monster.CollisionLayer == 0 && monster.CollisionMask == 0, "The main monster keeps its nonblocking settings.");

        player.DebugInvincible = true;
        monster.RestartPatrolAtSpawn();
        monster.SetAreaContext(game.World.CurrentArea.AreaId);
        monster.GlobalPosition = player.GlobalPosition;
        await Frames(4);
        Assert(game.State.CanExplore && !GetTree().Paused && player.Sprite.Visible,
            "Invincibility prevents collision death while leaving the player visible and in control.");
        Assert(monster.State != MonsterState.Chasing,
            "An invincible player cannot be acquired.");

        monster.RestartPatrolAtSpawn();
        monster.SetAreaContext(game.World.CurrentArea.AreaId);
        monster.GlobalPosition = player.GlobalPosition + Vector2.Left * 600;
        player.DebugInvincible = false;
        await Frames(4);
        Assert(monster.State == MonsterState.Chasing, "Normal detection is restored when invincibility is off.");
        player.DebugInvincible = true;
        await Frames(4);
        Assert(monster.State != MonsterState.Chasing,
            "Enabling invincibility breaks an active chase.");

        player.DebugInvincible = false;
        monster.RestartPatrolAtSpawn();
        monster.SetAreaContext(game.World.CurrentArea.AreaId);
        monster.GlobalPosition = player.GlobalPosition + Vector2.Left * 600;
        await Frames(4);
        Assert(monster.State == MonsterState.Chasing, "Set up a chase through a portal.");
        Assert(monster.BeginPortalTransition(monster.GlobalPosition, player.GlobalPosition, "corridor_2", delayOverride: 0),
            "Set up a pending pursuit transfer.");
        player.DebugInvincible = true;
        await Frames(4);
        Assert(monster.CurrentAreaId == game.World.CurrentArea.AreaId && !monster.IsPursuitPortalTransitionPending,
            "Enabling invincibility cancels a pursuit transfer before the monster can enter the next area.");
        player.DebugInvincible = false;

        monster.GlobalPosition = player.GlobalPosition + Vector2.Left * 180;
        Assert(monster.GlobalPosition != player.GlobalPosition, "The actor origins are already distinct.");
        await Frames(4);
        Assert(game.State.Mode == GameplayMode.Death && GetTree().Paused, "Overlapping collision shapes immediately lock and pause gameplay.");
        Assert(curtain.Visible && curtain.Color.A < 1.0f && !video.Visible, "The screen starts fading with the clip hidden.");
        Assert(!prompt.Visible, "The death controls stay hidden until playback finishes.");

        Vector2 playerBefore = player.GlobalPosition;
        Vector2 monsterBefore = monster.GlobalPosition;
        monster.ChaseSpeed = 600;
        Input.ActionPress("move_right");
        await ToSignal(GetTree().CreateTimer(0.25, processAlways: true, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
        Assert(curtain.Color.A > 0.0f && curtain.Color.A < 1.0f && !video.Visible, "The fade takes time before playback.");
        Assert(player.GlobalPosition.IsEqualApprox(playerBefore) && monster.GlobalPosition.IsEqualApprox(monsterBefore),
            "Neither actor moves while the game is paused.");

        await ToSignal(GetTree().CreateTimer(0.85, processAlways: true, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
        Assert(curtain.Color.IsEqualApprox(Colors.Black), "The screen reaches full black after one second.");
        if (game.Death.DeathVideoStream != null)
        {
            Assert(video.Visible && video.IsPlaying(), "An assigned clip begins after the blackout.");
            Assert(!prompt.Visible, "The death controls stay hidden during playback.");
            await ToSignal(video, VideoStreamPlayer.SignalName.Finished);
        }
        Assert(prompt.Visible && !video.Visible && !video.IsPlaying() && GetTree().Paused && game.State.Mode == GameplayMode.Death,
            "The death prompt appears on the black screen after playback.");

        Input.ActionRelease("move_right");
        SceneTree tree = GetTree();
        var sceneChanged = new TaskCompletionSource();
        Vector2 cabinetPosition = cabinet.InteractionPosition;
        void OnSceneChanged() => sceneChanged.TrySetResult();
        tree.SceneChanged += OnSceneChanged;
        await PressLoad();
        Assert(loadDialog.Visible && tree.Paused && !loadDialog.GetOkButton().Disabled, "R opens the load dialog after death.");
        loadDialog.GetCancelButton().EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Assert(!loadDialog.Visible && tree.Paused && prompt.Visible, "Cancel preserves the paused death screen.");
        await PressLoad();
        loadDialog.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
        await sceneChanged.Task;
        tree.SceneChanged -= OnSceneChanged;
        var restored = (GameRoot)tree.CurrentScene;
        Assert(restored.State.CanExplore && !tree.Paused && restored.World.CurrentArea.AreaId == "room_201"
            && restored.World.Player.GlobalPosition.IsEqualApprox(cabinetPosition), "Load resumes exploration at the last cabinet.");
        Assert(restored.State.HasFlag("test.saved") && !restored.State.HasFlag("test.unsaved")
            && restored.Inventory.GetQuantity(milk.ItemId) == 2, "Load rolls back flags and inventory.");
        Assert(restored.SoyMilkSpawner.SelectedPoints.Count(point => point.IsPickedUp) == 1
            && restored.SoyMilkSpawner.SelectedPoints.Select(point => restored.World.GetPathTo(point).ToString()).Order().SequenceEqual(selected),
            "Load preserves the randomized milk locations and picked-up state.");
    }

    private async Task PressLoad()
    {
        using var load = new InputEventKey { Keycode = Key.R, Pressed = true };
        Input.ParseInputEvent(load);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}
