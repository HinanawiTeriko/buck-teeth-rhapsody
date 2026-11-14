using Godot;

namespace Nago.World;

/// <summary>
/// 走廊与房间共用的空间描述资源，供位置换算和内容配置使用。
/// 当前场景中的门位、碰撞和节点变换由编辑器保存；修改本资源不会自动重摆这些节点。
/// </summary>
// 编辑器同样需要识别此自定义 Resource 的 C# 类型，故启用 Tool。
[Tool, GlobalClass]
public partial class RoomDefinition : Resource
{
    /// <summary>房间标识，用于构造 room_101 等区域 ID。</summary>
    [Export] public string RoomId { get; set; } = "";
    /// <summary>可选内容名称；当前探索画面不显示名称标签。</summary>
    [Export] public string DisplayName { get; set; } = "";
    /// <summary>所在楼层，用于关联 corridor_1 等走廊区域。</summary>
    [Export] public int FloorIndex { get; set; } = 1;
    /// <summary>
    /// 房间左边界在楼层统一坐标中的 X，单位为世界像素。
    /// 不限制房间必须落在走廊长度内：例如 201 前门对齐走廊右端，房间主体向右延伸。
    /// </summary>
    [Export] public float CorridorStart { get; set; }
    /// <summary>房间水平跨度；应与房间场景的边界碰撞同步配置。</summary>
    [Export] public float Width { get; set; } = 1100;
    /// <summary>后门没有显式坐标时，相对房间右边界的回退内缩距离。</summary>
    [Export] public float DoorInset { get; set; } = 90;
    /// <summary>前门相对房间左边界的局部 X 配置值。</summary>
    [Export] public float FrontDoorOffset { get; set; } = 90;
    /// <summary>后门局部 X 配置值；负值表示使用 Width - DoorInset。</summary>
    [Export] public float BackDoorOffset { get; set; } = -1;

    /// <summary>资源记录的前门局部坐标，不替代门节点的实际变换。</summary>
    public float FrontDoorX => FrontDoorOffset;
    /// <summary>资源记录的后门局部坐标，带默认内缩回退。</summary>
    public float BackDoorX => BackDoorOffset >= 0 ? BackDoorOffset : Width - DoorInset;
    /// <summary>世界控制器注册该房间时使用的区域键。</summary>
    public string AreaId => $"room_{RoomId}";
    /// <summary>同层走廊的区域键。</summary>
    public string CorridorId => $"corridor_{FloorIndex}";
}
