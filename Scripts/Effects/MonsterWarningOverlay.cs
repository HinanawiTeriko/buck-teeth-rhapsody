using Godot;
using Nago.Contracts;
using Nago.Monsters;
using Nago.Skills;

namespace Nago.Effects;

/// <summary>在基础视野之上显示怪物所在方向及追击强度。</summary>
public partial class MonsterWarningOverlay : CanvasLayer
{
    [Export] public Texture2D ListeningDanger { get; set; } = null!;
    [Export] public Texture2D Danger { get; set; } = null!;
    [Export] public Texture2D DangerNearest { get; set; } = null!;
    /// <summary>普通追击中，进入此距离后显示近距警示（世界像素）。</summary>
    [Export(PropertyHint.Range, "0,3000,1,or_greater")] public float NearestDistance { get; set; } = 600f;

    private enum Warning { None, Listening, Chase, Nearest }
    private TextureRect _left = null!;
    private TextureRect _right = null!;
    private InteractionContext? _context;

    internal void Bind(InteractionContext context) => _context = context;

    public override void _Ready()
    {
        _left = GetNode<TextureRect>("Left");
        _right = GetNode<TextureRect>("Right");
    }

    public override void _Process(double delta)
    {
        Warning left = Warning.None;
        Warning right = Warning.None;
        if (_context is { } context && context.State.CanExplore && !context.Player.IsHidden)
        {
            var world = context.Game.World;
            WorldLocation player = world.Location;
            foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
            {
                if (node is not MonsterController monster || monster.IsAwaitingScriptedPursuit
                    || !world.Areas.TryGetValue(monster.CurrentAreaId, out var area)
                    || area.FloorIndex != player.Floor) continue;

                bool pursuing = monster.Target == context.Player
                    && (monster.State is MonsterState.Chasing or MonsterState.SearchingHidingSpot || monster.IsPursuitPortalTransitionPending);
                Warning warning;
                if (pursuing)
                {
                    bool close = area == context.CurrentArea
                        && monster.GlobalPosition.DistanceTo(context.Player.GlobalPosition) <= NearestDistance;
                    warning = close ? Warning.Nearest : Warning.Chase;
                }
                else
                {
                    if (context.Game.Skills.Tier != SkillTier.Two) continue;
                    warning = Warning.Listening;
                }

                float offset = area.ToFloorCoordinate(monster.GlobalPosition.X) - player.HorizontalCoordinate;
                if (Mathf.IsZeroApprox(offset))
                {
                    if (!pursuing) continue;
                    if (warning > left) left = warning;
                    if (warning > right) right = warning;
                }
                else if (offset < 0)
                {
                    if (warning > left) left = warning;
                }
                else if (warning > right) right = warning;
            }
        }

        SetSide(_left, left);
        SetSide(_right, right);
    }

    private void SetSide(TextureRect side, Warning warning)
    {
        Texture2D? texture = warning switch
        {
            Warning.Listening => ListeningDanger,
            Warning.Chase => Danger,
            Warning.Nearest => DangerNearest,
            _ => null,
        };
        if (side.Texture != texture) side.Texture = texture;
        side.Visible = texture != null;
    }
}
