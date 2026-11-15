using Godot;
using Nago.Actors;
using Nago.Monsters;

namespace Nago.Tests;

/// <summary>独立验证怪物“走到源入口→延迟→目标入口进入”的测试夹具。</summary>
public partial class MonsterPortalTransitionTest : Node
{
    private int _frames;

    public override void _Ready() => _ = RunAsync();

    private async Task RunAsync()
    {
        PlayerController player = GetNode<PlayerController>("Player");
        player.DebugInvincible = false;
        MonsterController monster = GetNode<MonsterController>("Monster");
        monster.SetTarget(player);

        await Frames(4);
        if (monster.State != MonsterState.Chasing)
        {
            Fail($"Monster did not acquire the player; state={monster.State}.");
            return;
        }

        Vector2 sourcePortal = new(320, 0);
        Vector2 destinationArrival = new(640, 0);
        Vector2 start = monster.GlobalPosition;
        if (!monster.BeginPortalTransition(sourcePortal, destinationArrival, "destination"))
        {
            Fail("Monster refused a portal transition while chasing.");
            return;
        }

        bool reachedSource = false;
        for (int i = 0; i < 180; i++)
        {
            await Frames(1);
            if (monster.GlobalPosition.DistanceTo(sourcePortal) <= monster.MarkerArrivalDistance + 1)
            {
                reachedSource = true;
                break;
            }
        }

        if (!reachedSource)
        {
            Fail($"Monster did not walk to the source portal; start={start}, current={monster.GlobalPosition}.");
            return;
        }

        if (monster.GlobalPosition.DistanceTo(destinationArrival) < 1)
        {
            Fail("Monster entered the destination before the transition delay completed.");
            return;
        }

        for (int i = 0; i < 180; i++)
        {
            await Frames(1);
            if (monster.GlobalPosition.DistanceTo(destinationArrival) < 1)
            {
                GD.Print("MONSTER PORTAL TRANSITION PASSED");
                GetTree().Quit();
                return;
            }
        }

        Fail($"Monster did not arrive at the destination portal; current={monster.GlobalPosition}.");
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _frames++;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private void Fail(string message)
    {
        GD.PushError($"MONSTER PORTAL TRANSITION FAILED after {_frames} frames: {message}");
        GetTree().Quit(1);
    }
}
