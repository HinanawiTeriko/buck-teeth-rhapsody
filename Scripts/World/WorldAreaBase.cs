using Godot;

namespace Nago.World;

/// <summary>
/// 房间和走廊的共同基类，管理空间边界、入口查询及区域可见性／碰撞开关。
/// 节点长期保留在世界场景中；切换区域不销毁它们，因此道具和交互实例状态得以保留。
/// </summary>
public abstract partial class WorldAreaBase : Node2D
{
    /// <summary>整个世界内唯一的区域键；传送目标通过此标识查找。</summary>
    [Export] public string AreaId { get; set; } = "";
    /// <summary>区域内容名称，作为 AreaChanged 信号数据使用。</summary>
    [Export] public string DisplayName { get; set; } = "";
    /// <summary>逻辑楼层编号，不直接等同于场景树中楼层根节点的 Y 坐标。</summary>
    [Export] public int FloorIndex { get; set; } = 1;
    /// <summary>编辑器中预置的水平地板碰撞体路径；其上边缘决定本区域的行走高度。</summary>
    [Export] public NodePath GroundPath { get; set; } = new("Solids/Ground");
    /// <summary>区域可视高度，供镜头与地图坐标换算使用。</summary>
    [Export] public float Height { get; set; } = 1080;

    // 场景就绪时缓存固定碰撞体；临时节点若在之后加入，不会自动进入该列表。
    private readonly List<CollisionShape2D> _shapes = [];
    /// <summary>预置地板节点；保留场景中的位置、尺寸和缩放，每次查询都读取最新上边缘。</summary>
    public CollisionShape2D Ground { get; private set; } = null!;
    /// <summary>区域局部坐标中的行走基线，由地板上边缘计算，不再单独配置固定 Y 数值。</summary>
    public float WalkY => ToLocal(GroundSurfacePosition).Y;
    // 当前地图使用水平地板；碰撞形状的局部上边缘经完整节点变换转换为世界坐标。
    private Vector2 GroundSurfacePosition => Ground.GlobalTransform * new Vector2(0, Ground.Shape.GetRect().Position.Y);
    /// <summary>是否为当前活动区域，由 WorldController 统一切换。</summary>
    public bool IsActive { get; private set; }
    /// <summary>由具体区域提供宽度，保持走廊与房间可采用不同资源来源。</summary>
    public abstract float Width { get; }
    /// <summary>世界坐标下的矩形边界；假定区域根节点没有旋转或额外缩放。</summary>
    public Rect2 WorldBounds => new(GlobalPosition, new Vector2(Width, Height));

    /// <summary>缓存编辑器预置的碰撞节点，保留其原始位置和形状。</summary>
    public override void _Ready()
    {
        Ground = GetNode<CollisionShape2D>(GroundPath);
        if (Ground.Shape == null)
            throw new InvalidOperationException($"Area {AreaId} needs an authored floor collision shape at {GroundPath}.");
        _shapes.Clear();
        CacheShapes(this);
        foreach (Interaction.PortalInteractable portal in GetInteractables().OfType<Interaction.PortalInteractable>())
            portal.BindGround(this);
    }

    /// <summary>保留给定世界 X，把脚底 Y 投影到当前地板上边缘；门与初始落点共用此入口。</summary>
    public Vector2 ProjectToGround(Vector2 worldPosition) => new(worldPosition.X, GroundSurfacePosition.Y);

    /// <summary>将世界 X 换成楼层统一水平坐标；走廊以自身左边界为楼层原点。</summary>
    public virtual float ToFloorCoordinate(float globalX) => globalX - GlobalPosition.X;

    /// <summary>
    /// 按入口 ArrivalId 查找实时返回位置，找不到时回退到 Spawns 下的 Marker2D。
    /// 不检查入口能否交互：禁用的门仍可提供有效到达点，是否允许传送由调用方决定。
    /// </summary>
    public bool TryGetSpawn(string spawnId, out Vector2 position)
    {
        position = Vector2.Zero;
        if (string.IsNullOrWhiteSpace(spawnId)) return false;
        // 入口根节点就是返回点来源；编辑器中挪门后不需要再同步一个重复 Marker2D。
        foreach (Interaction.InteractableBase item in GetInteractables())
            if (item is Interaction.PortalInteractable portal && portal.ArrivalId == spawnId)
            {
                // 入口与偏移决定水平位置；站立高度统一读取地板，不再受旧门节点 Y 影响。
                position = ProjectToGround(portal.GlobalPosition + portal.ArrivalOffset);
                return true;
            }
        // 当前仅走廊初始位置仍使用 Marker2D，同时保留接口对其他预置标记的兼容。
        Marker2D? marker = GetNodeOrNull<Marker2D>(new NodePath($"Spawns/{spawnId}"));
        if (marker == null) return false;
        position = ProjectToGround(marker.GlobalPosition);
        return true;
    }

    /// <summary>递归枚举区域内所有固定交互对象，不限制它们位于哪一层分组节点。</summary>
    public IEnumerable<Interaction.InteractableBase> GetInteractables() => FindInteractables(this);

    /// <summary>切换区域显示、处理与碰撞；停用时保留原实例的数据。</summary>
    public void SetActive(bool active)
    {
        IsActive = active;
        Visible = active;
        ProcessMode = active ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        // 隐藏画面或停用处理不会移除物理对象，必须另行禁用碰撞形状。
        // 使用延迟属性写入，避免在物理回调期间修改正在参与查询的碰撞状态。
        foreach (CollisionShape2D shape in _shapes)
        {
            if (!GodotObject.IsInstanceValid(shape)) continue;
            // 重新进入区域时也不能重新启用已拾取道具的碰撞。
            bool pickedUp = shape.GetParent() is Interaction.PickupInteractable pickup && pickup.IsPickedUp;
            shape.SetDeferred(CollisionShape2D.PropertyName.Disabled, !active || pickedUp);
        }
    }

    /// <summary>按预置节点树递归收集碰撞形状，不创建或移动节点。</summary>
    private void CacheShapes(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is CollisionShape2D collision) _shapes.Add(collision);
            CacheShapes(child);
        }
    }

    /// <summary>使用惰性枚举遍历后代；由调用方决定何时将结果缓存为列表。</summary>
    private static IEnumerable<Interaction.InteractableBase> FindInteractables(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            if (child is Interaction.InteractableBase interactable) yield return interactable;
            foreach (var nested in FindInteractables(child)) yield return nested;
        }
    }
}
