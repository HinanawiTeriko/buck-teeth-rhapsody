using Godot;
using Nago.Contracts;
using Nago.Dialogue;

namespace Nago.Cutscenes;

/// <summary>可在互动剧情中独占输入播放的一段台词。</summary>
[GlobalClass]
public partial class DialogueCutscene : CutsceneBase
{
    [Export] public DialogueData? Dialogue { get; set; }

    public override bool CanPlay => base.CanPlay && Dialogue?.Lines.Count > 0;

    public override async Task PlayAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (Dialogue == null || !await context.Game.Dialogue.ShowDuringCutsceneAsync(Dialogue, cancellationToken))
            throw new InvalidOperationException("Cannot open cutscene dialogue.");
    }
}
