using Godot;

namespace Nago.Effects;

/// <summary>
/// 一张视野蒙版的完整校准数据。
/// 纹理和锚点必须成对配置：不同蒙版的透明开口不一定位于同一源图像素位置。
/// </summary>
[Tool, GlobalClass]
public partial class VisibilityMaskProfile : Resource
{
    /// <summary>运行时切换使用的稳定键，例如 min、min_plus、max。</summary>
    [Export] public string MaskId { get; set; } = "";

    /// <summary>该档案对应的 RGBA 蒙版纹理。</summary>
    [Export] public Texture2D? Texture { get; set; }

    /// <summary>源 PNG 的原始像素尺寸，不能使用 GPU 导入后的缩小尺寸。</summary>
    [Export] public Vector2 SourceSize { get; set; } = new(31496, 1772);

    /// <summary>源图中透明开口与玩家锚点重合的像素位置。</summary>
    [Export] public Vector2 SourceAnchor { get; set; } = new(15993, 1520);

    /// <summary>该档案的可视范围倍率；1 表示保持源图设计范围。</summary>
    [Export(PropertyHint.Range, "0.1,4,0.05")] public float RangeScale { get; set; } = 1;
}
