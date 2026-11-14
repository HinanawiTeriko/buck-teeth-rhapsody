using Godot;
using Nago.Interaction;

namespace Nago.World;

/// <summary>房间区域，负责室内水平坐标映射，以及按实际前门连接对齐并循环铺设预置前景。</summary>
public partial class RoomArea : WorldAreaBase
{
    /// <summary>与走廊登记的同一个资源；未配置时保留 1100 的原型宽度。</summary>
    [Export] public RoomDefinition? Definition { get; set; }
    /// <summary>房间实际水平跨度，供区域边界和镜头使用。</summary>
    public override float Width => Definition?.Width ?? 1100;

    /// <summary>房间场景中预先实例化的 RoomForeground.tscn，不在运行时新增或复制长期节点。</summary>
    public Polygon2D Foreground { get; private set; } = null!;
    private CorridorArea? _foregroundCorridor;
    private PortalInteractable? _corridorDoor;
    private PortalInteractable? _roomDoor;
    private Vector2 _lastForegroundSize;
    private float _lastForegroundPhase = float.NaN;

    /// <summary>先让基类绑定地板，再取得场景中已有的前景节点；连接由世界登记完成后注入。</summary>
    public override void _Ready()
    {
        base._Ready();
        Foreground = GetNode<Polygon2D>("Foreground");
    }

    /// <summary>只刷新当前房间，让地板、门位、宽度或走廊前景参数的运行时修改即时生效。</summary>
    public override void _Process(double delta)
    {
        if (IsActive && _foregroundCorridor != null) UpdateForeground();
    }

    /// <summary>绑定前门两端的实际节点；不以可能尚未同步的 CorridorStart 代替真实走廊门位。</summary>
    public void BindForeground(CorridorArea corridor, PortalInteractable corridorDoor, PortalInteractable roomDoor)
    {
        _foregroundCorridor = corridor;
        _corridorDoor = corridorDoor;
        _roomDoor = roomDoor;
        UpdateForeground();
    }

    /// <summary>前门尚无有效走廊连接时保留固定节点并隐藏，待补齐连接后再由世界重新绑定。</summary>
    public void ClearForegroundBinding()
    {
        _foregroundCorridor = null;
        _corridorDoor = null;
        _roomDoor = null;
        Foreground.Hide();
    }

    /// <summary>使用固定四顶点与原生纹理重复，保留小数像素尺寸，任意房间宽度都无需额外实例。</summary>
    private void UpdateForeground()
    {
        if (_foregroundCorridor == null || _corridorDoor == null || _roomDoor == null) return;
        Sprite2D source = _foregroundCorridor.GetNode<Sprite2D>("Foreground");
        if (source.Texture == null || source.Scale.X <= 0 || source.Scale.Y <= 0)
        {
            Foreground.Hide();
            return;
        }

        // 房间前门处的纹理采样位置 = 走廊对应门处的纹理采样位置。
        // 先算走廊门在原贴图中的 X，再减去房间左边界到前门的距离，得到房间起始采样相位。
        float corridorTextureX = source.ToLocal(_corridorDoor.GlobalPosition).X;
        float roomDoorX = ToLocal(_roomDoor.GlobalPosition).X;
        float phase = Mathf.PosMod(corridorTextureX - roomDoorX / source.Scale.X, source.Texture.GetWidth());
        Vector2 size = new(Width / source.Scale.X, source.Texture.GetHeight());
        Vector2 position = new(0, WalkY - _foregroundCorridor.WalkY + source.Position.Y);

        Foreground.Texture = source.Texture;
        Foreground.Scale = source.Scale;
        Foreground.Position = position;
        if (size != _lastForegroundSize)
            Foreground.Polygon = [Vector2.Zero, new(size.X, 0), size, new(0, size.Y)];
        if (size != _lastForegroundSize || phase != _lastForegroundPhase)
        {
            Foreground.UV = [new(phase, 0), new(phase + size.X, 0), new(phase + size.X, size.Y), new(phase, size.Y)];
            _lastForegroundSize = size;
            _lastForegroundPhase = phase;
        }
        Foreground.ZIndex = source.ZIndex;
        Foreground.TextureFilter = source.TextureFilter;
        // Repeat 按原图宽度首尾相接，包含超出走廊右端、负起点和跨多个周期的房间。
        Foreground.Show();
    }

    /// <summary>
    /// 楼层 X = 房间映射起点 + 玩家相对房间根节点的 X，保持室内外一比一的水平距离。
    /// 坐标不截断到走廊范围，因此位于 201 深处时可以大于同层走廊的最右端。
    /// </summary>
    public override float ToFloorCoordinate(float globalX) =>
        (Definition?.CorridorStart ?? 0) + globalX - GlobalPosition.X;
}
