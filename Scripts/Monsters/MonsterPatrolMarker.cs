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

    /// <summary>空值表示所有路线；填写后只有相同 PatrolRouteId 的怪物会使用该标记。</summary>
    [Export] public string RouteId { get; set; } = "";
    /// <summary>可选区域归属；为空时由 WorldController 根据父级或世界坐标推断。</summary>
    [Export] public string AreaId { get; set; } = "";
    /// <summary>有序巡逻模式使用的序号；相同序号按场景树顺序稳定排序。</summary>
    [Export] public int Order { get; set; }
    /// <summary>临时关闭该点而不必删除节点；正式内容可直接在 Inspector 调整。</summary>
    [Export] public bool Enabled { get; set; } = true;

    public override void _EnterTree() => AddToGroup(GroupName);
}
