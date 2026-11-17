using Godot;

namespace Nago.Interaction;

/// <summary>房间里预置的豆奶刷新点；只激活已有节点，未选中与已拾取时隐藏并停止交互。</summary>
public partial class SoyMilkSpawnPoint : PickupInteractable
{
    /// <summary>本轮开局是否选中此点，不随区域切换重新刷新。</summary>
    public bool IsSpawned { get; private set; }

    public override void _Ready()
    {
        base._Ready();
        InteractionEnabled = false;
        Hide();
        GetNode<CollisionShape2D>("CollisionShape2D").SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
    }

    /// <summary>由开局刷新管理器调用一次。保留场景中编辑的位置与显示偏移。</summary>
    internal void ActivateSpawn(bool selected)
    {
        IsSpawned = selected;
        InteractionEnabled = selected && !IsPickedUp;
        Visible = selected && !IsPickedUp;
        GetNode<CollisionShape2D>("CollisionShape2D").SetDeferred(CollisionShape2D.PropertyName.Disabled, !selected || IsPickedUp);
    }

    public override void _PhysicsProcess(double delta)
    {
        // WorldAreaBase 激活房间会恢复所有预置区域形状，未刷新的点须保持自己的碰撞禁用。
        if (!IsSpawned || IsPickedUp)
            GetNode<CollisionShape2D>("CollisionShape2D").SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
    }
}
