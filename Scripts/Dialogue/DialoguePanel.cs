using Godot;
using Nago.Contracts;
using Nago.Core;

namespace Nago.Dialogue;

/// <summary>
/// 场景中预置的线性对话面板，通过 F 或继续按钮推进台词。
/// ShowAsync 将玩家阅读过程转换为可等待的 Task，并在完成或取消后隐藏固定面板。
/// </summary>
public partial class DialoguePanel : Control, IDialogueService
{
    private GameState _state = null!;
    private Label _speaker = null!;
    private RichTextLabel _text = null!;
    private Button _advance = null!;
    private DialogueData? _dialogue;
    private int _index;
    // 由 Advance 完成任务；外部取消由 WaitAsync 处理，不伪装成“已读完”。
    private TaskCompletionSource<bool>? _completion;

    /// <summary>缓存预置控件并绑定按钮事件；探索时面板默认隐藏。</summary>
    public override void _Ready()
    {
        _speaker = GetNode<Label>("Panel/Margin/Lines/Speaker");
        _text = GetNode<RichTextLabel>("Panel/Margin/Lines/Text");
        _advance = GetNode<Button>("Panel/Margin/Lines/Advance");
        _advance.Pressed += Advance;
        Hide();
    }

    /// <summary>注入输入模式与游戏生命周期，由 GameRoot 在开始探索前调用。</summary>
    public void Bind(GameState state) => _state = state;

    /// <summary>
    /// 播放一段对话并等待全部台词完成。返回 false 表示配置为空或其他流程已占用输入。
    /// 取消或异常向上传播；finally 清理面板状态，using 归还对话输入占用。
    /// </summary>
    public async Task<bool> ShowAsync(DialogueData dialogue, CancellationToken cancellationToken = default)
    {
        if (dialogue == null || dialogue.Lines.Count == 0
            || !_state.TryAcquire(GameplayMode.Dialogue, out IDisposable? lease)) return false;
        using (lease)
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            _dialogue = dialogue;
            _index = 0;
            // 每次播放创建独立完成源，上一段对话的结果不会被复用。
            _completion = new TaskCompletionSource<bool>();
            RenderLine();
            Show();
            _advance.GrabFocus();
            try { return await _completion.Task.WaitAsync(linked.Token); }
            finally
            {
                // 释放键盘焦点，避免隐藏按钮继续处理后续界面操作。
                Hide();
                _advance.ReleaseFocus();
                _dialogue = null;
                _completion = null;
            }
        }
    }

    /// <summary>推进一条；超出最后一条时完成任务，重复按下用 TrySetResult 安全忽略。</summary>
    public void Advance()
    {
        if (_dialogue == null || _completion == null) return;
        _index++;
        if (_index >= _dialogue.Lines.Count) _completion.TrySetResult(true);
        else RenderLine();
    }

    /// <summary>面板显示期间消费单次 F 输入，防止同一次按键传给世界交互。</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Visible || @event.IsEcho() || !@event.IsActionPressed("interact")) return;
        GetViewport().SetInputAsHandled();
        Advance();
    }

    /// <summary>将当前资源台词写到已有控件；保留空按钮文案，不恢复原型说明文字。</summary>
    private void RenderLine()
    {
        DialogueLine line = _dialogue!.Lines[_index];
        _speaker.Text = line.Speaker;
        _text.Text = line.Text;
        _advance.Text = "";
    }
}
