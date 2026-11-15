using Godot;
using Nago.Actors;

namespace Nago.Effects;

/// <summary>
/// 在固定全屏 ColorRect 上采样提供的视野蒙版，将源图透明开口持续对齐玩家。
/// 使用玩家的最终画布变换，跟随镜头、楼层、房间和视口变化，不为每个区域创建新蒙版。
/// </summary>
public partial class VisibilityMask : CanvasLayer
{
    /// <summary>当前蒙版纹理；通常由 ActiveProfileId 对应的 VisibilityMaskProfile 自动设置。</summary>
    [Export] public Texture2D? MaskTexture { get; set; }
    /// <summary>源 PNG 的原始像素尺寸，不能换成受 GPU 导入上限缩小后的纹理尺寸。</summary>
    [Export] public Vector2 SourceSize { get; set; } = new(31496, 1772);
    /// <summary>当前蒙版档案的透明开口锚点；切换档案时由对应配置覆盖。</summary>
    [Export] public Vector2 SourceAnchor { get; set; } = new(16302, 1520);
    /// <summary>开口屏幕范围倍率，1 为当前 min 原型范围；数值必须保持正数。</summary>
    [Export(PropertyHint.Range, "0.1,4,0.05")] public float RangeScale { get; set; } = 1;
    /// <summary>玩家局部坐标中的开口对齐偏移，默认对齐角色脚底原点。</summary>
    [Export] public Vector2 TargetOffset { get; set; }
    /// <summary>编辑器中预置的所有蒙版档案；每张图必须有自己的源图锚点。</summary>
    [Export] public Godot.Collections.Array<VisibilityMaskProfile> Profiles { get; set; } = [];
    /// <summary>启动时使用的档案键；当前默认是已校准的 min_plus。</summary>
    [Export] public string ActiveProfileId { get; set; } = "min_plus";

    private ColorRect _overlay = null!;
    private ShaderMaterial _material = null!;
    private PlayerController? _target;
    private Texture2D? _sampledTexture;
    private Image? _sampledMask;
    private string? _profileOverride;
    private string _requestedProfile = "";
    /// <summary>最近一次更新后的玩家锚点，单位为逻辑视口像素。</summary>
    public Vector2 PlayerScreenPosition { get; private set; }
    /// <summary>整张源蒙版在逻辑视口中的显示尺寸，不只是透明开口的大小。</summary>
    public Vector2 MaskScreenSize { get; private set; }

    /// <summary>读取场景中独立的 ShaderMaterial，并订阅绘制前更新以消除镜头跟随延迟。</summary>
    public override void _Ready()
    {
        _overlay = GetNode<ColorRect>("Overlay");
        _material = (ShaderMaterial)_overlay.Material;
        _requestedProfile = ActiveProfileId;
        ApplyProfile(ActiveProfileId);
        // 普通 _Process 可能早于镜头最终变换；绘制前再采样，开口才能与当帧玩家位置重合。
        RenderingServer.FramePreDraw += UpdateFrame;
    }

    /// <summary>初始区域和镜头准备好后绑定玩家，立即填入一份有效的 shader 参数。</summary>
    public void Bind(PlayerController target)
    {
        _target = target;
        UpdateFrame();
    }

    /// <summary>供未来视野逻辑显式切换蒙版及其源坐标；不实现技能、消耗或扩大范围时机。</summary>
    public void SetMask(Texture2D texture, Vector2 sourceSize, Vector2 sourceAnchor)
    {
        MaskTexture = texture;
        SourceSize = sourceSize;
        SourceAnchor = sourceAnchor;
        UpdateFrame();
    }

    /// <summary>
    /// 切换到场景中预置的蒙版档案，并原子地更新纹理、尺寸、锚点和倍率。
    /// 返回 false 表示档案不存在或没有有效纹理，当前蒙版保持不变。
    /// </summary>
    public bool SetMaskProfile(string maskId)
    {
        VisibilityMaskProfile? profile = FindProfile(maskId);
        if (profile?.Texture == null) return false;
        _requestedProfile = profile.MaskId;
        if (_profileOverride == null)
        {
            ApplyProfile(profile);
            UpdateFrame();
        }
        return true;
    }

    /// <summary>临时采用演出档案，期间继续记住技能请求，解除后恢复最新请求。</summary>
    internal void SetCutsceneOverride(string? maskId)
    {
        _profileOverride = maskId;
        ApplyProfile(maskId ?? _requestedProfile);
        UpdateFrame();
    }

    /// <summary>在角色身体所在高度，从玩家锚点向两侧查找蒙版可见边界，返回世界 X。</summary>
    internal bool TryGetHorizontalOpening(string profileId, Vector2 worldPoint, out Vector2 worldEdges)
    {
        worldEdges = Vector2.Zero;
        VisibilityMaskProfile? profile = FindProfile(profileId);
        if (profile?.Texture == null || _target == null) return false;
        Image? image = GetSampledMask(profile.Texture);
        if (image == null) return false;

        Rect2 viewport = GetViewport().GetVisibleRect();
        Transform2D canvas = _target.GetCanvasTransform();
        Vector2 point = canvas * worldPoint;
        if (!viewport.HasPoint(point)) return false;
        bool VisibleAt(float x) => IsOpenAt(profile, image, viewport, new Vector2(x, point.Y));

        if (!VisibleAt(point.X)) return false;
        float left = point.X;
        float right = point.X;
        while (left > viewport.Position.X && VisibleAt(left)) left -= 4;
        while (right < viewport.End.X && VisibleAt(right)) right += 4;
        Transform2D inverse = canvas.AffineInverse();
        worldEdges = new Vector2((inverse * new Vector2(left, point.Y)).X, (inverse * new Vector2(right, point.Y)).X);
        return true;
    }

    /// <summary>判断世界位置在指定档案的开口内，无需切换正在显示的蒙版。</summary>
    internal bool IsWorldPointInOpening(string profileId, Vector2 worldPoint)
    {
        VisibilityMaskProfile? profile = FindProfile(profileId);
        if (_target == null || profile?.Texture is not { } texture || GetSampledMask(texture) is not { } image)
            return false;
        Rect2 viewport = GetViewport().GetVisibleRect();
        Vector2 point = _target.GetCanvasTransform() * worldPoint;
        return viewport.HasPoint(point) && IsOpenAt(profile, image, viewport, point);
    }

    private bool IsOpenAt(VisibilityMaskProfile profile, Image image, Rect2 viewport, Vector2 point)
    {
        Vector2 origin = _target!.GetGlobalTransformWithCanvas() * TargetOffset;
        Vector2 maskSize = profile.SourceSize * (viewport.Size.Y / profile.SourceSize.Y) * profile.RangeScale;
        Vector2 uv = (point - origin) / maskSize + profile.SourceAnchor / profile.SourceSize;
        if (uv.X < 0 || uv.X >= 1 || uv.Y < 0 || uv.Y >= 1) return false;
        return image.GetPixel((int)(uv.X * image.GetWidth()), (int)(uv.Y * image.GetHeight())).A < 0.55f;
    }

    private Image? GetSampledMask(Texture2D texture)
    {
        if (_sampledTexture != texture)
        {
            _sampledMask?.Dispose();
            _sampledMask = texture.GetImage();
            _sampledTexture = texture;
            if (_sampledMask?.IsCompressed() == true && _sampledMask.Decompress() != Error.Ok)
            {
                _sampledMask.Dispose();
                _sampledMask = null;
            }
        }
        return _sampledMask?.IsEmpty() == false ? _sampledMask : null;
    }

    /// <summary>常规逻辑帧同步参数；真正绘制前仍会再次用最新镜头位置更新。</summary>
    public override void _Process(double delta) => UpdateFrame();

    /// <summary>把玩家局部锚点换算为画布位置，并更新全屏 shader 使用的统一坐标参数。</summary>
    private void UpdateFrame()
    {
        if (!IsInsideTree() || _target == null || !GodotObject.IsInstanceValid(_target) || MaskTexture == null) return;
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        // 变换包含 Camera2D 的滚动／缩放；不是直接把 GlobalPosition 当作屏幕像素使用。
        PlayerScreenPosition = _target.GetGlobalTransformWithCanvas() * TargetOffset;
        // 以视口高度确定源图显示比例，不乘房间镜头倍率，窄房间中开口也不会突然放大。
        MaskScreenSize = SourceSize * (viewportSize.Y / SourceSize.Y) * RangeScale;
        _material.SetShaderParameter("mask_texture", MaskTexture);
        _material.SetShaderParameter("viewport_size", viewportSize);
        _material.SetShaderParameter("mask_screen_size", MaskScreenSize);
        // 原始像素归一化为 UV，纹理在导入时缩小仍可保持同一开口位置。
        _material.SetShaderParameter("anchor_uv", SourceAnchor / SourceSize);
        _material.SetShaderParameter("player_screen_position", PlayerScreenPosition);
    }

    /// <summary>按键查找档案；忽略大小写和首尾空格，便于剧情或设置系统调用。</summary>
    private VisibilityMaskProfile? FindProfile(string maskId)
    {
        if (string.IsNullOrWhiteSpace(maskId)) return null;
        return Profiles.FirstOrDefault(profile =>
            profile != null && string.Equals(profile.MaskId.Trim(), maskId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>把档案全部校准字段同步到运行时属性，并记录当前档案键。</summary>
    private void ApplyProfile(string maskId)
    {
        VisibilityMaskProfile? profile = FindProfile(maskId);
        if (profile?.Texture != null) ApplyProfile(profile);
    }

    private void ApplyProfile(VisibilityMaskProfile profile)
    {
        ActiveProfileId = profile.MaskId;
        MaskTexture = profile.Texture;
        SourceSize = profile.SourceSize;
        SourceAnchor = profile.SourceAnchor;
        RangeScale = profile.RangeScale;
    }

    /// <summary>解除全局渲染事件订阅，避免场景退出后仍回调已经释放的对象。</summary>
    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= UpdateFrame;
        _sampledMask?.Dispose();
    }
}
