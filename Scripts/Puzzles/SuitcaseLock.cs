using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Puzzles;

/// <summary>行李箱特写和四位拨轮。对白关闭前不会编辑或提交密码。</summary>
public partial class SuitcaseLock : PuzzleBase
{
    [Export] public string Combination { get; set; } = "3515";

    private readonly int[] _digits = [1, 1, 1, 1];
    private readonly CancellationTokenSource _dialogueLifetime = new();
    private Control _inputMask = null!;
    private Label _controls = null!;
    private Label[] _digitLabels = [];
    private int _cursor;
    private bool _speaking;

    public override void _Ready()
    {
        _inputMask = GetNode<Control>("InputMask");
        _controls = _inputMask.GetNode<Label>("Controls");
        _digitLabels = _inputMask.GetNode<Control>("Digits").GetChildren().OfType<Label>().ToArray();
        RenderDigits();
    }

    public override void Begin(InteractionContext context)
    {
        base.Begin(context);
        _ = IntroduceAsync();
    }

    public override void _ExitTree()
    {
        _dialogueLifetime.Cancel();
        _dialogueLifetime.Dispose();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!IsRunning || _speaking || !_inputMask.Visible || input.IsEcho()) return;
        if (input.IsActionPressed("interact"))
        {
            GetViewport().SetInputAsHandled();
            if (string.Concat(_digits) == Combination)
                CompleteSolved();
            else
                _ = SpeakAsync(new DialogueLine { Text = "（好像不对…再想想吧）", Emotion = "平和" });
            return;
        }

        if (input is not InputEventKey { Pressed: true } key) return;
        Key direction = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
        switch (direction)
        {
            case Key.Left: _cursor = Mathf.PosMod(_cursor - 1, _digits.Length); break;
            case Key.Right: _cursor = (_cursor + 1) % _digits.Length; break;
            case Key.Up: _digits[_cursor] = _digits[_cursor] % 7 + 1; break;
            case Key.Down: _digits[_cursor] = Mathf.PosMod(_digits[_cursor] - 2, 7) + 1; break;
            default: return;
        }

        GetViewport().SetInputAsHandled();
        RenderDigits();
    }

    private async Task IntroduceAsync()
    {
        if (!await SpeakAsync(new DialogueLine
            { Text = "（一个带密码锁的行李箱）", PortraitPolicy = DialogueLine.PortraitDisplay.Hidden }) || !IsRunning) return;
        _inputMask.Show();
        await SpeakAsync(new DialogueLine { Text = "（密码是什么呢）", Emotion = "平和" });
    }

    private async Task<bool> SpeakAsync(DialogueLine line)
    {
        CancellationToken cancellationToken = _dialogueLifetime.Token;
        _speaking = true;
        _controls.Hide();
        try
        {
            return await Context.Game.Dialogue.ShowDuringPuzzleAsync(line, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return false; }
        catch (Exception exception)
        {
            GD.PushError($"Suitcase dialogue failed: {exception}");
            return false;
        }
        finally
        {
            _speaking = false;
            if (IsRunning && _inputMask.Visible) _controls.Show();
        }
    }

    private void RenderDigits()
    {
        for (int i = 0; i < _digitLabels.Length; i++)
        {
            _digitLabels[i].Text = _digits[i].ToString();
            _digitLabels[i].SelfModulate = i == _cursor ? new Color(1f, 0.82f, 0.46f) : Colors.White;
        }
    }
}
