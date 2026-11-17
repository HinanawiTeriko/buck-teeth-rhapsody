using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Inventory;
using Nago.Monsters;
using Nago.Puzzles;
using Nago.World;

namespace Nago.Tests;

public partial class PrincipalOfficeFlowTest : Node
{
    private GameRoot _game = null!;
    private RichTextLabel _text = null!;

    public override async void _Ready()
    {
        try
        {
            _game = GetNode<GameRoot>("Game");
            _text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
            _game.Transition.FadeDuration = 0;
            await TestDormantMonsterAsync();
            await TestMusicRoomAsync();
            await TestChaseAsync();
            await TestOfficeAsync();
            GD.Print("MUSIC ROOM AND PRINCIPAL OFFICE FLOW PASSED");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"MUSIC ROOM AND PRINCIPAL OFFICE FLOW FAILED: {exception}");
            GetTree().Quit(1);
        }
        finally
        {
            Input.ActionRelease("move_left");
            Input.ActionRelease("sprint");
        }
    }

    private async Task TestDormantMonsterAsync()
    {
        var monster = _game.World.GetNode<MonsterController>("Monsters/MainMonster");
        Vector2 start = monster.GlobalPosition;
        _game.World.Player.DebugInvincible = false;
        Assert(await _game.World.TravelAsync("corridor_1", "Initial"), "Reach the monster's authored starting area.");
        _game.World.Player.WarpTo(start);
        await FramesAsync(12);
        Assert(monster.IsAwaitingScriptedPursuit && monster.State == MonsterState.Idle && !monster.Sprite.IsVisibleInTree()
            && monster.GlobalPosition.IsEqualApprox(start) && _game.State.CanExplore,
            "Before the scripted chase the monster does not patrol, detect, or hurt the player.");
    }

    private async Task TestMusicRoomAsync()
    {
        _game.World.Player.DebugInvincible = true;
        Assert(await _game.World.TravelAsync("corridor_2", "Door04"), "Reach the principal's corridor door.");
        var corridor = _game.World.CurrentArea;
        var principalDoor = corridor.GetNode<PortalInteractable>("Doors/Door04");
        await UntilAsync(() => principalDoor.GetNode<Sprite2D>("InteractionPrompt").IsVisibleInTree(), "the principal's door prompt");
        Task refusal = principalDoor.InteractAsync(_game.Context, _game.State.Lifetime);
        await ReadAsync("……", "……我可不想进去那地方。");
        await refusal;
        Assert(_game.World.CurrentArea == corridor, "The hallway door stays shut before the scripted chase.");

        var musicDoor = corridor.GetNode<PortalInteractable>("Doors/Door06");
        await musicDoor.InteractAsync(_game.Context, _game.State.Lifetime);
        var musicRoom = (RoomArea)_game.World.CurrentArea;
        var piano = musicRoom.GetNode<MusicRoomPuzzle>("Piano");
        piano.NoteSequence = [2, 4, 6, 2];
        Assert(piano.ComputerPassword == "DFAD", "The computer answer uses the inspector sequence.");
        Assert(musicRoom.AreaId == "room_205" && musicRoom.Width == 4320, "The music room uses the authored map width.");
        var blackboard = musicRoom.GetNode<CloseUpDialogueInteractable>("Blackboard");
        var ruleBoard = musicRoom.GetNode<DialogueInteractable>("RuleBoard");
        await FramesAsync(3);
        Assert(!_game.Dialogue.IsActive && blackboard.CanInteract(_game.Context) && ruleBoard.CanInteract(_game.Context),
            "Entering the music room does not open a dialogue or require a clue before either interaction.");

        MoveInRoom(musicRoom, 1000);
        await ReadAsync("……咦，今天怎么一个同学都没到，不是已经上课了吗？", "欸，以前……有这些色块吗？");
        MoveToKey(1);
        await FramesAsync(2);
        Assert(piano.GetNode<AudioStreamPlayer>("PianoSound").Stream != null, "A key sounds even when it is not the expected note.");
        Assert(Key(2).Visible, "A wrong step leaves the expected key highlighted.");
        foreach (int note in piano.NoteSequence)
        {
            Assert(Key(note).Visible, "The current required key is lit.");
            MoveToKey(note);
            await FramesAsync(3);
        }
        await ReadAsync("这是什么？", "今天一切都有点奇怪。", "也许是我记错上课时间了，我应该回宿舍睡觉。");
        await UntilAsync(() => _game.State.HasFlag(MusicRoomPuzzle.SolvedFlag), "the music clue is complete");
        await UntilAsync(() => piano.GetNode<AudioStreamPlayer>("PianoSound").Playing, "automatic playback begins");
        await CaptureAsync("205-replay");

        var boardArt = (AtlasTexture)blackboard.Artwork.CloseUpArtwork!;
        float boardCenter = boardArt.Region.GetCenter().X * musicRoom.GetNode<Sprite2D>("Artwork").Scale.X;
        Assert(Mathf.Abs(blackboard.Position.X - boardCenter) < 5, "The blackboard interaction aligns with the pictured board.");
        await FocusFurnitureAsync(blackboard);
        Assert(!_game.Dialogue.IsActive && !_game.ItemCloseUp.Visible, "Approaching the blackboard waits for F.");
        PressF();
        await UntilAsync(() => _game.ItemCloseUp.Visible && _game.Dialogue.IsActive, "F opens the blackboard close-up");
        await CaptureAsync("205-blackboard");
        await ReadAsync("啊……上节课老师留的板书还没擦掉啊。");
        await UntilAsync(() => _game.State.CanExplore && !_game.Interactions.IsExecuting, "the blackboard closes");

        await FocusFurnitureAsync(ruleBoard);
        Assert(!_game.Dialogue.IsActive && !_game.ItemCloseUp.Visible, "Approaching the wall rule board waits for F.");
        PressF();
        await CheckColoredRuleAsync("课堂守则：合唱音量必须大于110分贝", "110", "205-lecture-rules");
        Assert(!_game.ItemCloseUp.Visible && _game.Dialogue.IsActive, "The wall rule board opens only the classroom rule dialogue.");
        _game.Dialogue.Advance();
        await UntilAsync(() => _game.State.CanExplore && !_game.Interactions.IsExecuting, "the wall rule board dialogue closes");

        async Task FocusFurnitureAsync(InteractableBase furniture)
        {
            MoveInRoom(musicRoom, furniture.Position.X);
            _game.World.Player.Camera.ResetSmoothing();
            _game.World.Player.Camera.ForceUpdateScroll();
            await UntilAsync(() => _game.Interactions.Focused == furniture && furniture.CanInteract(_game.Context),
                $"the {furniture.Name} is in range and its cooldown has expired");
        }

        Polygon2D Key(int note) => piano.GetNode<Polygon2D>($"Keys/Key{note}");
        void MoveToKey(int note) => MoveInRoom(musicRoom, Key(note).Polygon.Average(point => point.X));
    }

    private async Task TestChaseAsync()
    {
        var player = _game.World.Player;
        player.DebugInvincible = false;
        var monster = _game.World.GetNode<MonsterController>("Monsters/MainMonster");
        var milk = GD.Load<ItemDefinition>("res://Resources/Items/SoyMilk.tres");
        _game.Inventory.TryAdd(milk);
        float energy = _game.Skills.Energy;

        var musicRoom = _game.World.CurrentArea;
        var exit = musicRoom.GetNode<PortalInteractable>("Exits/BackDoor");
        MoveInRoom(musicRoom, musicRoom.Width - 40);
        await UntilAsync(() => _game.Interactions.Focused == exit
            && exit.GetNode<Sprite2D>("InteractionPrompt").IsVisibleInTree(), "the right boundary exit shows F");
        await CaptureAsync("205-right-exit");
        PressF();
        await ReadAsync("——！", "这、这是……");
        await UntilAsync(() => !_game.Interactions.IsExecuting, "leaving 205 finishes");
        Assert(_game.PrincipalChase.IsRunning && monster.State == MonsterState.Chasing
            && monster.GlobalPosition.X > player.GlobalPosition.X, "The monster pursues from the right of the music room.");
        Vector2 checkpoint = player.GlobalPosition;
        _game.Skills.TryConsumeEnergy(31);
        _game.Inventory.TryRemove(milk.ItemId);
        monster.GlobalPosition = player.GlobalPosition;
        await UntilAsync(() => _game.Dialogue.IsActive && _text.Text == "——！", "collision resets the chase and replays the startled dialogue");
        Assert(monster.CurrentAreaId == "corridor_2" && !monster.IsAwaitingScriptedPursuit
            && !_game.Death.GetNode<ColorRect>("Curtain").Visible && player.GlobalPosition.IsEqualApprox(checkpoint)
            && Mathf.IsEqualApprox(_game.Skills.Energy, energy) && _game.Inventory.Contains(milk.ItemId),
            "Retry restores the checkpoint and consumables without triggering death.");
        await ReadAsync("——！", "这、这是……");

        var marker = _game.World.GetNode<MonsterPatrolMarker>("Monsters/PatrolMarkers/Marker01");
        marker.Position += Vector2.Right * 120;
        Vector2? patrolRestart = null;
        void RecordPatrolStart(int state)
        {
            if ((MonsterState)state == MonsterState.Patrolling) patrolRestart = monster.GlobalPosition;
        }
        monster.StateChanged += RecordPatrolStart;
        Input.ActionPress("move_left");
        Input.ActionPress("sprint");
        await UntilAsync(() => _game.World.CurrentArea.AreaId == "hall", "running left reaches the automatic principal's door");
        Input.ActionRelease("move_left");
        Input.ActionRelease("sprint");
        var office = _game.World.CurrentArea;
        Assert(office.TryGetSpawn("Front", out Vector2 spawn) && player.GlobalPosition.IsEqualApprox(spawn)
            && office.ToLocal(spawn).X > office.Width - 150, "The forced entrance spawns the player on the right side.");
        await UntilAsync(() => !_game.PrincipalChase.IsRunning && patrolRestart.HasValue, "the monster restarts its patrol");
        monster.StateChanged -= RecordPatrolStart;
        Assert(patrolRestart!.Value.IsEqualApprox(marker.GlobalPosition) && monster.CurrentAreaId == marker.AreaId
            && !monster.Sprite.IsVisibleInTree(), "The monster restarts exactly at the first route marker on the first floor.");
        await ReadAsync("呼……", "它、没追进来吧……", "它、没追进来吧……", "我竟然就这么进了校长室……");
        await ReadAsync("……？！", "（怎么还把门锁上了！）");
        await UntilAsync(() => monster.GlobalPosition.X > marker.GlobalPosition.X + 5 && monster.State == MonsterState.Patrolling,
            "the monster walks from the first marker toward its next patrol marker");
    }

    private async Task TestOfficeAsync()
    {
        var office = _game.World.CurrentArea;
        var exit = office.GetNode<PortalInteractable>("Exits/FrontDoor");
        var ac = office.GetNode<PrincipalDevice>("Devices/AirConditioner");
        var coffee = office.GetNode<PrincipalDevice>("Devices/CoffeeMachine");
        var dehumidifier = office.GetNode<PrincipalDevice>("Devices/Dehumidifier");
        CancellationToken token = _game.State.Lifetime;
        Assert(!exit.CanInteract(_game.Context) && !ac.CanInteract(_game.Context), "The exit and device interaction are initially locked.");
        var computer = office.GetNode<PrincipalComputerInteractable>("Computer");
        MoveInRoom(office, computer.Position.X);
        _game.World.Player.Camera.ResetSmoothing();
        _game.World.Player.Camera.ForceUpdateScroll();
        await UntilAsync(() => _game.Interactions.Focused == computer, "the computer can be focused from the floor");
        PressF();
        await ReadAsync("电脑怎么亮着？");
        await UntilAsync(() => _game.Puzzles.HasActivePuzzle, "the computer opens its password input");
        var panel = _game.Puzzles.GetNode<Control>("FullscreenContent/PrincipalComputer");
        var password = panel.GetNode<LineEdit>("Login/Password");
        password.Text = "AAAA";
        password.EmitSignal(LineEdit.SignalName.TextSubmitted, password.Text);
        Assert(password.Text == "" && panel.GetNode<Label>("Login/Feedback").Text.Length > 0, "Wrong passwords clear the field.");
        await CaptureAsync("hall-password");
        password.Text = "dfad";
        password.EmitSignal(LineEdit.SignalName.TextSubmitted, password.Text);
        Assert(panel.GetNode<Control>("Mail").Visible && !ac.CanInteract(_game.Context)
            && panel.GetNode<RichTextLabel>("Mail/Body").Text.Contains("袁XX")
            && panel.GetNode<Label>("Mail/Status").Text == "已读 · 未回复", "The computer opens the report before enabling the devices.");
        await CaptureAsync("hall-mail");
        panel.GetNode<Button>("Mail/Read").EmitSignal(Button.SignalName.Pressed);

        foreach (var line in computer.ReadDialogue.Lines.Concat(computer.FindKeyDialogue.Lines))
            await ReadAsync(line.Text);
        await UntilAsync(() => !_game.Interactions.IsExecuting && _game.State.CanExplore, "computer read-through finishes");

        Assert(!ac.IsOn && !coffee.IsOn && !dehumidifier.IsOn, "All three devices start turned off.");
        await UntilAsync(() => coffee.CanInteract(_game.Context), "the coffee machine is ready for its first inspection");
        Task coffeePickup = coffee.InteractAsync(_game.Context, token);
        await WaitForInspectionAsync(coffee);
        _game.Dialogue.Advance();
        await UntilAsync(() => _text.Text == "欸，这是…？", "Wu notices the fragment");
        Assert(Speaker() == "吴明视", "The coffee machine's extra line is spoken by Wu.");
        _game.Dialogue.Advance();
        await UntilAsync(() => _game.ItemCloseUp.Visible && !_game.Dialogue.IsActive, "the coffee machine awards a music fragment");
        Assert(_game.Inventory.GetQuantity("item.sheet_music_fragment") == 1 && !coffee.IsOn,
            "The fragment is available before the coffee machine is switched on.");
        _game.ItemCloseUp.Dismiss();
        await PickSettingAsync(coffee, true);
        await coffeePickup;

        await UntilAsync(() => computer.CanInteract(_game.Context), "the computer cooldown has expired before reading rules");
        Task rules = computer.InteractAsync(_game.Context, token);
        await CheckColoredRuleAsync("走廊喧哗音量禁止大于120分贝，违者开除学籍", "120", "hall-school-rules");
        _game.Dialogue.Advance();
        await rules;

        await InteractWithDeviceAsync(dehumidifier, true);
        await InteractWithDeviceAsync(ac, true);
        Assert(!exit.CanInteract(_game.Context), "Turning on all three devices leaves the exit locked.");
        await InteractWithDeviceAsync(coffee, false);
        await InteractWithDeviceAsync(coffee, true);
        Assert(_game.Inventory.GetQuantity("item.sheet_music_fragment") == 1,
            "Repeated coffee machine choices do not award another fragment.");

        var cutscene = office.GetNode<PrincipalDoorCutscene>("Story/DoorCutscene");
        var music = cutscene.GetNode<AudioStreamPlayer>("Music");
        var doorSound = cutscene.GetNode<AudioStreamPlayer>("DoorSound");
        var ambient = cutscene.GetNode<CanvasLayer>("AmbientDialogue");
        var ambientText = ambient.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        var ambientPortrait = ambient.GetNode<DialoguePortrait>("DialogueBox/Portrait");
        Assert(music.Stream != null && cutscene.KnockSound != null && cutscene.SlamSound != null && cutscene.UnlatchSound != null,
            "The production sequence has music and all three sound cues.");
        Assert(cutscene.KnockSound is AudioStreamOggVorbis { Loop: false }
            && cutscene.KnockSound.ResourcePath == "res://Arts/Audio/SFX/敲门_单声.ogg" && doorSound.MaxPolyphony >= 3,
            "The authored single knock plays without looping and preserves overlapping tails.");
        Assert(Mathf.IsEqualApprox(cutscene.KnockMiddleIntervalSeconds, .5f) && Mathf.IsEqualApprox(cutscene.KnockBurstPauseSeconds, .5f)
            && Mathf.IsEqualApprox(cutscene.KnockBurstIntervalSeconds, .15f) && Mathf.IsEqualApprox(doorSound.VolumeDb, 0f),
            "The authored sound retains increased volume and uses fast singles followed by spaced triple knocks.");
        // 缩短测试用的音轨，仍通过真正的音频结束信号驱动对白、砸门与解锁。
        if (!OS.GetCmdlineUserArgs().Contains("--real-music"))
        {
            // 与正式曲同为 44.1kHz。8kHz 的 GetPlaybackPosition 会按约 96ms 的混音块跳动，
            // 不足以测量 150ms 的三连间隔，不能拿该量化误差判定正式节奏。
            music.Stream = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 44100, Data = new byte[705600] };
            cutscene.SpeechDelaySeconds = .9f;
            cutscene.KnockStartIntervalSeconds = .65f;
            cutscene.SilenceSeconds = .05f;
        }
        var knockTimes = new List<double>();
        var knockPositions = new List<double>();
        bool firstKnockBeforeCaption = false;
        cutscene.KnockPlayed += RecordKnock;
        await InteractWithDeviceAsync(dehumidifier, false);
        await UntilAsync(() => music.Playing, "the one-shot room music starts");
        Assert(_game.State.CanExplore && !exit.CanInteract(_game.Context) && knockTimes.Count == 0,
            "The player can explore before the first knock while the exit stays locked.");
        float xBefore = _game.World.Player.GlobalPosition.X;
        Input.ActionPress("move_left");
        await FramesAsync(8);
        Input.ActionRelease("move_left");
        Assert(_game.World.Player.GlobalPosition.X < xBefore - 5 && music.Playing, "Normal movement remains available during the song.");

        MoveInRoom(office, coffee.Position.X);
        _game.World.Player.Camera.ResetSmoothing();
        _game.World.Player.Camera.ForceUpdateScroll();
        await UntilAsync(() => _game.Interactions.Focused == coffee && coffee.CanInteract(_game.Context),
            "the coffee machine can be focused during the song after cooldown");
        PressF();
        await WaitForInspectionAsync(coffee);
        Assert(GetTree().Paused && music.Playing && !music.StreamPaused,
            "Opening an item close-up pauses exploration without pausing the music.");
        float playbackFloor = Mathf.Max(1.05f, music.GetPlaybackPosition() + 0.25f);
        await UntilAsync(() => music.GetPlaybackPosition() >= playbackFloor, "the song advances during the item close-up");
        Assert(knockTimes.Count == 0 && !ambient.Visible, "The first knock and its response wait for the current inspection to finish.");
        await PickSettingAsync(coffee, true);
        await UntilAsync(() => !_game.Interactions.IsExecuting && _game.State.CanExplore, "the device interaction releases input");

        await UntilAsync(() => knockTimes.Count > 0, "the first knock plays before Wu's response");
        await UntilAsync(() => ambient.Visible, "the short unintrusive line displays");
        Assert(firstKnockBeforeCaption && Now() - knockTimes[0] >= cutscene.KnockSound!.GetLength() - .05
            && ambientText.Text == "…谁？" && ambientText.GetMouseFilterWithOverride() == Control.MouseFilterEnum.Ignore
            && !_game.Dialogue.IsActive && _game.State.CanExplore && music.Playing,
            "The first knock finishes before the response appears without opening a modal dialogue.");
        Assert(ambientPortrait.IsVisibleInTree() && ambientPortrait.Texture is AtlasTexture tense
            && tense.Atlas.ResourcePath.EndsWith("/紧张.png"), "The nonmodal who line uses the same authored tense portrait.");
        await UntilAsync(() => ambientText.VisibleCharacters == ambientText.GetTotalCharacterCount(), "the line finishes typing");
        await CaptureAsync("hall-music-ambient");

        await UntilAsync(() => _game.Interactions.Focused == coffee && coffee.CanInteract(_game.Context),
            "the coffee machine can be inspected again after knocking begins and cooldown ends");
        PressF();
        await WaitForInspectionAsync(coffee);
        int knocksBeforeInspection = knockTimes.Count;
        await UntilAsync(() => knockTimes.Count > knocksBeforeInspection, "knocking continues during the paused item close-up");
        Assert(GetTree().Paused && music.Playing && !music.StreamPaused && doorSound.Stream == cutscene.KnockSound,
            "The accelerated knocks and song continue while an inspection pauses exploration.");
        Assert(!ambientPortrait.IsVisibleInTree(), "A modal inspection hides the ambient portrait with its caption.");
        await PickSettingAsync(coffee, true);
        await UntilAsync(() => !_game.Interactions.IsExecuting && _game.State.CanExplore, "the second inspection releases input");

        await UntilAsync(() => _game.Dialogue.IsActive && _text.Text == "……！", "the second line follows the slam and silence", maxFrames: 2400);
        cutscene.KnockPlayed -= RecordKnock;
        Assert(knockTimes.Count >= 10, "The song contains enough knocks to verify all three phases.");
        double[] intervals = knockTimes.Zip(knockTimes.Skip(1), (a, b) => b - a).ToArray();
        Assert(Math.Abs(intervals[0] - cutscene.KnockStartIntervalSeconds) < .08,
            "Actual knock onsets begin with the configured slow single-knock interval.");
        double third = (music.Stream!.GetLength() - knockPositions[0]) / 3;
        int Phase(double position) => Math.Clamp((int)((position - knockPositions[0]) / third), 0, 2);
        var samePhaseGaps = knockPositions.Zip(knockPositions.Skip(1), (a, b) => (Phase: Phase(a), NextPhase: Phase(b), Gap: b - a))
            .Where(pair => pair.Phase == pair.NextPhase).ToArray();
        double[] singles = samePhaseGaps.Where(pair => pair.Phase == 0).Select(pair => pair.Gap).ToArray();
        double[] fast = samePhaseGaps.Where(pair => pair.Phase == 1).Select(pair => pair.Gap).ToArray();
        double[] triples = samePhaseGaps.Where(pair => pair.Phase == 2).Select(pair => pair.Gap).ToArray();
        Assert(singles.Length >= 1 && singles.All(gap => Math.Abs(gap - cutscene.KnockStartIntervalSeconds) < .06)
            && fast.Length >= 2 && fast.All(gap => Math.Abs(gap - cutscene.KnockMiddleIntervalSeconds) < .06),
            $"First and middle thirds use steady slow singles and 0.5-second fast singles: third={third:F3}, singles={string.Join(",", singles.Select(gap => gap.ToString("F3")))}, fast={string.Join(",", fast.Select(gap => gap.ToString("F3")))}, positions={string.Join(",", knockPositions.Select(position => position.ToString("F3")))}.");
        Assert(triples.Length >= 5 && triples.Select((gap, i) => Math.Abs(gap - (i % 3 == 2
                ? cutscene.KnockBurstPauseSeconds : cutscene.KnockBurstIntervalSeconds)) < .06).All(matches => matches),
            $"The final third repeats triple knocks and a 0.5-second pause: {string.Join(", ", triples.Select(gap => gap.ToString("F3")))}.");
        Assert(!music.Playing && !doorSound.Playing && doorSound.Stream == cutscene.SlamSound && !exit.CanInteract(_game.Context),
            "The slam follows the music and stops before the reaction.");
        Assert(ambientPortrait.Texture == null, "The ambient portrait is released before the modal startled dialogue.");
        _game.Dialogue.Advance();
        await UntilAsync(() => doorSound.Stream == cutscene.UnlatchSound, "the latch sound follows the reaction");
        Assert(!exit.CanInteract(_game.Context), "The door stays locked until the latch sound finishes.");
        await UntilAsync(() => exit.CanInteract(_game.Context), "the exit unlocks after the complete cutscene");

        Task leave = exit.InteractAsync(_game.Context, token);
        foreach (var line in ((PrincipalOfficeExit)exit).AfterExit.Lines)
            await ReadAsync(line.Text);
        await leave;
        Assert(_game.World.CurrentArea.AreaId == "corridor_2" && _game.State.HasFlag(exit.CompletionFlag)
            && _game.World.CurrentArea.TryGetSpawn("Door04", out Vector2 spawn)
            && _game.World.Player.GlobalPosition.IsEqualApprox(spawn),
            "Leaving the office returns to the correct corridor and records the follow-up.");

        async Task InteractWithDeviceAsync(PrincipalDevice device, bool on)
        {
            await UntilAsync(() => device.CanInteract(_game.Context), $"the {device.Name} interaction cooldown expires");
            Task use = device.InteractAsync(_game.Context, token);
            await PickSettingAsync(device, on);
            await use;
            Assert(device.IsOn == on, "The chosen setting is applied.");
        }

        async Task WaitForInspectionAsync(PrincipalDevice device)
        {
            string clue = device.InspectionDialogue.Lines[0].Text;
            await UntilAsync(() => _game.Dialogue.IsActive && _text.Text == clue && _game.ItemCloseUp.Visible,
                $"the {device.DisplayName} close-up and note");
            Assert(Speaker() == "小纸条" && _game.ItemCloseUp.GetNode<TextureRect>("Artwork").Texture != null,
                "A device displays its own artwork and the note as speaker.");
        }

        async Task PickSettingAsync(PrincipalDevice device, bool on)
        {
            await WaitForInspectionAsync(device);
            _game.Dialogue.Advance();
            var choices = _game.Dialogue.GetNode<Control>("DialogueBox/Panel/Margin/Lines/Choices");
            var open = choices.GetNode<Button>("Yes");
            var close = choices.GetNode<Button>("No");
            Assert(choices.IsVisibleInTree() && open.Text == "开" && close.Text == "关",
                "The device state is selected explicitly over the close-up.");
            if (device == ac && on) await CaptureAsync("hall-device-choice");
            (on ? open : close).EmitSignal(Button.SignalName.Pressed);
        }

        string Speaker() => _game.Dialogue.GetNode<Label>("DialogueBox/Panel/Margin/Lines/Speaker").Text;

        void RecordKnock()
        {
            if (knockTimes.Count == 0) firstKnockBeforeCaption = !ambient.Visible;
            knockTimes.Add(Now());
            knockPositions.Add(music.GetPlaybackPosition());
        }

        static double Now() => Time.GetTicksUsec() / 1_000_000.0;
    }

    private async Task CheckColoredRuleAsync(string text, string number, string screenshot)
    {
        await UntilAsync(() => _game.Dialogue.IsActive && _text.GetParsedText() == text, $"the rule mentioning {number}");
        Assert(_text.BbcodeEnabled && _text.Text.Contains($"[color=#ff4545]{number}[/color]")
            && _text.GetTotalCharacterCount() == text.Length, "Only the number is highlighted and BBCode is excluded from the typewriter.");
        if (_text.VisibleCharacters >= 0) PressF();
        await CaptureAsync(screenshot);
    }

    private async Task ReadAsync(params string[] lines)
    {
        foreach (string line in lines)
        {
            await UntilAsync(() => _game.Dialogue.IsActive && _text.Text == line, $"dialogue \"{line}\"");
            _game.Dialogue.Advance();
        }
        await UntilAsync(() => !_game.Dialogue.IsActive || !lines.Contains(_text.Text), "dialogue closes or advances");
    }

    private void MoveInRoom(WorldAreaBase room, float x) =>
        _game.World.Player.WarpTo(room.GlobalPosition + new Vector2(x, room.WalkY));

    private void PressF()
    {
        using var press = new InputEventKey { PhysicalKeycode = Key.F, Pressed = true };
        using var release = new InputEventKey { PhysicalKeycode = Key.F };
        GetViewport().PushInput(press);
        GetViewport().PushInput(release);
    }

    private async Task CaptureAsync(string name)
    {
        string? directory = OS.GetCmdlineUserArgs().FirstOrDefault();
        if (directory == null || DisplayServer.GetName() == "headless") return;
        System.IO.Directory.CreateDirectory(directory);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using Image image = GetViewport().GetTexture().GetImage();
        Assert(image.SavePng(System.IO.Path.Combine(directory, name + ".png")) == Error.Ok, "Capture rendered gameplay.");
    }

    private async Task FramesAsync(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async Task UntilAsync(Func<bool> condition, string message, int maxFrames = 420)
    {
        for (int i = 0; i < maxFrames && !condition(); i++) await FramesAsync(1);
        Assert(condition(), $"Timed out waiting for {message}; area {_game.World.CurrentArea.AreaId}, text {_text.Text}.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
