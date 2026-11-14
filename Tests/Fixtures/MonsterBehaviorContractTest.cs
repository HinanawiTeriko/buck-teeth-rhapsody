using Godot;
using Nago.Actors;
using Nago.Core;
using Nago.Interaction;
using Nago.Monsters;
using Nago.World;

namespace Nago.Tests;

/// <summary>
/// 怪物跨楼层/入口行为的黑盒契约夹具。
/// 该测试刻意不调用生产内部方法，只通过 WorldController 和公开怪物状态检查用户规则。
/// </summary>
public partial class MonsterBehaviorContractTest : Node
{
    private int _assertions;

    public override void _Ready() => _ = RunAsync();

    private async Task RunAsync()
    {
        try
        {
            GameRoot game = GetNode<GameRoot>("Game");
            MonsterController monster = GetNode<MonsterController>("Game/World/Monsters/MainMonster");
            PlayerController player = game.World.Player;
            CorridorArea corridor1 = (CorridorArea)game.World.Areas["corridor_1"];
            PortalInteractable stairs = corridor1.GetNode<PortalInteractable>("Exits/StairsLeft");

            player.WarpTo(stairs.GlobalPosition);
            monster.SetAreaContext("corridor_1");
            monster.SetTarget(player);
            monster.GlobalPosition = player.GlobalPosition + new Vector2(-260, 0);
            await Frames(8);
            Assert(monster.State == MonsterState.Chasing, "Monster acquires a visible player before the floor transition.");

            Task<bool> travel = game.World.TravelAsync("corridor_2", "StairsLeft");
            Assert(GetTree().Paused, "SceneTree is paused while the transition overlay is active.");
            bool completed = await travel;
            Assert(completed, "Floor transition completes.");
            await WaitUntil(() => monster.CurrentAreaId == "corridor_2", 360);
            Assert(monster.CurrentAreaId == "corridor_2", "Monster area context updates only after entering the target floor.");

            WorldAreaBase corridor2 = game.World.Areas["corridor_2"];
            Assert(corridor2.TryGetSpawn("StairsLeft", out Vector2 center), "Target stair arrival exists.");
            Assert(monster.GlobalPosition.DistanceTo(center) < 1.0f,
                "Monster enters the target portal at its center.");
            Assert(monster.State == MonsterState.Chasing, "Monster continues chasing after entering the target floor.");

            GD.Print($"MONSTER BEHAVIOR CONTRACT PASSED: {_assertions} assertions");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"MONSTER BEHAVIOR CONTRACT FAILED after {_assertions} assertions: {exception}");
            GetTree().Quit(1);
        }
    }

    private void Assert(bool condition, string message)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private async Task WaitUntil(Func<bool> predicate, int maxFrames)
    {
        for (int i = 0; i < maxFrames && !predicate(); i++) await Frames(1);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}
