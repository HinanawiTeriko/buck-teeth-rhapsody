using Godot;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Interaction;
using Nago.World;

namespace Nago.Tests;

/// <summary>验证空房间无法被传送到，六个已有背景的剧情房间与楼梯保留连接。</summary>
public partial class EmptyRoomPortalsTest : Node
{
    public override void _Ready() => CallDeferred(nameof(Run));

    private async void Run()
    {
        try
        {
            GameRoot game = GetNode<GameRoot>("Game");
            game.Transition.FadeDuration = 0;
            game.World.Player.DebugInvincible = true;
            game.State.SetFlag(Classroom105Story.NotesRemovedFlag);
            string start = game.World.CurrentArea.AreaId;
            RoomArea[] empty = game.World.Areas.Values.OfType<RoomArea>().Where(room => !room.HasNode("Artwork")).ToArray();
            Require(empty.Length == 12, "There are twelve unauthored room interiors.");
            foreach (RoomArea room in empty)
            {
                Require(!room.GetInteractables().OfType<PortalInteractable>().Any(), "Empty rooms have no remaining exit portals.");
                Require(!await game.World.TravelAsync(room.AreaId, "Front") && !await game.World.TravelAsync(room.AreaId, "Back")
                    && game.World.CurrentArea.AreaId == start && game.State.CanExplore,
                    "Neither former room endpoint can be reached or change the current game state.");
            }
            foreach (WorldAreaBase area in game.World.Areas.Values)
                foreach (PortalInteractable portal in area.GetInteractables().OfType<PortalInteractable>().Where(portal => portal.InteractionEnabled))
                    Require(game.World.HasDestination(portal.TargetAreaId, portal.TargetSpawnId)
                        && !empty.Any(room => room.AreaId == portal.TargetAreaId), "Every remaining portal points to an authored room or corridor.");
            Require(game.World.Areas["corridor_1"].GetNode("Doors/Door04") is Classroom106Entrance,
                "The classroom 106 entrance retains its dialogue before assembly and has a configured destination.");
            foreach (string area in new[] { "room_105", "room_205", "hall", "room_201", "room_106", "room_101" })
                Require(await game.World.TravelAsync(area, "Front"), "Authored rooms keep their destination markers.");
            Require(await game.World.TravelAsync("corridor_2", "StairsLeft")
                && await game.World.TravelAsync("corridor_1", "StairsLeft"), "Both staircase landings remain reachable.");
            GD.Print("EMPTY ROOM PORTALS PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"EMPTY ROOM PORTALS FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
