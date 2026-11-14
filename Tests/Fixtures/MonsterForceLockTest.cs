using Godot;
using Nago.Actors;
using Nago.Monsters;

namespace Nago.Tests;

public partial class MonsterForceLockTest : Node
{
    public override void _Ready() => _ = RunAsync();

    private async Task RunAsync()
    {
        PlayerController player = GetNode<PlayerController>("Player");
        MonsterController monster = GetNode<MonsterController>("Monster");
        monster.SetTarget(player);
        await Frames(6);
        Assert(monster.State == MonsterState.Chasing, "Monster acquires the player before force lock.");
        Assert(monster.ForceLockToTarget(true), "Force lock starts.");

        player.GlobalPosition = new Vector2(4000, 0);
        await Frames(30);
        Assert(monster.State == MonsterState.Chasing, "Forced lock does not immediately disengage when player runs away.");
        Assert(monster.IsForceLocked, "Forced lock remains active while skill is active.");

        monster.ClearForceLock();
        await Frames(30);
        Assert(monster.State != MonsterState.Chasing, "Clearing forced lock restores normal disengage behavior.");
        GD.Print("MONSTER FORCE LOCK PASSED");
        GetTree().Quit();
    }

    private void Assert(bool condition, string message)
    {
        if (condition) return;
        GD.PushError($"MONSTER FORCE LOCK FAILED: {message}");
        GetTree().Quit(1);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}
