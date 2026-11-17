using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Puzzles;

namespace Nago.Tests;

/// <summary>实际鼠标拖放覆盖线/线间、四拍顺序、调换音符、错误答案、完成、取消和窗口适配。</summary>
public partial class StaffNotePuzzleTest : Node
{
    private GameRoot _game = null!;
    private PackedScene _scene = null!;
    private bool _finished;
    private double _elapsed;

    public override void _Ready() => CallDeferred(nameof(Run));

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (!_finished && _elapsed > 35)
        {
            _finished = true;
            GD.PushError("STAFF NOTE PUZZLE FAILED: timed out.");
            GetTree().Quit(1);
        }
    }

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.World.Player.DebugInvincible = true;
            _scene = GD.Load<PackedScene>("res://Scenes/Puzzles/StaffNotePuzzle.tscn");
            await Frames(3);
            Task<PuzzleResult> session = Open();
            StaffNotePuzzle puzzle = Current();
            Require(_game.State.Mode == GameplayMode.Puzzle && GetTree().Paused && puzzle.PlacedDigits == "----",
                "The preauthored fullscreen staff owns puzzle input and begins with four unoccupied beats.");
            Require(puzzle.GetNode<TextureRect>("Frame/Stage/Artwork").Texture.ResourcePath.EndsWith("/mask_五线谱.png")
                && puzzle.GetNode<Sprite2D>("Frame/Stage/Notes/Note1/Artwork").Texture is AtlasTexture noteArt
                && noteArt.Atlas.ResourcePath.EndsWith("/音符.png"), "The staff and notes use the newly supplied production artwork.");
            await Capture("staff-initial");

            for (int note = 1; note <= 4; note++) await Drag(puzzle, note, StaffPoint(puzzle, note, 1));
            Require(!session.IsCompleted && puzzle.PlacedDigits == "1111", "A complete but incorrect arrangement stays editable.");
            await Drag(puzzle, 1, CanvasPoint(puzzle, new Vector2(1420, 1450)));
            Require(puzzle.PlacedDigits == "1111", "Dropping outside the staff restores the prior placement.");
            await Capture("staff-wrong");
            await CheckResize(puzzle);

            // 音符身份不对应密码位；将不同的音符放进已占拍，验证调换而不是固定图标顺序。
            await Drag(puzzle, 3, StaffPoint(puzzle, 1, 7));
            Require(puzzle.PlacedDigits == "7111" && !session.IsCompleted, "Beat one accepts the fourth line, numbered seven, and swaps its occupant.");
            await Drag(puzzle, 1, StaffPoint(puzzle, 2, 9));
            Require(puzzle.PlacedDigits == "7911", "Beat two accepts the fifth line, numbered nine.");
            await Drag(puzzle, 4, StaffPoint(puzzle, 3, 8));
            Require(puzzle.PlacedDigits == "7981", "Beat three accepts the gap between the fourth and fifth lines, numbered eight.");
            await Capture("staff-nearly-solved");
            await Drag(puzzle, 2, StaffPoint(puzzle, 4, 5));
            PuzzleResult result = await session;
            Require(result == new PuzzleResult("staff_note_106", PuzzleOutcome.Solved)
                && _game.State.CanExplore && !GetTree().Paused && !_game.Puzzles.HasActivePuzzle,
                "7985 immediately resolves to the caller and restores exploration without an extra confirm screen.");

            session = Open();
            puzzle = Current();
            await PressMouse(NotePoint(puzzle, 1));
            using (var cancel = new InputEventAction { Action = "cancel", Pressed = true })
                GetViewport().PushInput(cancel, inLocalCoords: true);
            result = await session;
            Require(result.Outcome == PuzzleOutcome.Cancelled && _game.State.CanExplore && !GetTree().Paused,
                "Esc also closes during an active drag and restores world input.");
            await ReleaseMouse(Vector2.Zero);

            using (var cancellation = new CancellationTokenSource())
            {
                session = Open(cancellation.Token);
                puzzle = Current();
                await PressMouse(NotePoint(puzzle, 1));
                cancellation.Cancel();
                try
                {
                    await session;
                    throw new InvalidOperationException("External cancellation must cancel the host task.");
                }
                catch (OperationCanceledException) { }
                await ReleaseMouse(Vector2.Zero);
                Require(_game.State.CanExplore && !GetTree().Paused && !_game.Puzzles.HasActivePuzzle
                    && !_game.Puzzles.HasNode("FullscreenContent/StaffNotePuzzle"),
                    "External cancellation releases the temporary scene and the fullscreen pause during a drag.");
            }

            _finished = true;
            GD.Print("STAFF NOTE PUZZLE PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            _finished = true;
            GD.PushError($"STAFF NOTE PUZZLE FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private Task<PuzzleResult> Open(CancellationToken token = default) => _game.Puzzles.OpenAsync(_scene, _game.Context, token);
    private StaffNotePuzzle Current() => _game.Puzzles.GetNode<StaffNotePuzzle>("FullscreenContent/StaffNotePuzzle");

    private static Vector2 NotePoint(StaffNotePuzzle puzzle, int note) =>
        puzzle.GetNode<Node2D>($"Frame/Stage/Notes/Note{note}").GetGlobalTransformWithCanvas().Origin;

    private static Vector2 CanvasPoint(StaffNotePuzzle puzzle, Vector2 point) =>
        puzzle.GetNode<Node2D>("Frame/Stage").GetGlobalTransformWithCanvas() * point;

    private static Vector2 StaffPoint(StaffNotePuzzle puzzle, int beat, int digit)
    {
        Control staff = puzzle.GetNode<Control>("Frame/Stage/Staff");
        return staff.GetGlobalTransformWithCanvas() * new Vector2((beat - .5f) * staff.Size.X / 4, (digit - 1) * staff.Size.Y / 8);
    }

    private async Task Drag(StaffNotePuzzle puzzle, int note, Vector2 destination)
    {
        Vector2 origin = NotePoint(puzzle, note);
        await PressMouse(origin);
        using var motion = new InputEventMouseMotion
        {
            Position = destination, GlobalPosition = destination, Relative = destination - origin,
            ButtonMask = MouseButtonMask.Left,
        };
        GetViewport().PushInput(motion, inLocalCoords: true);
        Require(NotePoint(puzzle, note).DistanceTo(destination) < 1, "The dragged note tracks actual viewport mouse motion.");
        await ReleaseMouse(destination);
    }

    private async Task PressMouse(Vector2 point)
    {
        using var press = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left, Pressed = true };
        GetViewport().PushInput(press, inLocalCoords: true);
        await Frames(1);
    }

    private async Task ReleaseMouse(Vector2 point)
    {
        using var release = new InputEventMouseButton { Position = point, GlobalPosition = point, ButtonIndex = MouseButton.Left };
        GetViewport().PushInput(release, inLocalCoords: true);
        await Frames(1);
    }

    private async Task CheckResize(StaffNotePuzzle puzzle)
    {
        if (DisplayServer.GetName() == "headless") return;
        Window window = GetWindow();
        Vector2I original = window.Size;
        try
        {
            window.Size = new Vector2I(1024, 768);
            await Frames(4);
            Node2D stage = puzzle.GetNode<Node2D>("Frame/Stage");
            Require(Mathf.IsEqualApprox(stage.Scale.X, stage.Scale.Y), "The notes and staff remain in the same uniform coordinate transform at 4:3.");
            Rect2 viewport = GetViewport().GetVisibleRect();
            for (int note = 1; note <= 4; note++)
                Require(viewport.HasPoint(NotePoint(puzzle, note)), "Every placed note remains inside the resized viewport.");
            await Drag(puzzle, 1, StaffPoint(puzzle, 1, 3));
            Require(puzzle.PlacedDigits == "3111", "A resized window still maps real drags to the same beat and line.");
            await Capture("staff-4x3");
            await Drag(puzzle, 1, StaffPoint(puzzle, 1, 1));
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
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(args[index + 1]);
        using Image image = GetViewport().GetTexture().GetImage();
        Require(image.SavePng(System.IO.Path.Combine(args[index + 1], name + ".png")) == Error.Ok, "Save the actual staff rendering.");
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
