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
            // 保持同点追击断言，死亡由独立夹具验证。
            game.Death.ProcessMode = ProcessModeEnum.Disabled;
            MonsterController monster = GetNode<MonsterController>("Game/World/Monsters/MainMonster");
            monster.RestartPatrolAtSpawn();
            PlayerController player = game.World.Player;
            player.DebugInvincible = false;
            CorridorArea corridor1 = (CorridorArea)game.World.Areas["corridor_1"];
            PortalInteractable stairs = corridor1.GetNode<PortalInteractable>("Exits/StairsLeft");

            if (OS.GetCmdlineUserArgs().Contains("--patrol-loop"))
            {
                await CheckPatrolLoopAsync(game, monster, corridor1);
                GD.Print($"MONSTER PATROL LOOP PASSED: {_assertions} assertions");
                GetTree().Quit();
                return;
            }

            await CheckCorridorPursuitAsync(game, monster, corridor1);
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

    private async Task CheckPatrolLoopAsync(GameRoot game, MonsterController monster, CorridorArea corridor1)
    {
        WorldAreaBase dorm = game.World.CurrentArea;
        Assert(dorm.AreaId == "room_201" && dorm.TryGetSpawn("Initial", out Vector2 spawn)
            && game.World.Player.GlobalPosition.IsEqualApprox(spawn), "Player spawns at the authored marker in 201.");
        Vector2 playerStart = game.World.Player.GlobalPosition;
        var first = game.GetNode<MonsterPatrolMarker>("World/Monsters/PatrolMarkers/Marker01");
        Assert(monster.CurrentAreaId == corridor1.AreaId
            && monster.GlobalPosition.IsEqualApprox(first.GlobalPosition), "Monster spawns at the first corridor patrol marker.");

        var markers = game.GetNode("World/Monsters/PatrolMarkers").GetChildren().OfType<MonsterPatrolMarker>()
            .Where(marker => marker.Enabled && marker.RouteId == monster.PatrolRouteId)
            .OrderBy(marker => marker.Order).ToArray();
        Assert(markers.Length == 4, "The route has two endpoint markers per floor.");

        var (left1, right1, left2, right2) = (markers[0], markers[1], markers[2], markers[3]);
        await CheckPatrolEndpointAsync(monster, right1);
        await CheckPatrolStairsAsync(game.World, monster, "corridor_2");
        await CheckPatrolEndpointAsync(monster, left2);
        await CheckPatrolEndpointAsync(monster, right2);
        await CheckPatrolStairsAsync(game.World, monster, "corridor_1");
        await CheckPatrolEndpointAsync(monster, left1);
        await CheckPatrolEndpointAsync(monster, right1);
        Assert(game.World.CurrentArea == dorm && game.World.Player.GlobalPosition.IsEqualApprox(playerStart),
            "The player stays in 201 throughout the patrol and the start of the next lap.");
    }

    private async Task CheckPatrolEndpointAsync(MonsterController monster, MonsterPatrolMarker marker)
    {
        bool AtMarker() => monster.CurrentAreaId == marker.AreaId
            && monster.GlobalPosition.DistanceTo(marker.GlobalPosition) <= monster.MarkerArrivalDistance;

        await WaitUntil(() => AtMarker() || monster.IsPortalTransitionPending, 9000);
        Assert(AtMarker() && monster.State == MonsterState.Patrolling,
            $"The monster reaches {marker.Name} on foot before changing floors.");
    }

    private async Task CheckPatrolStairsAsync(WorldController world, MonsterController monster, string destinationAreaId)
    {
        string sourceAreaId = monster.CurrentAreaId;
        var source = world.Areas[sourceAreaId].GetNode<PortalInteractable>("Exits/StairsLeft");
        var destination = world.Areas[destinationAreaId].GetNode<PortalInteractable>("Exits/StairsLeft");
        await WaitUntil(() => monster.IsTransitionFollowPending || monster.CurrentAreaId != sourceAreaId, 9000);
        Assert(monster.CurrentAreaId == sourceAreaId && monster.IsTransitionFollowPending
            && monster.GlobalPosition.DistanceTo(source.InteractionPosition) <= monster.MarkerArrivalDistance,
            "The monster walks to the source stairs before switching floors.");
        await WaitUntil(() => monster.CurrentAreaId != sourceAreaId, 360);
        Assert(monster.CurrentAreaId == destinationAreaId && monster.GlobalPosition.IsEqualApprox(destination.InteractionPosition),
            "The monster switches floors at the center of the destination stairs.");
    }

    private async Task CheckCorridorPursuitAsync(GameRoot game, MonsterController monster, CorridorArea corridor)
    {
        Assert(await game.World.TravelAsync(corridor.AreaId, "Initial"), "The player moves to the first-floor spawn for the WC1 regression.");
        Vector2 formerDoorPosition = corridor.GlobalPosition + new Vector2(609.48083f, corridor.WalkY);
        MonsterPatrolMarker firstMarker = game.GetNode<MonsterPatrolMarker>("World/Monsters/PatrolMarkers/Marker01");
        // 此用例保留全局标记的坐标推断，生产路线则显式配置各标记的 AreaId。
        firstMarker.AreaId = "";
        firstMarker.GlobalPosition = formerDoorPosition + new Vector2(190, 0);
        monster.GlobalPosition = formerDoorPosition + new Vector2(590, 0);
        monster.Disengage();
        Vector2 playerStart = game.World.Player.GlobalPosition;
        Assert(game.World.Areas["room_WC1"].WorldBounds.HasPoint(firstMarker.GlobalPosition)
            && corridor.WorldBounds.HasPoint(firstMarker.GlobalPosition),
            "The patrol marker overlaps the corridor and WC1 bounds.");

        await WaitUntil(() => monster.IsPortalTransitionPending || monster.GlobalPosition.X < formerDoorPosition.X - 40, 420);
        Assert(!monster.IsPortalTransitionPending && monster.CurrentAreaId == corridor.AreaId,
            "The first corridor marker cannot route the monster through the WC1 portal.");
        Assert(monster.GlobalPosition.X < formerDoorPosition.X - 40 && monster.State == MonsterState.Chasing,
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
