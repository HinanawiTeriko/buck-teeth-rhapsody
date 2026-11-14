using Godot;

namespace Nago.Dialogue;

/// <summary>一段线性对话的资源，按 Lines 的顺序展示，不包含选项或分支逻辑。</summary>
[Tool, GlobalClass]
public partial class DialogueData : Resource
{
    /// <summary>有序台词列表；空列表不会打开对话面板。</summary>
    [Export] public Godot.Collections.Array<DialogueLine> Lines { get; set; } = [];
}
