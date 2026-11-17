using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Cutscenes;

/// <summary>106 视频备份的固定 CG、对白与音频入口；播完或取消时恢复普通对话和探索画面。</summary>
public partial class ClassroomRecording : CutsceneBase
{
    /// <summary>NPC 的逐句对白，包含划木桌前后的两段。</summary>
    [Export] public DialogueData RecordingDialogue { get; set; } = null!;
    /// <summary>视频结束后出现的温柔声音，不显示主角立绘。</summary>
    [Export] public DialogueData GentleVoice { get; set; } = null!;
    /// <summary>主角想到宿舍保险柜的后续对白。</summary>
    [Export] public DialogueData AfterRecording { get; set; } = null!;
    /// <summary>视频对白使用的深色框；结束后恢复进入演出前的背景。</summary>
    [Export] public Texture2D? RecordingDialogueBackground { get; set; }
    /// <summary>尚缺正式配音；留空时以手动推进的对白播放同一段剧情。</summary>
    [Export] public AudioStream? RecordingAudio { get; set; }
    /// <summary>划木桌音效入口，缺正式资源时留空。</summary>
    [Export] public AudioStream? ScratchSound { get; set; }
    /// <summary>“那我来划！”之后的停顿，给正式划木桌音效留出位置。</summary>
    [Export(PropertyHint.Range, "0,10,0.1,or_greater")] public double ScratchPauseSeconds { get; set; } = 0.8;

    public override async Task PlayAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        Control video = GetNode<Control>("Overlay/Video");
        AudioStreamPlayer audio = GetNode<AudioStreamPlayer>("Audio");
        AudioStreamPlayer scratch = GetNode<AudioStreamPlayer>("Scratch");
        var dialogue = context.Game.Dialogue;
        Texture2D? previousBackground = dialogue.BackgroundTexture;
        SceneTree tree = GetTree();
        bool wasPaused = tree.Paused;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            tree.Paused = true;
            video.Show();
            dialogue.BackgroundTexture = RecordingDialogueBackground;
            audio.Stream = RecordingAudio;
            if (RecordingAudio != null) audio.Play();
            foreach (DialogueLine line in RecordingDialogue.Lines)
            {
                using var segment = new DialogueData { Lines = [line] };
                await Present(segment);
                if (line.LineId == "Dialog_class_b_audio_13")
                {
                    scratch.Stream = ScratchSound;
                    if (ScratchSound != null) scratch.Play();
                    if (ScratchPauseSeconds > 0)
                        await Pause().WaitAsync(cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
            // 视频结束的边界先清掉 CG 和音频，再借用普通对话框显示结尾文字。
            audio.Stop();
            scratch.Stop();
            video.Hide();
            dialogue.BackgroundTexture = previousBackground;
            await Present(GentleVoice);
            await Present(AfterRecording);
        }
        finally
        {
            audio.Stop();
            scratch.Stop();
            video.Hide();
            dialogue.BackgroundTexture = previousBackground;
            if (GodotObject.IsInstanceValid(tree)) tree.Paused = wasPaused;
        }

        async Task Present(DialogueData data)
        {
            if (!await dialogue.ShowDuringCutsceneAsync(data, cancellationToken))
                throw new InvalidOperationException("Cannot open the classroom recording dialogue.");
        }
        async Task Pause() => await ToSignal(tree.CreateTimer(ScratchPauseSeconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);
    }
}
