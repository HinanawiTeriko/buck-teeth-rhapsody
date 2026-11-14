using Godot;
using Nago.Contracts;
using Nago.Cutscenes;

namespace Nago.Interaction;

/// <summary>触发场景中已经预置的演出节点，例如原地躲藏演出；不替换当前世界。</summary>
public partial class CutsceneInteractable : InteractableBase
{
    /// <summary>与交互物一起编辑好的演出节点引用，不能指向尚未进入场景树的模板。</summary>
    [Export] public CutsceneBase? Cutscene { get; set; }

    /// <summary>目标演出已就绪并满足基础交互条件时才可执行。</summary>
    public override bool CanInteract(InteractionContext context) => base.CanInteract(context) && Cutscene?.CanPlay == true;
    /// <summary>通过统一调度器获取演出输入归属，完成后返回业务结果。</summary>
    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken) =>
        Cutscene == null ? Task.FromResult(false) : context.Cutscenes.PlayAsync(Cutscene, context, cancellationToken);
}
