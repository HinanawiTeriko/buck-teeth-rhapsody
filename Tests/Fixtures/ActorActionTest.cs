using Godot;
using Nago.Actors;
using Nago.Core;
using Nago.Monsters;

namespace Nago.Tests;

/// <summary>使用真实角色脚本验证移动、待机重播与巡逻动画。</summary>
public partial class ActorActionTest : Node
{
    public override void _Ready() => CallDeferred(MethodName.Run);

    private async void Run()
    {
        try
        {
            await CheckPlayer();
            await CheckMonster();
            GD.Print("ACTOR ACTIONS PASSED");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"ACTOR ACTIONS FAILED: {exception}");
            GetTree().Quit(1);
        }
        finally
        {
            Input.ActionRelease("move_right");
            Input.ActionRelease("sprint");
        }
    }

    private async Task CheckPlayer()
    {
        PlayerController player = GetNode<PlayerController>("Player");
        AnimatedSprite2D sprite = player.Sprite;
        GameState state = GetNode<GameState>("GameState");
        var authored = (SpriteFrames)sprite.SpriteFrames.Duplicate();
        if (!authored.HasAnimation(player.IdleAnimation))
            authored.AddAnimation(player.IdleAnimation);
        if (authored.GetFrameCount(player.IdleAnimation) == 0)
            authored.AddFrame(player.IdleAnimation, authored.GetFrameTexture(player.WalkAnimation, 0));
        if (!authored.HasAnimation(player.SpecialIdleAnimation))
            authored.AddAnimation(player.SpecialIdleAnimation);
        authored.Clear(player.SpecialIdleAnimation);
        authored.SetAnimationSpeed(player.SpecialIdleAnimation, 4);
        authored.SetAnimationLoopMode(player.SpecialIdleAnimation, SpriteFrames.LoopMode.Linear);
        authored.AddFrame(player.SpecialIdleAnimation, authored.GetFrameTexture(player.WalkAnimation, 0));
        authored.AddFrame(player.SpecialIdleAnimation, authored.GetFrameTexture(player.WalkAnimation, 1));
        sprite.SpriteFrames = authored;
        player.Bind(state);

        int specialStarts = 0;
        sprite.AnimationChanged += () =>
        {
            if (sprite.Animation == player.SpecialIdleAnimation) specialStarts++;
        };

        await Frames(110);
        Assert(specialStarts == 0, "Special idle waits two seconds before it can start.");
        await Frames(30);
        Assert(specialStarts == 1 && sprite.Animation == player.SpecialIdleAnimation, "Special idle starts when the timer elapses.");
        await Frames(150);
        Assert(specialStarts == 1 && sprite.Animation == player.IdleAnimation,
            "A looping special idle plays through once and returns to idle.");
        Assert(authored.GetAnimationLoopMode(player.SpecialIdleAnimation) == SpriteFrames.LoopMode.Linear,
            "The one-shot override leaves the original SpriteFrames resource unchanged.");

        float beginWalk = player.GlobalPosition.X;
        Input.ActionPress("move_right");
        await Frames(12);
        Assert(sprite.Animation == player.WalkAnimation && sprite.IsPlaying(), "Movement without Shift plays walk.");
        float walkDistance = player.GlobalPosition.X - beginWalk;
        Input.ActionRelease("move_right");
        await Frames(135);
        Assert(specialStarts == 1, "Walking does not rearm special idle.");

        SetKey(Key.Shift, true, shift: true);
        await Frames(135);
        Assert(specialStarts == 1, "Holding Shift while stationary does not rearm special idle.");
        float beginRun = player.GlobalPosition.X;
        SetKey(Key.D, true, shift: true);
        await Frames(12);
        Assert(sprite.Animation == player.RunAnimation && sprite.IsPlaying(), "Moving with physical Shift plays run.");
        Assert(Mathf.IsEqualApprox(player.GlobalPosition.X - beginRun, 2 * walkDistance), "Sprinting doubles movement speed.");
        SetKey(Key.D, false, shift: true);
        SetKey(Key.Shift, false);
        await Frames(110);
        Assert(specialStarts == 1, "Stopping after running waits for the full delay again.");
        await Frames(30);
        Assert(specialStarts == 2 && sprite.Animation == player.SpecialIdleAnimation, "Running rearms one special idle.");
        await Frames(150);
        Assert(specialStarts == 2 && sprite.Animation == player.IdleAnimation, "The rearmed animation does not loop.");

        sprite.SpriteFrames.Clear(player.RunAnimation);
        sprite.SpriteFrames.Clear(player.IdleAnimation);
        sprite.SpriteFrames.Clear(player.SpecialIdleAnimation);
        float beginFallback = player.GlobalPosition.X;
        Input.ActionPress("move_right");
        Input.ActionPress("sprint");
        await Frames(12);
        Assert(sprite.Animation == player.WalkAnimation && sprite.IsPlaying(), "An empty run animation falls back to walk.");
        Assert(Mathf.IsEqualApprox(player.GlobalPosition.X - beginFallback, 2 * walkDistance), "Missing run frames do not change sprint speed.");
        Input.ActionRelease("move_right");
        Input.ActionRelease("sprint");
        await Frames(135);
        Assert(specialStarts == 2 && sprite.Animation == player.WalkAnimation && sprite.Frame == 0 && !sprite.IsPlaying(),
            "Empty idle animations leave the player on the first walk frame.");
    }

    private async Task CheckMonster()
    {
        PlayerController player = GetNode<PlayerController>("Player");
        player.DebugInvincible = false;
        MonsterController monster = GetNode<MonsterController>("Monster");
        monster.SetTarget(player);
        await Frames(3);
        Assert(monster.State == MonsterState.Patrolling && monster.Sprite.Animation == monster.WalkAnimation && monster.Sprite.IsPlaying(),
            "Unalerted monsters play walk while moving to a patrol marker.");

        player.WarpTo(monster.GlobalPosition + new Vector2(300, 0));
        await Frames(3);
        Assert(monster.State == MonsterState.Chasing && monster.Sprite.Animation == monster.RunAnimation && monster.Sprite.IsPlaying(),
            "Monsters play run during direct pursuit.");
        Assert(Mathf.IsEqualApprox(monster.Velocity.X, 600), "The default pursuit speed is 600 world pixels per second.");

        Vector2 portal = monster.GlobalPosition + new Vector2(150, 0);
        Assert(monster.BeginPortalTransition(portal, portal + new Vector2(0, 1500), "next"),
            "A chasing monster can start a portal approach.");
        await Frames(3);
        Assert(monster.State == MonsterState.TransitionToPortal && monster.Sprite.Animation == monster.RunAnimation && monster.Sprite.IsPlaying(),
            "The portal approach preserves the run animation during pursuit.");
        await Frames(20);
        Assert(monster.State == MonsterState.TransitionWaiting && !monster.Sprite.IsPlaying() && monster.Sprite.Animation == monster.RunAnimation,
            "A monster waiting at the portal freezes its last run frame.");
    }

    private static void SetKey(Key key, bool pressed, bool shift = false)
    {
        using var keyEvent = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed, ShiftPressed = shift };
        Input.ParseInputEvent(keyEvent);
        Input.FlushBufferedEvents();
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
