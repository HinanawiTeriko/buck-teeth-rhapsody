using Godot;

namespace Nago.Cutscenes;

/// <summary>互动剧情中的等待段；玩家保持探索，直到指定剧情标记写入。</summary>
[GlobalClass]
public partial class StoryFlagWait : Node
{
    [Export] public string Flag { get; set; } = "";
}
