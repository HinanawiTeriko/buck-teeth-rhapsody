using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Monsters;

namespace Nago.UI;

/// <summary>检查玩家与同区怪物的碰撞形状，并在死亡后暂停世界、播放过场。</summary>
public partial class DeathSequence : CanvasLayer
{
    /// <summary>全黑后播放的视频资源；留空时保持黑屏。</summary>
    [Export] public VideoStream? DeathVideoStream { get; set; }

    private GameRoot? _game;
    private ColorRect _curtain = null!;
    private VideoStreamPlayer _video = null!;
    private IDisposable? _deathLease;
    private SceneTree? _pausedTree;

    /// <summary>由游戏根节点提供世界与输入模式。</summary>
    public void Bind(GameRoot game) => _game = game;

    public override void _Ready()
    {
        _curtain = GetNode<ColorRect>("Curtain");
        _video = GetNode<VideoStreamPlayer>("Video");
        _video.Finished += _video.Hide;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_game is not { } game || _deathLease != null || GetTree().Paused || !game.State.CanExplore) return;

        var player = game.World.Player;
        if (player.IsHidden || player.DebugInvincible) return;

        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
        {
            if (node is MonsterController monster && !monster.IsAwaitingScriptedPursuit
                && monster.CurrentAreaId == game.World.CurrentArea.AreaId
                && BodiesOverlap(player, monster))
            {
                if (!game.PrincipalChase.TryRetryCapture()) BeginDeath(game);
                return;
            }
        }
    }

    private static bool BodiesOverlap(CollisionObject2D player, CollisionObject2D monster)
    {
        // 直接检测当前形状与世界变换，允许怪物保持零碰撞层，避免双方被物理阻挡。
        foreach (var (playerShape, playerTransform) in EnabledShapes(player))
        {
            foreach (var (monsterShape, monsterTransform) in EnabledShapes(monster))
            {
                if (playerShape.Collide(playerTransform, monsterShape, monsterTransform)) return true;
            }
        }
        return false;
    }

    private static IEnumerable<(Shape2D Shape, Transform2D Transform)> EnabledShapes(CollisionObject2D body)
    {
        foreach (int id in body.GetShapeOwners())
        {
            uint ownerId = (uint)id;
            if (body.IsShapeOwnerDisabled(ownerId)) continue;
            Transform2D transform = body.GlobalTransform * body.ShapeOwnerGetTransform(ownerId);
            int count = body.ShapeOwnerGetShapeCount(ownerId);
            for (int i = 0; i < count; i++)
                yield return (body.ShapeOwnerGetShape(ownerId, i), transform);
        }
    }

    private void BeginDeath(GameRoot game)
    {
        if (!game.State.TryAcquire(GameplayMode.Death, out _deathLease)) return;

        game.Interactions.ClearFocus();
        _pausedTree = GetTree();
        _pausedTree.Paused = true;
        _curtain.Show();

        // 过场节点设为 Always，世界暂停时遮罩和视频仍会更新。
        Tween fade = CreateTween().SetIgnoreTimeScale();
        fade.TweenProperty(_curtain, "color:a", 1.0f, 1.0);
        fade.TweenCallback(Callable.From(PlayVideo));
    }

    private void PlayVideo()
    {
        if (DeathVideoStream == null) return;
        _video.Stream = DeathVideoStream;
        _video.Show();
        _video.Play();
        if (!_video.IsPlaying()) _video.Hide();
    }

    public override void _ExitTree()
    {
        if (_pausedTree != null) _pausedTree.Paused = false;
        _deathLease?.Dispose();
    }
}
