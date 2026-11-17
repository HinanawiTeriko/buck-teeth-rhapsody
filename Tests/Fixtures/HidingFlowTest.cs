using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Interaction;
using Nago.Monsters;
using Nago.World;

namespace Nago.Tests;

/// <summary>真实 F 键入出柜、0.5 秒锁键、跨区域追逐丢失目标和当面入柜被抓。</summary>
public partial class HidingFlowTest : Node
{
    private GameRoot _game = null!;
    private MonsterController _monster = null!;
    private bool _finished;
    private double _elapsed;

    public override void _Ready() => CallDeferred(nameof(Run));
    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (!_finished && _elapsed > 30)
        {
            _finished = true;
            GD.PushError("HIDING FLOW FAILED: timed out.");
            GetTree().Quit(1);
        }
    }

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.Transition.FadeDuration = 0;
            _game.Death.SetPhysicsProcess(false);
            _monster = _game.World.GetNode<MonsterController>("Monsters/MainMonster");
            _game.World.Player.DebugInvincible = true;
            _game.State.SetFlag(PrincipalOfficeStory.EnteredFlag);
            _game.State.SetFlag(Classroom105Story.DeskApproachedFlag);
            _game.State.SetFlag(Classroom105Story.NotesRemovedFlag);
            _game.State.SetFlag("story.sheet_music.assembled");
            foreach (RoomArea room in _game.World.Areas.Values.OfType<RoomArea>())
                Require(room.GetInteractables().OfType<HidingSpot>().Count() == 1,
                    "All eighteen rooms have exactly one preauthored cabinet or desk hiding spot.");
            Require(!_game.World.Areas["hall"].HasNode("HideCabinet") && _game.World.Areas["hall"].HasNode("DeskHidingSpot"),
                "The office uses its desk, without adding a cabinet.");
            await _game.World.TravelAsync("room_106", "Front");
            HidingSpot spot = _game.World.CurrentArea.GetNode<HidingSpot>("HideCabinet");
            _game.World.Player.WarpTo(spot.InteractionPosition);
            await Until(() => _game.Interactions.Focused == spot);
            PressF();
            await Until(() => _game.World.Player.IsHidden);
            Require(_game.Hiding.CurrentSpot == spot && !_game.World.Player.Sprite.Visible && _game.State.CanExplore,
                "F hides in the cabinet while the world and monster continue running.");
            PressF();
            await Frames(2);
            Require(_game.World.Player.IsHidden && _game.Hiding.ExitLocked, "An immediate second F cannot exit within 0.5 seconds.");
            await Capture("cabinet-locked");
            await Until(() => !_game.Hiding.ExitLocked);
            PressF();
            await Until(() => !_game.World.Player.IsHidden);
            Require(spot.IsCoolingDown && !spot.CanInteract(_game.Context), "Exiting starts the same per-item cooldown before reentering.");
            await Until(() => !spot.IsCoolingDown);
            await Frames(2);

            _monster.RestartPatrolAtFirstMarker();
            _monster.StartPatrolling = false;
            _monster.AggroDistance = 1600;
            _monster.ChaseSpeed = 650;
            _game.World.Player.DebugInvincible = false;
            await _game.World.TravelAsync("corridor_1", "Door04");
            _monster.SetAreaContext("corridor_1");
            _monster.SetTarget(_game.World.Player);
            _monster.GlobalPosition = _game.World.Player.GlobalPosition + Vector2.Right * 650;
            await Until(() => _monster.State == MonsterState.Chasing);
            var entrance = _game.World.CurrentArea.GetNode<PortalInteractable>("Doors/Door04");
            await entrance.InteractAsync(_game.Context, _game.State.Lifetime);
            Require(_game.World.CurrentArea.AreaId == "room_106" && _monster.IsPursuitPortalTransitionPending
                && _monster.CurrentAreaId == "corridor_1", "The chasing monster targets the source door until entering the room.");
            _game.World.Player.WarpTo(spot.InteractionPosition);
            await Until(() => _game.Interactions.Focused == spot);
            PressF();
            await Until(() => _game.World.Player.IsHidden);
            await Until(() => _monster.State == MonsterState.HiddenTargetLost);
            Require(_monster.CurrentAreaId == "room_106", "The monster enters before losing the unseen hiding target.");
            double lostAt = Time.GetTicksMsec();
            await Frames(3);
            Require(_monster.CurrentAreaId == "room_106", "The monster briefly remains in the room for the 0.5-second lost-target pause.");
            await Until(() => _monster.CurrentAreaId == "corridor_1");
            Require(Time.GetTicksMsec() - lostAt >= 420 && _game.World.Player.IsHidden
                && _monster.State != MonsterState.Chasing, "After half a second the monster leaves and the hidden player is safe.");
            _game.Hiding.Leave();
            await Until(() => !spot.IsCoolingDown);

            // 即使开启通用接触检测的隐藏豁免，目击入柜仍走到柜前后通过独立抓获信号失败。
            _monster.SetAreaContext("room_106");
            _monster.SetTargetAreaContext("room_106");
            _monster.GlobalPosition = spot.InteractionPosition + Vector2.Left * 1100;
            _game.World.Player.WarpTo(spot.InteractionPosition);
            await Until(() => _game.Interactions.Focused == spot);
            PressF();
            await Until(() => _monster.State == MonsterState.SearchingHidingSpot);
            Require(_game.World.Player.IsHidden && _game.State.Mode != GameplayMode.Death,
                "A witnessed entry does not end danger or fail before the monster approaches the cabinet.");
            await Until(() => _game.State.Mode == GameplayMode.Death);
            Require(_monster.GlobalPosition.DistanceTo(spot.InteractionPosition) < 20 && GetTree().Paused,
                "The monster reaches the witnessed cabinet and triggers the actual failure sequence.");
            _finished = true;
            GD.Print("HIDING FLOW PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            _finished = true;
            GD.PushError($"HIDING FLOW FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private void PressF()
    {
        using var press = new InputEventAction { Action = "interact", Pressed = true };
        using var release = new InputEventAction { Action = "interact" };
        GetViewport().PushInput(press, true);
        GetViewport().PushInput(release, true);
    }
    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 500 && !condition(); i++) await Frames(1);
        Require(condition(), $"Timed out: area {_game.World.CurrentArea.AreaId}, monster {_monster.State}/{_monster.CurrentAreaId}, hidden {_game.World.Player.IsHidden}.");
    }
    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
    private async Task Capture(string name)
    {
        string[] args = OS.GetCmdlineUserArgs();
        int index = Array.IndexOf(args, "--capture");
        if (DisplayServer.GetName() == "headless" || index < 0 || index + 1 >= args.Length) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(args[index + 1]);
        using Image image = GetViewport().GetTexture().GetImage();
        image.SavePng(System.IO.Path.Combine(args[index + 1], name + ".png"));
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
