using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Cutscenes;

/// <summary>音乐和敲门声随探索继续，砸门和开锁时接管操作。</summary>
public partial class PrincipalDoorCutscene : CutsceneBase
{
    [Export] public DialogueData Who { get; set; } = null!;
    [Export] public DialogueData Startled { get; set; } = null!;
    [Export] public AudioStream? KnockSound { get; set; }
    [Export] public AudioStream? SlamSound { get; set; }
    [Export] public AudioStream? UnlatchSound { get; set; }
    [Export(PropertyHint.Range, "0,15,0.05")] public float SpeechDelaySeconds { get; set; } = 4f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float SilenceSeconds { get; set; } = 0.65f;

    private AudioStreamPlayer _music = null!;
    private AudioStreamPlayer _door = null!;
    private CanvasLayer _caption = null!;
    private TextureRect _captionBackdrop = null!;
    private Texture2D _captionDefaultTexture = null!;
    private Label _captionSpeaker = null!;
    private RichTextLabel _captionText = null!;
    private double _untilKnock;

    public override void _Ready()
    {
        _music = GetNode<AudioStreamPlayer>("Music");
        _door = GetNode<AudioStreamPlayer>("DoorSound");
        _caption = GetNode<CanvasLayer>("AmbientDialogue");
        var box = _caption.GetNode<Control>("DialogueBox");
        box.MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Disabled;
        _captionBackdrop = box.GetNode<TextureRect>("Backdrop");
        _captionDefaultTexture = _captionBackdrop.Texture;
        _captionBackdrop.Modulate = new Color(1f, 1f, 1f, 0.55f);
        var lines = box.GetNode<Control>("Panel/Margin/Lines");
        _captionSpeaker = lines.GetNode<Label>("Speaker");
        _captionText = lines.GetNode<RichTextLabel>("Text");
        _captionText.VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping;
        lines.GetNode<Button>("Advance").Hide();
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        if (!_music.Playing || KnockSound == null) return;
        _untilKnock -= delta;
        if (_untilKnock > 0) return;
        double musicLength = _music.Stream.GetLength();
        float progress = musicLength > 0 ? Mathf.Clamp((float)(_music.GetPlaybackPosition() / musicLength), 0f, 1f) : 0f;
        _untilKnock = Mathf.Lerp(2.1f, 0.27f, progress);
        _door.Stream = KnockSound;
        _door.Play();
    }

    internal async Task PlayMusicAsync(InteractionContext context, CancellationToken token)
    {
        _untilKnock = 0.7;
        SetProcess(true);
        try
        {
            Task music = PlayToEndAsync(_music, _music.Stream, token);
            await Task.WhenAny(music, Task.Delay(TimeSpan.FromSeconds(SpeechDelaySeconds), token));
            await WaitForExplorationAsync(context, token);
            await ShowWhoAsync(context, token);
            await music;
            await WaitForExplorationAsync(context, token);
        }
        finally
        {
            SetProcess(false);
            _music.Stop();
            _door.Stop();
        }
    }

    private async Task WaitForExplorationAsync(InteractionContext context, CancellationToken token)
    {
        while (!context.State.CanExplore || context.Game.Interactions.IsExecuting)
        {
            token.ThrowIfCancellationRequested();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        token.ThrowIfCancellationRequested();
    }

    private async Task ShowWhoAsync(InteractionContext context, CancellationToken token)
    {
        DialogueLine line = Who.Lines[0];
        _captionBackdrop.Texture = context.Game.Dialogue.BackgroundTexture ?? _captionDefaultTexture;
        _captionSpeaker.Text = line.Speaker;
        _captionText.Text = line.Text;
        _captionText.VisibleCharacters = 0;
        int count = _captionText.GetTotalCharacterCount();
        float revealTime = count / Mathf.Max(1f, context.Game.Dialogue.CharactersPerSecond);
        var reveal = CreateTween();
        reveal.TweenProperty(_captionText, "visible_characters", count, revealTime);

        void OnModeChanged(int mode) => _caption.Visible = (GameplayMode)mode == GameplayMode.Exploration;
        context.State.ModeChanged += OnModeChanged;
        _caption.Show();
        try { await Task.Delay(TimeSpan.FromSeconds(revealTime + 1.6), token); }
        finally
        {
            context.State.ModeChanged -= OnModeChanged;
            _caption.Hide();
            reveal.Kill();
        }
    }

    public override async Task PlayAsync(InteractionContext context, CancellationToken token)
    {
        try
        {
            await PlayToEndAsync(_door, SlamSound, token);
            await Task.Delay(TimeSpan.FromSeconds(SilenceSeconds), token);
            if (!await context.Game.Dialogue.ShowDuringCutsceneAsync(Startled, token))
                throw new InvalidOperationException("Cannot show the door cutscene dialogue.");
            await PlayToEndAsync(_door, UnlatchSound, token);
        }
        finally { _door.Stop(); }
    }

    private static async Task PlayToEndAsync(AudioStreamPlayer player, AudioStream? stream, CancellationToken token)
    {
        if (stream == null) return;
        token.ThrowIfCancellationRequested();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnFinished() => done.TrySetResult();
        player.Finished += OnFinished;
        try
        {
            player.Stream = stream;
            player.Play();
            if (player.Playing) await done.Task.WaitAsync(token);
        }
        finally
        {
            if (GodotObject.IsInstanceValid(player)) player.Finished -= OnFinished;
        }
    }
}
