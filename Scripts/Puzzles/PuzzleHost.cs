using Godot;
using Nago.Contracts;
using Nago.Core;

namespace Nago.Puzzles;

/// <summary>
/// 固定谜题宿主，负责输入归属、临时子场景、结果等待与退出清理。
/// 宿主和返回按钮长期保留，只有一次打开期间的谜题会话实例会动态创建和释放。
/// </summary>
public partial class PuzzleHost : Control, IPuzzleService
{
    private GameState _state = null!;
    private Control _content = null!;
    private Control _fullscreenContent = null!;
    private Control _panel = null!;
    private Control _backdrop = null!;
    private Label _title = null!;
    private Button _back = null!;
    private IPuzzle? _current;
    /// <summary>是否持有正在使用的谜题实现，供外部流程或测试查询。</summary>
    public bool HasActivePuzzle => _current != null;

    /// <summary>缓存预置标题、内容容器、返回按钮，并保持初始隐藏。</summary>
    public override void _Ready()
    {
        _fullscreenContent = GetNode<Control>("FullscreenContent");
        _panel = GetNode<Control>("Panel");
        _backdrop = GetNode<Control>("Backdrop");
        _content = GetNode<Control>("Panel/Content");
        _title = GetNode<Label>("Panel/Title");
        _back = GetNode<Button>("Panel/Back");
        _back.Pressed += CloseCurrent;
        Hide();
    }

    /// <summary>注入公共输入模式和会话取消令牌。</summary>
    public void Bind(GameState state) => _state = state;

    /// <summary>
    /// 打开一个已有谜题 PackedScene，并等待其完成事件。
    /// 无法启动时返回空 ID 的 Cancelled；场景类型错误会抛出异常，外部取消会取消等待任务。
    /// </summary>
    public async Task<PuzzleResult> OpenAsync(PackedScene scene, InteractionContext context,
        CancellationToken cancellationToken = default)
    {
        if (scene == null || !_state.TryAcquire(GameplayMode.Puzzle, out IDisposable? lease))
            return new PuzzleResult("", PuzzleOutcome.Cancelled);
        using (lease)
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            SceneTree tree = GetTree();
            bool wasPaused = tree.Paused;
            bool fullscreen = false;
            Control content = _content;
            Node? instance = null;
            IPuzzle? puzzle = null;
            var completion = new TaskCompletionSource<PuzzleResult>();
            // 捕获局部完成源，避免其他会话覆盖等待目标；TrySetResult 容忍重复事件。
            void OnFinished(PuzzleResult result) => completion.TrySetResult(result);
            try
            {
                // 这里只创建临时会话；按钮等固定节点已经保存在被加载的谜题场景里。
                instance = scene.Instantiate();
                if (instance is not Control control || instance is not IPuzzle implementation)
                    throw new InvalidOperationException("Puzzle scenes must have a Control root implementing IPuzzle.");
                puzzle = implementation;
                fullscreen = instance is PuzzleBase { Fullscreen: true };
                if (fullscreen)
                {
                    content = _fullscreenContent;
                    tree.Paused = true;
                }
                _panel.Visible = _backdrop.Visible = !fullscreen;
                _current = puzzle;
                // 必须先订阅，再 AddChild/Begin；谜题可能在初始化阶段立即结束。
                puzzle.Finished += OnFinished;
                content.AddChild(control);
                control.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                _title.Text = instance is PuzzleBase puzzleBase ? puzzleBase.DisplayName : "";
                Show();
                puzzle.Begin(context);
                return await completion.Task.WaitAsync(linked.Token);
            }
            finally
            {
                if (puzzle != null)
                {
                    // 先解绑再请求取消，避免清理动作再次完成宿主已结束的等待源。
                    puzzle.Finished -= OnFinished;
                    puzzle.Cancel();
                }
                _current = null;
                Hide();
                if (_back.IsInsideTree()) _back.ReleaseFocus();
                if (GodotObject.IsInstanceValid(instance))
                {
                    // 先从内容容器移除，再延迟释放；宿主可以立即开始下一次会话。
                    if (instance!.GetParent() == content) content.RemoveChild(instance);
                    instance.QueueFree();
                }
                if (fullscreen && GodotObject.IsInstanceValid(tree)) tree.Paused = wasPaused;
            }
        }
    }

    /// <summary>返回按钮和 Esc 的共同入口；没有会话时无操作。</summary>
    public void CloseCurrent() => _current?.Cancel();

    /// <summary>仅在宿主可见时消费单次 cancel 输入，不接管谜题内部的其他操作。</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || @event.IsEcho() || !@event.IsActionPressed("cancel")) return;
        GetViewport().SetInputAsHandled();
        CloseCurrent();
    }
}
