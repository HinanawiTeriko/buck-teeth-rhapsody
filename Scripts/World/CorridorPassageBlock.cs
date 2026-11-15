using Godot;
using Nago.Core;

namespace Nago.World;

/// <summary>从楼梯右侧截断玩家通行，并将同一条边界右边的画面盖黑。</summary>
public partial class CorridorPassageBlock : Node2D
{
    [Export] public string OpenFlag { get; set; } = "";

    private CorridorArea _corridor = null!;
    private StaticBody2D _wall = null!;
    private CanvasLayer _overlay = null!;
    private ColorRect _blackout = null!;
    private GameRoot? _game;
    private bool _closed;

    public override void _Ready()
    {
        _corridor = GetParent<CorridorArea>();
        _wall = GetNode<StaticBody2D>("Wall");
        _overlay = GetNode<CanvasLayer>("Overlay");
        _blackout = _overlay.GetNode<ColorRect>("Blackout");
        RenderingServer.FramePreDraw += UpdateScreenEdge;
    }

    internal void Bind(GameRoot game)
    {
        _game = game;
        game.State.FlagChanged += OnFlagChanged;
        game.World.AreaChanged += OnAreaChanged;
        UpdateAccess();
    }

    internal bool Blocks(float x) => _closed && x >= GlobalPosition.X;

    private void OnFlagChanged(string flag, bool value)
    {
        if (flag == OpenFlag) UpdateAccess();
    }

    private void OnAreaChanged(string areaId, int floor, string displayName) => UpdateAccess();

    private void UpdateAccess()
    {
        _closed = _game != null && !_game.State.HasFlag(OpenFlag);
        _wall.SetDeferred(CollisionObject2D.PropertyName.CollisionLayer, _closed ? 1 : 0);
        _overlay.Visible = _closed && _corridor.IsActive;
        UpdateScreenEdge();
    }

    private void UpdateScreenEdge()
    {
        if (!_overlay.Visible) return;
        float width = GetViewport().GetVisibleRect().Size.X;
        _blackout.OffsetLeft = Mathf.Clamp(GetGlobalTransformWithCanvas().Origin.X, 0, width);
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePreDraw -= UpdateScreenEdge;
        if (_game == null) return;
        if (GodotObject.IsInstanceValid(_game.State)) _game.State.FlagChanged -= OnFlagChanged;
        if (GodotObject.IsInstanceValid(_game.World)) _game.World.AreaChanged -= OnAreaChanged;
    }
}
