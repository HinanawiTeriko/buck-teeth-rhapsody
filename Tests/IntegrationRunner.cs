using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Inventory;
using Nago.World;

namespace Nago.Tests;

/// <summary>
/// 独立 Tests/Integration.tscn 的引擎内集成验证入口；不参与游戏主场景运行。
/// 使用真实预置世界与服务检查连通性、输入、碰撞、资源显示及异步生命周期。
/// 无界面模式检查逻辑；图形模式加 --capture 目录后还会保存视口并验证像素遮罩和视口变化。
/// </summary>
public partial class IntegrationRunner : Node
{
    private GameRoot _game = null!;
    private int _assertions;
    // _finished 同时防止超时看门狗在正常结束／失败后再次请求退出。
    private bool _finished;
    private double _elapsed;
    // 命令行用户参数中的绝对输出目录；null 表示只跑不需要截图的验证路径。
    private string? _captureDirectory;
    // 保存美术在场景中配置的局部变换，验证转向／移动不再覆盖这些参数。
    private Transform2D _playerSpriteTransform;
    private Transform2D _playerCollisionTransform;
    private float _playerVisualHeight;

    /// <summary>读取已有游戏节点和可选截图参数，延迟启动以等待整棵场景树完成就绪。</summary>
    public override void _Ready()
    {
        _game = GetNode<GameRoot>("Game");
        // 导航测试可把玩家和怪物放在同一位置，死亡由独立夹具验证。
        _game.Death.ProcessMode = ProcessModeEnum.Disabled;
        _playerSpriteTransform = _game.World.Player.Sprite.Transform;
        _playerCollisionTransform = _game.World.Player.GetNode<CollisionShape2D>("CollisionShape2D").Transform;
        AnimatedSprite2D sprite = _game.World.Player.Sprite;
        _playerVisualHeight = sprite.SpriteFrames.GetFrameTexture(sprite.Animation, sprite.Frame).GetHeight() * Mathf.Abs(sprite.GlobalScale.Y);
        string[] args = OS.GetCmdlineUserArgs();
        int captureIndex = Array.IndexOf(args,"--capture");
        if (captureIndex >= 0 && captureIndex + 1 < args.Length) _captureDirectory = args[captureIndex + 1];
        CallDeferred(nameof(Start));
    }

    /// <summary>60 秒看门狗，防止信号或任务永不完成时验证进程持续挂起。</summary>
    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (!_finished && _elapsed > 60)
        {
            _finished = true;
            GD.PushError("INTEGRATION FAILED: timed out after 60 seconds.");
            GetTree().Quit(1);
        }
    }

    /// <summary>
    /// 顺序运行验证；async void 仅作为 Godot 延迟调用入口，所有异常必须在内部捕获。
    /// 任一断言失败用非零退出码退出，finally 归还模拟按键，避免影响后续运行。
    /// </summary>
    public async void Start()
    {
        try
        {
            // 连通性验证不需要等待美术过场；专门的 F 键验证会临时恢复少量淡入淡出时间。
            _game.Transition.FadeDuration = 0;
            await Frames(3);
            await Capture("room_201_initial");
            await SyncPresentedFrame();
            CheckExplorationPresentation();
            Assert(_game.World.Player.FacingRight && !_game.World.Player.Sprite.FlipH,
                "The authored right-facing sprite starts without horizontal flipping.");
            await CheckFirstFloorPassage();
            if (OS.GetCmdlineUserArgs().Contains("--first-floor-only"))
            {
                _finished = true;
                GD.Print("FIRST FLOOR PASSAGE PASSED");
                GetTree().Quit();
                return;
            }
            await CheckClassroomDesk();
            if (OS.GetCmdlineUserArgs().Contains("--classroom-105-only"))
            {
                _finished = true;
                GD.Print("CLASSROOM 105 AND STAIR BOUNDARY PASSED");
                GetTree().Quit();
                return;
            }
            await CheckWorldAndAllExits();
            CheckCameraCoverage();
            await CheckDorm201();
            await CheckGroundStanding();
            await CheckRoomForeground();
            if (_captureDirectory != null)
            {
                // 在真实楼梯和房间位置截图，覆盖两层背景、前景和窄房间镜头。
                await _game.World.TravelAsync("corridor_1","StairsLeft");
                await Frames(5);
                await Capture("corridor_1_stairs");
                await CheckRenderedMask();
                await _game.World.TravelAsync("corridor_2","StairsLeft");
                await Frames(5);
                await Capture("corridor_2");
                await _game.World.TravelAsync("room_205","Front");
                await Frames(5);
                await Capture("room_205");
                await CheckViewportResize();
                await _game.World.TravelAsync("room_201","Front");
                await Frames(5);
                await Capture("room_201");
            }
            await CheckMovementAndInput();
            await CheckEditablePortal();
            await CheckDialogueAndInventory();
            await CheckListeningPerceptionAsync();
            await CheckPuzzleLifecycle();
            await CheckCutsceneLifecycle();
            // 最后一项也会 QueueFree 临时演出；先让延迟释放和结束信号回调收尾，再退出引擎。
            await Frames(2);
            _finished = true;
            GD.Print($"INTEGRATION PASSED: {_assertions} assertions; 2 floors, 18 room scenes; connected portals, artwork, visibility mask and extension lifecycles.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            _finished = true;
            GD.PushError($"INTEGRATION FAILED: {exception}");
            GetTree().Quit(1);
        }
        finally
        {
            Input.ActionRelease("move_left");
            Input.ActionRelease("move_right");
        }
    }

    private async Task CheckFirstFloorPassage()
    {
        Assert(await _game.World.TravelAsync("corridor_2", "StairsLeft"), "Start above the first floor.");
        var upstairs = _game.World.CurrentArea.GetNode<PortalInteractable>("Exits/StairsLeft");
        await upstairs.InteractAsync(_game.Context, CancellationToken.None);
        var corridor = (CorridorArea)_game.World.CurrentArea;
        Assert(corridor.AreaId == "corridor_1", "Descending the stairs leads to the first-floor corridor.");
        var passage = corridor.RightPassage!;
        var overlay = passage.GetNode<CanvasLayer>("Overlay");
        Assert(overlay.Visible && !corridor.HasNode("Doors/Door07"),
            "The first-floor blackout is visible and the empty room beyond it has no portal.");
        await Capture("floor_1_right_block");
        if (DisplayServer.GetName() != "headless")
        {
            await SyncPresentedFrame();
            using Image frame = GetViewport().GetTexture().GetImage();
            Color right = frame.GetPixel(frame.GetWidth() * 9 / 10, frame.GetHeight() / 2);
            Assert(right.R < .01f && right.G < .01f && right.B < .01f, "The corridor to the right renders pure black.");
        }

        var player = _game.World.Player;
        float startX = player.GlobalPosition.X;
        Assert(passage.GlobalPosition.X > startX + 400,
            "The cutoff is authored at the right edge of the staircase art, beyond its arrival point.");
        Input.ActionPress("move_right");
        await Frames(105);
        Input.ActionRelease("move_right");
        float blockedX = player.GlobalPosition.X;
        var collider = player.GetNode<CollisionShape2D>("CollisionShape2D");
        float bodyRight = collider.ToGlobal(new Vector2(collider.Shape.GetRect().End.X, 0)).X;
        Assert(Mathf.Abs(bodyRight - passage.GlobalPosition.X) < 12,
            $"The player's collision edge ({bodyRight}) stops at the staircase edge ({passage.GlobalPosition.X}).");
        Input.ActionPress("move_left");
        await Frames(24);
        Input.ActionRelease("move_left");
        Assert(player.GlobalPosition.X < blockedX - 40, "The player can walk left after reaching the boundary.");

        var classroom = corridor.GetNode<Classroom106Entrance>("Doors/Door04");
        player.WarpTo(classroom.InteractionPosition);
        await WaitUntil(() => _game.Interactions.Focused == classroom);
        Assert(classroom.GetNode<Sprite2D>("InteractionPrompt").IsVisibleInTree(), "Classroom 106 retains its F prompt.");
        PressInteraction();
        await WaitUntil(() => _game.Dialogue.IsActive);
        var text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        Assert(text.Text == "这是学姐的教室。" && _game.World.CurrentArea == corridor,
            "F at 106 plays the authored line without entering the classroom.");
        _game.Dialogue.Advance();
        await WaitUntil(() => !_game.Interactions.IsExecuting);
        Assert(_game.World.CurrentArea == corridor && _game.State.CanExplore, "Closing the line returns to corridor exploration.");

        // 后续遍历验证原型地图的完整门连接，因此仅在测试内推进开放标记。
        _game.State.SetFlag(passage.OpenFlag);
        await Frames(2);
        Assert(!overlay.Visible && !corridor.HasNode("Doors/Door07"),
            "Opening the passage does not restore removed empty-room portals.");
        await _game.World.TravelAsync("room_201", "Initial");
    }

    private async Task CheckClassroomDesk()
    {
        Assert(await _game.World.TravelAsync("corridor_1", "Door06"), "Reach classroom 105 from the corridor.");
        var door = _game.World.CurrentArea.GetNode<PortalInteractable>("Doors/Door06");
        await WaitUntil(() => _game.Interactions.Focused == door);
        PressInteraction();
        await WaitUntil(() => _game.World.CurrentArea.AreaId == "room_105" && _game.Dialogue.IsActive);
        var text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        var player = _game.World.Player;
        float arrivalX = player.GlobalPosition.X;
        Assert(text.Text == "——！" && _game.State.Mode == GameplayMode.Cutscene, "Entering 105 opens Wu's first reaction.");
        _game.Dialogue.Advance();
        Assert(text.Text == "我的桌子……", "The second line identifies the desk.");
        _game.Dialogue.Advance();
        await WaitUntil(() => player.GlobalPosition.X > arrivalX + 50);
        Assert(_game.State.Mode == GameplayMode.Cutscene && player.Sprite.Animation == player.WalkAnimation
            && player.FacingRight && player.Sprite.FlipH,
            "The cutscene uses the same right-facing walk animation as normal movement.");
        await Capture("105-walk-to-desk");
        await WaitUntil(() => _game.Puzzles.HasActivePuzzle);
        var desk = _game.World.CurrentArea.GetNode<PuzzleInteractable>("Desk");
        Assert(player.GlobalPosition.IsEqualApprox(desk.GlobalPosition) && GetTree().Paused,
            "Arriving at the desk automatically opens the paused CG.");
        var view = _game.Puzzles.GetNode<Control>("FullscreenContent/ClassroomDesk105");
        var hotspots = view.GetNode<Control>("DeskFrame/Surface/Hotspots");
        Assert(!hotspots.GetNode<Button>("SheetMusic").Visible, "The score cannot be taken during the first close-up.");
        await Frames(2);
        await Capture("105-desk");

        (string name, string line)[] captions =
        [
            ("Yellow", "你每天照镜子不恶心吗"),
            ("Orange", "你一张嘴，谁还乐意听你唱歌"),
            ("Blue", "你学姐在她教室给你留了“大惊喜”哦。"),
            ("Green", "每天都会有新的便签，你撕不完的"),
            ("Pink", "你那学姐帮了你那么多，怎么毕业了还不带你走啊"),
        ];
        foreach (var (name, line) in captions)
        {
            Click(hotspots.GetNode<Button>($"Notes/{name}"));
            await WaitUntil(() => _game.Dialogue.IsActive && text.Text == line);
            Assert(_game.Puzzles.HasActivePuzzle && GetTree().Paused, $"{name} keeps the desk open while changing the caption.");
            if (name == "Blue")
            {
                text.VisibleCharacters = -1;
                await Capture("105-desk-blue-note");
            }
        }

        Click(view.GetNode<Button>("Close"));
        await WaitUntil(() => _game.State.Mode == GameplayMode.Cutscene && _game.Dialogue.IsActive);
        Assert(!_game.Puzzles.HasActivePuzzle && text.Text == "……", "Closing the desk starts Wu's reaction in the room.");
        var room = _game.World.CurrentArea;
        var story = room.GetNode<Classroom105Story>("Story");
        var sound = story.GetNode<AudioStreamPlayer>("Sound");
        var cleanDesk = room.GetNode<Node2D>("Artwork/CleanDeskPatch");
        Assert(!cleanDesk.Visible, "The room retains the notes until Wu tears them off.");
        _game.Dialogue.Advance();
        await WaitUntil(() => sound.Playing && sound.Stream == story.TinnitusSound && _game.Dialogue.IsActive);
        await ReadLinesAsync("（谩骂，侮辱，……无休无尽。）", "（这么久了，也该习惯了吧。）", "……", "（……怎么可能习惯。）");
        await WaitUntil(() => sound.Playing && sound.Stream == story.TearSound);
        Assert(!cleanDesk.Visible, "The rip starts before the background changes.");
        await WaitUntil(() => cleanDesk.Visible);
        Assert(_game.State.HasFlag(Classroom105Story.NotesRemovedFlag), "The art switches after the tear and records the change.");
        await ReadLinesAsync("算了。来教室不是为了看这些的。", "乐谱呢……");
        await WaitUntil(() => _game.State.CanExplore && !_game.Dialogue.IsActive);
        await Capture("105-notes-removed");
        Assert(_game.State.HasFlag(Classroom105Story.DeskApproachedFlag), "The introduction is completed once per session.");
        var (reopened, reopenedHotspots) = await ReopenDeskAsync();
        Assert(!reopenedHotspots.GetNode<Control>("Notes").Visible && reopenedHotspots.GetNode<Button>("SheetMusic").Visible,
            "The clean CG exposes the drawer hotspot and removes the notes.");
        Assert(reopened.GetNode<TextureRect>("DeskFrame/Surface/Artwork").Texture.ResourcePath.EndsWith("主角桌子.png"),
            "Reopening the desk uses the note-free CG.");
        await Capture("105-clean-desk-with-sheet");
        using var escape = new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true };
        using var releaseEscape = new InputEventKey { PhysicalKeycode = Key.Escape };
        GetViewport().PushInput(escape);
        GetViewport().PushInput(releaseEscape);
        await WaitUntil(() => _game.State.CanExplore && !_game.Interactions.IsExecuting);
        Assert(cleanDesk.Visible && !_game.Dialogue.IsActive, "Closing again does not replay the reaction.");

        string itemId = ((ClassroomDeskInteractable)desk).SheetMusic.ItemId;
        int quantity = _game.Inventory.GetQuantity(itemId);
        (_, reopenedHotspots) = await ReopenDeskAsync();
        Click(reopenedHotspots.GetNode<Button>("SheetMusic"));
        await WaitUntil(() => _game.ItemCloseUp.Visible);
        Assert(!_game.Puzzles.HasActivePuzzle && _game.Inventory.GetQuantity(itemId) == quantity + 1
            && _game.State.HasFlag(ClassroomDeskInteractable.SheetMusicTakenFlag), "Clicking the sheet collects it and opens the pickup close-up.");
        await WaitUntil(() => _game.Dialogue.IsActive && text.Text == "在这里。");
        text.VisibleCharacters = -1;
        await Capture("105-sheet-pickup");
        await ReadLinesAsync("在这里。");
        await WaitUntil(() => !_game.ItemCloseUp.Visible);
        await ReadLinesAsync("……", "（学姐……）", "……还是很在意啊。", "学姐的……惊喜，会是什么呢。");
        await WaitUntil(() => _game.State.CanExplore && !_game.Interactions.IsExecuting);
        var (emptyDesk, emptyHotspots) = await ReopenDeskAsync();
        Assert(!emptyHotspots.GetNode<Button>("SheetMusic").Visible && !emptyHotspots.HasNode("Scratches"),
            "The drawer is empty after pickup and the removed scratch caption has no hotspot.");
        await Capture("105-desk-after-pickup");
        Click(emptyDesk.GetNode<Button>("Close"));
        await WaitUntil(() => _game.State.CanExplore && !_game.Interactions.IsExecuting);
        Assert(_game.Inventory.GetQuantity(itemId) == quantity + 1, "Reopening does not grant another copy of the score.");
        await _game.World.TravelAsync("corridor_1", "Door06");
        await _game.World.TravelAsync("room_105", "Front");
        await Frames(3);
        Assert(cleanDesk.IsVisibleInTree() && !_game.Dialogue.IsActive, "Returning to 105 keeps the notes removed and the scene finished.");
        await _game.World.TravelAsync("room_201", "Initial");

        async Task ReadLinesAsync(params string[] lines)
        {
            foreach (string line in lines)
            {
                await WaitUntil(() => _game.Dialogue.IsActive && text.Text == line);
                _game.Dialogue.Advance();
            }
        }

        async Task<(Control View, Control Hotspots)> ReopenDeskAsync()
        {
            await WaitUntil(() => _game.Interactions.Focused == desk);
            PressInteraction();
            await WaitUntil(() => _game.Puzzles.HasActivePuzzle);
            Assert(!_game.Dialogue.IsActive, "Reopening the desk goes straight to the CG.");
            var deskView = _game.Puzzles.GetNode<Control>("FullscreenContent/ClassroomDesk105");
            await Frames(2);
            return (deskView, deskView.GetNode<Control>("DeskFrame/Surface/Hotspots"));
        }
    }

    /// <summary>检查预置区域与资源，并实际遍历每一条已经启用的有向入口。</summary>
    private async Task CheckWorldAndAllExits()
    {
        // 新增出门对白由独立专项验证；遍历门连接时不重复占用对话输入。
        _game.State.SetFlag(Classroom105Exit.AssemblyAvailableFlag);
        Assert(_game.World.Areas.Count == 20, "Exactly two corridors and eighteen room scenes are authored.");
        Assert(_game.World.CurrentArea.AreaId == "room_201", "Initial area is dorm 201.");
        Assert(_game.World.CurrentArea.TryGetSpawn("Initial", out Vector2 initial)
            && _game.World.Player.GlobalPosition.IsEqualApprox(initial), "Player starts at the dorm's authored spawn marker.");
        Assert(_game.State.CanExplore, "Initial input mode is exploration.");
        var player = _game.World.Player;
        Assert(!player.HasNode("Visual") && !player.HasNode("AnimationPlayer"), "Player no longer depends on the removed placeholder nodes.");
        Assert(player.Sprite.SpriteFrames.HasAnimation(player.WalkAnimation), "The configured walking sequence exists.");
        Assert(IsPlayerIdle(), "The player starts with a visible idle pose.");
        Assert(player.Sprite.SpriteFrames.GetFrameCount(player.WalkAnimation) == 30, "All thirty authored walking frames are available.");
        AssertClose((float)player.Sprite.SpriteFrames.GetAnimationSpeed(player.WalkAnimation), 30, "The authored 30 FPS playback speed is preserved.");
        Assert(player.Sprite.SpriteFrames.GetAnimationLoopMode(player.WalkAnimation) == SpriteFrames.LoopMode.Linear, "The authored walking sequence loops.");
        SpriteFrames frames = player.Sprite.SpriteFrames;
        foreach (StringName animation in new[] { player.IdleAnimation, player.WalkAnimation, player.RunAnimation, player.SpecialIdleAnimation })
        {
            int count = frames.GetFrameCount(animation);
            Assert(count > 0, $"Player animation {animation} has authored frames.");
            for (int i = 0; i < count; i++)
            {
                Texture2D frame = frames.GetFrameTexture(animation, i);
                Assert(frame != null && frame.GetWidth() > 0 && frame.GetHeight() > 0,
                    $"Player animation {animation} frame {i + 1} loads as a valid texture.");
            }
        }

        foreach (WorldAreaBase area in _game.World.Areas.Values)
        {
            Assert(area.GetInteractables().All(i => i is PortalInteractable or HidingSpot or SoyMilkSpawnPoint
                || (area.AreaId is "room_101" or "room_106" && i is PuzzleInteractable)
                || (area.AreaId == "room_201" && i is
                    (PickupInteractable { Item.ItemId: "item.soy_milk" or "item.sheet_music" } or SuitcaseInteractable))
                || (area.AreaId == "room_105" && i is PuzzleInteractable)
                || (area.AreaId == "room_205" && i is
                    (CloseUpDialogueInteractable or DialogueInteractable { InteractionId: "room_205:rule_board" } or MusicStandInteractable))
                || (area.AreaId == "hall" && i is PrincipalComputerInteractable or PrincipalDevice or DialogueInteractable { InteractionId: "hall:school_rules_board" })),
                "The map contains its authored portals and room interactions.");
            if (area is RoomArea room)
            {
                RoomDefinition definition = room.Definition!;
                CorridorArea corridor = (CorridorArea)_game.World.Areas[definition.CorridorId];
                Assert(corridor.Rooms.Any(r => r == room.Definition), "Room and frontage share the same resource.");
                AssertClose(definition.Width, room.Width, "Room retains its configured physical width.");
                if (definition.RoomId is "201" or "101")
                {
                    Assert(definition.CorridorStart >= 0 && definition.CorridorStart + room.Width > corridor.Width,
                        "Authored dorm rooms intentionally extend past their corridor's right edge.");
                }
                else
                {
                    Assert(definition.CorridorStart >= 0 && definition.CorridorStart + room.Width <= corridor.Width,
                        "Other prototype rooms retain their existing corridor spans.");
                }
            }
        }

        var edges = _game.World.Areas.Values.SelectMany(area => area.GetInteractables()
            .OfType<PortalInteractable>().Where(portal => portal.InteractionEnabled && portal.AllowsMonsterTravel).Select(portal => (Area:area,Portal:portal))).ToList();
        // 未确认关系的门保留碰撞但禁用，不能把它们当作已接通的边来测试。
        Assert(edges.Count == 13, "Only six authored rooms and the central staircase retain traversable portals.");
        _game.State.SetFlag(Nago.Puzzles.SheetMusicAssembly.AssembledFlag);
        _game.State.SetFlag(ClassroomMultimedia.WatchedFlag);
        foreach (var (source, portal) in edges)
        {
            string entry = source is RoomArea ? "Front" : "Initial";
            Assert(await _game.World.TravelAsync(source.AreaId, entry), "Can reach source area.");
            await Frames(3);
            _game.World.Player.WarpTo(portal.GlobalPosition);
            // 重叠检测需要经过物理帧，不能刚传送到门口就读取 OverlapsBody 结果。
            await Frames(3);
            Assert(_game.Interactions.Focused == portal, $"Near {portal.InteractionId} selects its interaction.");
            Assert(portal.GetNode<Sprite2D>("InteractionPrompt").IsVisibleInTree(), $"{portal.InteractionId} shows F in range.");
            float coordinate = _game.World.Location.HorizontalCoordinate;
            await portal.InteractAsync(_game.Context, CancellationToken.None);
            await Frames(3);
            Assert(_game.World.CurrentArea.AreaId == portal.TargetAreaId, $"Portal reaches {portal.TargetAreaId}.");
            _game.World.CurrentArea.TryGetSpawn(portal.TargetSpawnId, out Vector2 targetPosition);
            Assert(_game.World.Player.GlobalPosition.DistanceTo(targetPosition) < .1f,
                $"Portal {source.AreaId}/{portal.InteractionId} -> {portal.TargetAreaId}/{portal.TargetSpawnId} arrives at {targetPosition}, actual {_game.World.Player.GlobalPosition}.");
            // 其他原型房门已经由设计方在编辑器中微调，按实际入口配置验证到达位置即可。
            // 两层楼梯和本轮明确校准的 201 仍须保持切换前后楼层水平坐标连续。
            if (source.AreaId is "room_201" or "room_101" or "room_106" || portal.TargetAreaId is "room_201" or "room_101" or "room_106"
                || (source is CorridorArea && _game.World.CurrentArea is CorridorArea))
                AssertClose(_game.World.Location.HorizontalCoordinate, coordinate,
                    "Calibrated dorm and stair travel preserves the floor's horizontal coordinate.");
            Assert(_game.State.CanExplore, "Travel returns input ownership to exploration.");
            AssertOnlyCurrentAreaHasCollision();
            await SyncPresentedFrame();
            CheckCameraCoverage();
            CheckMaskAnchor();
        }

        Assert(!await _game.World.TravelAsync("missing_area", "missing_spawn"), "Unknown destination fails without modifying the world.");
        Assert(_game.State.CanExplore, "Invalid destination cannot lock player input.");
        GD.Print("Verified confirmed doorplates, central stairs, coordinate mapping, mask anchoring and inactive collisions.");
    }

    /// <summary>
    /// 201 按素材等比映射到 4320 × 1080；以前门连接走廊，室内后半段允许超出走廊坐标。
    /// 验证完整宽度、实际行走碰撞、唯一前门往返，以及三套蒙版在房间中的持续跟随。
    /// </summary>
    private async Task CheckDorm201()
    {
        RoomArea dorm = (RoomArea)_game.World.Areas["room_201"];
        CorridorArea corridor = (CorridorArea)_game.World.Areas["corridor_2"];
        Sprite2D artwork = dorm.GetNode<Sprite2D>("Artwork");
        PortalInteractable insideDoor = dorm.GetNode<PortalInteractable>("Exits/FrontDoor");
        PortalInteractable outsideDoor = corridor.GetNode<PortalInteractable>("Doors/Door11");

        AssertClose(dorm.Width, 4320, "Dorm width follows the 3600px source scaled by 1.2.");
        AssertClose(dorm.Height, 1080, "Dorm height is 1080 world pixels.");
        AssertClose(dorm.WalkY, dorm.Ground.Position.Y - ((RectangleShape2D)dorm.Ground.Shape).Size.Y / 2,
            "Dorm walking height comes from the designer's current floor top, independently of door Y.");
        Assert(artwork.Texture.ResourcePath.EndsWith("Arts/Images/Rooms/Dorm/dorm_base.png"), "Dorm 201 uses the supplied base artwork.");
        Assert(!artwork.Centered && artwork.Position == Vector2.Zero, "The artwork origin matches the room's top-left corner.");
        AssertClose(artwork.Scale.X, 1.2f, "Dorm artwork is scaled uniformly in X.");
        AssertClose(artwork.Scale.Y, 1.2f, "Dorm artwork is scaled uniformly in Y.");
        AssertClose(artwork.GetRect().Size.X * artwork.Scale.X, dorm.Width, "Artwork width exactly matches the physical room.");
        AssertClose(artwork.GetRect().Size.Y * artwork.Scale.Y, dorm.Height, "Artwork height exactly matches the room bounds.");
        AssertClose(insideDoor.Position.X, 290 * 1.2f, "Front interaction aligns with the door painted near source X=290.");
        AssertClose(dorm.ToFloorCoordinate(insideDoor.GlobalPosition.X), corridor.ToFloorCoordinate(outsideDoor.GlobalPosition.X),
            "The interior front door and corridor door share one floor coordinate.");
        Assert(dorm.GetInteractables().OfType<PortalInteractable>().Count() == 1 && !dorm.HasNode("Exits/BackDoor") && !dorm.TryGetSpawn("Back", out _),
            "Dorm 201 has one front door and no back door or back arrival point.");
        Assert((dorm.Definition!.CorridorStart + dorm.Width - corridor.Width) / dorm.Width > 0.5f,
            "Most of dorm 201 lies beyond the corridor's right edge.");

        // 状态图尺寸一致时，替换同一个 Sprite 的纹理即可保留空间和门位映射。
        Texture2D originalTexture = artwork.Texture;
        try
        {
            artwork.Texture = GD.Load<Texture2D>("res://Arts/Images/Rooms/Dorm/dorm_no_book.png");
            AssertClose(artwork.GetRect().Size.X * artwork.Scale.X, dorm.Width, "The alternate artwork uses the same width mapping.");
            AssertClose(artwork.GetRect().Size.Y * artwork.Scale.Y, dorm.Height, "The alternate artwork uses the same height mapping.");
        }
        finally { artwork.Texture = originalTexture; }

        Assert(await _game.World.TravelAsync("corridor_2", "Door11"), "Can reach the actual corridor entrance to dorm 201.");
        await Frames(3);
        await outsideDoor.InteractAsync(_game.Context, CancellationToken.None);
        await Frames(3);
        Assert(_game.World.CurrentArea == dorm, "The corridor entrance opens dorm 201.");
        float entryCoordinate = _game.World.Location.HorizontalCoordinate;

        // 在走廊坐标之外实际移动，检查没有沿用旧的 1650px 右墙或将映射坐标夹回走廊。
        _game.World.Player.WarpTo(dorm.GlobalPosition + new Vector2(3200, dorm.WalkY));
        await Frames(3);
        float beforeMove = _game.World.Player.GlobalPosition.X;
        Input.ActionPress("move_right");
        try { await Frames(8); }
        finally { Input.ActionRelease("move_right"); }
        Assert(_game.World.Player.GlobalPosition.X > beforeMove + 1, "The enlarged right side is physically traversable.");
        Assert(_game.World.Location.HorizontalCoordinate > corridor.Width, "Room positions past the corridor remain valid floor coordinates.");
        AssertClose(_game.World.Location.HorizontalCoordinate - entryCoordinate,
            _game.World.Player.GlobalPosition.X - insideDoor.GlobalPosition.X, "Room motion maps one-to-one to floor horizontal distance.");

        foreach (string maskId in new[] { "min", "min_plus", "max" })
        {
            Assert(_game.VisibilityMask.SetMaskProfile(maskId), "Can select every mask while inside the dorm.");
            await Frames(2);
            await SyncPresentedFrame();
            Vector2 expected = _game.World.Player.GetGlobalTransformWithCanvas() * _game.VisibilityMask.TargetOffset;
            if (DisplayServer.GetName() != "headless")
                Assert(_game.VisibilityMask.PlayerScreenPosition.DistanceTo(expected) < 1,
                    "The active mask keeps following the player beyond the corridor's coordinate range.");
        }
        _game.VisibilityMask.SetMaskProfile("min_plus");
        await Frames(3);
        await SyncPresentedFrame();
        CheckCameraCoverage();
        AssertOnlyCurrentAreaHasCollision();
        await Capture("room_201_right");

        CollisionShape2D collision = _game.World.Player.GetNode<CollisionShape2D>("CollisionShape2D");
        float actorRadius = ((CapsuleShape2D)collision.Shape).Radius * Mathf.Abs(collision.GlobalScale.X);
        _game.World.Player.WarpTo(dorm.GlobalPosition + new Vector2(dorm.Width - actorRadius - 2, dorm.WalkY));
        Input.ActionPress("move_right");
        try { await Frames(15); }
        finally { Input.ActionRelease("move_right"); }
        Assert(_game.World.Player.GlobalPosition.X <= dorm.WorldBounds.End.X - actorRadius + .1f,
            "The resized right boundary blocks the authored actor collision at the artwork edge.");
        Assert(_game.World.Player.GlobalPosition.X >= dorm.WorldBounds.End.X - actorRadius - 2,
            "The room's right wall is at 4320px rather than the old prototype width.");

        _game.World.Player.WarpTo(insideDoor.GlobalPosition);
        await Frames(3);
        Assert(_game.Interactions.Focused == insideDoor, "The existing front door can still be selected after exploring the full room.");
        await insideDoor.InteractAsync(_game.Context, CancellationToken.None);
        await Frames(3);
        Assert(_game.World.CurrentArea == corridor && _game.World.Player.GlobalPosition.DistanceTo(outsideDoor.GlobalPosition) < .1f,
            "Leaving through the only door returns to corridor 2 Door11.");
        GD.Print("Verified dorm 201 artwork, uniform scale, sole front entrance, outside-corridor mapping and resized collisions.");
    }

    /// <summary>调整房间地板的位置、厚度和父节点，验证脚底、门落点、交互、镜头和演出互斥。</summary>
    private async Task CheckGroundStanding()
    {
        RoomArea dorm = (RoomArea)_game.World.Areas["room_201"];
        WorldAreaBase corridor = _game.World.Areas["corridor_2"];
        var portal = dorm.GetNode<PortalInteractable>("Exits/FrontDoor");
        var outside = corridor.GetNode<PortalInteractable>("Doors/Door11");
        CollisionShape2D ground = dorm.Ground;
        var shape = (RectangleShape2D)ground.Shape;
        Node2D solids = ground.GetParent<Node2D>();
        Vector2 originalPosition = ground.Position, originalSize = shape.Size, originalGroupPosition = solids.Position;
        Vector2 originalPortalPosition = portal.Position;
        float corridorWalkY = corridor.WalkY;
        try
        {
            Assert(await _game.World.TravelAsync("room_201", "Front"), "Can enter the dorm to edit its floor.");
            foreach (float offset in new[] { -240f, 20f })
            {
                float x = _game.World.Player.GlobalPosition.X;
                ground.Position = originalPosition + new Vector2(0, offset);
                await Frames(4);
                float top = ground.GlobalPosition.Y - shape.Size.Y * ground.GlobalScale.Y / 2;
                AssertClose(_game.World.Player.GlobalPosition.Y, top, "An idle player follows a moved floor immediately.");
                AssertClose(_game.World.Player.GlobalPosition.X, x, "Changing floor height preserves the horizontal location.");
                AssertClose(corridor.WalkY, corridorWalkY, "Room floor height does not change the corridor floor.");
                Assert(portal.Position.IsEqualApprox(originalPortalPosition), "Floor alignment preserves the authored door root position.");
                CollisionShape2D actor = _game.World.Player.GetNode<CollisionShape2D>("CollisionShape2D");
                AssertClose(actor.GlobalPosition.Y + ((CapsuleShape2D)actor.Shape).Height * actor.GlobalScale.Y / 2,
                    top, "The actor collision's feet touch the actual floor surface.");
                CheckPlayerPresentation();
                Input.ActionPress("move_right");
                try { await Frames(5); }
                finally { Input.ActionRelease("move_right"); }
                Assert(_game.World.Player.GlobalPosition.X > x + 1, "The player can still walk after changing floor height.");
                AssertClose(_game.World.Player.GlobalPosition.Y, top, "Walking stays on the adjusted floor.");
                await SyncPresentedFrame();
                CheckCameraCoverage();
                CheckMaskAnchor();

                _game.World.Player.WarpTo(dorm.ProjectToGround(portal.GlobalPosition));
                await Frames(4);
                await WaitUntil(() => !portal.IsCoolingDown);
                await Frames(2);
                Assert(_game.Interactions.Focused == portal, "The door remains interactable even when floor and door Y differ by more than 110px.");
                await portal.InteractAsync(_game.Context, CancellationToken.None);
                await Frames(3);
                Assert(_game.World.CurrentArea == corridor, "The adjusted floor does not break leaving the room.");
                AssertClose(_game.World.Player.GlobalPosition.Y, corridor.ProjectToGround(Vector2.Zero).Y,
                    "Leaving uses the corridor's own floor height.");
                await WaitUntil(() => outside.CanInteract(_game.Context));
                await outside.InteractAsync(_game.Context, CancellationToken.None);
                await Frames(3);
                Assert(_game.World.CurrentArea == dorm, "The corridor still re-enters the adjusted room.");
                AssertClose(_game.World.Player.GlobalPosition.Y, top, "Re-entry uses the room floor instead of the door's stale Y.");
            }

            shape.Size = originalSize + new Vector2(0, 20);
            solids.Position += new Vector2(0, 30);
            await Frames(4);
            float changedTop = ground.GlobalPosition.Y - shape.Size.Y * ground.GlobalScale.Y / 2;
            AssertClose(_game.World.Player.GlobalPosition.Y, changedTop,
                "Floor thickness and parent transforms both contribute to the standing position.");
            Assert(_game.State.TryAcquire(GameplayMode.Cutscene, out IDisposable? lease), "Can acquire cutscene ownership for floor override.");
            using (lease)
            {
                Vector2 staged = _game.World.Player.GlobalPosition + new Vector2(0, -140);
                _game.World.Player.WarpTo(staged);
                await Frames(4);
                Assert(_game.World.Player.GlobalPosition.DistanceTo(staged) < .1f,
                    "Floor grounding does not overwrite a cutscene's explicit vertical position.");
            }
            await Frames(4);
            AssertClose(_game.World.Player.GlobalPosition.Y, changedTop, "Exploration returns to the floor after a cutscene.");
        }
        finally
        {
            ground.Position = originalPosition;
            shape.Size = originalSize;
            solids.Position = originalGroupPosition;
        }
        await Frames(4);
        await SyncPresentedFrame();
        CheckCameraCoverage();
        GD.Print("Verified per-room floor standing height, live edits, floor-aligned portal ranges, camera/mask following and cutscene ownership.");
    }

    /// <summary>逐个房间检查前门纹理相位、地板偏移，并覆盖未配置连接与多周期的真实渲染。</summary>
    private async Task CheckRoomForeground()
    {
        foreach (RoomArea room in _game.World.Areas.Values.OfType<RoomArea>())
        {
            Polygon2D foreground = room.Foreground;
            Assert(foreground.SceneFilePath.EndsWith("Scenes/World/RoomForeground.tscn"), "Every room has a preinstantiated foreground scene.");
            Assert(foreground.Polygon.Length == 4 && foreground.UV.Length == 4
                && foreground.TextureRepeat == CanvasItem.TextureRepeatEnum.Enabled,
                "Room foreground uses one fixed quad and native texture repetition.");
            var front = room.GetNodeOrNull<PortalInteractable>("Exits/FrontDoor");
            if (front == null || front.TargetAreaId.Length == 0)
            {
                Assert(!foreground.Visible, "An unconfirmed front-door mapping keeps its foreground hidden.");
                continue;
            }
            var corridor = (CorridorArea)_game.World.Areas[front.TargetAreaId];
            var source = corridor.GetNode<Sprite2D>("Foreground");
            PortalInteractable door = corridor.GetInteractables().OfType<PortalInteractable>()
                .Single(portal => portal.ArrivalId == front.TargetSpawnId);
            Assert(foreground.Visible && foreground.Texture == source.Texture, "A connected room uses its corridor's foreground texture.");
            Assert(foreground.ZIndex > _game.World.Player.ZIndex, "Room foreground draws over the player.");
            AssertClose(foreground.Polygon[2].X * foreground.Scale.X, room.Width, "Foreground covers the full room width.");
            AssertClose(foreground.Polygon[2].Y * foreground.Scale.Y, corridor.Height, "Foreground keeps the corridor's vertical scale.");
            float textureX = foreground.UV[0].X + room.ToLocal(front.GlobalPosition).X / foreground.Scale.X;
            float expectedX = source.ToLocal(door.GlobalPosition).X;
            float difference = Mathf.PosMod(textureX - expectedX + source.Texture.GetWidth() / 2f, source.Texture.GetWidth())
                - source.Texture.GetWidth() / 2f;
            AssertClose(difference, 0, "The room front door samples exactly the same foreground position as its corridor door.");
            AssertClose(foreground.Position.Y - source.Position.Y, room.WalkY - corridor.WalkY,
                "Room foreground follows the difference between the room and corridor floor heights.");
        }

        var dorm = (RoomArea)_game.World.Areas["room_201"];
        var corridor2 = (CorridorArea)_game.World.Areas["corridor_2"];
        var roomDoor = dorm.GetNode<PortalInteractable>("Exits/FrontDoor");
        var corridorDoor = corridor2.GetNode<PortalInteractable>("Doors/Door11");
        Vector2 originalRoomDoor = roomDoor.Position, originalCorridorDoor = corridorDoor.Position;
        float originalWidth = dorm.Definition!.Width;
        int nodeCount = dorm.GetChildCount();
        Assert(await _game.World.TravelAsync("room_201", "Front"), "Can enter the room to test foreground edits.");
        try
        {
            corridorDoor.Position += new Vector2(137, 0);
            roomDoor.Position += new Vector2(63, 0);
            await Frames(3);
            var foreground = dorm.Foreground;
            float sample = foreground.UV[0].X + dorm.ToLocal(roomDoor.GlobalPosition).X / foreground.Scale.X;
            float expected = corridor2.GetNode<Sprite2D>("Foreground").ToLocal(corridorDoor.GlobalPosition).X;
            AssertClose(Mathf.PosMod(sample, foreground.Texture.GetWidth()), Mathf.PosMod(expected, foreground.Texture.GetWidth()),
                "Moving either real door updates foreground alignment without editing CorridorStart.");
            corridorDoor.Position = new Vector2(10, originalCorridorDoor.Y);
            await Frames(3);
            Assert(foreground.UV[0].X >= 0 && foreground.UV[0].X < foreground.Texture.GetWidth(),
                "A negative corridor start wraps into a valid texture phase.");
            corridorDoor.Position = originalCorridorDoor;
            roomDoor.Position = originalRoomDoor;
            float period = foreground.Texture.GetWidth() * foreground.Scale.X;
            dorm.Definition.Width = period * 2 + 300;
            await Frames(3);
            Assert(foreground.UV[1].X - foreground.UV[0].X > foreground.Texture.GetWidth() * 2, "Foreground supports rooms spanning multiple corridor periods.");
            AssertClose(foreground.Polygon[2].X * foreground.Scale.X, dorm.Width, "A widened room still receives complete foreground coverage.");
            Assert(dorm.GetChildCount() == nodeCount, "Looping does not instantiate any additional permanent nodes.");
            await CheckRenderedForegroundPeriod(dorm, period);
        }
        finally
        {
            corridorDoor.Position = originalCorridorDoor;
            roomDoor.Position = originalRoomDoor;
            dorm.Definition.Width = originalWidth;
        }

        foreach (RoomArea empty in _game.World.Areas.Values.OfType<RoomArea>().Where(room => !room.HasNode("Exits/FrontDoor")))
            Assert(!empty.Foreground.Visible && !empty.TryGetSpawn("Front", out _),
                "An empty room has neither a teleport point nor an active room foreground.");
        await _game.World.TravelAsync("room_201", "Front");
        await Frames(3);
        CheckCameraCoverage();
        GD.Print("Verified 18 fixed room foregrounds, real-door alignment, floor offsets, negative origins and multiple texture periods.");
    }

    /// <summary>在两个相差整条走廊长度的位置读取真实渲染；隔离前景后，两张画面应一致。</summary>
    private async Task CheckRenderedForegroundPeriod(RoomArea room, float period)
    {
        if (DisplayServer.GetName() == "headless") return;
        Sprite2D artwork = room.GetNode<Sprite2D>("Artwork");
        bool artworkVisible = artwork.Visible, spriteVisible = _game.World.Player.Sprite.Visible;
        Node2D? cabinet = room.GetNodeOrNull<Node2D>("HideCabinet");
        Node2D? milkPoints = room.GetNodeOrNull<Node2D>("SoyMilkSpawns");
        bool cabinetVisible = cabinet?.Visible ?? false, milkVisible = milkPoints?.Visible ?? false;
        bool maskVisible = _game.VisibilityMask.Visible;
        try
        {
            artwork.Hide();
            cabinet?.Hide();
            milkPoints?.Hide();
            _game.World.Player.Sprite.Hide();
            _game.VisibilityMask.Hide();
            float seam = (room.Foreground.Texture.GetWidth() - room.Foreground.UV[0].X) * room.Foreground.Scale.X;
            Vector2 first = room.GlobalPosition + new Vector2(seam + 1100, room.WalkY);
            _game.World.Player.WarpTo(first);
            _game.World.Player.ConfigureCamera(room);
            await Frames(3);
            await SyncPresentedFrame();
            await Capture("room_foreground_period_0");
            using Image a = GetViewport().GetTexture().GetImage();
            _game.World.Player.WarpTo(first + new Vector2(period, 0));
            _game.World.Player.ConfigureCamera(room);
            await Frames(3);
            await SyncPresentedFrame();
            await Capture("room_foreground_period_1");
            using Image b = GetViewport().GetTexture().GetImage();
            int samples = 0, different = 0;
            for (int y = 8; y < a.GetHeight(); y += 16)
                for (int x = 8; x < a.GetWidth(); x += 16)
                {
                    Color c = a.GetPixel(x, y), d = b.GetPixel(x, y);
                    if (Mathf.Abs(c.R - d.R) + Mathf.Abs(c.G - d.G) + Mathf.Abs(c.B - d.B) > .04f) different++;
                    samples++;
                }
            Assert(different < samples * .01f, "Actual foreground rendering repeats after exactly one full corridor length.");
        }
        finally
        {
            artwork.Visible = artworkVisible;
            if (cabinet != null) cabinet.Visible = cabinetVisible;
            if (milkPoints != null) milkPoints.Visible = milkVisible;
            _game.World.Player.Sprite.Visible = spriteVisible;
            _game.VisibilityMask.Visible = maskVisible;
        }
    }

    /// <summary>走廊必须覆盖窗口；所有区域都必须容纳 StandingHeight 配置的角色高度包络。</summary>
    private void CheckCameraCoverage()
    {
        Rect2 bounds = _game.World.CurrentArea.WorldBounds;
        Vector2 visible = GetViewport().GetVisibleRect().Size / _game.World.Player.Camera.Zoom;
        if (_game.World.CurrentArea is CorridorArea)
            Assert(visible.X <= bounds.Size.X + 1 && visible.Y <= bounds.Size.Y + 1,
                "Corridor artwork fills the viewport without letterboxing.");
        Vector2 screenPosition = _game.World.Player.GetGlobalTransformWithCanvas().Origin;
        float top = screenPosition.Y - _game.World.Player.StandingHeight * _game.World.Player.Camera.Zoom.Y;
        Assert(top >= 20 && screenPosition.Y <= GetViewport().GetVisibleRect().Size.Y - 20,
            "The configured standing-height envelope remains inside the viewport after entering narrow rooms.");
    }

    /// <summary>验证使用 min 资源、覆盖范围足够，并在有渲染的环境中比较最新画布锚点。</summary>
    private void CheckMaskAnchor()
    {
        Vector2 expected = _game.World.Player.GetGlobalTransformWithCanvas() * _game.VisibilityMask.TargetOffset;
        if (DisplayServer.GetName() != "headless")
            Assert(_game.VisibilityMask.PlayerScreenPosition.DistanceTo(expected) < 1,
                "Visibility opening follows the player's actual canvas position after travel.");
        Assert(_game.VisibilityMask.MaskTexture!.ResourcePath.EndsWith("mask_min_plus.png"), "Exploration uses the supplied plus mask.");
        AssertClose(_game.VisibilityMask.SourceAnchor.X, 16302, "The plus mask uses its corrected horizontal aperture anchor.");
        Assert(_game.VisibilityMask.Profiles.Count == 3, "All three calibrated mask profiles are preloaded.");
        Assert(_game.VisibilityMask.SetMaskProfile("min"), "The original min profile can be selected.");
        Assert(_game.VisibilityMask.MaskTexture!.ResourcePath.EndsWith("mask_min.png"), "Min profile selects the min texture.");
        AssertClose(_game.VisibilityMask.SourceAnchor.X, 15993, "Min profile restores its own horizontal anchor.");
        Assert(_game.VisibilityMask.SetMaskProfile("max"), "The max profile can be selected.");
        Assert(_game.VisibilityMask.MaskTexture!.ResourcePath.EndsWith("mask_max.png"), "Max profile selects the max texture.");
        Assert(_game.VisibilityMask.SetMaskProfile("min_plus"), "Switching back to min_plus restores the active gameplay profile.");
        AssertClose(_game.VisibilityMask.SourceAnchor.X, 16302, "Switching back restores the plus anchor.");
        Assert(_game.VisibilityMask.MaskScreenSize.X > GetViewport().GetVisibleRect().Size.X,
            "The mask covers the viewport even near an area edge.");
    }

    /// <summary>通过实际实例检查旧地图／文字已移除，背景与前景的原点、尺度和层级一致。</summary>
    private void CheckExplorationPresentation()
    {
        Assert(!_game.Hud.HasNode("Root"), "All prototype exploration panels and labels were removed.");
        CheckPlayerPresentation();
        foreach (WorldAreaBase area in _game.World.Areas.Values)
        {
            Assert(!area.HasNode("Backdrop/Title"), "No prototype area label remains.");
            foreach (InteractableBase portal in area.GetInteractables())
            {
                Assert(!portal.HasNode("Visual/Placeholder") && !portal.HasNode("Visual/Label"), "Portals retain collision without extra art or text.");
                Assert(!portal.ShowFocusOutline && portal.PromptText.Length == 0, "No prototype prompt or focus rectangle is enabled.");
            }
            if (area is CorridorArea corridor)
            {
                Sprite2D artwork = corridor.GetNode<Sprite2D>("Backdrop/Artwork");
                AssertClose(artwork.GetRect().Size.X * artwork.Scale.X,corridor.Width,"The full corridor texture has the correct physical width.");
                AssertClose(artwork.GetRect().Size.Y * artwork.Scale.Y,corridor.Height,"Corridor texture fills the configured world height.");
                Sprite2D foreground = corridor.GetNode<Sprite2D>("Foreground");
                Assert(foreground.Texture.ResourcePath.EndsWith("Arts/Images/Grounds/foreground.png"),"The supplied foreground is preinstantiated in each corridor.");
                AssertClose(foreground.GetRect().Size.X * foreground.Scale.X,corridor.Width,"Foreground has exactly the same length as the corridor.");
                AssertClose(foreground.GetRect().Size.Y * foreground.Scale.Y,corridor.Height,"Foreground height matches the corridor.");
                Assert(foreground.GlobalPosition.DistanceTo(artwork.GlobalPosition)<.1f,"Foreground and corridor share the same origin.");
                Assert(foreground.ZIndex>_game.World.Player.ZIndex,"Foreground draws in front of the player.");
                Assert(!corridor.HasNode("Spawns/StairsLeft"),"The duplicate stair spawn marker was removed.");
            }
        }
        foreach (RoomArea room in _game.World.Areas.Values.OfType<RoomArea>())
        {
            Assert(!room.HasNode("Backdrop"),"The room retains interaction/collision without the old color-block map.");
            Node? spawns = room.GetNodeOrNull("Spawns");
            Assert(spawns == null || (room.AreaId == "room_201" && spawns.GetChildCount() == 1
                && spawns.GetNodeOrNull<Marker2D>("Initial") != null),
                "Room arrivals use entrance nodes, with a separate initial spawn only in 201.");
        }
        CheckMaskAnchor();
    }

    /// <summary>直接检查序列帧尺寸和已保存的场景变换，转向不得影响编辑器设置的精灵与碰撞。</summary>
    private void CheckPlayerPresentation()
    {
        AnimatedSprite2D sprite = _game.World.Player.Sprite;
        Assert(sprite.Transform.IsEqualApprox(_playerSpriteTransform), "Movement and facing preserve the authored sprite transform.");
        AssertClose(sprite.SpriteFrames.GetFrameTexture(sprite.Animation, sprite.Frame).GetHeight() * Mathf.Abs(sprite.GlobalScale.Y), _playerVisualHeight,
            "Animation playback preserves the current editor-authored visual height.");
        CollisionShape2D collision = _game.World.Player.GetNode<CollisionShape2D>("CollisionShape2D");
        Assert(collision.Transform.IsEqualApprox(_playerCollisionTransform), "Facing preserves the authored collision position and scale.");
    }

    private bool IsPlayerIdle()
    {
        var player = _game.World.Player;
        AnimatedSprite2D sprite = player.Sprite;
        SpriteFrames frames = sprite.SpriteFrames;
        if (frames.HasAnimation(player.IdleAnimation) && frames.GetFrameCount(player.IdleAnimation) > 0)
            return sprite.IsPlaying() && sprite.Animation == player.IdleAnimation;
        return !sprite.IsPlaying() && sprite.Animation == player.WalkAnimation && sprite.Frame == 0;
    }

    /// <summary>模拟左右轴与 F 键，检查序列帧播放／静止、FlipH、墙体、躲藏以及独占模式互斥。</summary>
    private async Task CheckMovementAndInput()
    {
        await _game.World.TravelAsync("corridor_1", "Initial");
        await Frames(3);
        _game.World.Player.WarpTo(_game.World.CurrentArea.GlobalPosition + new Vector2(4000,_game.World.CurrentArea.WalkY));
        await Frames(3);
        Assert(_game.Interactions.Focused == null, "No F prompt outside interaction range.");
        PressInteraction();
        await Frames(3);
        Assert(_game.World.CurrentArea.AreaId == "corridor_1", "F far from all portals does not travel.");

        float before = _game.World.Player.GlobalPosition.X;
        Input.ActionPress("move_right");
        await Frames(8);
        Assert(_game.World.Player.GlobalPosition.X > before + 1, "Right input moves the character.");
        Assert(_game.World.Player.IsMoving && _game.World.Player.FacingRight, "Walking/facing state follows rightward motion.");
        // 素材朝向由当前玩家脚本配置；验证左右翻转互为相反，兼容设计方对素材朝向的调整。
        bool rightFlip = _game.World.Player.Sprite.FlipH;
        CheckPlayerPresentation();
        var sprite = _game.World.Player.Sprite;
        Assert(sprite.IsPlaying() && sprite.Animation == _game.World.Player.WalkAnimation, "Actual movement plays the configured sprite-frame animation.");
        int advances = 0;
        void OnFrameChanged() => advances++;
        sprite.FrameChanged += OnFrameChanged;
        try { await Frames(12); }
        finally { sprite.FrameChanged -= OnFrameChanged; }
        Assert(advances >= 3, "Walking advances through multiple frames instead of restarting at frame zero each tick.");
        await Capture("player_walk_right");
        Input.ActionRelease("move_right");
        Input.ActionPress("move_left");
        await Frames(8);
        Assert(!_game.World.Player.FacingRight, "Left input changes facing direction.");
        bool leftFlip = sprite.FlipH;
        Assert(leftFlip != rightFlip, "Opposite motion directions use opposite horizontal sprite flips.");
        CheckPlayerPresentation();
        await Capture("player_walk_left");
        Input.ActionRelease("move_left");
        await Frames(3);
        Assert(IsPlayerIdle(), "Stopping switches from walking to a visible idle pose.");
        Assert(sprite.FlipH == leftFlip && !_game.World.Player.FacingRight, "Stopping preserves the last left-facing direction.");
        await Capture("player_idle_left");
        Input.ActionPress("move_left");
        await Frames(5);
        Assert(sprite.IsPlaying() && sprite.Animation == _game.World.Player.WalkAnimation && sprite.FlipH == leftFlip,
            "Walking can resume from idle while retaining the left-facing artwork.");
        Input.ActionRelease("move_left");
        await Frames(3);
        _game.World.Player.WarpTo(_game.World.Player.GlobalPosition);
        Assert(sprite.FlipH == leftFlip && IsPlayerIdle(),
            "Warping returns to idle without changing the facing direction.");

        Assert(_game.State.TryAcquire(GameplayMode.Dialogue, out IDisposable? lease), "Can acquire modal input ownership.");
        using (lease)
        {
            before = _game.World.Player.GlobalPosition.X;
            Input.ActionPress("move_right");
            await Frames(5);
            Input.ActionRelease("move_right");
            AssertClose(_game.World.Player.GlobalPosition.X, before, "Modal mode blocks exploration movement.");
            Assert(IsPlayerIdle() && sprite.FlipH == leftFlip,
                "Modal input keeps the idle sequence and the existing facing direction.");
            Assert(!await _game.World.TravelAsync("corridor_2", "StairsLeft"), "Competing modal systems cannot travel.");
        }

        _game.World.Player.WarpTo(new Vector2(20,_game.World.CurrentArea.WalkY));
        Input.ActionPress("move_left");
        await Frames(10);
        Input.ActionRelease("move_left");
        Assert(_game.World.Player.GlobalPosition.X >= 17, "Left wall prevents leaving the area.");
        _game.World.Player.WarpTo(new Vector2(_game.World.CurrentArea.Width-20,_game.World.CurrentArea.WalkY));
        Input.ActionPress("move_right");
        await Frames(10);
        Input.ActionRelease("move_right");
        Assert(_game.World.Player.GlobalPosition.X <= _game.World.CurrentArea.Width-17, "Right wall prevents leaving the area.");

        _game.World.Player.SetHiddenState(true);
        before = _game.World.Player.GlobalPosition.X;
        Input.ActionPress("move_left");
        await Frames(5);
        Input.ActionRelease("move_left");
        AssertClose(_game.World.Player.GlobalPosition.X, before, "Hide-state interface stops player movement.");
        Assert(_game.Interactions.Focused == null, "Hidden character cannot focus interaction objects.");
        Assert(!sprite.Visible && IsPlayerIdle(),
            "Hide-state hides the sprite and switches from walking to idle.");
        _game.World.Player.SetHiddenState(false);
        Assert(sprite.Visible, "Leaving hide-state restores the sprite.");

        PortalInteractable door = (PortalInteractable)_game.World.Areas["corridor_1"].GetInteractables().First(portal => portal.InteractionEnabled);
        _game.World.Player.WarpTo(door.GlobalPosition);
        await Frames(3);
        _game.Transition.FadeDuration = .025;
        // 记录真实模式切换事件，不假定渲染一帧一定短于 25ms（首次加载纹理时可能更慢）。
        int transitionCount = 0;
        void OnModeChanged(int mode) { if ((GameplayMode)mode == GameplayMode.Transition) transitionCount++; }
        _game.State.ModeChanged += OnModeChanged;
        try
        {
            // 同一轮输入连续按 F，保证第二次发生在首次操作尚未让出异步控制之前。
            PressInteraction();
            PressInteraction();
            await Frames(1);
            await WaitUntil(() => !_game.Interactions.IsExecuting);
            Assert(transitionCount == 1, "Repeated F starts exactly one transition mode.");
            Assert(_game.World.CurrentArea.AreaId == door.TargetAreaId, "Repeated F cannot trigger an extra portal transition.");
            Assert(_game.State.CanExplore, "F-triggered transition restores exploration.");
        }
        finally
        {
            _game.State.ModeChanged -= OnModeChanged;
            _game.Transition.FadeDuration = 0;
        }
        GD.Print("Verified keyboard input, movement animation, walls, interaction distance, hiding state, and modal input ownership.");
    }

    /// <summary>用内存台词和临时拾取模板验证正常完成、外部取消、数量校验及跨区域拾取状态。</summary>
    private async Task CheckDialogueAndInventory()
    {
        await _game.World.TravelAsync("corridor_1", "Initial");
        var data = new DialogueData
        {
            Lines = [new DialogueLine { Speaker = "test", Text = "逐字显示第一句，按键后显示完整内容。" }, new DialogueLine { Text = "second" }],
        };
        Task<bool> dialogue = _game.Dialogue.ShowAsync(data);
        Assert(_game.State.Mode == GameplayMode.Dialogue && _game.Dialogue.Visible, "Dialogue uses its preauthored panel and acquires input.");
        var text = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        Assert(GetTree().Paused && text.VisibleCharacters == 0, "A new line starts with its text hidden.");
        await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        Assert(text.VisibleCharacters > 0 && text.VisibleCharacters < text.GetTotalCharacterCount(),
            "Dialogue reveals part of the line while the scene is paused.");
        PressInteraction();
        Input.FlushBufferedEvents();
        Assert(_game.Dialogue.CurrentLineIndex == 0 && text.VisibleCharacters == -1,
            "Pressing F while typing reveals the rest of the current line.");
        TextureRect backdrop = _game.Dialogue.GetNode<TextureRect>("DialogueBox/Backdrop");
        Texture2D? original = _game.Dialogue.BackgroundTexture;
        Assert(backdrop.Texture?.ResourcePath == "res://Arts/Images/UI/dialog_box.png",
            "The HUD uses the original light dialogue background by default.");
        Texture2D deeper = GD.Load<Texture2D>("res://Arts/Images/UI/dialog_box_deeper.png");
        _game.Dialogue.BackgroundTexture = deeper;
        Assert(backdrop.Texture == deeper, "The dialogue background can be changed during playback.");
        await Capture("dialogue_asset");
        _game.Dialogue.BackgroundTexture = null;
        Assert(backdrop.Texture?.ResourcePath == "res://Arts/Images/UI/dialog_box.png"
            && _game.Dialogue.CurrentLineIndex == 0, "Clearing the override restores the default background during dialogue.");
        _game.Dialogue.BackgroundTexture = original;
        PressInteraction();
        Input.FlushBufferedEvents();
        Assert(!dialogue.IsCompleted && _game.Dialogue.CurrentLineIndex == 1 && text.VisibleCharacters == 0,
            "Pressing F after the full line starts typing the next line.");
        var advance = _game.Dialogue.GetNode<Button>("DialogueBox/Panel/Margin/Lines/Advance");
        advance.EmitSignal(Button.SignalName.Pressed);
        Assert(!dialogue.IsCompleted && text.VisibleCharacters == -1, "The continue button also completes the current line first.");
        _game.Dialogue.Advance();
        Assert(await dialogue, "Dialogue completion reaches the caller.");
        Assert(_game.State.CanExplore && !_game.Dialogue.Visible, "Dialogue closes and restores input.");
        using (var cancellation = new CancellationTokenSource())
        {
            Task<bool> pending = _game.Dialogue.ShowAsync(data,cancellation.Token);
            cancellation.Cancel();
            await ExpectCancelled(pending);
            Assert(_game.State.CanExplore && !_game.Dialogue.Visible, "Dialogue cancellation restores input and panel state.");
        }

        var item = new ItemDefinition { ItemId="integration_item",DisplayName="test" };
        Assert(_game.Inventory.TryAdd(item,2), "Inventory accepts a configured item.");
        Assert(!_game.Inventory.TryRemove(item.ItemId,3), "Inventory cannot remove more than it contains.");
        Assert(_game.Inventory.TryRemove(item.ItemId,2) && !_game.Inventory.Contains(item.ItemId), "Item quantities and removal remain consistent.");
        Assert(!_game.Inventory.TryAdd(item,-1), "Inventory rejects invalid quantities.");

        PackedScene pickupScene = GD.Load<PackedScene>("res://Scenes/Interaction/PickupInteractable.tscn");
        PickupInteractable pickup = pickupScene.Instantiate<PickupInteractable>();
        var key = GD.Load<ItemDefinition>("res://Resources/Items/Key.tres");
        item.CloseUpArtwork = key.CloseUpArtwork;
        pickup.Item = item;
        pickup.InteractionId = "integration_pickup";
        // 仅测试期间创建的临时夹具；游戏主地图仍不放拾取样例。
        _game.World.CurrentArea.AddChild(pickup);
        pickup.Position = new Vector2(900,_game.World.CurrentArea.WalkY);
        Task pickupTask = pickup.InteractAsync(_game.Context, CancellationToken.None);
        Assert(_game.ItemCloseUp.Visible && GetTree().Paused && _game.State.Mode == GameplayMode.ItemCloseUp,
            "A successful pickup opens a paused close-up.");
        Assert(_game.ItemCloseUp.GetNode<TextureRect>("Artwork").Texture == key.CloseUpArtwork,
            "The item uses its authored close-up artwork.");
        await Capture("pickup_closeup");
        _game.ItemCloseUp.Dismiss();
        await pickupTask;
        Assert(!_game.ItemCloseUp.Visible && !GetTree().Paused, "Dismissing the close-up restores exploration.");
        Assert(_game.Inventory.GetQuantity(item.ItemId) == 1 && pickup.IsPickedUp && !pickup.Visible, "Pickup awards once and retains its authored node.");
        await pickup.InteractAsync(_game.Context,CancellationToken.None);
        Assert(_game.Inventory.GetQuantity(item.ItemId) == 1, "Repeated pickup cannot duplicate inventory.");
        await _game.World.TravelAsync("corridor_2", "StairsLeft");
        await _game.World.TravelAsync("corridor_1", "Initial");
        Assert(!pickup.Visible && pickup.IsPickedUp, "Collected item state persists across area changes.");
        pickup.GetParent().RemoveChild(pickup);
        pickup.QueueFree();
        _game.Inventory.TryRemove(item.ItemId);
        GD.Print("Verified dialogue completion/cancellation and persistent pickup/inventory interfaces using isolated fixtures.");
    }

    private async Task CheckListeningPerceptionAsync()
    {
        Assert(await _game.World.TravelAsync("room_201", "Initial"), "Return to the dorm for listening.");
        var skills = _game.Skills;
        var profile = (Nago.Skills.SkillProfile)skills.Profile!.Duplicate();
        profile.TierTwoAfterSeconds = 0.1f;
        skills.Profile = profile;
        // 刷新选择由专项覆盖；技能／背包测试使用独立的临时瓶子，避免依赖随机开局。
        var milk = GD.Load<PackedScene>("res://Scenes/Interaction/SoyMilkPickup.tscn").Instantiate<PickupInteractable>();
        GetNode("TemporaryFixtures").AddChild(milk);
        var bag = _game.Hud.GetNode<Control>("SoyMilkBag");
        var milkButton = bag.GetNode<Button>("SoyMilkButton");
        var dialogueText = _game.Dialogue.GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        var choices = _game.Dialogue.GetNode<Control>("DialogueBox/Panel/Margin/Lines/Choices");
        string milkId = milk.Item!.ItemId;

        PressKey(Key.B);
        Assert(bag.Visible && !milkButton.IsVisibleInTree() && GetTree().Paused
            && _game.State.Mode == GameplayMode.Inventory, "B opens the empty bag and pauses exploration.");
        PressKey(Key.B);
        Assert(!bag.Visible && _game.State.CanExplore && !GetTree().Paused, "B closes the bag.");

        Assert(milk.CanInteract(_game.Context), "Soy milk can be collected at full perception.");
        milk.Quantity = 2;
        await milk.InteractAsync(_game.Context, CancellationToken.None);
        Assert(milk.IsPickedUp && _game.Inventory.GetQuantity(milkId) == 2 && !_game.ItemCloseUp.Visible,
            "Picking up a stack stores the soy milk without opening a close-up.");
        AssertClose(skills.Energy, skills.MaxEnergy, "Collecting soy milk does not spend or recover perception.");

        PressKey(Key.B);
        Assert(milkButton.IsVisibleInTree(), "The bag shows the stored soy milk.");
        PressKey(Key.Escape);
        Assert(!bag.Visible && _game.State.CanExplore && !GetTree().Paused, "Esc closes the bag.");

        skills.SetActive(true);
        Assert(skills.Tier == Nago.Skills.SkillTier.One && _game.VisibilityMask.ActiveProfileId == "min",
            "Listening immediately enters tier one and uses the wider mask.");
        await Frames(12);
        Assert(skills.Tier == Nago.Skills.SkillTier.Two && skills.Energy < skills.MaxEnergy,
            "Listening drains perception and advances to tier two.");
        var monster = _game.World.GetNode<Nago.Monsters.MonsterController>("Monsters/MainMonster");
        AssertClose(monster.DetectionDistanceMultiplier, profile.TierTwoMonsterDetectionMultiplier,
            "Tier two extends monster detection.");
        float energy = skills.Energy;
        skills.SetActive(false);
        await Frames(12);
        AssertClose(skills.Energy, energy, "Perception does not recover on its own.");
        AssertClose(monster.DetectionDistanceMultiplier, 1, "Switching off listening restores monster detection.");

        Assert(skills.TryConsumeEnergy(skills.Energy), "Deplete perception for the pickup check.");
        skills.SetActive(true);
        Assert(!skills.IsActive, "Listening cannot start with no perception.");
        await OpenDrinkPromptAsync();
        Click(choices.GetNode<Button>("No"));
        await WaitUntil(() => _game.State.CanExplore);
        AssertClose(skills.Energy, 0, "Declining leaves perception unchanged.");
        Assert(_game.Inventory.GetQuantity(milkId) == 2, "Declining keeps both bottles.");

        await OpenDrinkPromptAsync();
        Click(choices.GetNode<Button>("Yes"));
        await WaitUntil(() => _game.State.CanExplore);
        AssertClose(skills.Energy, milk.Item.PerceptionRestore, "Drinking restores the configured perception.");
        Assert(_game.Inventory.GetQuantity(milkId) == 1, "One bottle is consumed per confirmation.");

        skills.RefillEnergy(skills.MaxEnergy);
        await OpenDrinkPromptAsync();
        Click(choices.GetNode<Button>("Yes"));
        await WaitUntil(() => _game.State.CanExplore);
        AssertClose(skills.Energy, skills.MaxEnergy, "Drinking at full perception does not exceed the cap.");
        Assert(!_game.Inventory.Contains(milkId) && !_game.ItemCloseUp.Visible && !_game.Dialogue.Visible && !GetTree().Paused,
            "Finishing the drink returns to exploration with an empty bag.");
        PressKey(Key.B);
        Assert(bag.Visible && !milkButton.IsVisibleInTree(), "An exhausted soy milk stack is hidden.");
        PressKey(Key.Escape);

        async Task OpenDrinkPromptAsync()
        {
            PressKey(Key.B);
            await Frames(2);
            Assert(bag.Visible && milkButton.IsVisibleInTree(), "Stored soy milk can be selected by mouse.");
            await Capture("soy_milk_bag");
            Click(milkButton);
            await WaitUntil(() => _game.Dialogue.IsActive);
            Assert(!bag.Visible && _game.ItemCloseUp.Visible && GetTree().Paused
                && _game.State.Mode == GameplayMode.ItemCloseUp && dialogueText.Text == "（一瓶豆奶）",
                "Clicking the soy milk replaces the bag with the paused close-up and dialogue.");
            if (dialogueText.VisibleCharacters >= 0) PressKey(Key.F);
            PressKey(Key.F);
            Assert(dialogueText.Text == "（要喝吗）", "The second line asks whether to drink.");
            if (dialogueText.VisibleCharacters >= 0) PressKey(Key.F);
            await Frames(2);
            Assert(choices.IsVisibleInTree() && choices.GetNode<Button>("Yes").Text == "（吨吨吨）"
                && choices.GetNode<Button>("No").Text == "还是算了", "The final line offers both authored choices.");
            await Capture("soy_milk_choices");
        }

        static void PressKey(Key key)
        {
            using var press = new InputEventKey { Pressed = true, PhysicalKeycode = key };
            using var release = new InputEventKey { PhysicalKeycode = key };
            Input.ParseInputEvent(press);
            Input.ParseInputEvent(release);
            Input.FlushBufferedEvents();
        }
    }

    /// <summary>覆盖谜题成功、主动退出、外部取消和交互完成标记，确保宿主清空临时子节点。</summary>
    private async Task CheckPuzzleLifecycle()
    {
        PackedScene scene = GD.Load<PackedScene>("res://Tests/Fixtures/TestPuzzle.tscn");
        Task<PuzzleResult> opened = _game.Puzzles.OpenAsync(scene,_game.Context);
        Assert(_game.State.Mode == GameplayMode.Puzzle && _game.Puzzles.HasActivePuzzle, "Temporary puzzle session acquires input.");
        TestPuzzle.Current!.SolveForTest();
        PuzzleResult result = await opened;
        Assert(result.Outcome == PuzzleOutcome.Solved && result.PuzzleId == "integration_puzzle", "Solved puzzle reports its identity and outcome.");
        Assert(_game.State.CanExplore && !_game.Puzzles.HasActivePuzzle, "Solved puzzle releases input and temporary child.");
        Assert(_game.Puzzles.GetNode("Panel/Content").GetChildCount() == 0, "Puzzle host cleans up the session without removing fixed UI.");
        // 宿主用 QueueFree 延迟释放会话，给场景树时间清掉上一轮夹具。
        await Frames(2);

        opened = _game.Puzzles.OpenAsync(scene,_game.Context);
        _game.Puzzles.CloseCurrent();
        result = await opened;
        Assert(result.Outcome == PuzzleOutcome.Cancelled && _game.State.CanExplore, "Leaving a puzzle cancels it and preserves exploration.");
        await Frames(2);
        using (var cancellation = new CancellationTokenSource())
        {
            opened = _game.Puzzles.OpenAsync(scene,_game.Context,cancellation.Token);
            cancellation.Cancel();
            await ExpectCancelled(opened);
            Assert(_game.State.CanExplore && !_game.Puzzles.HasActivePuzzle, "Puzzle cancellation cleans up input and session.");
        }
        await Frames(2);

        PackedScene interactableScene = GD.Load<PackedScene>("res://Scenes/Interaction/PuzzleInteractable.tscn");
        PuzzleInteractable interaction = interactableScene.Instantiate<PuzzleInteractable>();
        interaction.PuzzleScene = scene;
        interaction.PuzzleId = "integration_puzzle";
        interaction.SolvedFlag = "integration_solved";
        GetNode("TemporaryFixtures").AddChild(interaction);
        Task pending = interaction.InteractAsync(_game.Context,CancellationToken.None);
        TestPuzzle.Current!.SolveForTest();
        await pending;
        Assert(_game.State.HasFlag("integration_solved") && !interaction.CanInteract(_game.Context), "Puzzle interaction stores completion without reopening solved content.");
        interaction.QueueFree();
        GD.Print("Verified temporary puzzle sessions, solve/cancel results, completion flags, and fixed host controls.");
    }

    /// <summary>播放实际非循环轨道，并验证取消会停止播放器且归还输入，世界实例保持不变。</summary>
    private async Task CheckCutsceneLifecycle()
    {
        AnimationCutscene cutscene = GD.Load<PackedScene>("res://Tests/Fixtures/TestCutscene.tscn").Instantiate<AnimationCutscene>();
        GetNode("TemporaryFixtures").AddChild(cutscene);
        WorldAreaBase area = _game.World.CurrentArea;
        Task<bool> playback = _game.Cutscenes.PlayAsync(cutscene,_game.Context);
        Assert(_game.State.Mode == GameplayMode.Cutscene, "Original-world cutscene acquires input.");
        Assert(await playback, "Authored AnimationPlayer cutscene completes.");
        Assert(_game.World.CurrentArea == area && _game.State.CanExplore, "Cutscene retains the world and returns input.");

        cutscene.Animations.GetAnimation("test").Length = .5;
        using (var cancellation = new CancellationTokenSource())
        {
            playback = _game.Cutscenes.PlayAsync(cutscene,_game.Context,cancellation.Token);
            cancellation.Cancel();
            await ExpectCancelled(playback);
            Assert(_game.State.CanExplore && !cutscene.Animations.IsPlaying(), "Cancelled cutscene releases input and stops its track.");
        }
        cutscene.QueueFree();
        GD.Print("Verified scene-owned cutscene tracks and completion/cancellation input recovery.");
    }

    /// <summary>对每个区域检查可见性与固定边界碰撞，防止不可见房间仍阻挡走廊玩家。</summary>
    private void AssertOnlyCurrentAreaHasCollision()
    {
        foreach (WorldAreaBase area in _game.World.Areas.Values)
        {
            bool current = area == _game.World.CurrentArea;
            Assert(area.IsActive == current && area.Visible == current, "Exactly the current area is active and visible.");
            foreach (string path in new[]{"Solids/LeftWall","Solids/RightWall","Solids/Ground"})
                Assert(area.GetNode<CollisionShape2D>(path).Disabled == !current, "Inactive area collisions are disabled.");
        }
    }

    /// <summary>注入真实的 F 按下／松开事件，经过 Godot 输入分发，而不是直接调用业务函数。</summary>
    private void PressInteraction()
    {
        var input = new InputEventKey { PhysicalKeycode=Key.F,Pressed=true };
        Input.ParseInputEvent(input);
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode=Key.F,Pressed=false });
    }

    /// <summary>等待物理帧以刷新碰撞、移动和重叠数据；不假设固定墙钟时间。</summary>
    private async Task Frames(int count)
    {
        for (int i=0;i<count;i++) await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
    }

    /// <summary>图形模式下等待蒙版采样过当帧最终镜头位置，避免把帧时序差异误判为锚点错误。</summary>
    private async Task SyncPresentedFrame()
    {
        // 蒙版在绘制前更新；无界面渲染器不需要、也不能依赖真实呈现结果。
        if (DisplayServer.GetName()!="headless")
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
    }

    /// <summary>绘制结束后读取实际视口，保存 PNG；只在显式指定输出目录时执行。</summary>
    private async Task Capture(string name)
    {
        if (_captureDirectory == null) return;
        System.IO.Directory.CreateDirectory(_captureDirectory);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        using Image screenshot = GetViewport().GetTexture().GetImage();
        Error error = screenshot.SavePng(System.IO.Path.Combine(_captureDirectory,name+".png"));
        Assert(error == Error.Ok,"Rendered viewport capture was saved.");
    }

    /// <summary>比较同一画面有／无蒙版的像素，分别确认玩家处透明和周围被遮挡。</summary>
    private async Task CheckRenderedMask()
    {
        if (DisplayServer.GetName() == "headless") return;
        _game.VisibilityMask.Hide();
        // 给可见性变化跨过渲染提交，再读回纹理，避免拿到前一帧的缓存。
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        using Image original = GetViewport().GetTexture().GetImage();
        _game.VisibilityMask.Show();
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        using Image masked = GetViewport().GetTexture().GetImage();
        // 图片像素和逻辑视口可能因窗口缩放不同，先换算采样位置。
        Vector2 ratio = new Vector2(masked.GetWidth(),masked.GetHeight()) / GetViewport().GetVisibleRect().Size;
        Vector2 body = (_game.World.Player.GetGlobalTransformWithCanvas() * new Vector2(0,-_game.World.Player.StandingHeight*.55f)) * ratio;
        Color clearBody = original.GetPixel((int)body.X,(int)body.Y);
        Color maskedBody = masked.GetPixel((int)body.X,(int)body.Y);
        Assert(new Vector3(clearBody.R-maskedBody.R,clearBody.G-maskedBody.G,clearBody.B-maskedBody.B).Length()<.04f,
            "The source mask's transparent aperture leaves the player visible.");
        bool darkened=false;
        // 在多点寻找有效背景差异，不把前景本身已经为黑色的区域当作遮罩证据。
        for (int column=1;column<10;column++)
            for (int row=1;row<8;row++)
            {
                int x=masked.GetWidth()*column/10, y=masked.GetHeight()*row/8;
                Color a=original.GetPixel(x,y), b=masked.GetPixel(x,y);
                float before=a.R+a.G+a.B, after=b.R+b.G+b.B;
                if (before>.05f && after<before*.3f) darkened=true;
            }
        Assert(darkened,"The min aperture obscures the surrounding corridor after adding foreground.");
    }

    /// <summary>模拟在编辑器移动门根节点，验证到达点同步且区域切换不会重置该变换。</summary>
    private async Task CheckEditablePortal()
    {
        await _game.World.TravelAsync("corridor_1","Initial");
        PortalInteractable portal = (PortalInteractable)_game.World.CurrentArea.GetInteractables()
            .First(item => item is PortalInteractable entrance && entrance.InteractionEnabled && entrance.ArrivalId.StartsWith("Door"));
        Vector2 original = portal.Position;
        try
        {
            portal.Position += new Vector2(31,0);
            _game.World.CurrentArea.TryGetSpawn(portal.ArrivalId,out Vector2 arrival);
            Assert(arrival.DistanceTo(_game.World.CurrentArea.ProjectToGround(portal.GlobalPosition+portal.ArrivalOffset))<.1f,
                "Moving a door's root also moves its return point.");
            await _game.World.TravelAsync("corridor_2","StairsLeft");
            await _game.World.TravelAsync("corridor_1",portal.ArrivalId);
            AssertClose(portal.Position.X,original.X+31,"Area changes do not overwrite editor-authored door transforms.");
        }
        // 即使断言抛出异常，也恢复临时改动，不污染后续验证状态。
        finally { portal.Position=original; }
    }

    /// <summary>修改逻辑视口的尺寸和比例，检查镜头、完整角色及固定蒙版覆盖范围。</summary>
    private async Task CheckViewportResize()
    {
        if (DisplayServer.GetName()=="headless") return;
        Window window = GetTree().Root;
        Vector2I original = window.ContentScaleSize;
        try
        {
            foreach (Vector2I size in new[]{new Vector2I(1280,720),new Vector2I(1920,1200)})
            {
                window.ContentScaleSize=size;
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                CheckCameraCoverage();
                CheckMaskAnchor();
                Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
                Assert(_game.VisibilityMask.GetNode<ColorRect>("Overlay").Size.DistanceTo(viewportSize)<1,
                    "The fixed overlay still covers the whole viewport after a logical viewport resize.");
                AssertClose(_game.VisibilityMask.MaskScreenSize.Y,viewportSize.Y*_game.VisibilityMask.RangeScale,
                    "Mask range keeps its intended screen proportion after a resize.");
            }
        }
        finally
        {
            // 还原窗口内容尺度并等待渲染，使下一组测试回到原始基准。
            window.ContentScaleSize=original;
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
        }
    }

    private void Click(Control control)
    {
        Viewport viewport = GetViewport();
        Vector2 position = control.GetGlobalTransformWithCanvas() * (control.Size / 2);
        using var press = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = position };
        using var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = position };
        viewport.PushInput(press, inLocalCoords: true);
        viewport.PushInput(release, inLocalCoords: true);
    }

    /// <summary>最多等 300 个物理帧观察异步条件，超出后用明确异常终止本组测试。</summary>
    private async Task WaitUntil(Func<bool> condition)
    {
        for (int i=0;i<300;i++)
        {
            if (condition()) return;
            await Frames(1);
        }
        throw new InvalidOperationException("Async operation did not finish.");
    }

    /// <summary>任务必须以取消异常结束；正常返回不算通过，其他异常继续向上传播。</summary>
    private async Task ExpectCancelled(Task task)
    {
        try { await task; }
        catch (OperationCanceledException) { _assertions++; return; }
        throw new InvalidOperationException("Expected cancellation was not observed.");
    }

    /// <summary>累计检查次数，失败时保留具体断言文本供命令行和 Godot 输出查看。</summary>
    private void Assert(bool condition,string message)
    {
        _assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>世界像素数值比较允许 0.1 以内浮点误差，失败时同时报告实际值与预期值。</summary>
    private void AssertClose(float actual,float expected,string message) => Assert(Mathf.Abs(actual-expected)<.1f,$"{message} ({actual} != {expected})");
}
