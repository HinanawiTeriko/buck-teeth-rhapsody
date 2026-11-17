using Godot;
using Nago.Contracts;

namespace Nago.Puzzles;

/// <summary>将四个音符拖到四拍的线或线间；谱位自上而下为 1–9，排列正确后立即交还宿主。</summary>
public partial class StaffNotePuzzle : PuzzleBase
{
    /// <summary>四拍从左至右对应的谱位。最上方线为 1，线间为 2，第二条线为 3，依次到第五条线的 9。</summary>
    [Export] public string Combination { get; set; } = "7985";
    /// <summary>预置谱面与外围音符使用的设计画布；整个舞台在窗口变化时统一等比缩放。</summary>
    [Export] public Vector2 CanvasSize { get; set; } = new(2840, 1620);
    /// <summary>源画布中音符头的点击半径；只缩放整个舞台，保持实际音符与拖放锚点一致。</summary>
    [Export(PropertyHint.Range, "1,200,1,or_greater")] public float NoteGrabRadius { get; set; } = 68;

    private Control _frame = null!;
    private Control _staff = null!;
    private Node2D _stage = null!;
    private Node2D[] _notes = [];
    private Vector2[] _homes = [];
    private readonly int[] _beats = [-1, -1, -1, -1];
    private readonly int[] _digits = new int[4];
    private int _dragging = -1;
    private Vector2 _grabOffset;

    /// <summary>当前四拍的谱位；未放音符的拍以“-”表示。音符彼此相同，其身份不影响答案。</summary>
    public string PlacedDigits => string.Concat(Enumerable.Range(0, 4).Select(beat =>
    {
        int note = Array.IndexOf(_beats, beat);
        return note < 0 ? "-" : _digits[note].ToString();
    }));

    public override void _Ready()
    {
        _frame = GetNode<Control>("Frame");
        _stage = _frame.GetNode<Node2D>("Stage");
        _staff = _stage.GetNode<Control>("Staff");
        _notes = Enumerable.Range(1, 4).Select(i => _stage.GetNode<Node2D>($"Notes/Note{i}")).ToArray();
        _homes = _notes.Select(note => note.Position).ToArray();
        _frame.Resized += LayoutStage;
        GetNode<Button>("Close").Pressed += Cancel;
        LayoutStage();
    }

    public override void Begin(InteractionContext context)
    {
        if (Combination.Length != 4 || Combination.Any(digit => digit < '1' || digit > '9'))
            throw new InvalidOperationException("Staff note Combination must contain four positions from 1 to 9.");
        base.Begin(context);
        Array.Fill(_beats, -1);
        Array.Clear(_digits);
        _dragging = -1;
        for (int i = 0; i < _notes.Length; i++) RestoreNote(i);
    }

    private void LayoutStage()
    {
        float scale = Mathf.Min(_frame.Size.X / CanvasSize.X, _frame.Size.Y / CanvasSize.Y);
        _stage.Scale = Vector2.One * scale;
        _stage.Position = (_frame.Size - CanvasSize * scale) / 2;
    }

    public override void _Input(InputEvent input)
    {
        if (!IsRunning) return;
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
        {
            // MouseEvent 坐标属于视口画布；舞台变换包含窗口缩放，不能直接当作设计画布坐标。
            Vector2 point = _stage.GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position;
            if (mouse.Pressed)
            {
                for (int i = _notes.Length - 1; i >= 0; i--)
                    if (_notes[i].Position.DistanceSquaredTo(point) <= NoteGrabRadius * NoteGrabRadius)
                    {
                        _dragging = i;
                        _grabOffset = _notes[i].Position - point;
                        _notes[i].ZIndex = 3;
                        GetViewport().SetInputAsHandled();
                        break;
                    }
            }
            else if (_dragging >= 0)
            {
                int note = _dragging;
                _dragging = -1;
                _notes[note].Position = point + _grabOffset;
                // 正确落下会同步结束宿主并移除此节点，所以必须先消费输入，再提交可能结束会话的结果。
                GetViewport().SetInputAsHandled();
                Drop(note);
            }
        }
        else if (input is InputEventMouseMotion motion && _dragging >= 0)
        {
            _notes[_dragging].Position = _stage.GetGlobalTransformWithCanvas().AffineInverse() * motion.Position + _grabOffset;
            GetViewport().SetInputAsHandled();
        }
    }

    private void Drop(int note)
    {
        Vector2 point = _notes[note].Position - _staff.Position;
        float step = _staff.Size.Y / 8;
        // 谱线和谱线之间都有效；上下留半个谱位的吸附范围，谱面以外放下则回到此前位置。
        if (point.X < 0 || point.X >= _staff.Size.X || point.Y < -step / 2 || point.Y > _staff.Size.Y + step / 2)
        {
            RestoreNote(note);
            return;
        }

        int beat = Mathf.Clamp((int)(point.X / (_staff.Size.X / 4)), 0, 3);
        int digit = Mathf.Clamp(Mathf.RoundToInt(point.Y / step) + 1, 1, 9);
        int occupant = Array.IndexOf(_beats, beat);
        if (occupant >= 0 && occupant != note)
        {
            // 从谱面调换时把被占音符交换回原拍；从外围拖入时把被占音符送回它的外围初始位置。
            _beats[occupant] = _beats[note];
            _digits[occupant] = _digits[note];
            RestoreNote(occupant);
        }
        _beats[note] = beat;
        _digits[note] = digit;
        RestoreNote(note);
        if (PlacedDigits == Combination) CompleteSolved();
    }

    private void RestoreNote(int note)
    {
        _notes[note].Position = _beats[note] < 0 ? _homes[note] : _staff.Position +
            new Vector2((_beats[note] + .5f) * _staff.Size.X / 4, (_digits[note] - 1) * _staff.Size.Y / 8);
        _notes[note].ZIndex = 2;
    }

    public override void Cancel()
    {
        _dragging = -1;
        base.Cancel();
    }
}
