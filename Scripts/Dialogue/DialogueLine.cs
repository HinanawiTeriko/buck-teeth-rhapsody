using Godot;

namespace Nago.Dialogue;

/// <summary>单条台词内容，可作为 DialogueData 的子资源在编辑器中配置。</summary>
[Tool, GlobalClass]
public partial class DialogueLine : Resource
{
    /// <summary>说话人名称；独白或无署名文本可以留空。</summary>
    [Export] public string Speaker { get; set; } = "";
    /// <summary>实际展示的多行正文；当前面板按普通文本显示。</summary>
    [Export(PropertyHint.MultilineText)] public string Text { get; set; } = "";
}
