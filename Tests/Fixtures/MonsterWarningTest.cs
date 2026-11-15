using Godot;
using Nago.Core;
using Nago.Effects;
using Nago.Monsters;
using Nago.Skills;

namespace Nago.Tests;

public partial class MonsterWarningTest : Node
{
    public override async void _Ready()
    {
        try
        {
            await RunAsync();
            GD.Print("MONSTER WARNING PASSED");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"MONSTER WARNING FAILED: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunAsync()
    {
        var game = GetNode<GameRoot>("Game");
        var warning = game.GetNode<MonsterWarningOverlay>("MonsterWarning");
        var left = warning.GetNode<TextureRect>("Left");
        var right = warning.GetNode<TextureRect>("Right");
        var monster = game.World.GetNode<MonsterController>("Monsters/MainMonster");
        monster.RestartPatrolAtSpawn();
        var player = game.World.Player;
        monster.SetPhysicsProcess(false);
        player.DebugInvincible = false;
        var profile = (SkillProfile)game.Skills.Profile!.Duplicate();
        profile.TierTwoAfterSeconds = 0;
        game.Skills.Profile = profile;
        float x = player.GlobalPosition.X;
        float corridorY = game.World.Areas["corridor_2"].ProjectToGround(Vector2.Zero).Y;

        game.Skills.SetActive(true);
        await FramesAsync();
        Assert(game.Skills.Tier == SkillTier.Two && !left.Visible && !right.Visible,
            "Stage two hides the direction warning when the monster is on another floor.");

        monster.SetAreaContext("corridor_2");
        monster.GlobalPosition = new Vector2(x - 5000, corridorY);
        await FramesAsync();
        Assert(left.Visible && left.FlipH && left.Texture == warning.ListeningDanger && !right.Visible,
            "A same-floor monster across a room boundary lights the left side only.");
        monster.GlobalPosition = new Vector2(x + 100, corridorY);
        await FramesAsync();
        Assert(right.Visible && right.Texture == warning.ListeningDanger && !left.Visible,
            "The direction updates when the monster crosses the mapped player coordinate.");
        await CaptureAsync("listening_danger");

        game.Skills.SetActive(false);
        await FramesAsync();
        Assert(!left.Visible && !right.Visible, "Listening indications disappear after leaving stage two.");

        monster.SetAreaContext(game.World.CurrentArea.AreaId);
        monster.GlobalPosition = player.GlobalPosition + Vector2.Left * (warning.NearestDistance + 50);
        monster.ChaseSpeed = 0;
        monster.PatrolSpeed = 0;
        monster.SetPhysicsProcess(true);
        for (int frame = 0; frame < 5; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(monster.State == MonsterState.Chasing, "Monster finds the player through normal detection.");
        await FramesAsync();
        Assert(left.Texture == warning.Danger && !right.Visible, "Detection starts the danger warning.");
        await CaptureAsync("danger");

        monster.GlobalPosition = player.GlobalPosition + Vector2.Left * (warning.NearestDistance - 20);
        await FramesAsync();
        Assert(left.Texture == warning.DangerNearest, "A near pursuit switches to the stronger warning.");
        await CaptureAsync("danger_nearest");

        monster.GlobalPosition = player.GlobalPosition + Vector2.Right * (monster.DisengageDistance + 500);
        for (int frame = 0; frame < 5; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await FramesAsync();
        Assert(!left.Visible && !right.Visible, "Disengagement clears danger.");
    }

    private async Task CaptureAsync(string name)
    {
        string? directory = OS.GetCmdlineUserArgs().FirstOrDefault();
        if (string.IsNullOrWhiteSpace(directory) || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(directory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        Assert(image.SavePng(System.IO.Path.Combine(directory, name + ".png")) == Error.Ok,
            "Warning screenshot saves.");
    }

    private async Task FramesAsync()
    {
        for (int i = 0; i < 3; i++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Assert(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
