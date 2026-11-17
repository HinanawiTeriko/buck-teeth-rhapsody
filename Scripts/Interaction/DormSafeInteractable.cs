using Godot;

namespace Nago.Interaction;

/// <summary>101 的保险柜，解开后可重新查看唱片与信件；物品领取由谜题内独立标记保护。</summary>
public partial class DormSafeInteractable : PuzzleInteractable
{
    protected override bool CanReopenSolvedPuzzle => true;
}
