using Godot;
using Nago.Core;
using Nago.Interaction;

namespace Nago.Tests;

/// <summary>新校长室背景的电脑和左校规板与实际 F 交互；提供图形捕获供核对素材位置。</summary>
public partial class AssetLayoutTest : Node
{
    private GameRoot _game = null!;

    public override void _Ready() => CallDeferred(nameof(Run));

    private async void Run()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _game.World.Player.DebugInvincible = true;
            _game.Transition.FadeDuration = 0;
            _game.State.SetFlag(PrincipalOfficeStory.EnteredFlag);
            await Frames(3);
            Require(await _game.World.TravelAsync("hall", "Front"), "Enter the preauthored office.");
            var office = _game.World.CurrentArea;
            var board = office.GetNode<DialogueInteractable>("SchoolRulesBoard");
            var computer = office.GetNode<PrincipalComputerInteractable>("Computer");
            var art = office.GetNode<Sprite2D>("Artwork");
            Require(art.Texture.ResourcePath.EndsWith("/hall_with_computer.png") && art.Scale.IsEqualApprox(new Vector2(1.016f, 1.016f)),
                "The office uses the new computer artwork without changing its authored scale.");
            Require(board.Position.X == 1118 && computer.Position.X == 2327 && !board.CanInteract(_game.Context),
                "The new wall board and computer positions align with the supplied image, and the board waits for the letter.");
            _game.State.SetFlag(PrincipalOfficeStory.EmailReadFlag);
            _game.World.Player.WarpTo(office.ProjectToGround(board.GlobalPosition));
            _game.World.Player.Camera.ForceUpdateScroll();
            await Until(() => _game.Interactions.Focused == board);
            await Capture("hall-new-rules-board");
            PressF();
            await Until(() => _game.Dialogue.IsActive);
            var text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
            Require(text.Text.Contains("[color=#ff4545]120[/color]") && text.GetParsedText() == "走廊喧哗音量禁止大于120分贝，违者开除学籍",
                "F at the wall plaque reads the same rule and keeps 120 red.");
            await Capture("hall-new-rules-dialogue");
            _game.Dialogue.Advance();
            await Until(() => _game.State.CanExplore && !_game.Interactions.IsExecuting);
            _game.World.Player.WarpTo(office.ProjectToGround(computer.GlobalPosition));
            _game.World.Player.Camera.ForceUpdateScroll();
            await Until(() => _game.Interactions.Focused == computer);
            await Capture("hall-new-computer");
            GD.Print("ASSET LAYOUT PASSED");
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError($"ASSET LAYOUT FAILED: {error}");
            GetTree().Quit(1);
        }
    }

    private void PressF()
    {
        using var press = new InputEventKey { PhysicalKeycode = Key.F, Pressed = true };
        using var release = new InputEventKey { PhysicalKeycode = Key.F };
        GetViewport().PushInput(press);
        GetViewport().PushInput(release);
    }

    private async Task Capture(string name)
    {
        string[] args = OS.GetCmdlineUserArgs();
        int index = Array.IndexOf(args, "--capture");
        if (DisplayServer.GetName() == "headless" || index < 0 || index + 1 >= args.Length) return;
        if (_game.Dialogue.IsActive)
            _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text").VisibleCharacters = -1;
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        System.IO.Directory.CreateDirectory(args[index + 1]);
        using Image image = GetViewport().GetTexture().GetImage();
        Require(image.SavePng(System.IO.Path.Combine(args[index + 1], name + ".png")) == Error.Ok, "Save the supplied artwork in gameplay.");
    }

    private async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 360 && !condition(); i++) await Frames(1);
        Require(condition(), "Timed out waiting for the artwork interaction.");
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
