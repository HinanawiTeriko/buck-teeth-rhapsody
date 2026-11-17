using Godot;

namespace Nago.Interaction;

/// <summary>音乐室的乐谱架；拼完后仍可打开完整乐谱特写查看线索。</summary>
public partial class MusicStandInteractable : PuzzleInteractable
{
    protected override bool CanReopenSolvedPuzzle => true;
}
