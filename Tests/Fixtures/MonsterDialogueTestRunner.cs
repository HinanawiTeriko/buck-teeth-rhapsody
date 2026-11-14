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

    private Node? _fixture;

    public override void _Ready() => CallDeferred(MethodName.InstallFixture);

    private async void InstallFixture()
    {
        if (DialogueFixture == null) return;
        GameRoot game = GetNode<GameRoot>("Game");
        try
        {
            if (!await game.World.TravelAsync("corridor_1", "Initial", game.State.Lifetime)) return;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        WorldAreaBase area = game.World.CurrentArea;
        _fixture = DialogueFixture.Instantiate();
        area.AddChild(_fixture);
        if (_fixture is Node2D node)
        {
            node.GlobalPosition = DialoguePosition;
            node.ZIndex = 11;
        }
        // WorldController 在启动时已经登记过固定交互；临时测试对象加入后重新登记当前区域。
        game.Interactions.SetArea(area);
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(_fixture)) _fixture!.QueueFree();
    }
}
