using Godot;
using Nago.Core;
using Nago.World;

namespace Nago.Tests;

/// <summary>
/// 怪物与对话的单场景测试夹具。
/// 测试允许在运行时加入一次性对象；正式场景不保存测试物体。
/// </summary>
public partial class MonsterDialogueTestRunner : Node
{
    [Export] public PackedScene? DialogueFixture { get; set; }
    [Export] public Vector2 DialoguePosition { get; set; } = new(560, 926.4108f);

    public override void _Ready() => CallDeferred(MethodName.InstallFixture);

    private void InstallFixture()
    {
        if (DialogueFixture == null) return;
        GameRoot game = GetNode<GameRoot>("Game");
        WorldAreaBase area = game.World.Areas["corridor_1"];
        Node fixture = DialogueFixture.Instantiate();
        area.AddChild(fixture);
        if (fixture is Node2D node)
        {
            node.GlobalPosition = DialoguePosition;
            node.ZIndex = 11;
        }
        // 进入走廊时会自动登记该测试物体；若本局就从走廊开场则立即刷新。
        if (game.World.CurrentArea == area) game.Interactions.SetArea(area);
    }
}
