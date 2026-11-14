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

            await CheckStartupPursuitAsync(game, monster);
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


            await CheckRapidReturnAsync(game, monster, stairs);
            await CheckCancelledTravelAsync(game, monster);
            await CheckContinuedTravelAsync(game, monster, stairs);
            await CheckTravelWithoutPortalAsync(game, monster, stairs);
            await CheckPatrolDuringTravelAsync(game, monster, stairs);
            GD.Print($"MONSTER BEHAVIOR CONTRACT PASSED: {_assertions} assertions");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"MONSTER BEHAVIOR CONTRACT FAILED after {_assertions} assertions: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task CheckStartupPursuitAsync(GameRoot game, MonsterController monster)
    {
        WorldAreaBase corridor = game.World.CurrentArea;
        PortalInteractable door = corridor.GetNode<PortalInteractable>("Doors/Door01");
        MonsterPatrolMarker firstMarker = game.GetNode<MonsterPatrolMarker>("World/Monsters/PatrolMarkers/Marker01");
        Vector2 playerStart = game.World.Player.GlobalPosition;
        Assert(game.World.Areas["room_WC1"].WorldBounds.HasPoint(firstMarker.GlobalPosition)
            && corridor.WorldBounds.HasPoint(firstMarker.GlobalPosition),
            "The first authored patrol marker overlaps the corridor and WC1 bounds.");

        await WaitUntil(() => monster.IsPortalTransitionPending || monster.GlobalPosition.X < door.InteractionPosition.X - 40, 240);
        Assert(!monster.IsPortalTransitionPending && monster.CurrentAreaId == corridor.AreaId,
            "The first corridor marker cannot route the monster through the WC1 portal.");
        Assert(monster.GlobalPosition.X < door.InteractionPosition.X - 40 && monster.State == MonsterState.Chasing,
            "The monster walks past the WC1 door while chasing the stationary player.");
        Assert(game.World.CurrentArea == corridor && game.World.Player.GlobalPosition.IsEqualApprox(playerStart),
            "The player stays at the original spawn without using a portal.");
    }

    private async Task CheckRapidReturnAsync(GameRoot game, MonsterController monster, PortalInteractable stairs)
    {
        Assert(await game.World.TravelAsync("corridor_1", "StairsLeft"), "Return to the first floor.");
        PlayerController player = game.World.Player;
        monster.Disengage();
        monster.SetAreaContext("corridor_1");
        monster.GlobalPosition = stairs.InteractionPosition - new Vector2(300, 0);
        monster.SetTarget(player);
        await Frames(4);
        Assert(monster.State == MonsterState.Chasing, "Monster chases on the original floor.");

        await stairs.InteractAsync(game.Context, CancellationToken.None);
        Assert(game.World.CurrentArea.AreaId == "corridor_2", "The player uses the stairs to go upstairs.");
        Assert(monster.IsPortalTransitionPending, "The monster starts walking towards the stairs.");
        Vector2 before = monster.GlobalPosition;
        Assert(await game.World.TravelAsync("corridor_1", "StairsLeft"), "The player returns before the monster arrives.");
        Assert(monster.State == MonsterState.Chasing && !monster.IsPortalTransitionPending,
            "A monster already in the player's area resumes direct pursuit.");
        Assert(monster.GlobalPosition.IsEqualApprox(before), "The monster stays frozen during the fade.");
        await Frames(170);
        Assert(monster.CurrentAreaId == "corridor_1" && monster.State == MonsterState.Chasing,
            "The obsolete trip cannot complete after the player returns.");
    }

    private async Task CheckCancelledTravelAsync(GameRoot game, MonsterController monster)
    {
        using var cancellation = new CancellationTokenSource();
        Vector2 before = monster.GlobalPosition;
        Task<bool> travel = game.World.TravelAsync("corridor_2", "StairsLeft", cancellation.Token);
        cancellation.Cancel();
        try
        {
            await travel;
            throw new InvalidOperationException("Cancelled travel completed.");
        }
        catch (OperationCanceledException)
        {
            Assert(!GetTree().Paused && game.World.CurrentArea.AreaId == "corridor_1",
                "Cancellation before activation restores the original area and unpauses the tree.");
            Assert(monster.State == MonsterState.Chasing && monster.GlobalPosition.IsEqualApprox(before),
                "Cancellation leaves the original pursuit in place.");
        }
    }

    private async Task CheckContinuedTravelAsync(GameRoot game, MonsterController monster, PortalInteractable stairs)
    {
        Assert(await game.World.TravelAsync("corridor_2", "StairsLeft"), "The player takes the stairs again.");
        Assert(monster.IsPortalTransitionPending, "The monster begins to follow the stair route.");
        PortalInteractable door = game.World.CurrentArea.GetNode<PortalInteractable>("Doors/Door11");
        game.World.Player.WarpTo(door.InteractionPosition);
        await door.InteractAsync(game.Context, CancellationToken.None);
        Assert(game.World.CurrentArea.AreaId == "room_201", "The player takes a second portal.");
        Assert(!monster.IsPortalTransitionPending && monster.State != MonsterState.Chasing,
            "The second portal cannot redirect a monster still on the first floor.");
        await Frames(170);
        Assert(monster.CurrentAreaId == "corridor_1", "The obsolete stair route never transfers the monster.");
        Assert(await game.World.TravelAsync("corridor_1", "StairsLeft"), "Return to the first floor for the next case.");
        monster.GlobalPosition = stairs.InteractionPosition - new Vector2(260, 0);
        await Frames(4);
        Assert(monster.State == MonsterState.Chasing, "The monster can reacquire a player back on the first floor.");
    }

    private async Task CheckTravelWithoutPortalAsync(GameRoot game, MonsterController monster, PortalInteractable stairs)
    {
        PlayerController player = game.World.Player;
        player.WarpTo(stairs.InteractionPosition - new Vector2(400, 0));
        monster.GlobalPosition = player.GlobalPosition - new Vector2(100, 0);
        await Frames(4);
        Assert(monster.State == MonsterState.Chasing, "The monster keeps chasing near the stairs.");
        Assert(await game.World.TravelAsync("corridor_2", "StairsLeft"), "A scripted transfer can use the stair landing.");
        Assert(!monster.IsPortalTransitionPending && monster.State != MonsterState.Chasing,
            "Travel away from the source door cannot send the monster through it.");
    }

    private async Task CheckPatrolDuringTravelAsync(GameRoot game, MonsterController monster, PortalInteractable stairs)
    {
        MonsterPatrolMarker marker = game.GetNode<MonsterPatrolMarker>("World/Monsters/PatrolMarkers/Marker01");
        PortalInteractable upstairs = game.World.CurrentArea.GetNode<PortalInteractable>("Exits/StairsLeft");
        foreach (MonsterPatrolMarker other in marker.GetParent().GetChildren().OfType<MonsterPatrolMarker>())
            other.Enabled = other == marker;
        marker.AreaId = "";
        marker.GlobalPosition = upstairs.InteractionPosition + new Vector2(150, 0);
        monster.RefreshPatrolMarkers();
        monster.GlobalPosition = stairs.InteractionPosition - new Vector2(200, 0);
        await Frames(4);
        Assert(monster.IsPortalTransitionPending, "The marker on the second floor starts a patrol trip through the stairs.");

        game.World.Player.WarpTo(game.World.CurrentArea.GetNode<PortalInteractable>("Doors/Door11").InteractionPosition);
        Assert(await game.World.TravelAsync("room_201", "Front"), "The player goes into the dorm during the patrol.");
        Assert(monster.IsPortalTransitionPending, "Player travel leaves the pending patrol trip in place.");
        await WaitUntil(() => monster.CurrentAreaId == "corridor_2", 360);
        Assert(monster.CurrentAreaId == "corridor_2" && monster.State == MonsterState.Patrolling,
            "The patrol enters the upstairs corridor and continues towards its own marker.");
        Assert(monster.GlobalPosition.IsEqualApprox(upstairs.InteractionPosition),
            "The patrol enters the center of its stair portal.");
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
