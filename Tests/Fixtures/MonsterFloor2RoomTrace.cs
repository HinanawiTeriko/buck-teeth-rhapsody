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
    public override async void _Ready()
    {
        try
        {
            await RunAsync();
        }
        catch (Exception exception)
        {
            GD.PushError($"MONSTER FLOOR AND ROOM TRANSITIONS FAILED: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunAsync()
    {
        GameRoot game = GetNode<GameRoot>("Game");
        // 保持同点追击断言，死亡由独立夹具验证。
        game.Death.ProcessMode = ProcessModeEnum.Disabled;
        MonsterController monster = GetNode<MonsterController>("Game/World/Monsters/MainMonster");
        monster.RestartPatrolAtSpawn();
        PlayerController player = game.World.Player;
        player.DebugInvincible = false;
        CorridorArea corridor1 = (CorridorArea)game.World.Areas["corridor_1"];
        PortalInteractable stairs1 = corridor1.GetNode<PortalInteractable>("Exits/StairsLeft");

        Assert(await game.World.TravelAsync("corridor_1", "StairsLeft"), "Set up the player on the first floor.");
        player.WarpTo(stairs1.GlobalPosition);
        monster.GlobalPosition = player.GlobalPosition + new Vector2(-300, 0);
        monster.SetAreaContext("corridor_1");
        monster.SetTarget(player);
        await Frames(6);
        PrintState("before floor transition", game, monster);

        bool upstairs = await TravelWhileCheckingPause(game, "corridor_2", "StairsLeft");
        await WaitForAreaAsync(monster, "corridor_2", 360);
        PrintState($"after stairs transition={upstairs}", game, monster);
        Assert(monster.CurrentAreaId == "corridor_2", "Monster entered the destination floor through the stairs.");
        Assert(monster.GlobalPosition.IsEqualApprox(player.GlobalPosition),
            "A stationary player and a pursuing monster arrive at the same stair center.");
        await Frames(4);
        Assert(monster.CurrentAreaId == "corridor_2" && monster.State == MonsterState.Chasing,
            "Sharing the stair center does not trigger another transfer.");

        CorridorArea corridor2 = (CorridorArea)game.World.Areas["corridor_2"];
        PortalInteractable door = corridor2.GetNode<PortalInteractable>("Doors/Door11");
        player.WarpTo(door.GlobalPosition);
        monster.GlobalPosition = player.GlobalPosition + new Vector2(-300, 0);
        monster.SetAreaContext("corridor_2");
        monster.SetTarget(player);
        await Frames(6);
        PrintState("before room transition", game, monster);

        bool entered = await TravelWhileCheckingPause(game, "room_201", "Front");
        await WaitForAreaAsync(monster, "room_201", 360);
        PrintState($"after room transition={entered}", game, monster);
        Assert(monster.CurrentAreaId == "room_201", "Monster entered the room through its front door.");
        PortalInteractable front = game.World.CurrentArea.GetNode<PortalInteractable>("Exits/FrontDoor");
        Assert(monster.GlobalPosition.IsEqualApprox(front.InteractionPosition),
            "The monster enters at the center of the room door.");
        Assert(monster.State == MonsterState.Chasing && monster.Sprite.IsVisibleInTree(),
            "The monster continues pursuing a player at the room entrance.");

        RoomArea room201 = (RoomArea)game.World.Areas["room_201"];
        player.WarpTo(room201.GlobalPosition + new Vector2(3200, room201.WalkY));
        await Frames(120);
        await WaitForAreaAsync(monster, "corridor_2", 360);
        Assert(monster.CurrentAreaId == "corridor_2", "A monster that loses aggro in a room returns through its room door.");
        Assert(monster.State == MonsterState.Patrolling || monster.State == MonsterState.TransitionToPortal,
            "The returning monster resumes patrol logic instead of reacquiring the player.");

        player.WarpTo(front.InteractionPosition);
        Assert(await game.World.TravelAsync("corridor_2", "Door11"), "The player leaves the dorm.");
        monster.SetAreaContext("corridor_2");
        monster.GlobalPosition = door.InteractionPosition - new Vector2(300, 0);
        monster.Disengage();
        await Frames(6);
        Assert(monster.State == MonsterState.Chasing, "The monster acquires the player again in the corridor.");
        Assert(await game.World.TravelAsync("room_201", "Front"), "The player enters the dorm again.");
        player.WarpTo(front.InteractionPosition + new Vector2(850, 0));
        await WaitForAreaAsync(monster, "room_201", 360);
        Assert(monster.CurrentAreaId == "room_201", "The monster follows the door even if the player runs ahead.");
        Assert(monster.State != MonsterState.Chasing,
            "Room entry checks detection range even when the player is still within ordinary disengage range.");
        GD.Print("MONSTER FLOOR AND ROOM TRANSITIONS PASSED");
        GetTree().Quit();
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private void PrintState(string label, GameRoot game, MonsterController monster) =>
        GD.Print($"TRACE {label}: area={game.World.CurrentArea.AreaId} player={game.World.Player.GlobalPosition} monster={monster.GlobalPosition} state={monster.State} monsterArea={monster.CurrentAreaId} targetArea={monster.TargetAreaId}");

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async Task WaitForAreaAsync(MonsterController monster, string areaId, int maxFrames)
    {
        for (int i = 0; i < maxFrames && monster.CurrentAreaId != areaId; i++)
            await Frames(1);
    }

    private async Task<bool> TravelWhileCheckingPause(GameRoot game, string areaId, string spawnId)
    {
        Vector2 playerBefore = game.World.Player.GlobalPosition;
        Task<bool> travel = game.World.TravelAsync(areaId, spawnId);
        Assert(GetTree().Paused, "SceneTree pauses for the visual transition.");
        bool result = await travel;
        Assert(game.World.Player.GlobalPosition != playerBefore,
            "Player moves after the transition completes.");
        Assert(!GetTree().Paused, "SceneTree pause is restored after the transition.");
        return result;
    }
}
