using Godot;
using Nago.Contracts;
using Nago.Core;

namespace Nago.Dialogue;

/// <summary>
/// 场景中预置的线性对话面板，通过 F 或继续按钮推进台词。
/// 面板只负责一次会话的显示与等待；文本可以在会话开始时传入，也可以在运行时替换或追加。
/// </summary>
public partial class DialoguePanel : Control, IDialogueService
{
    /// <summary>
    /// 对话打开时对世界模拟的处理方式。
    /// SceneTree 会暂停物理与常规处理，但本面板保持 Always 处理；InputOnly 只占用输入；None 供追击、演出等特殊流程使用。
    /// </summary>
    public enum DialoguePausePolicy
    {
        None,
        InputOnly,
        SceneTree,
    }

    private GameState _state = null!;
    private Label _speaker = null!;
    private RichTextLabel _text = null!;
    private Button _advance = null!;
    private readonly List<DialogueLine> _lines = [];
    private int _index;
    private TaskCompletionSource<bool>? _completion;
    private bool _treePauseApplied;
    private bool _treeWasPaused;

    /// <summary>默认暂停场景树；可在 Inspector 或调用方切换以支持特殊追击和演出场景。</summary>
    [Export] public DialoguePausePolicy PausePolicy { get; set; } = DialoguePausePolicy.SceneTree;
    /// <summary>是否有正在等待玩家推进的会话。</summary>
    public bool IsActive => _completion != null;
    /// <summary>当前台词索引；没有会话时为 -1。</summary>
    public int CurrentLineIndex => IsActive ? _index : -1;
    /// <summary>当前会话的只读台词数量，供外部 UI 或测试读取。</summary>
    public int CurrentLineCount => IsActive ? _lines.Count : 0;

    /// <summary>缓存预置控件和按钮事件；对话框固定节点由独立 DialogueBox.tscn 提供。</summary>
    public override void _Ready()
    {
        _speaker = GetNode<Label>("DialogueBox/Panel/Margin/Lines/Speaker");
        _text = GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        _advance = GetNode<Button>("DialogueBox/Panel/Margin/Lines/Advance");
        _advance.Pressed += Advance;
        Hide();
    }

    /// <summary>注入输入模式与游戏生命周期，由 GameRoot 在开始探索前调用。</summary>
    public void Bind(GameState state) => _state = state;

    /// <summary>
    /// 播放资源中的一段对话。资源内容会复制到本次会话，运行时改写不会污染共享资源。
    /// 无台词或其他流程已占用输入时返回 false；取消或异常向上传播。
    /// </summary>
    public Task<bool> ShowAsync(DialogueData dialogue, CancellationToken cancellationToken = default)
    {
        if (dialogue == null) return Task.FromResult(false);
        return ShowLinesAsync(dialogue.Lines, cancellationToken);
    }

    /// <summary>直接以一组台词开启本次会话，适合运行时拼接的剧情文本。</summary>
    public Task<bool> ShowLinesAsync(IEnumerable<DialogueLine> lines, CancellationToken cancellationToken = default)
    {
        List<DialogueLine> copy = CloneLines(lines);
        return ShowLinesInternalAsync(copy, cancellationToken);
    }

    /// <summary>直接以一条文本开启本次会话，调用方无需先创建 DialogueData 资源。</summary>
    public Task<bool> ShowTextAsync(string text, string speaker = "", CancellationToken cancellationToken = default) =>
        ShowLinesAsync([new DialogueLine { Speaker = speaker ?? "", Text = text ?? "" }], cancellationToken);

    /// <summary>
    /// 将指定文本替换为当前台词。只能更新活动会话；返回 false 表示没有可更新的当前台词。
    /// </summary>
    public bool SetCurrentText(string text, string? speaker = null)
    {
        if (!IsActive || _index < 0 || _index >= _lines.Count) return false;
        DialogueLine line = _lines[_index];
        line.Text = text ?? "";
        if (speaker != null) line.Speaker = speaker;
        RenderLine();
        return true;
    }

    /// <summary>替换活动会话的全部剩余内容，并从当前索引继续；不会结束已经开始的输入占用。</summary>
    public bool ReplaceCurrentLines(IEnumerable<DialogueLine> lines)
    {
        if (!IsActive) return false;
        List<DialogueLine> replacement = CloneLines(lines);
        if (replacement.Count == 0)
        {
            _completion?.TrySetResult(true);
            return true;
        }

        _lines.Clear();
        _lines.AddRange(replacement);
        _index = Math.Clamp(_index, 0, _lines.Count - 1);
        RenderLine();
        return true;
    }

    /// <summary>向活动会话末尾追加一条台词；适合异步加载或条件分支追加内容。</summary>
    public bool AppendLine(DialogueLine line)
    {
        if (!IsActive || line == null) return false;
        _lines.Add(CloneLine(line));
        return true;
    }

    /// <summary>推进一条；超出最后一条时完成任务，重复调用用 TrySetResult 安全忽略。</summary>
    public void Advance()
    {
        if (!IsActive) return;
        _index++;
        if (_index >= _lines.Count) _completion!.TrySetResult(true);
        else RenderLine();
    }

    /// <summary>面板显示期间消费单次 F 输入，防止同一次按键传给世界交互。</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || @event.IsEcho() || !@event.IsActionPressed("interact")) return;
        GetViewport().SetInputAsHandled();
        Advance();
    }

    private async Task<bool> ShowLinesInternalAsync(IReadOnlyList<DialogueLine> lines, CancellationToken cancellationToken)
    {
        if (lines.Count == 0 || !_state.TryAcquire(GameplayMode.Dialogue, out IDisposable? lease)) return false;
        using (lease)
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            _lines.Clear();
            _lines.AddRange(lines);
            _index = 0;
            _completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _treePauseApplied = false;
            _treeWasPaused = false;
            ApplyPausePolicy();
            RenderLine();
            Show();
            _advance.GrabFocus();
            try { return await _completion.Task.WaitAsync(linked.Token); }
            finally
            {
                Hide();
                _advance.ReleaseFocus();
                RestorePausePolicy();
                _lines.Clear();
                _completion = null;
            }
        }
    }

    private void ApplyPausePolicy()
    {
        if (PausePolicy != DialoguePausePolicy.SceneTree) return;
        SceneTree tree = GetTree();
        _treeWasPaused = tree.Paused;
        tree.Paused = true;
        _treePauseApplied = true;
    }

    private void RestorePausePolicy()
    {
        if (!_treePauseApplied) return;
        GetTree().Paused = _treeWasPaused;
        _treePauseApplied = false;
    }

    private void RenderLine()
    {
        if (_lines.Count == 0 || _index < 0 || _index >= _lines.Count) return;
        DialogueLine line = _lines[_index];
        _speaker.Text = line.Speaker;
        _text.Text = line.Text;
        _advance.Text = "";
    }

    private static List<DialogueLine> CloneLines(IEnumerable<DialogueLine> lines) =>
        lines?.Where(line => line != null).Select(CloneLine).ToList() ?? [];

    private static DialogueLine CloneLine(DialogueLine line) =>
        new() { Speaker = line.Speaker ?? "", Text = line.Text ?? "" };
}
