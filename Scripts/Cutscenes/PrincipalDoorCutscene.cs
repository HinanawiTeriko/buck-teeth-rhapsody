using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Cutscenes;

/// <summary>音乐和敲门声随探索继续，砸门和开锁时接管操作。</summary>
public partial class PrincipalDoorCutscene : CutsceneBase
{
    /// <summary>每次敲门开始时发出，供其他演出同步音效触发点。</summary>
    [Signal] public delegate void KnockPlayedEventHandler();

    [Export] public DialogueData Who { get; set; } = null!;
    [Export] public DialogueData Startled { get; set; } = null!;
    [Export] public AudioStream? KnockSound { get; set; }
    [Export] public AudioStream? SlamSound { get; set; }
    [Export] public AudioStream? UnlatchSound { get; set; }
    /// <summary>音乐开始后等待多久触发首次敲门；「谁」的对白在首声播完后出现。</summary>
    [Export(PropertyHint.Range, "0,15,0.05")] public float SpeechDelaySeconds { get; set; } = 4f;
    /// <summary>敲门有效时段前三分之一的单敲起音间隔，单位为秒。</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05,or_greater")] public float KnockStartIntervalSeconds { get; set; } = 2.1f;
    /// <summary>中间三分之一的加快单敲起音间隔，默认每 0.5 秒一声，不改变音频播放速度。</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05,or_greater")] public float KnockMiddleIntervalSeconds { get; set; } = 0.5f;
    /// <summary>最后三分之一中，每组三连敲的内部起音间隔。</summary>
    [Export(PropertyHint.Range, "0.05,1,0.01,or_greater")] public float KnockBurstIntervalSeconds { get; set; } = 0.15f;
    /// <summary>第三声起音至下一组三连敲第一声的间隔，默认 0.5 秒。</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05,or_greater")] public float KnockBurstPauseSeconds { get; set; } = 0.5f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float SilenceSeconds { get; set; } = 0.65f;

    private AudioStreamPlayer _music = null!;
    private AudioStreamPlayer _door = null!;
    private CanvasLayer _caption = null!;
    private TextureRect _captionBackdrop = null!;
    private Texture2D _captionDefaultTexture = null!;
    private Label _captionSpeaker = null!;
    private RichTextLabel _captionText = null!;
    private DialoguePortrait _captionPortrait = null!;
    private double _knockStartPosition;
    private double _nextKnockPosition;
    private int _knockPhase;
    private int _burstKnockCount;

    public override void _Ready()
    {
        _music = GetNode<AudioStreamPlayer>("Music");
        _door = GetNode<AudioStreamPlayer>("DoorSound");
        _caption = GetNode<CanvasLayer>("AmbientDialogue");
        var box = _caption.GetNode<Control>("DialogueBox");
        _captionPortrait = box.GetNode<DialoguePortrait>("Portrait");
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
        double position = _music.GetPlaybackPosition();
        double duration = Math.Max(0.001, _music.Stream.GetLength() - _knockStartPosition);
        int phase = Mathf.Clamp((int)((position - _knockStartPosition) / duration * 3), 0, 2);
        if (phase != _knockPhase)
        {
            _knockPhase = phase;
            _burstKnockCount = 0;
            // 切阶段时按音乐进度立即进入新节奏，不能继续等上一阶段排好的慢敲。
            _nextKnockPosition = _knockStartPosition + duration * phase / 3;
        }
        if (position < _nextKnockPosition) return;
        PlayKnock();
        float interval;
        if (phase == 0) interval = KnockStartIntervalSeconds;
        else if (phase == 1) interval = KnockMiddleIntervalSeconds;
        else
        {
            _burstKnockCount = (_burstKnockCount + 1) % 3;
            interval = _burstKnockCount == 0 ? KnockBurstPauseSeconds : KnockBurstIntervalSeconds;
        }
        _nextKnockPosition += Mathf.Max(0.05f, interval);
    }

    internal async Task PlayMusicAsync(InteractionContext context, CancellationToken token)
    {
        try
        {
            Task music = PlayToEndAsync(_music, _music.Stream, token);
            await Task.WhenAny(music, Task.Delay(TimeSpan.FromSeconds(SpeechDelaySeconds), token));
            await WaitForExplorationAsync(context, token);
            if (KnockSound != null)
            {
                _door.Stream = KnockSound;
                _knockStartPosition = _music.GetPlaybackPosition();
                _knockPhase = 0;
                _burstKnockCount = 0;
                _nextKnockPosition = _knockStartPosition + Mathf.Max(0.05f, KnockStartIntervalSeconds);
                PlayKnock();
                SetProcess(true);
                // 按首声长度等到对白，避免短间隔下叠加的余音让 Finished 信号迟迟不触发。
                await Task.Delay(TimeSpan.FromSeconds(KnockSound.GetLength()), token);
                await WaitForExplorationAsync(context, token);
            }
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

    private void PlayKnock()
    {
        // Stream 只在首次敲门时赋值；重复 Play 保留 MaxPolyphony 允许的上一声余音。
        _door.Play();
        if (_door.Playing) EmitSignal(SignalName.KnockPlayed);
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
        _captionPortrait.ShowLine(line);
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
            _captionPortrait.Clear();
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
