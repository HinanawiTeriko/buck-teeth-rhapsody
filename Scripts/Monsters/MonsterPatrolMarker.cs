using Godot;

namespace Nago.Monsters;

/// <summary>
/// 怪物巡逻路线的编辑器标记。节点可在任意预置区域中增删，运行时通过类型组自动发现，
/// 不依赖固定节点名称或固定数量；RouteId 允许多个怪物共享世界但使用不同路线。
/// </summary>
[GlobalClass]
public partial class MonsterPatrolMarker : Marker2D
{
    public const string GroupName = "monster_patrol_marker";

    /// <summary>填写后供相同 PatrolRouteId 的怪物使用；未指定路线的怪物可使用所有已启用标记。</summary>
    [Export] public string RouteId { get; set; } = "";
    /// <summary>可选区域归属；为空时使用父区域，全局标记按世界坐标匹配楼层走廊。</summary>
    [Export] public string AreaId { get; set; } = "";
    /// <summary>有序巡逻模式使用的序号；相同序号按场景树顺序稳定排序。</summary>
    [Export] public int Order { get; set; }
    /// <summary>临时关闭该点而不必删除节点；正式内容可直接在 Inspector 调整。</summary>
    [Export] public bool Enabled { get; set; } = true;

    public override void _EnterTree() => AddToGroup(GroupName);
}
