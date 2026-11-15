using Godot;

namespace Nago.Inventory;

/// <summary>可在 Inspector 中创建和复用的道具内容资源，不保存某个玩家持有的数量。</summary>
// Tool 使自定义资源在编辑器内也能按 C# 类型加载，避免被当成普通 Resource 后强转失败。
[Tool, GlobalClass]
public partial class ItemDefinition : Resource
{
    /// <summary>背包中的唯一键；同一标识的拾取会合并数量。</summary>
    [Export] public string ItemId { get; set; } = "";
    /// <summary>道具名称，留给后续内容界面使用。</summary>
    [Export] public string DisplayName { get; set; } = "";
    /// <summary>多行描述文本，不定义道具使用或组合规则。</summary>
    [Export(PropertyHint.MultilineText)] public string Description { get; set; } = "";
    /// <summary>可选图标；缺少资产时允许留空。</summary>
    [Export] public Texture2D? Icon { get; set; }
    /// <summary>拾取成功时优先展示的道具立绘。</summary>
    [Export] public Texture2D? CloseUpArtwork { get; set; }
    /// <summary>拾取后是否立即打开道具特写。</summary>
    [Export] public bool ShowPickupCloseUp { get; set; } = true;
    /// <summary>使用道具时恢复的感知力。</summary>
    [Export(PropertyHint.Range, "0,1000,1,or_greater")] public float PerceptionRestore { get; set; }
}
