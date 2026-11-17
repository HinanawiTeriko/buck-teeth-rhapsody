using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Puzzles;
using Nago.World;

namespace Nago.Tests;

/// <summary>106 实际门口、音符锁、CG 与录音取消恢复，以及通往 101 的剧情开放条件。</summary>
public partial class Classroom106FlowTest : Node
{
    private GameRoot _game = null!;
    private RichTextLabel _text = null!;
    private bool _finished;
    private double _elapsed;

    public override void _Ready() => CallDeferred(nameof(Run));
    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (!_finished && _elapsed > 40)
        {
            _finished = true;
            GD.PushError("CLASSROOM 106 FLOW FAILED: timed out.");
            GetTree().Quit(1);
        }
    }

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.World.Player.DebugInvincible = true;
            _game.Transition.FadeDuration = 0;
            _text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
            await Frames(3);
            await _game.World.TravelAsync("corridor_1", "Door04");
            var entrance = _game.World.CurrentArea.GetNode<Classroom106Entrance>("Doors/Door04");
            _game.World.Player.WarpTo(entrance.InteractionPosition);
            await Until(() => _game.Interactions.Focused == entrance);
            Task enter = entrance.InteractAsync(_game.Context, _game.State.Lifetime);
            await Until(() => _game.Dialogue.IsActive);
            Require(_text.Text == "这是学姐的教室。" && _game.World.CurrentArea.AreaId == "corridor_1",
                "The original door line remains before sheet assembly.");
            _game.Dialogue.Advance();
            await enter;
            _game.State.SetFlag(SheetMusicAssembly.AssembledFlag);
            await Until(() => entrance.CanInteract(_game.Context));
            await entrance.InteractAsync(_game.Context, _game.State.Lifetime);
            Require(_game.World.CurrentArea.AreaId == "room_106" && _game.World.Location.HorizontalCoordinate > 5300,
                "The same door leads into classroom B after assembly.");
            var room = (RoomArea)_game.World.CurrentArea;
            Require(room.Width == 4320 && room.GetNode<Sprite2D>("Artwork").Texture.ResourcePath.EndsWith("/教室2.png"),
                "The classroom uses its supplied full-width artwork.");
            var multimedia = room.GetNode<ClassroomMultimedia>("Multimedia");
            var recording = room.GetNode<ClassroomRecording>("Recording");
            var video = recording.GetNode<Control>("Overlay/Video");
            var portrait = _game.Dialogue.GetNode<DialoguePortrait>("DialogueBox/Portrait");
            _game.World.Player.WarpTo(multimedia.InteractionPosition);
            _game.World.Player.Camera.ForceUpdateScroll();
            await Until(() => _game.Interactions.Focused == multimedia);
            await Capture("106-multimedia");

            using var firstCancellation = new CancellationTokenSource();
            Task use = multimedia.InteractAsync(_game.Context, firstCancellation.Token);
            await Until(() => _game.ItemCloseUp.Visible);
            Require(!_game.Inventory.Contains("view.classroom_106.multimedia"), "A media view does not grant a fake inventory item.");
            await Capture("106-backup-password");
            _game.ItemCloseUp.Dismiss();
            await Until(() => _game.Puzzles.HasActivePuzzle);
            var staff = _game.Puzzles.GetNode<StaffNotePuzzle>("FullscreenContent/StaffNotePuzzle");
            for (int i = 1; i <= 4; i++) await Drag(staff, i, "7985"[i - 1] - '0');
            await Until(() => _game.Dialogue.IsActive && video.Visible);
            Require(_game.State.HasFlag(ClassroomMultimedia.UnlockedFlag) && !_game.Puzzles.HasActivePuzzle
                && _game.State.Mode == GameplayMode.Cutscene && !portrait.Visible,
                "Correct notes immediately start the permanent NPC CG with no main-character portrait.");
            await Capture("106-recording-first-line");
            _game.Dialogue.Advance();
            await Until(() => _text.Text.StartsWith("哎呀别想那么多了"));
            Require(video.Visible, "CG stays present between NPC lines.");

            // 外部取消不开放保险柜路线；已解开的音符锁保留，下一次调查从视频重来。
            firstCancellation.Cancel();
            try { await use; }
            catch (OperationCanceledException) when (firstCancellation.IsCancellationRequested) { }
            Require(!video.Visible && !_game.Dialogue.IsActive && _game.State.CanExplore && !GetTree().Paused
                && !_game.State.HasFlag(ClassroomMultimedia.WatchedFlag) && !_game.State.HasFlag(ClassroomMultimedia.RightPassageOpenFlag),
                "An interrupted video releases CG and input without opening the dorm route.");
            await Until(() => multimedia.CanInteract(_game.Context));
            use = multimedia.InteractAsync(_game.Context, _game.State.Lifetime);
            await Until(() => _game.Dialogue.IsActive && video.Visible);
            Require(!_game.Puzzles.HasActivePuzzle && !_game.ItemCloseUp.Visible, "Unlocked media resumes without repeating the note puzzle.");
            await FinishRecording(recording, video, portrait);
            await use;
            Require(_game.State.HasFlag(ClassroomMultimedia.WatchedFlag) && _game.State.HasFlag(ClassroomMultimedia.RightPassageOpenFlag)
                && _game.State.CanExplore && !GetTree().Paused && !video.Visible,
                "Finishing the recording opens the first-floor right passage and restores exploration.");
            await _game.World.TravelAsync("corridor_1", "Door11");
            var dormDoor = _game.World.CurrentArea.GetNode<PortalInteractable>("Doors/Door11");
            await dormDoor.InteractAsync(_game.Context, _game.State.Lifetime);
            Require(_game.World.CurrentArea.AreaId == "room_101", "The newly opened route enters dorm B.");
            await Capture("101-from-recording");
            await _game.World.TravelAsync("room_106", "Front");
            _game.State.SetFlag(ClassroomMultimedia.WatchedFlag, false);
            _game.State.SetFlag(ClassroomMultimedia.RightPassageOpenFlag, false);
            Texture2D? originalBackground = _game.Dialogue.BackgroundTexture;
            using (var cancellation = new CancellationTokenSource())
            {
                await Until(() => multimedia.CanInteract(_game.Context));
                use = multimedia.InteractAsync(_game.Context, cancellation.Token);
                await Until(() => _game.Dialogue.IsActive && video.Visible);
                Require(!_game.Puzzles.HasActivePuzzle && !_game.ItemCloseUp.Visible,
                    "A previously unlocked video skips the note lock and its first close-up.");
                cancellation.Cancel();
                try { await use; }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
                Require(!video.Visible && !_game.Dialogue.IsActive && _game.State.CanExplore && !GetTree().Paused
                    && _game.Dialogue.BackgroundTexture == originalBackground && !_game.State.HasFlag(ClassroomMultimedia.WatchedFlag),
                    "Cancellation hides CG, releases input and does not advance the route.");
            }
            await Until(() => multimedia.CanInteract(_game.Context));
            use = multimedia.InteractAsync(_game.Context, _game.State.Lifetime);
            await Until(() => _game.Dialogue.IsActive && video.Visible);
            await FinishRecording(recording, video, portrait);
            await use;
            await Frames(2);
            _finished = true;
            GD.Print("CLASSROOM 106 FLOW PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            _finished = true;
            GD.PushError($"CLASSROOM 106 FLOW FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private async Task FinishRecording(ClassroomRecording recording, Control video, DialoguePortrait portrait)
    {
        for (int i = 0; i < 15 && video.Visible; i++)
        {
            Require(!portrait.Visible, "All NPC recording lines suppress the main-character portrait.");
            string previous = _text.Text;
            _game.Dialogue.Advance();
            await Until(() => (_game.Dialogue.IsActive && _text.Text != previous) || !video.Visible);
        }
        await Until(() => !video.Visible && _game.Dialogue.IsActive);
        Require(_text.Text == "明视，如果有一天我不在这里了，或许这个音频可以帮你找到我。"
            && !portrait.Visible && !recording.GetNode<AudioStreamPlayer>("Audio").Playing,
            "The final gentle voice appears only after CG and recording audio stop.");
        await Capture("106-gentle-voice");
        _game.Dialogue.Advance();
        await Until(() => _text.Text == "……" && portrait.Visible);
        Require(_game.Dialogue.CurrentLineCount == 6, "The two calm pauses and four authored protagonist lines are present.");
        _game.Dialogue.Advance();
        Require(_text.Text == "找到……你？" && portrait.Texture is AtlasTexture art && art.Atlas.ResourcePath.EndsWith("/疑惑.png"),
            "The post-video question restores the confirmed puzzled portrait.");
        _game.Dialogue.Advance();
        _game.Dialogue.Advance();
        _game.Dialogue.Advance();
        Require(_text.Text == "对了！学姐平时会把东西放在宿舍的保险柜里！", "The clue points to the dorm safe.");
        await Capture("106-safe-clue");
        _game.Dialogue.Advance();
        _game.Dialogue.Advance();
    }

    private async Task Drag(StaffNotePuzzle puzzle, int note, int digit)
    {
        Node2D icon = puzzle.GetNode<Node2D>($"Frame/Stage/Notes/Note{note}");
        Control staff = puzzle.GetNode<Control>("Frame/Stage/Staff");
        Vector2 origin = icon.GetGlobalTransformWithCanvas().Origin;
        Vector2 target = staff.GetGlobalTransformWithCanvas() * new Vector2((note - .5f) * staff.Size.X / 4, (digit - 1) * staff.Size.Y / 8);
        using var press = new InputEventMouseButton { Position = origin, GlobalPosition = origin, ButtonIndex = MouseButton.Left, Pressed = true };
        using var motion = new InputEventMouseMotion { Position = target, GlobalPosition = target, Relative = target - origin, ButtonMask = MouseButtonMask.Left };
        using var release = new InputEventMouseButton { Position = target, GlobalPosition = target, ButtonIndex = MouseButton.Left };
        GetViewport().PushInput(press, true);
        GetViewport().PushInput(motion, true);
        GetViewport().PushInput(release, true);
        await Frames(2);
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
        Require(image.SavePng(System.IO.Path.Combine(args[index + 1], name + ".png")) == Error.Ok, "Save the actual 106 story frame.");
    }
    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 360 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for the 106 flow.");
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
