using Godot;

namespace Nago.World;

/// <summary>
/// 长走廊区域的数据入口。背景、前景、门和楼梯均已保存在 .tscn，不通过脚本重建布局。
/// </summary>
public partial class CorridorArea : WorldAreaBase
{
    /// <summary>走廊世界宽度；默认值来自 31496 × 1772 源图按 1080 高度等比映射。</summary>
    [Export] public float CorridorLength { get; set; } = 19196.2077f;
    /// <summary>本层房间定义列表，用于描述空间归属；不会自动实例化这些房间。</summary>
    [Export] public Godot.Collections.Array<RoomDefinition> Rooms { get; set; } = [];
    internal CorridorPassageBlock? RightPassage { get; private set; }

    public override void _Ready()
    {
        base._Ready();
        RightPassage = GetNodeOrNull<CorridorPassageBlock>("RightPassage");
    }

    /// <summary>为共同区域接口提供走廊长度。</summary>
    public override float Width => CorridorLength;
}
