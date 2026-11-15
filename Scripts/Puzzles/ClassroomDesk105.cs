using Godot;
using Nago.Contracts;
using Nago.Cutscenes;
using Nago.Dialogue;
using Nago.Interaction;

namespace Nago.Puzzles;

/// <summary>桌面留在画面中，点击便签切换共用对话框中的正文。</summary>
public partial class ClassroomDesk105 : PuzzleBase
{
    [Export] public DialogueData Captions { get; set; } = null!;
    [Export] public Texture2D CleanDesk { get; set; } = null!;
    [Export] public Texture2D EmptyDesk { get; set; } = null!;

    private readonly CancellationTokenSource _session = new();
    private TextureRect _artwork = null!;
    private Control _notes = null!;
    private Button _sheetMusic = null!;
    private Task _captionPlayback = Task.CompletedTask;
    private bool _closing;

    public override void _Ready()
    {
        _artwork = GetNode<TextureRect>("DeskFrame/Surface/Artwork");
        var controls = GetNode<Control>("DeskFrame/Surface/Hotspots");
        _notes = controls.GetNode<Control>("Notes");
        Button[] hotspots = [.. _notes.GetChildren().OfType<Button>(), controls.GetNode<Button>("Scratches")];
        if (hotspots.Length != Captions.Lines.Count)
            throw new InvalidOperationException("The desk needs one caption for each hotspot.");
        for (int i = 0; i < hotspots.Length; i++)
        {
            DialogueLine caption = Captions.Lines[i];
            hotspots[i].Pressed += () => ReadCaption(caption);
        }
        _sheetMusic = controls.GetNode<Button>("SheetMusic");
        _sheetMusic.Pressed += () =>
        {
            if (_sheetMusic.Visible) _ = CloseAsync(takeSheetMusic: true);
        };
        GetNode<Button>("Close").Pressed += Cancel;
    }

    public override void Begin(InteractionContext context)
    {
        base.Begin(context);
        bool notesRemoved = context.State.HasFlag(Classroom105Story.NotesRemovedFlag);
        bool musicTaken = context.State.HasFlag(ClassroomDeskInteractable.SheetMusicTakenFlag);
        _notes.Visible = !notesRemoved;
        _sheetMusic.Visible = notesRemoved && !musicTaken;
        if (notesRemoved) _artwork.Texture = musicTaken ? EmptyDesk : CleanDesk;
    }

    public override void _ExitTree()
    {
        _session.Cancel();
        _session.Dispose();
    }

    public override void Cancel() => _ = CloseAsync(takeSheetMusic: false);

    private async Task CloseAsync(bool takeSheetMusic)
    {
        if (!IsRunning || _closing) return;
        _closing = true;
        _session.Cancel();
        // 等便签对白释放界面，再把输入交给后续演出或拾取特写。
        await _captionPlayback;
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        if (takeSheetMusic) CompleteSolved();
        else base.Cancel();
    }

    private void ReadCaption(DialogueLine caption)
    {
        if (!IsRunning || _closing) return;
        if (_captionPlayback.IsCompleted) _captionPlayback = PlayCaptionAsync(caption);
        else Context.Game.Dialogue.SetCurrentText(caption.Text, caption.Speaker);
    }

    private async Task PlayCaptionAsync(DialogueLine caption)
    {
        CancellationToken token = _session.Token;
        try { await Context.Game.Dialogue.ShowDuringPuzzleAsync(caption, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
