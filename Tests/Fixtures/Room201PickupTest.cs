using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Interaction;
using Nago.Skills;

namespace Nago.Tests;

public partial class Room201PickupTest : Node
{
    public override async void _Ready()
    {
        try
        {
            await RunAsync();
            GD.Print("ROOM 201 DORM PUZZLE PASSED");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"ROOM 201 DORM PUZZLE FAILED: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunAsync()
    {
        GameRoot game = GetNode<GameRoot>("Playable/Game");
        game.World.Player.DebugInvincible = true;
        await FramesAsync(4);
        var initialArea = game.World.CurrentArea;
        Assert(initialArea.AreaId == game.World.InitialAreaId && initialArea.AreaId == "room_201"
            && initialArea.TryGetSpawn(game.World.InitialSpawnId, out Vector2 spawn)
            && game.World.Player.GlobalPosition.IsEqualApprox(spawn) && game.State.CanExplore,
            "The test starts at the production spawn in 201.");
        Assert(game.World.Areas["corridor_1"].HasNode("TestDialogueObject"),
            "The corridor dialogue fixture is still installed without moving the player.");
        game.Transition.FadeDuration = 0;
        var pickup = game.World.CurrentArea.GetNode<PickupInteractable>("UnderBedSheetMusic");
        // 此夹具专测床下道具的边缘 F 范围；新增柜子由躲藏专项验证，避免同一距离上的柜子接走模拟 F。
        game.World.CurrentArea.GetNode<HidingSpot>("HideCabinet").InteractionEnabled = false;
        var suitcase = game.World.CurrentArea.GetNode<SuitcaseInteractable>("UnderBedSuitcase");
        var music = game.GetNode<AudioStreamPlayer>("DormSecret");
        var dialogue = game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        var speaker = game.Dialogue.GetNode<Label>("DialogueBox/Panel/Margin/Lines/Speaker");
        Assert(!music.Playing, "Dorm music is silent before collecting the sheet music.");
        var prompt = pickup.GetNode<Sprite2D>("InteractionPrompt");
        var suitcasePrompt = suitcase.GetNode<Sprite2D>("InteractionPrompt");
        var player = game.World.Player;

        game.VisibilityMask.SetMaskProfile("max");
        await FramesAsync(4);
        Assert(!prompt.Visible && !suitcasePrompt.Visible, "The larger active mask does not widen the F-prompt range.");

        player.WarpTo(pickup.GlobalPosition + Vector2.Left * 198);
        SnapCamera();
        await FramesAsync(4);
        Assert(game.VisibilityMask.IsWorldPointInOpening("min", prompt.GlobalPosition) && !prompt.Visible,
            "F stays hidden at the previous distance even though the item is in minimum vision.");
        PressF();
        Assert(!game.Inventory.Contains("item.sheet_music"), "An invisible pickup cannot be used.");

        game.VisibilityMask.SetMaskProfile("min_plus");
        player.WarpTo(pickup.GlobalPosition + Vector2.Right * 125);
        SnapCamera();
        await FramesAsync(4);
        Assert(game.Interactions.Focused == pickup && prompt.Visible && suitcasePrompt.Visible
            && Mathf.IsEqualApprox(prompt.SelfModulate.A, 1f) && Mathf.IsEqualApprox(suitcasePrompt.SelfModulate.A, 0.5f),
            $"Closer sheet music has the solid F; the suitcase has a dim F. Focus={game.Interactions.Focused?.Name}, sheet={prompt.Visible}/{prompt.SelfModulate}, suitcase={suitcasePrompt.Visible}/{suitcasePrompt.SelfModulate}.");
        await CaptureAsync("bed-sheet-music-prompt");

        player.WarpTo(suitcase.GlobalPosition + Vector2.Left * 125);
        SnapCamera();
        await FramesAsync(4);
        Assert(game.Interactions.Focused == suitcase && prompt.Visible && suitcasePrompt.Visible
            && Mathf.IsEqualApprox(prompt.SelfModulate.A, 0.5f) && Mathf.IsEqualApprox(suitcasePrompt.SelfModulate.A, 1f),
            "Moving closer to the suitcase swaps the solid and dim prompts.");
        PressF();
        Assert(game.Dialogue.IsActive && dialogue.Text == "（一个带密码锁的行李箱）"
            && !game.Inventory.Contains("item.sheet_music"), "F inspects only the selected suitcase.");
        game.Dialogue.Advance();
        await ExpectDialogueAsync("（密码是什么呢）");
        game.Dialogue.Advance();
        var controls = game.Puzzles.GetNode<Label>("FullscreenContent/SuitcaseLock/InputMask/Controls");
        await WaitUntilAsync(() => controls.IsVisibleInTree());
        Assert(controls.Text.Contains("Esc 退出"), "The password controls explain how to exit.");
        Press(Key.Escape);
        await WaitUntilAsync(() => game.State.CanExplore && !game.Dialogue.IsActive && !game.Interactions.IsExecuting);
        Assert(!GetTree().Paused && suitcase.IsCoolingDown, "Esc closes an unsolved suitcase, returns input and starts its short cooldown.");

        bool alreadyTierTwo = OS.GetCmdlineUserArgs().Contains("--already-tier-two");
        var profile = (SkillProfile)game.Skills.Profile!.Duplicate();
        profile.TierTwoAfterSeconds = 0.1f;
        game.Skills.Profile = profile;
        if (alreadyTierTwo)
        {
            game.Skills.SetActive(true);
            await WaitUntilAsync(() => game.Skills.Tier == SkillTier.Two);
            Assert(!game.Dialogue.IsActive, "Tier two alone does not trigger the piano cue before pickup.");
        }

        player.WarpTo(pickup.GlobalPosition + Vector2.Left * 158);
        SnapCamera();
        await WaitUntilAsync(() => game.Interactions.Focused == pickup);
        Assert(prompt.Visible && Mathf.IsEqualApprox(prompt.SelfModulate.A, 1f),
            "The pickup can be used as soon as the solid F appears.");
        PressF();
        Assert(pickup.IsPickedUp && !pickup.Visible && game.ItemCloseUp.Visible && GetTree().Paused
            && game.Inventory.GetQuantity("item.sheet_music") == 1, "F grants one sheet music and opens the paused close-up.");
        await CaptureAsync("bed-sheet-music-closeup");
        await WaitUntilAsync(() => music.Playing);
        Assert(music.Stream is AudioStreamOggVorbis { Loop: true } && !music.StreamPaused,
            "The dorm track loops from acquisition through the paused pickup close-up.");
        PressF();
        await ExpectDialogueAsync("（什么声音？）");
        game.Dialogue.Advance();
        if (!alreadyTierTwo)
        {
            await WaitUntilAsync(() => game.State.CanExplore && !game.Interactions.IsExecuting);
            await FramesAsync(4);
            Assert(!game.Dialogue.IsActive, "Recognizing the piano waits for tier two.");
            game.Skills.SetActive(true);
        }
        await ExpectDialogueAsync("（琴声…）");
        game.Dialogue.Advance();
        await WaitUntilAsync(() => game.State.CanExplore && !game.Interactions.IsExecuting);
        game.Skills.SetActive(false);
        Assert(!prompt.IsVisibleInTree() && !GetTree().Paused, "The prompt stays hidden after pickup.");

        player.WarpTo(suitcase.GlobalPosition);
        SnapCamera();
        await WaitUntilAsync(() => game.Interactions.Focused == suitcase);
        PressF();
        await ExpectDialogueAsync("（一个带密码锁的行李箱）");
        var lockView = game.Puzzles.GetNode<Control>("FullscreenContent/SuitcaseLock");
        var mask = lockView.GetNode<Control>("InputMask");
        Assert(GetTree().Paused && game.State.Mode == GameplayMode.Puzzle && !mask.Visible,
            "The first prompt overlays the paused, fullscreen suitcase artwork.");
        PressF();
        Assert(dialogue.VisibleCharacters == -1 && !mask.Visible, "F immediately reveals the line while it types.");
        await CaptureAsync("suitcase-inspect");
        PressF();
        await ExpectDialogueAsync("（密码是什么呢）");
        Assert(mask.Visible, "Finishing the first dialogue switches to the password overlay.");
        game.Dialogue.Advance();
        await WaitUntilAsync(() => !game.Dialogue.IsActive);
        await CaptureAsync("suitcase-lock");
        var firstDigit = mask.GetNode<Label>("Digits/Digit1");
        var fourthDigit = mask.GetNode<Label>("Digits/Digit4");
        Press(Key.Down);
        Assert(firstDigit.Text == "7", "Down wraps 1 to 7.");
        Press(Key.Up);
        Assert(firstDigit.Text == "1", "Up wraps 7 to 1.");
        Press(Key.Left);
        Assert(fourthDigit.SelfModulate != firstDigit.SelfModulate, "Left wraps the cursor to the last wheel.");
        Press(Key.Right);
        PressF();
        await ExpectDialogueAsync("（好像不对…再想想吧）");
        Assert(!game.Inventory.Contains("item.diary") && !game.Inventory.Contains("item.key"),
            "An incorrect combination does not grant either reward.");
        game.Dialogue.Advance();
        await WaitUntilAsync(() => !game.Dialogue.IsActive);
        Press(Key.Up);
        Press(Key.Up);
        Press(Key.Right);
        Press(Key.Down);
        Press(Key.Down);
        Press(Key.Down);
        Press(Key.Right);
        Press(Key.Right);
        Press(Key.Down);
        Press(Key.Down);
        Press(Key.Down);
        PressF();

        await ExpectCloseUpAsync("日记", "一本破旧的日记本");
        Assert(game.Inventory.GetQuantity("item.diary") == 1, "The diary is awarded once.");
        await CaptureAsync("suitcase-diary");
        PressF();
        await ExpectDialogueAsync("“2001年5月27日”\n今天和爸妈一起去看了音乐会！台上唱着歌的叔叔阿姨好耀眼啊！");
        game.Dialogue.Advance();
        await ExpectDialogueAsync("等我长大了，也可以成为像他们一样的人吗？\n好期待那一天！我也要像他们一样，在台上这样唱歌！”");
        game.Dialogue.Advance();
        foreach (var line in suitcase.ChildhoodDream.Lines)
        {
            await ExpectDialogueAsync(line.Text);
            game.Dialogue.Advance();
        }
        await ExpectCloseUpAsync("钥匙", "宿舍门的钥匙");
        Assert(game.Inventory.GetQuantity("item.key") == 1, "The suitcase also awards one dorm key.");
        PressF();
        await WaitUntilAsync(() => game.State.CanExplore && !game.Interactions.IsExecuting);
        Assert(!suitcase.CanInteract(game.Context) && !game.Dialogue.IsActive,
            "The solved suitcase cannot be reopened and the key requires no further dialogue.");
        Assert(await game.World.TravelAsync("corridor_2", "Door11"), "Leave the dorm.");
        Assert(!music.Playing, "Leaving the dorm stops the track.");
        Assert(await game.World.TravelAsync("room_201", "Initial"), "Re-enter the dorm.");
        game.Skills.SetActive(true);
        await WaitUntilAsync(() => game.Skills.Tier == SkillTier.Two);
        Assert(!music.Playing && !game.Dialogue.IsActive, "Re-entering and listening again do not replay the track or the dialogue cues.");
        await FramesAsync(4);
        Assert(pickup.IsPickedUp && !prompt.IsVisibleInTree() && pickup.GetNode<CollisionShape2D>("CollisionShape2D").Disabled,
            "Re-entering the room does not restore a collected pickup.");

        async Task ExpectDialogueAsync(string expected)
        {
            await WaitUntilAsync(() => game.Dialogue.IsActive && dialogue.Text == expected);
            Assert(speaker.IsVisibleInTree() && speaker.Text == "吴明视", "Every dorm dialogue displays the protagonist as its speaker.");
        }

        async Task ExpectCloseUpAsync(string name, string description)
        {
            await WaitUntilAsync(() => game.ItemCloseUp.Visible);
            Assert(game.ItemCloseUp.GetNode<Label>("Title").Text == name
                && game.ItemCloseUp.GetNode<Label>("Description").Text == description
                && GetTree().Paused && !game.Dialogue.IsActive, "The item has a paused close-up and its own description.");
        }

        void SnapCamera()
        {
            player.Camera.ResetSmoothing();
            player.Camera.ForceUpdateScroll();
        }
    }

    private static void PressF() => Press(Key.F);

    private static void Press(Key code)
    {
        using var key = new InputEventKey { Pressed = true, Keycode = code, PhysicalKeycode = code };
        Input.ParseInputEvent(key);
        Input.FlushBufferedEvents();
        using var release = new InputEventKey { Keycode = code, PhysicalKeycode = code };
        Input.ParseInputEvent(release);
        Input.FlushBufferedEvents();
    }

    private async Task CaptureAsync(string fileName)
    {
        string? directory = OS.GetCmdlineUserArgs().FirstOrDefault(argument => !argument.StartsWith("--"));
        if (directory == null || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(directory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        Assert(image.SavePng(System.IO.Path.Combine(directory, fileName + ".png")) == Error.Ok, "Save pickup screenshot.");
    }

    private async Task WaitUntilAsync(Func<bool> predicate)
    {
        for (int i = 0; i < 180 && !predicate(); i++) await FramesAsync(1);
        Assert(predicate(), "Timed out waiting for pickup state.");
    }

    private async Task FramesAsync(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
