using Godot;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Interaction;
using Nago.Inventory;
using Nago.Puzzles;
using Nago.World;

namespace Nago.Tests;

/// <summary>检查36预置点、12候选中八瓶、正式图与前景关系、无重复刷新及开局点位可拾取。</summary>
public partial class SoyMilkSpawnsTest : Node
{
    public override void _Ready() => CallDeferred(nameof(Run));

    private async void Run()
    {
        try
        {
            GameRoot game = GetNode<GameRoot>("Game");
            var spawner = game.GetNode<SoyMilkSpawner>("SoyMilkSpawner");
            game.World.Player.DebugInvincible = true;
            game.Transition.FadeDuration = 0;
            game.State.SetFlag(Classroom105Story.DeskApproachedFlag);
            game.State.SetFlag(Classroom105Story.NotesRemovedFlag);
            game.State.SetFlag(PrincipalOfficeStory.EnteredFlag);
            game.State.SetFlag(PrincipalOfficeStory.EmailReadFlag);
            game.State.SetFlag(ClassroomMultimedia.WatchedFlag);
            game.State.SetFlag("story.sheet_music.assembled");
            // 豆奶验收直接走过音乐地板，不触发独立已验证的音乐室开场对白。
            game.World.Areas["room_205"].GetNode<MusicRoomPuzzle>("Piano").SetPhysicsProcess(false);
            await Frames(3);
            Require(spawner.Points.Count == 36 && spawner.SelectedPoints.Count == 8,
                "Eighteen authored rooms have two fixed points; each start activates eight bottles.");
            foreach (RoomArea room in game.World.Areas.Values.OfType<RoomArea>())
            {
                SoyMilkSpawnPoint[] points = room.GetInteractables().OfType<SoyMilkSpawnPoint>().ToArray();
                Require(points.Length == 2, "Every room contains exactly two preauthored milk points.");
                foreach (SoyMilkSpawnPoint point in points)
                {
                    Require(point.Item?.Icon?.ResourcePath.EndsWith("/豆奶.png") == true && point.Quantity == 1,
                        "Every point uses the official milk asset and represents one bottle.");
                    Sprite2D art = point.GetNode<Sprite2D>("Artwork");
                    Require(art.ZIndex < 20 && art.Texture.ResourcePath.EndsWith("/豆奶.png"),
                        "The milk is rendered below foreground z20 rather than punching through it.");
                    foreach (InteractableBase other in room.GetInteractables().Where(other => other != point && other.InteractionEnabled))
                        Require(Mathf.Abs(other.Position.X - point.Position.X) >= 280 || other is SoyMilkSpawnPoint,
                            $"Milk point {room.AreaId}/{point.Name} does not overlap {other.Name}.");
                }
                if (!room.HasNode("Artwork")) Require(points.All(point => !point.IsSpawned && !point.Visible && !point.InteractionEnabled),
                    "Empty rooms keep future markers without consuming the eight available bottles.");
            }
            Require(spawner.SelectedPoints.All(point => point.Visible && point.InteractionEnabled), "Selected bottles are initially available.");
            string[] before = spawner.SelectedPoints.Select(point => point.GetPath().ToString()).Order().ToArray();
            spawner.Bind(game.World);
            Require(before.SequenceEqual(spawner.SelectedPoints.Select(point => point.GetPath().ToString()).Order()),
                "Binding again cannot reroll or restore already collected pickups.");
            if (DisplayServer.GetName() != "headless" && OS.GetCmdlineUserArgs().Contains("--capture"))
            {
                // 图形验收覆盖12个候选点，而非只覆盖本次随机中的8个；预览后恢复原开局选择。
                foreach (SoyMilkSpawnPoint point in spawner.Points)
                {
                    var room = point.GetParent().GetParent<RoomArea>();
                    if (!room.HasNode("Artwork")) continue;
                    bool selected = point.IsSpawned;
                    point.ActivateSpawn(true);
                    Require(await game.World.TravelAsync(room.AreaId, "Front"), "Preview enters each authored room.");
                    game.World.Player.WarpTo(room.ProjectToGround(point.GlobalPosition + Vector2.Left * 125));
                    game.World.Player.Camera.ResetSmoothing();
                    game.World.Player.Camera.ForceUpdateScroll();
                    await Frames(4);
                    await Capture(game, room, point);
                    point.ActivateSpawn(selected);
                }
            }
            int count = 0;
            foreach (SoyMilkSpawnPoint point in spawner.SelectedPoints)
            {
                var room = point.GetParent().GetParent<RoomArea>();
                Require(await game.World.TravelAsync(room.AreaId, "Front"), "Every selected bottle is in a room with a real entrance.");
                game.World.Player.WarpTo(room.ProjectToGround(point.GlobalPosition + Vector2.Left * 125));
                game.World.Player.Camera.ResetSmoothing();
                game.World.Player.Camera.ForceUpdateScroll();
                await Frames(4);
                Require(point.CanInteract(game.Context), "A selected point is collectable when the player stands in front of it.");
                for (int i = 0; i < 180 && game.Interactions.Focused != point; i++) await Frames(1);
                Require(game.Interactions.Focused == point && point.GetNode<Sprite2D>("InteractionPrompt").IsVisibleInTree(),
                    "Standing in front of the visible bottle selects its F interaction.");
                await Capture(game, room, point);
                using var press = new InputEventKey { PhysicalKeycode = Key.F, Pressed = true };
                using var release = new InputEventKey { PhysicalKeycode = Key.F };
                GetViewport().PushInput(press);
                GetViewport().PushInput(release);
                for (int i = 0; i < 180 && !point.IsPickedUp; i++) await Frames(1);
                count++;
                Require(point.IsPickedUp && !point.Visible && !point.CanInteract(game.Context)
                    && game.Inventory.GetQuantity("item.soy_milk") == count, "One pickup adds one bottle and cannot be collected twice.");
                await game.World.TravelAsync(room.AreaId, "Front");
                await Frames(2);
                Require(!point.Visible && point.IsPickedUp, "Room re-entry preserves a collected spawn.");
            }
            Require(game.Inventory.GetQuantity("item.soy_milk") == 8, "Exactly eight startup bottles can be collected.");
            GD.Print("SOY MILK SPAWNS PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"SOY MILK SPAWNS FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private async Task Capture(GameRoot game, RoomArea room, SoyMilkSpawnPoint point)
    {
        string[] args = OS.GetCmdlineUserArgs();
        int index = Array.IndexOf(args, "--capture");
        if (DisplayServer.GetName() == "headless" || index < 0 || index + 1 >= args.Length) return;
        Sprite2D art = point.GetNode<Sprite2D>("Artwork");
        // 实际绘制时比较前景开关前后的瓶身位置；点位本身必须没有被前景明显盖住。
        game.VisibilityMask.Visible = false;
        game.World.Player.Sprite.Visible = false;
        bool roomProcess = room.IsProcessing();
        room.SetProcess(false);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Vector2 center = art.GetGlobalTransformWithCanvas().Origin;
        using Image actual = GetViewport().GetTexture().GetImage();
        room.Foreground.Hide();
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image withoutForeground = GetViewport().GetTexture().GetImage();
        int cx = (int)(center.X * actual.GetWidth() / GetViewport().GetVisibleRect().Size.X);
        int cy = (int)(center.Y * actual.GetHeight() / GetViewport().GetVisibleRect().Size.Y);
        Require(cx >= 0 && cx < actual.GetWidth() && cy >= 0 && cy < actual.GetHeight(),
            $"Bottle {room.AreaId}/{point.Name} lies inside camera: center={center}, sampled=({cx},{cy}), size={actual.GetWidth()}x{actual.GetHeight()}, mode={game.State.Mode}, player={game.World.Player.GlobalPosition}.");
        Color a = actual.GetPixel(cx, cy), b = withoutForeground.GetPixel(cx, cy);
        System.IO.Directory.CreateDirectory(args[index + 1]);
        actual.SavePng(System.IO.Path.Combine(args[index + 1], room.AreaId + "-" + point.Name + "-foreground.png"));
        withoutForeground.SavePng(System.IO.Path.Combine(args[index + 1], room.AreaId + "-" + point.Name + "-without-foreground.png"));
        Require(Mathf.Abs(a.R - b.R) + Mathf.Abs(a.G - b.G) + Mathf.Abs(a.B - b.B) < .15f,
            $"Bottle {room.AreaId}/{point.Name} remains visible below the foreground at ({cx},{cy}): foreground={a}, without={b}.");
        room.Foreground.Show();
        room.SetProcess(roomProcess);
        game.VisibilityMask.Visible = true;
        game.World.Player.Sprite.Visible = true;
        System.IO.Directory.CreateDirectory(args[index + 1]);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image presented = GetViewport().GetTexture().GetImage();
        presented.SavePng(System.IO.Path.Combine(args[index + 1], room.AreaId + "-" + point.Name + ".png"));
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
