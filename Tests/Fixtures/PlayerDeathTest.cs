using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Monsters;

namespace Nago.Tests;

/// <summary>在主场景中验证致死碰撞、暂停与视频播放顺序。</summary>
public partial class PlayerDeathTest : Node
{
    public override async void _Ready()
    {
        try
        {
            await RunAsync();
            GD.Print("PLAYER DEATH PASSED");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"PLAYER DEATH FAILED: {exception}");
            GetTree().Quit(1);
        }
        finally
        {
            Input.ActionRelease("move_right");
        }
    }

    private async Task RunAsync()
    {
        GameRoot game = GetNode<GameRoot>("Game");
        var player = game.World.Player;
        player.DebugInvincible = false;
        var monster = game.World.GetNode<MonsterController>("Monsters/MainMonster");
        monster.RestartPatrolAtSpawn();
        var curtain = game.Death.GetNode<ColorRect>("Curtain");
        var video = game.Death.GetNode<VideoStreamPlayer>("Video");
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
        if (videoPath != null)
        {
            Assert(video.Visible && video.IsPlaying(), "An assigned clip begins after the blackout.");
            await ToSignal(video, VideoStreamPlayer.SignalName.Finished);
        }
        Assert(!video.Visible && !video.IsPlaying() && GetTree().Paused && game.State.Mode == GameplayMode.Death,
            "The death screen stays black while the clip is absent or after it finishes.");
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
