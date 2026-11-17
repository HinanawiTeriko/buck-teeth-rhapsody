using Godot;
using Nago.Contracts;
using Nago.World;

namespace Nago.Interaction;

/// <summary>房间内预置的柜子／桌下交互；范围随地板投影，布局与贴图保留场景配置。</summary>
public partial class HidingSpot : InteractableBase
{
    [Export] public bool Autosaves { get; set; }

    private WorldAreaBase _area = null!;
    private CollisionShape2D _range = null!;
    private Vector2 _rangeOffset;
    public override Vector2 InteractionPosition => _area == null ? GlobalPosition : _area.ProjectToGround(GlobalPosition);

    public override void _Ready()
    {
        base._Ready();
        for (Node? parent = GetParent(); parent != null; parent = parent.GetParent())
            if (parent is WorldAreaBase area) { _area = area; break; }
        _range = GetNode<CollisionShape2D>("CollisionShape2D");
        _rangeOffset = _range.Position;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_area != null) _range.Position = _rangeOffset + ToLocal(InteractionPosition);
    }

    public override bool CanInteract(InteractionContext context) => base.CanInteract(context)
        && context.State.CanExplore && !context.Player.IsHidden && !context.Game.PrincipalChase.IsRunning;

    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(context.Game.Hiding.Enter(this));
    }
}
