using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Skills;

namespace Nago.Interaction;

/// <summary>把固定场景物品的交互转成一次对话；台词读完才计为交互完成。</summary>
public partial class DialogueInteractable : InteractableBase
{
    /// <summary>需要展示的有序台词资源，未配置或无台词时不接受交互。</summary>
    [Export] public DialogueData? Dialogue { get; set; }
    /// <summary>二档聆听时优先播放的对白；留空则沿用普通对白。</summary>
    [Export] public DialogueData? TierTwoDialogue { get; set; }
    /// <summary>将资源有效性和基础剧情／道具条件一起判断。</summary>
    public override bool CanInteract(InteractionContext context) => base.CanInteract(context)
        && ResolveDialogue(context)?.Lines.Count > 0;
    /// <summary>把取消令牌传给对话服务，等待玩家读完全部台词。</summary>
    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        ResolveDialogue(context) is { } dialogue
            ? context.Dialogue.ShowAsync(dialogue, cancellationToken)
            : Task.FromResult(false);

    private DialogueData? ResolveDialogue(InteractionContext context) =>
        context.Game.Skills.Tier == SkillTier.Two && TierTwoDialogue?.Lines.Count > 0 ? TierTwoDialogue : Dialogue;
}
