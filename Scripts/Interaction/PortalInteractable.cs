using Godot;
using Nago.Contracts;
using Nago.World;

namespace Nago.Interaction;

/// <summary>门或楼梯的通用入口，引用世界中已经存在的区域和入口，不实例化新的长期场景。</summary>
[Tool]
public partial class PortalInteractable : InteractableBase
{
    /// <summary>目标区域的 AreaId；留空或不存在时不能交互。</summary>
    [Export] public string TargetAreaId { get; set; } = "";
    /// <summary>目标区域中的 ArrivalId，或 Spawns 下的 Marker2D 名称。</summary>
    [Export] public string TargetSpawnId { get; set; } = "";
    /// <summary>其他门返回本入口时使用的到达标识，同一区域内应唯一。</summary>
    [Export] public string ArrivalId { get; set; } = "";
    /// <summary>入口到达偏移；水平偏移参与落点计算，最终脚底 Y 统一取目标区域地板上边缘。</summary>
    [Export] public Vector2 ArrivalOffset { get; set; }

    /// <summary>封闭的剧情门可阻止怪物寻路和跟随。</summary>
    [Export] public bool AllowsMonsterTravel { get; set; } = true;

    private WorldAreaBase? _area;
    private CollisionShape2D _range = null!;
    private Vector2 _authoredRangePosition;
    private Sprite2D? _prompt;
    private Vector2 _authoredPromptPosition;
    /// <summary>门和楼梯的交互锚点始终位于当前地板，避免调整房间高度后超出交互距离。</summary>
    public override Vector2 InteractionPosition => _area?.ProjectToGround(GlobalPosition) ?? GlobalPosition;

    /// <summary>缓存场景中已有的交互碰撞体；不改门根节点或编辑器中的原始配置。</summary>
    public override void _Ready()
    {
        base._Ready();
        _range = GetNode<CollisionShape2D>("CollisionShape2D");
        _authoredRangePosition = _range.Position;
        _prompt = GetNodeOrNull<Sprite2D>("InteractionPrompt");
        if (_prompt != null) _authoredPromptPosition = _prompt.Position;
    }

    /// <summary>由所属区域就绪后绑定；范围碰撞随地板同步，门的水平位置和形状保持原配置。</summary>
    public void BindGround(WorldAreaBase area)
    {
        _area = area;
        UpdateGroundRange();
    }

    /// <summary>仅运行时同步已有范围碰撞；Tool 模式下不覆盖编辑器手动布局。</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (!Engine.IsEditorHint() && _area != null) UpdateGroundRange();
    }

    private void UpdateGroundRange()
    {
        // ToLocal 将世界地板偏移转回入口局部坐标，避免房间或分组节点有位移时重复叠加。
        Vector2 groundOffset = ToLocal(InteractionPosition);
        Vector2 rangePosition = _authoredRangePosition + groundOffset;
        if (!_range.Position.IsEqualApprox(rangePosition)) _range.Position = rangePosition;
        if (_prompt != null)
        {
            Vector2 promptPosition = _authoredPromptPosition + groundOffset;
            if (!_prompt.Position.IsEqualApprox(promptPosition)) _prompt.Position = promptPosition;
        }
    }

    // 门的 F 提示跟随原有碰撞范围，避免改动既有门位的可达距离。
    internal override bool IsPlayerInRange(InteractionContext context) => IsPlayerInCollisionRange(context.Player);

    /// <summary>基础条件满足且目标可解析才允许作为交互候选。</summary>
    public override bool CanInteract(InteractionContext context) => base.CanInteract(context)
        && (_area is not CorridorArea corridor || corridor.RightPassage?.Blocks(InteractionPosition.X) != true)
        && !context.Game.PrincipalChase.IsRunning && context.Game.World.HasDestination(TargetAreaId, TargetSpawnId);

    /// <summary>由世界服务统一处理过场、碰撞、玩家位置、镜头和输入归还。</summary>
    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        context.Game.World.TravelThroughPortalAsync(this, cancellationToken);
}
