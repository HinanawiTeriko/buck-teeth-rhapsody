using Godot;
using Nago.Actors;
using Nago.Core;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Interaction;
using Nago.Inventory;
using Nago.Puzzles;
using Nago.World;

namespace Nago.Contracts;

/// <summary>当前接收玩家操作的流程；只有 Exploration 允许自由移动和寻找交互目标。</summary>
public enum GameplayMode { Exploration, Dialogue, Puzzle, Cutscene, Transition, Death, ItemCloseUp, Inventory }
/// <summary>谜题会话的正常结束方式；外部取消令牌触发的中断通过任务取消另行传播。</summary>
public enum PuzzleOutcome { Solved, Cancelled }
/// <summary>谜题标识与本次结果；调用方据此决定是否设置解谜完成标记。</summary>
public readonly record struct PuzzleResult(string PuzzleId, PuzzleOutcome Outcome);
/// <summary>玩家的位置快照；HorizontalCoordinate 使用楼层统一水平坐标，而非房间局部坐标。</summary>
public readonly record struct WorldLocation(string AreaId, int Floor, float HorizontalCoordinate);

/// <summary>
/// 一次游戏会话共享的交互上下文，将场景中已有的服务交给各类交互实现。
/// 属性实时读取 GameRoot，切换房间后不会保留过期的当前区域引用，也不创建全局静态单例。
/// </summary>
public sealed class InteractionContext(GameRoot game)
{
    /// <summary>持有本次游戏各服务的主场景根节点。</summary>
    public GameRoot Game { get; } = game;
    /// <summary>在所有楼层、房间之间复用的同一个玩家实例。</summary>
    public PlayerController Player => Game.World.Player;
    /// <summary>剧情标记、输入模式和游戏会话生命周期。</summary>
    public GameState State => Game.State;
    /// <summary>道具数量查询及增减接口。</summary>
    public IInventory Inventory => Game.Inventory;
    /// <summary>区域切换和楼层位置查询接口。</summary>
    public IWorldService World => Game.World;
    /// <summary>预置对话面板的播放接口。</summary>
    public IDialogueService Dialogue => Game.Dialogue;
    /// <summary>临时谜题子场景的会话管理接口。</summary>
    public IPuzzleService Puzzles => Game.Puzzles;
    /// <summary>保留当前世界的演出调度接口。</summary>
    public ICutsceneService Cutscenes => Game.Cutscenes;
    /// <summary>本次访问时玩家所在的活动区域。</summary>
    public WorldAreaBase CurrentArea => Game.World.CurrentArea;
    /// <summary>主场景退出时取消；异步交互应传递此令牌，避免场景结束后继续执行。</summary>
    public CancellationToken Lifetime => State.Lifetime;
}

/// <summary>可被玩家聚焦并执行的交互契约；距离和物理重叠由交互控制器筛选。</summary>
public interface IInteractable
{
    /// <summary>用于信号、日志和事件关联的稳定标识。</summary>
    string InteractionId { get; }
    /// <summary>内容名称，不代表当前一定存在可见的名称标签。</summary>
    string DisplayName { get; }
    /// <summary>检查业务条件，例如是否启用、是否完成以及所需道具或剧情状态。</summary>
    bool CanInteract(InteractionContext context);
    /// <summary>提供提示数据；当前探索画面没有提示 UI，接口供后续内容使用。</summary>
    string GetPrompt(InteractionContext context);
    /// <summary>切换交互焦点表现；实现可以选择不绘制任何高亮。</summary>
    void SetFocused(bool focused);
    /// <summary>等待交互流程结束；实现应将令牌继续传给对话、谜题、切换或演出服务。</summary>
    Task InteractAsync(InteractionContext context, CancellationToken cancellationToken);
}

/// <summary>当前会话内的背包接口；按 ItemId 统计数量，不包含存盘或道具使用规则。</summary>
public interface IInventory
{
    /// <summary>返回现有数量，未持有时为 0。</summary>
    int GetQuantity(string itemId);
    /// <summary>判断是否持有至少指定数量；数量必须大于 0。</summary>
    bool Contains(string itemId, int quantity = 1);
    /// <summary>增加道具；定义、数量不合法或总数溢出时返回 false。</summary>
    bool TryAdd(ItemDefinition item, int quantity = 1);
    /// <summary>扣除道具；数量不足或参数不合法时返回 false，不修改背包。</summary>
    bool TryRemove(string itemId, int quantity = 1);
}

/// <summary>管理已经保存在世界场景中的区域，切换时继续复用原有玩家和区域实例。</summary>
public interface IWorldService
{
    /// <summary>返回玩家所在区域、楼层和统一水平坐标。</summary>
    WorldLocation Location { get; }
    /// <summary>前往目标入口；目标无效或输入被其他流程占用时返回 false。</summary>
    Task<bool> TravelAsync(string areaId, string spawnId, CancellationToken cancellationToken = default);
}

/// <summary>对话播放服务；使用预置面板，并在会话期间占用对话输入模式。</summary>
public interface IDialogueService
{
    /// <summary>全部台词阅读完成返回 true；无台词或无法开始返回 false，外部取消会取消任务。</summary>
    Task<bool> ShowAsync(DialogueData dialogue, CancellationToken cancellationToken = default);
}

/// <summary>谜题场景根节点实现的契约；由宿主订阅结果并负责场景实例的创建与释放。</summary>
public interface IPuzzle
{
    /// <summary>谜题内容标识，用于区分结果属于哪个谜题。</summary>
    string PuzzleId { get; }
    /// <summary>谜题正常结束时发出完成或退出结果。</summary>
    event Action<PuzzleResult>? Finished;
    /// <summary>节点已加入宿主后调用，接收依赖并开始一次谜题会话。</summary>
    void Begin(InteractionContext context);
    /// <summary>请求退出当前谜题；应允许宿主在清理阶段再次调用。</summary>
    void Cancel();
}

/// <summary>将已有 PackedScene 作为临时谜题会话展示，当前世界始终保留。</summary>
public interface IPuzzleService
{
    /// <summary>等待完成或主动退出；场景根必须是实现 IPuzzle 的 Control，外部取消会取消任务。</summary>
    Task<PuzzleResult> OpenAsync(PackedScene scene, InteractionContext context,
        CancellationToken cancellationToken = default);
}

/// <summary>已经放在场景树中的演出；具体实现决定动画轨道及参与演出的对象。</summary>
public interface ICutscene
{
    /// <summary>判断演出节点和内容是否已准备好。</summary>
    bool CanPlay { get; }
    /// <summary>播放到结束；接受取消请求，并负责停止自己启动的播放流程。</summary>
    Task PlayAsync(InteractionContext context, CancellationToken cancellationToken);
}

/// <summary>统一申请演出输入模式，避免演出与探索、对话、谜题或传送同时运行。</summary>
public interface ICutsceneService
{
    /// <summary>完整播放返回 true；无法启动返回 false，外部取消或播放异常向调用方传播。</summary>
    Task<bool> PlayAsync(ICutscene cutscene, InteractionContext context,
        CancellationToken cancellationToken = default);
}
