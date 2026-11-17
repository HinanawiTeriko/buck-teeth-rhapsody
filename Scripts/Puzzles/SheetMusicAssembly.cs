using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Puzzles;

/// <summary>点击五张碎片放到预置标记；本局保留进度，拼好后切换正面特写并播放对白。</summary>
public partial class SheetMusicAssembly : PuzzleBase
{
    public const string AssembledFlag = "story.sheet_music.assembled";
    public const string CompletionReadFlag = "story.sheet_music.assembly_dialogue_read";
    public const string PieceFlagPrefix = "story.sheet_music.piece_placed.";
    private const int PieceCount = 5;

    /// <summary>拼图界面参考图的源画布尺寸；外围碎片与乐谱架在同一画布上等比缩放。</summary>
    [Export] public Vector2 CanvasSize { get; set; } = new(1095, 789);
    /// <summary>拼好后展示的完整乐谱；使用 AtlasTexture 裁去源图透明边距，不改动源文件。</summary>
    [Export] public Texture2D CompletedArtwork { get; set; } = null!;
    /// <summary>首次拼好时播放的主角对白；资源正文和情绪独立配置。</summary>
    [Export] public DialogueData CompletionDialogue { get; set; } = null!;

    private readonly CancellationTokenSource _session = new();
    private Button[] _fragments = [];
    private Control[] _placed = [];
    private Control _frame = null!;
    private Control _assemblyView = null!;
    private Control _completedView = null!;
    private Node2D _stage = null!;
    private TextureRect _completed = null!;
    private Task _dialogue = Task.CompletedTask;
    private bool _assembled;
    private bool _closing;

    public override void _Ready()
    {
        _assemblyView = GetNode<Control>("AssemblyView");
        _completedView = GetNode<Control>("CompletedView");
        _frame = _assemblyView.GetNode<Control>("Frame");
        _stage = _frame.GetNode<Node2D>("Stage");
        _completed = _completedView.GetNode<TextureRect>("Artwork");
        _completed.Texture = CompletedArtwork;
        _fragments = Enumerable.Range(1, PieceCount).Select(i => _stage.GetNode<Button>($"Fragments/Fragment{i}")).ToArray();
        _placed = Enumerable.Range(1, PieceCount).Select(i => _stage.GetNode<Control>($"PlacedScore/Marker{i}/Piece")).ToArray();
        for (int i = 0; i < PieceCount; i++)
        {
            int index = i;
            _fragments[i].Pressed += () => Place(index);
        }
        _frame.Resized += LayoutBoard;
        GetNode<Button>("Close").Pressed += Cancel;
        LayoutBoard();
    }

    public override void Begin(InteractionContext context)
    {
        base.Begin(context);
        _assemblyView.Show();
        _completedView.Hide();
        for (int i = 0; i < PieceCount; i++)
        {
            bool placed = context.State.HasFlag(PieceFlagPrefix + (i + 1));
            _fragments[i].Visible = !placed;
            _placed[i].Visible = placed;
        }
        _assembled = context.State.HasFlag(AssembledFlag);
        if (_assembled) ShowCompleted();
    }

    private void LayoutBoard()
    {
        float scale = Mathf.Min(_frame.Size.X / CanvasSize.X, _frame.Size.Y / CanvasSize.Y);
        _stage.Scale = Vector2.One * scale;
        _stage.Position = (_frame.Size - CanvasSize * scale) / 2;
    }

    private void Place(int index)
    {
        if (!IsRunning || _closing || _assembled || !_fragments[index].Visible) return;
        _fragments[index].Hide();
        _placed[index].Show();
        Context.State.SetFlag(PieceFlagPrefix + (index + 1));
        if (_placed.All(piece => piece.Visible))
        {
            _assembled = true;
            Context.State.SetFlag(AssembledFlag);
            ShowCompleted();
        }
    }

    private void ShowCompleted()
    {
        _assemblyView.Hide();
        _completedView.Show();
        if (!Context.State.HasFlag(CompletionReadFlag)) _dialogue = PresentCompletion();
    }

    private async Task PresentCompletion()
    {
        try
        {
            if (await Context.Game.Dialogue.ShowDuringPuzzleAsync(CompletionDialogue.Lines[0], _session.Token))
                Context.State.SetFlag(CompletionReadFlag);
        }
        catch (OperationCanceledException) when (_session.IsCancellationRequested) { }
    }

    public override void Cancel() => _ = CloseAsync();

    private async Task CloseAsync()
    {
        if (!IsRunning || _closing) return;
        _closing = true;
        _session.Cancel();
        await _dialogue;
        if (!IsInsideTree()) return;
        if (_assembled) CompleteSolved();
        else base.Cancel();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!IsRunning || !_assembled || !_dialogue.IsCompleted || input.IsEcho() || !input.IsActionPressed("interact")) return;
        GetViewport().SetInputAsHandled();
        Cancel();
    }

    public override void _ExitTree()
    {
        _session.Cancel();
        _session.Dispose();
    }
}
