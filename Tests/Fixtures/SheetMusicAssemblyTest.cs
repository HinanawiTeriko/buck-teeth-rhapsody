using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Puzzles;

namespace Nago.Tests;

/// <summary>验证教室 A 出门条件、五块拼图、取消恢复、完成特写及防重复播放。</summary>
public partial class SheetMusicAssemblyTest : Node
{
    private GameRoot _game = null!;
    private RichTextLabel _text = null!;

    public override void _Ready() => CallDeferred(nameof(Run));

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.World.Player.DebugInvincible = true;
            _game.Transition.FadeDuration = 0;
            _text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
            _game.State.SetFlag(Classroom105Story.DeskApproachedFlag);
            _game.State.SetFlag(Classroom105Story.NotesRemovedFlag);
            await Frames(3);
            await CheckExitAndStand();
            await CheckAssembly();
            GD.Print("SHEET MUSIC ASSEMBLY PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"SHEET MUSIC ASSEMBLY FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private async Task CheckExitAndStand()
    {
        await _game.World.TravelAsync("room_205", "Front");
        var stand = _game.World.CurrentArea.GetNode<MusicStandInteractable>("MusicStand");
        Require(!stand.CanInteract(_game.Context), "The music stand waits for the classroom A exit dialogue.");
        await _game.World.TravelAsync("room_105", "Front");
        var exit = _game.World.CurrentArea.GetNode<Classroom105Exit>("Exits/FrontDoor");
        await exit.InteractAsync(_game.Context, _game.State.Lifetime);
        Require(!_game.Dialogue.IsActive && !_game.State.HasFlag(Classroom105Exit.AssemblyAvailableFlag),
            "Leaving before collecting the classroom fragment does not start the new story.");
        await _game.World.TravelAsync("room_105", "Front");
        _game.State.SetFlag(ClassroomDeskInteractable.SheetMusicTakenFlag);
        await Until(() => exit.CanInteract(_game.Context));
        Task leave = exit.InteractAsync(_game.Context, _game.State.Lifetime);
        await Until(() => _game.Dialogue.IsActive);
        Require(_game.World.CurrentArea.AreaId == "corridor_1"
            && _text.Text == "乐谱碎片好像凑齐了，去音乐教室用乐谱架拼起来看看吧。",
            "The return-to-music line appears only after the actual portal transition.");
        Require(_game.Dialogue.GetNode<DialoguePortrait>("DialogueBox/Portrait").Texture is AtlasTexture calm
            && calm.Atlas.ResourcePath.EndsWith("/平和.png"), "The new exit line uses the latest calm portrait.");
        await Capture("105-exit-return-to-music");
        _game.Dialogue.Advance();
        await leave;
        Require(_game.State.HasFlag(Classroom105Exit.AssemblyAvailableFlag), "Finishing the line enables the music stand.");
        await _game.World.TravelAsync("room_105", "Front");
        await Until(() => exit.CanInteract(_game.Context));
        await exit.InteractAsync(_game.Context, _game.State.Lifetime);
        Require(!_game.Dialogue.IsActive, "Returning and leaving does not repeat the exit line.");
        await _game.World.TravelAsync("room_205", "Front");
        _game.World.Player.WarpTo(_game.World.CurrentArea.ProjectToGround(stand.GlobalPosition));
        _game.World.Player.Camera.ResetSmoothing();
        _game.World.Player.Camera.ForceUpdateScroll();
        await Until(() => _game.Interactions.Focused == stand);
        Require(stand.CanInteract(_game.Context) && stand.Position.X > 3300 && stand.Position.X < 3450,
            "The enabled entrance aligns with the leftmost pictured music stand.");
        await Capture("205-left-music-stand");
    }

    private async Task CheckAssembly()
    {
        var stand = _game.World.CurrentArea.GetNode<MusicStandInteractable>("MusicStand");
        int inventoryCount = _game.Inventory.Items.Values.Sum();
        Task use = stand.InteractAsync(_game.Context, _game.State.Lifetime);
        await Until(() => _game.Puzzles.HasActivePuzzle);
        SheetMusicAssembly puzzle = Current();
        var stage = puzzle.GetNode<Node2D>("AssemblyView/Frame/Stage");
        Require(GetTree().Paused && stage.GetNode<Node2D>("PlacedScore").GetChildren().OfType<Marker2D>().Count() == 5,
            "The preauthored puzzle has five placement markers and pauses exploration.");
        Require(stage.GetNode<TextureRect>("Stand").Texture is AtlasTexture standArt
            && standArt.Atlas.ResourcePath.EndsWith("/乐谱架.png"), "The stand uses its independent artwork so removed fragments leave no remnants.");
        for (int i = 1; i <= 5; i++)
        {
            Require(stage.GetNode<TextureRect>($"Fragments/Fragment{i}/Artwork").Texture is AtlasTexture loose
                && loose.Atlas.ResourcePath.EndsWith($"/待拼图{i}.png"), "Every source fragment uses its authored loose image.");
            Require(stage.GetNode<TextureRect>($"PlacedScore/Marker{i}/Piece").Texture is AtlasTexture placed
                && placed.Atlas.ResourcePath.EndsWith($"/拼图{i}.png")
                && stage.GetNode<Marker2D>($"PlacedScore/Marker{i}").Position.IsEqualApprox(placed.Region.Position),
                "Every destination preserves the shared source-canvas alignment of its placed fragment.");
        }
        await Capture("assembly-empty");
        await ResizeAndCheck(puzzle);
        await ClickFragment(puzzle, 4);
        await ClickFragment(puzzle, 2);
        stage.GetNode<Button>("Fragments/Fragment2").EmitSignal(Button.SignalName.Pressed);
        Require(_game.State.HasFlag(SheetMusicAssembly.PieceFlagPrefix + 4)
            && !_game.State.HasFlag(SheetMusicAssembly.AssembledFlag), "Partial and repeated clicks do not solve the puzzle.");
        await Capture("assembly-two-pieces");
        puzzle.Cancel();
        await use;
        Require(_game.State.CanExplore && !_game.State.HasFlag(SheetMusicAssembly.AssembledFlag),
            "Cancelling a partial puzzle returns exploration without completing it.");

        await Until(() => stand.CanInteract(_game.Context));
        use = stand.InteractAsync(_game.Context, _game.State.Lifetime);
        await Until(() => _game.Puzzles.HasActivePuzzle);
        puzzle = Current();
        Require(!puzzle.GetNode<Button>("AssemblyView/Frame/Stage/Fragments/Fragment2").Visible
            && !puzzle.GetNode<Button>("AssemblyView/Frame/Stage/Fragments/Fragment4").Visible,
            "Reopening preserves the pieces placed earlier in the session.");
        await ClickFragment(puzzle, 1);
        await ClickFragment(puzzle, 5);
        await Capture("assembly-four-pieces");
        await ClickFragment(puzzle, 3);
        await Until(() => _game.Dialogue.IsActive);
        Require(_text.Text == "这样就…完成了。" && _game.State.HasFlag(SheetMusicAssembly.AssembledFlag)
            && !puzzle.GetNode<Control>("AssemblyView").Visible,
            "Five placed fragments switch to the front close-up and the authored completion line.");
        var completed = puzzle.GetNode<TextureRect>("CompletedView/Artwork");
        Require(puzzle.GetNode<Control>("CompletedView").Visible && completed.IsVisibleInTree()
            && completed.Texture == puzzle.CompletedArtwork && completed.Texture is AtlasTexture score
            && score.Atlas.ResourcePath.EndsWith("/拼好的乐谱.png"),
            "Finishing switches to the supplied complete sheet in an enlarged front close-up.");
        await Capture("assembly-completed-dialogue");
        _game.Dialogue.Advance();
        await Until(() => !_game.Dialogue.IsActive && _game.State.HasFlag(SheetMusicAssembly.CompletionReadFlag));
        Require(_game.State.HasFlag(SheetMusicAssembly.CompletionReadFlag) && _game.Puzzles.HasActivePuzzle,
            "The finished score stays open for inspection after the reaction.");
        await Capture("assembly-completed-inspection");
        puzzle.Cancel();
        await use;
        Require(_game.Inventory.Items.Values.Sum() == inventoryCount, "Assembly does not duplicate or consume inventory rewards.");

        await Until(() => stand.CanInteract(_game.Context));
        use = stand.InteractAsync(_game.Context, _game.State.Lifetime);
        await Until(() => _game.Puzzles.HasActivePuzzle);
        puzzle = Current();
        Require(!puzzle.GetNode<Control>("AssemblyView").Visible && puzzle.GetNode<Control>("CompletedView").Visible
            && !_game.Dialogue.IsActive,
            "The assembled score can be viewed again without replaying its completion dialogue.");
        using var finish = new InputEventAction { Action = "interact", Pressed = true };
        puzzle._UnhandledInput(finish);
        await use;

        SheetMusicAssembly Current() => _game.Puzzles.GetNode<SheetMusicAssembly>("FullscreenContent/SheetMusicAssembly");
        async Task ClickFragment(SheetMusicAssembly view, int number)
        {
            Button button = view.GetNode<Button>($"AssemblyView/Frame/Stage/Fragments/Fragment{number}");
            // 使用真正的鼠标输入，验证源图的整张白色画布不会挡住其他碎片。
            Vector2 point = button.GetGlobalTransformWithCanvas() * (button.Size / 2);
            using var press = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, Pressed = true };
            using var release = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left };
            GetViewport().PushInput(press, inLocalCoords: true);
            GetViewport().PushInput(release, inLocalCoords: true);
            await Frames(2);
            Require(!button.Visible && view.GetNode<Control>($"AssemblyView/Frame/Stage/PlacedScore/Marker{number}/Piece").Visible,
                $"Clicking fragment {number} at {point} removes its source and reveals it at the corresponding preauthored marker.");
        }
    }

    private async Task ResizeAndCheck(SheetMusicAssembly puzzle)
    {
        if (DisplayServer.GetName() == "headless") return;
        Window window = GetWindow();
        Vector2I original = window.Size;
        try
        {
            window.Size = new Vector2I(1024, 768);
            await Frames(4);
            var stage = puzzle.GetNode<Node2D>("AssemblyView/Frame/Stage");
            Require(Mathf.IsEqualApprox(stage.Scale.X, stage.Scale.Y), "The reference interface scales uniformly in a 4:3 window.");
            Rect2 viewport = GetViewport().GetVisibleRect();
            for (int i = 1; i <= 5; i++)
            {
                Rect2 bounds = stage.GetNode<Button>($"Fragments/Fragment{i}").GetGlobalRect();
                Require(viewport.Encloses(bounds), "All five fragment click areas remain inside the resized viewport.");
            }
            await Capture("assembly-4x3");
        }
        finally
        {
            window.Size = original;
            await Frames(4);
        }
    }

    private async Task Capture(string name)
    {
        string[] args = OS.GetCmdlineUserArgs();
        int index = Array.IndexOf(args, "--capture");
        if (DisplayServer.GetName() == "headless" || index < 0 || index + 1 >= args.Length) return;
        if (_game.Dialogue.IsActive) _text.VisibleCharacters = -1;
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(args[index + 1]);
        using Image image = GetViewport().GetTexture().GetImage();
        Require(image.SavePng(System.IO.Path.Combine(args[index + 1], name + ".png")) == Error.Ok, "Save the actual story/puzzle rendering.");
    }

    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 420 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for sheet music story state.");
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
