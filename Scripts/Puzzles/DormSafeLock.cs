using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Inventory;

namespace Nago.Puzzles;

/// <summary>101 保险柜拨轮、逐件特写和信件阅读；会话内记住解锁及奖励，取消后可继续查看。</summary>
public partial class DormSafeLock : PuzzleBase
{
    public const string OpenedFlag = "story.dorm_101.safe_opened";
    public const string LetterReadFlag = "story.dorm_101.letter_read";
    public const string RecordAwardedFlag = "story.dorm_101.record_awarded";
    public const string LetterAwardedFlag = "story.dorm_101.letter_awarded";
    public const string RecordShownFlag = "story.dorm_101.record_shown";
    public const string LetterShownFlag = "story.dorm_101.letter_shown";

    /// <summary>按四道划痕的长边数量得到的四位密码；当前已确认 1131。</summary>
    [Export] public string Combination { get; set; } = "1131";
    /// <summary>首次打开后展示并领取的唱片。</summary>
    [Export] public ItemDefinition Record { get; set; } = null!;
    /// <summary>首次打开后展示并领取的学姐信件。</summary>
    [Export] public ItemDefinition Letter { get; set; } = null!;
    /// <summary>信件全文资源；独立滚动页不使用人物立绘。</summary>
    [Export] public DialogueData LetterText { get; set; } = null!;

    private readonly int[] _digits = [1, 1, 1, 1];
    private Control _lock = null!;
    private Control _contents = null!;
    private Control _item = null!;
    private Control _letter = null!;
    private Label[] _labels = [];
    private Label _error = null!;
    private ScrollContainer _scroll = null!;
    private Button _read = null!;
    private TextureRect _art = null!;
    private Label _title = null!;
    private int _cursor;
    private bool _showingRecord;
    private bool _initialPresentation;

    public override void _Ready()
    {
        _lock = GetNode<Control>("LockView");
        _contents = GetNode<Control>("ContentsView");
        _item = GetNode<Control>("ItemView");
        _letter = GetNode<Control>("LetterView");
        _error = _lock.GetNode<Label>("Panel/Error");
        _labels = Enumerable.Range(1, 4).Select(i => _lock.GetNode<Label>($"Panel/Wheels/Wheel{i}/Digit")).ToArray();
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            _lock.GetNode<Button>($"Panel/Wheels/Wheel{i + 1}/Up").Pressed += () => Adjust(index, 1);
            _lock.GetNode<Button>($"Panel/Wheels/Wheel{i + 1}/Down").Pressed += () => Adjust(index, -1);
        }
        _lock.GetNode<Button>("Panel/Confirm").Pressed += Submit;
        _contents.GetNode<Button>("Record").Pressed += () => ShowItem(true, false);
        _contents.GetNode<Button>("Letter").Pressed += ShowLetter;
        _art = _item.GetNode<TextureRect>("Artwork");
        _title = _item.GetNode<Label>("Title");
        _item.GetNode<Button>("Continue").Pressed += ContinueItem;
        _scroll = _letter.GetNode<ScrollContainer>("Paper/Scroll");
        _read = _letter.GetNode<Button>("Read");
        _read.Pressed += ReadLetter;
        GetNode<Button>("Close").Pressed += Cancel;
        RenderDigits();
    }

    public override void Begin(InteractionContext context)
    {
        base.Begin(context);
        _letter.GetNode<RichTextLabel>("Paper/Scroll/Text").Text = string.Join("\n\n", LetterText.Lines.Select(line => line.Text));
        if (!context.State.HasFlag(OpenedFlag)) ShowOnly(_lock);
        else if (!context.State.HasFlag(RecordShownFlag)) ShowItem(true, true);
        else if (!context.State.HasFlag(LetterShownFlag)) ShowItem(false, true);
        else if (!context.State.HasFlag(LetterReadFlag)) ShowLetter();
        else ShowOnly(_contents);
    }

    public override void _Process(double delta)
    {
        if (!IsRunning || !_letter.Visible) return;
        VScrollBar bar = _scroll.GetVScrollBar();
        _read.Disabled = bar.Value + bar.Page < bar.MaxValue - 2;
    }

    private void ShowOnly(Control target)
    {
        foreach (Control view in new[] { _lock, _contents, _item, _letter }) view.Visible = view == target;
    }

    private void Adjust(int index, int change)
    {
        if (!IsRunning || !_lock.Visible) return;
        _cursor = index;
        _digits[index] = Mathf.PosMod(_digits[index] + change, 10);
        _error.Text = "";
        RenderDigits();
    }

    private void RenderDigits()
    {
        for (int i = 0; i < _labels.Length; i++)
        {
            _labels[i].Text = _digits[i].ToString();
            _labels[i].SelfModulate = i == _cursor ? new Color(1, .82f, .46f) : Colors.White;
        }
    }

    private void Submit()
    {
        if (!IsRunning || !_lock.Visible) return;
        if (string.Concat(_digits) != Combination)
        {
            _error.Text = "密码不正确";
            return;
        }
        Context.State.SetFlag(OpenedFlag);
        ShowItem(true, true);
    }

    private void ShowItem(bool record, bool firstPresentation)
    {
        if (!IsRunning) return;
        ItemDefinition item = record ? Record : Letter;
        string awarded = record ? RecordAwardedFlag : LetterAwardedFlag;
        if (!Context.State.HasFlag(awarded))
        {
            if (!Context.Inventory.TryAdd(item)) throw new InvalidOperationException("The safe reward must have a valid item definition.");
            // Set before another UI can begin, so cancelling this close-up never duplicates its reward.
            Context.State.SetFlag(awarded);
        }
        _showingRecord = record;
        _initialPresentation = firstPresentation;
        _art.Texture = item.CloseUpArtwork ?? item.Icon;
        _title.Text = item.DisplayName;
        ShowOnly(_item);
    }

    private void ContinueItem()
    {
        if (!IsRunning || !_item.Visible) return;
        Context.State.SetFlag(_showingRecord ? RecordShownFlag : LetterShownFlag);
        if (!_initialPresentation) ShowOnly(_contents);
        else if (_showingRecord) ShowItem(false, true);
        else ShowLetter();
    }

    private void ShowLetter()
    {
        if (!IsRunning) return;
        ShowOnly(_letter);
        _scroll.ScrollVertical = 0;
        _read.Disabled = true;
    }

    private void ReadLetter()
    {
        if (!IsRunning || !_letter.Visible || _read.Disabled) return;
        Context.State.SetFlag(LetterReadFlag);
        ShowOnly(_contents);
    }

    public override void Cancel()
    {
        if (IsRunning && Context.State.HasFlag(OpenedFlag)) CompleteSolved();
        else base.Cancel();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!IsRunning || input.IsEcho()) return;
        if (input.IsActionPressed("interact"))
        {
            if (_lock.Visible) Submit();
            else if (_item.Visible) ContinueItem();
            else if (_letter.Visible && !_read.Disabled) ReadLetter();
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!_lock.Visible || input is not InputEventKey { Pressed: true } key) return;
        Key direction = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
        switch (direction)
        {
            case Key.Left: _cursor = Mathf.PosMod(_cursor - 1, 4); RenderDigits(); break;
            case Key.Right: _cursor = (_cursor + 1) % 4; RenderDigits(); break;
            case Key.Up: Adjust(_cursor, 1); break;
            case Key.Down: Adjust(_cursor, -1); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }
}
