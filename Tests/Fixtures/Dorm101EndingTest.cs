using Godot;
using Nago.Core;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Puzzles;
using Nago.World;

namespace Nago.Tests;

/// <summary>保险柜密码、取消续看、逐件奖励、信件全文滚动与房门往返的引擎专项。</summary>
public partial class Dorm101EndingTest : Node
{
    private GameRoot _game = null!;
    private bool _done;
    private double _elapsed;

    public override void _Ready() => CallDeferred(nameof(Run));

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_done || _elapsed < 60) return;
        _done = true;
        GD.PushError("DORM 101 ENDING FAILED: timed out.");
        GetTree().Quit(1);
    }

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.World.Player.DebugInvincible = true;
            _game.Transition.FadeDuration = 0;
            await Frames(3);
            Require(await _game.World.TravelAsync("room_101", "Front"), "101 has an authored arrival marker.");
            var room = (RoomArea)_game.World.CurrentArea;
            var door = room.GetNode<PortalInteractable>("Exits/FrontDoor");
            var safe = room.GetNode<DormSafeInteractable>("Safe");
            Require(room.Width == 4320 && room.GetNode<Sprite2D>("Artwork").Scale.IsEqualApprox(new Vector2(1.2f, 1.2f))
                && !room.HasNode("Exits/BackDoor"), "The reused dorm artwork covers a 4320-wide room with a single front door.");
            Require(!safe.CanInteract(_game.Context), "The safe waits for the 106 recording.");
            _game.State.SetFlag("story.classroom_106.recording_watched");
            _game.State.SetFlag("story.floor_1.right_open");
            _game.World.Player.WarpTo(safe.GlobalPosition);
            _game.World.Player.Camera.ResetSmoothing();
            _game.World.Player.Camera.ForceUpdateScroll();
            await Until(() => _game.Interactions.Focused == safe);
            await Capture("101-safe-placeholder");

            Task interaction = safe.InteractAsync(_game.Context, _game.State.Lifetime);
            await Until(() => _game.Puzzles.HasActivePuzzle);
            DormSafeLock puzzle = Current();
            Require(GetTree().Paused && !_game.Dialogue.IsActive, "The safe owns a paused fullscreen session without character dialogue.");
            Press(Key.Down);
            Press(Key.Down);
            Require(puzzle.GetNode<Label>("LockView/Panel/Wheels/Wheel1/Digit").Text == "9", "The safe wheels wrap through all decimal digits.");
            Press(Key.Up);
            Press(Key.Up);
            Press(Key.F);
            Require(puzzle.GetNode<Label>("LockView/Panel/Error").Text == "密码不正确"
                && !_game.State.HasFlag(DormSafeLock.OpenedFlag) && !_game.Inventory.Contains("item.record"),
                "An incorrect answer does not unlock or grant a record.");
            await Capture("101-safe-lock");
            Press(Key.Escape);
            await interaction;
            Require(_game.State.CanExplore && !GetTree().Paused && safe.IsCoolingDown, "Esc returns an unsolved safe to exploration with a short cooldown.");

            await Until(() => safe.CanInteract(_game.Context));
            interaction = safe.InteractAsync(_game.Context, _game.State.Lifetime);
            await Until(() => _game.Puzzles.HasActivePuzzle);
            puzzle = Current();
            Press(Key.Right);
            Press(Key.Right);
            Press(Key.Up);
            Press(Key.Up);
            Press(Key.F);
            Require(_game.State.HasFlag(DormSafeLock.OpenedFlag) && puzzle.GetNode<Control>("ItemView").Visible
                && puzzle.GetNode<Label>("ItemView/Title").Text == "唱片"
                && _game.Inventory.GetQuantity("item.record") == 1 && !_game.Inventory.Contains("item.senior_letter"),
                "1131 unlocks the safe and first grants the record alone.");
            await Capture("101-record-closeup");
            Press(Key.Escape);
            await interaction;
            Require(_game.Inventory.GetQuantity("item.record") == 1 && !_game.State.HasFlag(DormSafeLock.RecordShownFlag),
                "Cancelling the close-up keeps the reward while leaving its presentation pending.");

            await Until(() => safe.CanInteract(_game.Context));
            interaction = safe.InteractAsync(_game.Context, _game.State.Lifetime);
            await Until(() => _game.Puzzles.HasActivePuzzle);
            puzzle = Current();
            Require(!puzzle.GetNode<Control>("LockView").Visible && puzzle.GetNode<Label>("ItemView/Title").Text == "唱片"
                && _game.Inventory.GetQuantity("item.record") == 1, "Reopening resumes the pending record without another lock or reward.");
            Press(Key.F);
            Require(puzzle.GetNode<Label>("ItemView/Title").Text == "学姐的信" && _game.Inventory.GetQuantity("item.senior_letter") == 1,
                "The next close-up grants and displays the letter.");
            await Capture("101-letter-closeup");
            Press(Key.F);
            await Frames(4);
            var letter = puzzle.GetNode<RichTextLabel>("LetterView/Paper/Scroll/Text");
            var scroll = puzzle.GetNode<ScrollContainer>("LetterView/Paper/Scroll");
            var read = puzzle.GetNode<Button>("LetterView/Read");
            Require(puzzle.GetNode<Control>("LetterView").Visible && letter.Text.StartsWith("致亲爱的 吴明视 ：")
                && letter.Text.Contains("但明视，错不在你。") && letter.Text.Contains("你天生就是要唱歌的。")
                && letter.Text.EndsWith("万事如意\n\n袁游") && !letter.ScrollActive && letter.FitContent,
                "The readable page contains the complete original letter through the sign-off.");
            Require(!_game.Dialogue.IsActive && !_game.Dialogue.GetNode<DialoguePortrait>("DialogueBox/Portrait").IsVisibleInTree(),
                "The letter does not introduce a protagonist portrait.");
            VScrollBar bar = scroll.GetVScrollBar();
            Require(!_game.State.HasFlag(DormSafeLock.LetterReadFlag) && (bar.MaxValue <= bar.Page || read.Disabled),
                "The read action waits when the page has more text below the visible area.");
            await Capture("101-letter-start");
            scroll.ScrollVertical = (int)bar.MaxValue;
            await Until(() => !read.Disabled);
            await Capture("101-letter-end");
            Press(Key.F);
            Require(_game.State.HasFlag(DormSafeLock.LetterReadFlag) && puzzle.GetNode<Control>("ContentsView").Visible,
                "Finishing the letter returns to the safe contents and records completion.");
            Press(Key.Escape);
            await interaction;

            await door.InteractAsync(_game.Context, _game.State.Lifetime);
            Require(_game.World.CurrentArea.AreaId == "corridor_1", "The safe room returns to the first-floor corridor.");
            var corridorDoor = _game.World.CurrentArea.GetNode<PortalInteractable>("Doors/Door11");
            float corridorX = _game.World.CurrentArea.ToFloorCoordinate(corridorDoor.GlobalPosition.X);
            Require(Mathf.Abs(room.ToFloorCoordinate(door.GlobalPosition.X) - corridorX) < 1, "The two ends preserve the same floor coordinate.");
            await corridorDoor.InteractAsync(_game.Context, _game.State.Lifetime);
            Require(_game.World.CurrentArea == room, "The restored 101 door supports the return trip.");
            await Until(() => safe.CanInteract(_game.Context));
            interaction = safe.InteractAsync(_game.Context, _game.State.Lifetime);
            await Until(() => _game.Puzzles.HasActivePuzzle);
            puzzle = Current();
            Require(puzzle.GetNode<Control>("ContentsView").Visible, "A completed safe reopens its contents.");
            puzzle.GetNode<Button>("ContentsView/Letter").EmitSignal(Button.SignalName.Pressed);
            await Frames(3);
            Require(puzzle.GetNode<Control>("LetterView").Visible && puzzle.GetNode<ScrollContainer>("LetterView/Paper/Scroll").ScrollVertical == 0,
                "The letter can be read again from the beginning.");
            Press(Key.Escape);
            await interaction;
            Require(_game.Inventory.GetQuantity("item.record") == 1 && _game.Inventory.GetQuantity("item.senior_letter") == 1
                && _game.State.CanExplore && !GetTree().Paused, "Repeated inspection never duplicates rewards or leaves the tree paused.");
            _done = true;
            GD.Print("DORM 101 ENDING PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            _done = true;
            GD.PushError($"DORM 101 ENDING FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private DormSafeLock Current() => _game.Puzzles.GetNode<DormSafeLock>("FullscreenContent/DormSafeLock");

    private static void Press(Key code)
    {
        using var press = new InputEventKey { Pressed = true, Keycode = code, PhysicalKeycode = code };
        Input.ParseInputEvent(press);
        Input.FlushBufferedEvents();
        using var release = new InputEventKey { Keycode = code, PhysicalKeycode = code };
        Input.ParseInputEvent(release);
        Input.FlushBufferedEvents();
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 240 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for the safe UI.");
    }

    private async Task Capture(string name)
    {
        string[] args = OS.GetCmdlineUserArgs();
        int index = Array.IndexOf(args, "--capture");
        if (DisplayServer.GetName() == "headless" || index < 0 || index + 1 >= args.Length) return;
        System.IO.Directory.CreateDirectory(args[index + 1]);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image frame = GetViewport().GetTexture().GetImage();
        Require(frame.SavePng(System.IO.Path.Combine(args[index + 1], name + ".png")) == Error.Ok, "Save the ending screenshot.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
