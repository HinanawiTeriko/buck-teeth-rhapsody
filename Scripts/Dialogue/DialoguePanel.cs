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

    private const string DefaultSpeaker = "吴明视";

    private GameState _state = null!;
    private TextureRect? _backdrop;
    private Texture2D? _defaultBackground;
    private Texture2D? _backgroundTexture;
    private Label _speaker = null!;
    private DialoguePortrait _portrait = null!;
    private RichTextLabel _text = null!;
    private Button _advance = null!;
    private Control _choices = null!;
    private Button _yes = null!;
    private Button _no = null!;
    private bool _hasChoices;
    private readonly List<DialogueLine> _lines = [];
    private int _index;
    private int _characterCount;
    private double _letterProgress;
    private TaskCompletionSource<bool?>? _completion;
    private bool _treePauseApplied;
    private bool _treeWasPaused;

    /// <summary>默认暂停场景树；可在 Inspector 或调用方切换以支持特殊追击和演出场景。</summary>
    [Export] public DialoguePausePolicy PausePolicy { get; set; } = DialoguePausePolicy.SceneTree;
    /// <summary>每秒显示的字符数。</summary>
    [Export(PropertyHint.Range, "1,120,1,or_greater")] public float CharactersPerSecond { get; set; } = 30f;
    /// <summary>覆盖对话框背景贴图；留空时使用 DialogueBox 场景中的默认背景。</summary>
    [Export]
    public Texture2D? BackgroundTexture
    {
        get => _backgroundTexture;
        set
        {
            _backgroundTexture = value;
            if (_backdrop != null) _backdrop.Texture = value ?? _defaultBackground;
        }
    }

    /// <summary>是否有正在等待玩家推进的会话。</summary>
    public bool IsActive => _completion != null;
    /// <summary>当前台词索引；没有会话时为 -1。</summary>
    public int CurrentLineIndex => IsActive ? _index : -1;
    /// <summary>当前会话的只读台词数量，供外部 UI 或测试读取。</summary>
    public int CurrentLineCount => IsActive ? _lines.Count : 0;

    /// <summary>缓存预置控件和按钮事件；对话框固定节点由独立 DialogueBox.tscn 提供。</summary>
    public override void _Ready()
    {
        _backdrop = GetNode<TextureRect>("DialogueBox/Backdrop");
        _defaultBackground = _backdrop.Texture;
        _backdrop.Texture = BackgroundTexture ?? _defaultBackground;
        _portrait = GetNode<DialoguePortrait>("DialogueBox/Portrait");
        _speaker = GetNode<Label>("DialogueBox/Panel/Margin/Lines/Speaker");
        _text = GetNode<RichTextLabel>("DialogueBox/Panel/Margin/Lines/Text");
        _text.VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping;
        _advance = GetNode<Button>("DialogueBox/Panel/Margin/Lines/Advance");
        _advance.Pressed += RevealOrAdvance;
        _choices = GetNode<Control>("DialogueBox/Panel/Margin/Lines/Choices");
        _yes = _choices.GetNode<Button>("Yes");
        _no = _choices.GetNode<Button>("No");
        _yes.Pressed += () => _completion?.TrySetResult(true);
        _no.Pressed += () => _completion?.TrySetResult(false);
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

    /// <summary>在导演持有演出输入时借用面板，关闭后继续当前演出。</summary>
    internal Task<bool> ShowDuringCutsceneAsync(DialogueData dialogue, CancellationToken cancellationToken) =>
        ShowLinesInternalAsync(CloneLines(dialogue.Lines), cancellationToken, GameplayMode.Cutscene);

    /// <summary>谜题持有输入时在谜题画面上方显示一句对白。</summary>
    internal Task<bool> ShowDuringPuzzleAsync(string text, CancellationToken cancellationToken) =>
        ShowDuringPuzzleAsync(new DialogueLine { Text = text }, cancellationToken);

    internal Task<bool> ShowDuringPuzzleAsync(DialogueLine line, CancellationToken cancellationToken) =>
        ShowLinesInternalAsync([CloneLine(line)], cancellationToken, GameplayMode.Puzzle);

    internal Task<bool?> ShowOverItemAsync(DialogueData dialogue, CancellationToken cancellationToken) =>
        ShowSessionAsync(CloneLines(dialogue.Lines), cancellationToken, GameplayMode.ItemCloseUp);

    /// <summary>在道具特写上展示对白，最后一句读完后等待选择。</summary>
    internal Task<bool?> ShowChoiceOverItemAsync(IEnumerable<DialogueLine> lines, string yesText, string noText,
        CancellationToken cancellationToken) =>
        ShowSessionAsync(CloneLines(lines), cancellationToken, GameplayMode.ItemCloseUp, (yesText, noText));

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

    /// <summary>替换当前台词及完整情绪等元数据，适用于在同一面板内切换调查对象。</summary>
    public bool SetCurrentLine(DialogueLine line)
    {
        if (!IsActive || _index < 0 || _index >= _lines.Count) return false;
        _lines[_index] = CloneLine(line);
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

    /// <summary>由脚本直接推进到下一条；最后一条后完成对话。</summary>
    public void Advance()
    {
        if (_completion is not { Task.IsCompleted: false }) return;
        if (_index + 1 < _lines.Count)
        {
            _index++;
            RenderLine();
        }
        else if (_hasChoices)
            RevealWholeLine();
        else
            _completion.TrySetResult(true);
    }

    public override void _Process(double delta)
    {
        if (!IsActive || _text.VisibleCharacters < 0) return;
        _letterProgress += delta * Mathf.Max(1f, CharactersPerSecond);
        if (_letterProgress >= _characterCount)
            RevealWholeLine();
        else
            _text.VisibleCharacters = (int)_letterProgress;
    }

    private void RevealWholeLine()
    {
        _text.VisibleCharacters = -1;
        if (!_hasChoices || _index + 1 != _lines.Count || _choices.Visible) return;
        _advance.Hide();
        _choices.Show();
        if (IsVisibleInTree()) _no.GrabFocus();
    }

    private void RevealOrAdvance()
    {
        if (!IsActive || _choices.Visible) return;
        if (_text.VisibleCharacters >= 0)
            RevealWholeLine();
        else
            Advance();
    }

    /// <summary>面板显示期间消费单次 F 输入，防止同一次按键传给世界交互。</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || @event.IsEcho()) return;
        if (_hasChoices && @event.IsActionPressed("cancel"))
        {
            GetViewport().SetInputAsHandled();
            _completion?.TrySetResult(null);
        }
        else if (@event.IsActionPressed("interact"))
        {
            GetViewport().SetInputAsHandled();
            if (!_choices.Visible)
                RevealOrAdvance();
            else if (_yes.HasFocus() || _no.HasFocus())
                _completion?.TrySetResult(_yes.HasFocus());
        }
    }

    private async Task<bool> ShowLinesInternalAsync(IReadOnlyList<DialogueLine> lines, CancellationToken cancellationToken,
        GameplayMode? owner = null) =>
        await ShowSessionAsync(lines, cancellationToken, owner) == true;

    private async Task<bool?> ShowSessionAsync(IReadOnlyList<DialogueLine> lines, CancellationToken cancellationToken,
        GameplayMode? owner, (string Yes, string No)? choices = null)
    {
        if (lines.Count == 0 || IsActive) return null;
        IDisposable? lease = null;
        if (owner is { } mode ? _state.Mode != mode
            : !_state.TryAcquire(GameplayMode.Dialogue, out lease)) return null;
        using (lease)
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            _lines.Clear();
            _lines.AddRange(lines);
            _index = 0;
            _completion = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _hasChoices = choices.HasValue;
            if (choices is { } labels)
            {
                _yes.Text = labels.Yes;
                _no.Text = labels.No;
            }
            _treePauseApplied = false;
            _treeWasPaused = false;
            if (owner == null) ApplyPausePolicy();
            RenderLine();
            Show();
            if (_choices.Visible) _no.GrabFocus();
            else _advance.GrabFocus();
            try { return await _completion.Task.WaitAsync(linked.Token); }
            finally
            {
                Hide();
                _portrait.Clear();
                _choices.Hide();
                if (_advance.IsInsideTree()) _advance.ReleaseFocus();
                _hasChoices = false;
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
        _portrait.ShowLine(line);
        _choices.Hide();
        _advance.Show();
        _speaker.Text = string.IsNullOrWhiteSpace(line.Speaker) ? DefaultSpeaker : line.Speaker;
        if (line.TextColor.A > 0)
            _text.AddThemeColorOverride("default_color", line.TextColor);
        else
            _text.RemoveThemeColorOverride("default_color");
        _text.BbcodeEnabled = line.UseBbcode;
        _text.Text = line.Text;
        _characterCount = _text.GetTotalCharacterCount();
        _letterProgress = 0;
        _text.VisibleCharacters = 0;
        if (_characterCount == 0) RevealWholeLine();
    }

    private static List<DialogueLine> CloneLines(IEnumerable<DialogueLine> lines) =>
        lines?.Where(line => line != null).Select(CloneLine).ToList() ?? [];

    private static DialogueLine CloneLine(DialogueLine line) =>
        new()
        {
            LineId = line.LineId,
            Emotion = line.Emotion,
            PortraitPolicy = line.PortraitPolicy,
            TextColor = line.TextColor,
            UseBbcode = line.UseBbcode,
            Speaker = line.Speaker ?? "",
            Text = line.Text ?? "",
        };
}
