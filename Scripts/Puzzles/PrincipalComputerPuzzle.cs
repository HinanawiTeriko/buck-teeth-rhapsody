using Godot;
using Nago.Contracts;

namespace Nago.Puzzles;

/// <summary>输入音乐室音名对应的四字母密码，读完来信后完成本次谜题。</summary>
public partial class PrincipalComputerPuzzle : PuzzleBase
{
    private Control _login = null!;
    private Control _mail = null!;
    private LineEdit _input = null!;
    private Label _feedback = null!;
    private Button _read = null!;
    private string _answer = "";

    public override void _Ready()
    {
        _login = GetNode<Control>("Login");
        _mail = GetNode<Control>("Mail");
        _input = _login.GetNode<LineEdit>("Password");
        _feedback = _login.GetNode<Label>("Feedback");
        _read = _mail.GetNode<Button>("Read");
        _login.GetNode<Button>("Submit").Pressed += CheckPassword;
        _input.TextSubmitted += _ => CheckPassword();
        _read.Pressed += CompleteSolved;
    }

    public override void Begin(InteractionContext context)
    {
        base.Begin(context);
        _answer = context.Game.World.Areas["room_205"].GetNode<MusicRoomPuzzle>("Piano").ComputerPassword;
        _input.GrabFocus();
    }

    private void CheckPassword()
    {
        if (!IsRunning || !_login.Visible) return;
        if (!string.Equals(_input.Text, _answer, StringComparison.OrdinalIgnoreCase))
        {
            _input.Clear();
            _feedback.Text = "密码错误，请重试";
            _input.GrabFocus();
            return;
        }

        _login.Hide();
        _mail.Show();
        _read.GrabFocus();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!IsRunning || !_mail.Visible || input.IsEcho() || !input.IsActionPressed("interact")) return;
        GetViewport().SetInputAsHandled();
        CompleteSolved();
    }
}
