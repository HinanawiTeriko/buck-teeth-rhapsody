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
    private Label _prompt = null!;
    private ConfirmationDialog _loadDialog = null!;
    private bool _pausedBeforeLoad;
    private readonly List<Node> _suspendedDuringLoad = [];
    private Tween? _deathFade;
    private IDisposable? _deathLease;
    private SceneTree? _pausedTree;

    /// <summary>由游戏根节点提供世界与输入模式。</summary>
    public void Bind(GameRoot game)
    {
        _game = game;
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
            if (node is MonsterController monster) monster.HidingPlayerCaught += OnHidingPlayerCaught;
    }

    private void OnHidingPlayerCaught()
    {
        if (_game is not { } game || game.World.Player.DebugInvincible || !game.World.Player.IsHidden || _deathLease != null) return;
        BeginDeath(game);
    }

    public override void _Ready()
    {
        _curtain = GetNode<ColorRect>("Curtain");
        _video = GetNode<VideoStreamPlayer>("Video");
        _prompt = GetNode<Label>("Prompt");
        _video.Finished += ShowPrompt;
        _loadDialog = GetNode<ConfirmationDialog>("LoadDialog");
        _loadDialog.Confirmed += ConfirmLoad;
        _loadDialog.Canceled += CancelLoad;
    }

    public override void _Input(InputEvent inputEvent)
    {
        if (inputEvent is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (_loadDialog.Visible) return;
        if (key.Keycode == Key.R && _game != null)
        {
            GetViewport().SetInputAsHandled();
            _pausedBeforeLoad = GetTree().Paused;
            GetTree().Paused = true;
            _video.Paused = true;
            if (_deathFade?.IsRunning() == true) _deathFade.Pause();
            foreach (Node node in _game.FindChildren("*", "Node", recursive: true, owned: false))
            {
                if (node == this || node.ProcessMode != ProcessModeEnum.Always) continue;
                node.ProcessMode = ProcessModeEnum.Disabled;
                _suspendedDuringLoad.Add(node);
            }
            bool hasSave = _game.Autosave.HasSave;
            _loadDialog.DialogText = hasSave ? "读取最近的自动存档？当前进度将回退。" : "还没有自动存档。";
            _loadDialog.GetOkButton().Disabled = !hasSave;
            _loadDialog.PopupCentered();
        }
        else if (_prompt.Visible && key.Keycode == Key.E)
        {
            GetViewport().SetInputAsHandled();
            GetTree().Quit();
        }
    }

    private void ConfirmLoad()
    {
        if (_game == null) return;
        SceneTree tree = GetTree();
        string? error = _game.Autosave.LoadLatest(tree);
        if (error == null)
        {
            tree.Paused = false;
            return;
        }

        _loadDialog.DialogText = error;
        _loadDialog.GetOkButton().Disabled = true;
        _loadDialog.CallDeferred(Window.MethodName.PopupCentered);
    }

    private void CancelLoad()
    {
        foreach (Node node in _suspendedDuringLoad)
            if (GodotObject.IsInstanceValid(node)) node.ProcessMode = ProcessModeEnum.Always;
        _suspendedDuringLoad.Clear();
        if (_deathFade?.IsValid() == true) _deathFade.Play();
        _video.Paused = false;
        GetTree().Paused = _pausedBeforeLoad;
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
        _deathFade = CreateTween().SetIgnoreTimeScale();
        _deathFade.TweenProperty(_curtain, "color:a", 1.0f, 1.0);
        _deathFade.TweenCallback(Callable.From(PlayVideo));
    }

    private void PlayVideo()
    {
        if (DeathVideoStream == null)
        {
            ShowPrompt();
            return;
        }
        _video.Stream = DeathVideoStream;
        _video.Show();
        _video.Play();
        if (!_video.IsPlaying()) ShowPrompt();
    }

    private void ShowPrompt()
    {
        _video.Hide();
        _prompt.Show();
    }

    public override void _ExitTree()
    {
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
            if (node is MonsterController monster) monster.HidingPlayerCaught -= OnHidingPlayerCaught;
        if (_pausedTree != null) _pausedTree.Paused = false;
        _deathLease?.Dispose();
    }
}
