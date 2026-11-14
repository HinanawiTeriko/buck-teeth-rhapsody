using Godot;
using Nago.Actors;
using Nago.Core;
using Nago.Interaction;
using Nago.Monsters;
using Nago.World;

namespace Nago.Tests;

/// <summary>回归验证：同一只怪物从一楼楼梯进入二楼，再从二楼房门进入房间。</summary>
public partial class MonsterFloor2RoomTrace : Node
{
    public override void _Ready() => _ = RunAsync();

    private async Task RunAsync()
    {
        GameRoot game = GetNode<GameRoot>("Game");
        MonsterController monster = GetNode<MonsterController>("Game/World/Monsters/MainMonster");
        PlayerController player = game.World.Player;
        CorridorArea corridor1 = (CorridorArea)game.World.Areas["corridor_1"];
        PortalInteractable stairs1 = corridor1.GetNode<PortalInteractable>("Exits/StairsLeft");

        player.WarpTo(stairs1.GlobalPosition);
        monster.GlobalPosition = player.GlobalPosition + new Vector2(-300, 0);
        monster.SetAreaContext("corridor_1");
        monster.SetTarget(player);
        await Frames(6);
        PrintState("before floor transition", game, monster);

        bool upstairs = await game.World.TravelAsync("corridor_2", "StairsLeft");
        await Frames(3);
        PrintState($"after stairs transition={upstairs}", game, monster);
        Assert(monster.CurrentAreaId == "corridor_2", "Monster entered the destination floor through the stairs.");

        CorridorArea corridor2 = (CorridorArea)game.World.Areas["corridor_2"];
        PortalInteractable door = corridor2.GetNode<PortalInteractable>("Doors/Door11");
        player.WarpTo(door.GlobalPosition);
        monster.GlobalPosition = player.GlobalPosition + new Vector2(-300, 0);
        monster.SetAreaContext("corridor_2");
        monster.SetTarget(player);
        await Frames(6);
        PrintState("before room transition", game, monster);

        bool entered = await game.World.TravelAsync("room_201", "Front");
        await Frames(3);
        PrintState($"after room transition={entered}", game, monster);
        Assert(monster.CurrentAreaId == "room_201", "Monster entered the room through its front door.");
        Assert(monster.GlobalPosition.DistanceTo(player.GlobalPosition) < 2,
            "Monster continues chasing after entering the room.");
        GD.Print("MONSTER FLOOR AND ROOM TRANSITIONS PASSED");
        GetTree().Quit();
    }

    private void Assert(bool condition, string message)
    {
        if (condition) return;
        GD.PushError($"MONSTER FLOOR AND ROOM TRANSITIONS FAILED: {message}");
        GetTree().Quit(1);
    }

    private void PrintState(string label, GameRoot game, MonsterController monster) =>
        GD.Print($"TRACE {label}: area={game.World.CurrentArea.AreaId} player={game.World.Player.GlobalPosition} monster={monster.GlobalPosition} state={monster.State} monsterArea={monster.CurrentAreaId} targetArea={monster.TargetAreaId}");

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}
