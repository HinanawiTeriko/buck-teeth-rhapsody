using Godot;
using Nago.Contracts;
using Nago.Audio;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Effects;
using Nago.Interaction;
using Nago.Inventory;
using Nago.Monsters;
using Nago.Puzzles;
using Nago.Skills;
using Nago.UI;
using Nago.World;

namespace Nago.Core;

/// <summary>
/// Game.tscn 的依赖组装入口。只查找和绑定已经编辑好的长期节点，不在启动时生成世界或固定 UI。
/// 子节点先完成 _Ready，因此这里可以安全使用 World.Player 及各面板缓存的节点引用。
/// </summary>
public partial class GameRoot : Node
{
    /// <summary>本次游戏的输入模式、剧情标记和生命周期。</summary>
    public GameState State { get; private set; } = null!;
    /// <summary>跨区域保留的背包服务。</summary>
    public InventoryService Inventory { get; private set; } = null!;
    /// <summary>持有所有预置区域和玩家的世界控制器。</summary>
    public WorldController World { get; private set; } = null!;
    /// <summary>探索模式下的目标筛选与 F 键分发。</summary>
    public InteractionController Interactions { get; private set; } = null!;
    /// <summary>当前世界中的演出调度器。</summary>
    public CutsceneDirector Cutscenes { get; private set; } = null!;
    /// <summary>预置面板宿主，探索时没有额外说明 UI。</summary>
    public Hud Hud { get; private set; } = null!;
    /// <summary>可等待完成的对话面板。</summary>
    public DialoguePanel Dialogue { get; private set; } = null!;
    /// <summary>固定的拾取展示面板。</summary>
    public ItemCloseUp ItemCloseUp { get; private set; } = null!;
    /// <summary>管理临时谜题实例的固定宿主。</summary>
    public PuzzleHost Puzzles { get; private set; } = null!;
    /// <summary>切换区域时覆盖画面的淡入淡出层。</summary>
    public TransitionOverlay Transition { get; private set; } = null!;
    /// <summary>玩家死亡后的独占过场与视频入口。</summary>
    public DeathSequence Death { get; private set; } = null!;
    /// <summary>始终跟随同一个玩家实例的视野蒙版。</summary>
    public VisibilityMask VisibilityMask { get; private set; } = null!;
    /// <summary>固定在主场景中的技能控制器，负责能量、档位和外部效果请求。</summary>
    public SkillController Skills { get; private set; } = null!;
    /// <summary>安全／附近怪物／索敌 BGM，自动让出剧情音乐。</summary>
    public ExplorationMusic ExplorationMusic { get; private set; } = null!;
    /// <summary>房间柜子及校长室桌下的 F 键躲藏状态。</summary>
    public HidingService Hiding { get; private set; } = null!;
    /// <summary>36 个固定刷新点中，本局选择当前可进入房间的八瓶豆奶。</summary>
    public SoyMilkSpawner SoyMilkSpawner { get; private set; } = null!;
    /// <summary>供所有交互对象共享的服务访问上下文。</summary>
    public InteractionContext Context { get; private set; } = null!;
    internal CabinetAutosave Autosave { get; private set; } = null!;
    internal ConfigFile? PendingAutosave { get; set; }
    internal PrincipalOfficeChase PrincipalChase { get; private set; } = null!;

    /// <summary>按“查找节点 → 绑定依赖 → 进入初始区域 → 绑定蒙版”的顺序完成初始化。</summary>
    public override void _Ready()
    {
        // 这些路径是 Game.tscn / Hud.tscn 的节点约定；修改场景树时须同步更新。
        State = GetNode<GameState>("State");
        Inventory = GetNode<InventoryService>("Inventory");
        World = GetNode<WorldController>("World");
        Interactions = GetNode<InteractionController>("Interactions");
        Cutscenes = GetNode<CutsceneDirector>("Cutscenes");
        Hud = GetNode<Hud>("Hud");
        Dialogue = Hud.GetNode<DialoguePanel>("Dialogue");
        ItemCloseUp = Hud.GetNode<ItemCloseUp>("ItemCloseUp");
        Puzzles = Hud.GetNode<PuzzleHost>("Puzzles");
        Transition = GetNode<TransitionOverlay>("Transition");
        Death = GetNode<DeathSequence>("Death");
        VisibilityMask = GetNode<VisibilityMask>("VisibilityMask");
        Skills = GetNode<SkillController>("Skills");
        ExplorationMusic = GetNode<ExplorationMusic>("ExplorationMusic");
        Hiding = GetNode<HidingService>("Hiding");
        SoyMilkSpawner = GetNode<SoyMilkSpawner>("SoyMilkSpawner");
        PrincipalChase = GetNode<PrincipalOfficeChase>("PrincipalOfficeChase");
        Context = new InteractionContext(this);
        Autosave = new CabinetAutosave(this);
        using ConfigFile? checkpoint = PendingAutosave;
        PendingAutosave = null;
        if (checkpoint != null)
            foreach (string flag in checkpoint.GetValue("progress", "flags", Array.Empty<string>()).AsStringArray())
                State.SetFlag(flag);

        // 此时只建立引用，先让全部服务认识同一个状态节点，再允许玩家开始探索。
        Dialogue.Bind(State);
        ItemCloseUp.Bind(State);
        Hud.GetNode<SoyMilkBag>("SoyMilkBag").Bind(this);
        Puzzles.Bind(State);
        Cutscenes.Bind(State);
        Skills.Bind(State);
        Interactions.Bind(Context);
        World.Bind(State, Transition, Interactions);
        SoyMilkSpawner.Bind(World);
        World.Player.Bind(State);
        World.Player.GetNode<PlayerAnimationAudio>("AnimationAudio").Bind(State);
        World.Player.GetNode<AudioListener2D>("AudioListener2D").MakeCurrent();
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
            if (node is MonsterController monster)
                monster.GetNode<MonsterAnimationAudio>("AnimationAudio").Bind(World, State);
        ExplorationMusic.Bind(this);
        Hiding.Bind(this);
        World.Areas["room_105"].GetNode<Classroom105Story>("Story").Bind(Context);
        World.Areas["room_205"].GetNode<MusicRoomPuzzle>("Piano").Bind(Context);
        World.Areas["hall"].GetNode<PrincipalOfficeStory>("Story").Bind(Context);
        PrincipalChase.Bind(this);
        foreach (CorridorArea corridor in World.Areas.Values.OfType<CorridorArea>())
            corridor.RightPassage?.Bind(this);
        Death.Bind(this);
        GetNode<MonsterWarningOverlay>("MonsterWarning").Bind(Context);
        foreach (StorySequence sequence in Cutscenes.GetChildren().OfType<StorySequence>())
            sequence.Bind(Context);
        GetNode<ListeningCorridorWarning>("ListeningCorridorWarning").Bind(Context);
        GetNode<DormSecret>("DormSecret").Bind(Context);
        Skills.MaskProfileRequested += OnSkillMaskProfileRequested;
        Skills.MonsterDetectionMultiplierRequested += OnSkillMonsterDetectionMultiplierRequested;
        Hud.GetNode<SkillHud>("SkillHud").Bind(Skills);
        if (checkpoint == null) World.EnterInitialArea();
        else Autosave.Restore(checkpoint);
        VisibilityMask.Bind(World.Player);
        if (checkpoint == null && GetParent() == GetTree().Root) _ = ShowOpeningHintAsync();
    }

    private async Task ShowOpeningHintAsync()
    {
        CancellationToken lifetime = State.Lifetime;
        try
        {
            await Dialogue.ShowLinesAsync([new DialogueLine
            {
                Speaker = "作者",
                Text = "记住按住shift疾跑，按下L开启/关闭技能。总之记住就对了",
                PortraitPolicy = DialogueLine.PortraitDisplay.Hidden,
            }], lifetime);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    public override void _PhysicsProcess(double delta) => Autosave.Update();

    private void OnSkillMaskProfileRequested(string profileId) => VisibilityMask.SetMaskProfile(profileId);

    private void OnSkillMonsterDetectionMultiplierRequested(float multiplier)
    {
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
            if (node is MonsterController monster) monster.SetDetectionDistanceMultiplier(multiplier);
    }

    public override void _ExitTree()
    {
        Skills.MaskProfileRequested -= OnSkillMaskProfileRequested;
        Skills.MonsterDetectionMultiplierRequested -= OnSkillMonsterDetectionMultiplierRequested;
    }
}
