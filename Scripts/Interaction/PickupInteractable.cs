using Godot;
using Nago.Contracts;
using Nago.Inventory;

namespace Nago.Interaction;

/// <summary>一次性拾取物；成功后隐藏并停用碰撞，但保留原节点以保存跨区域拾取状态。</summary>
public partial class PickupInteractable : InteractableBase
{
    /// <summary>实际加入背包的定义资源，必须具有有效 ItemId。</summary>
    [Export] public ItemDefinition? Item { get; set; }
    /// <summary>本次拾取数量，必须大于 0。</summary>
    [Export] public int Quantity { get; set; } = 1;
    private bool _pickedUp;
    /// <summary>区域重新激活时据此避免恢复道具碰撞。</summary>
    public bool IsPickedUp => _pickedUp;

    /// <summary>独立于 OneShot 防止重复拾取，同时检查道具配置有效性。</summary>
    public override bool CanInteract(InteractionContext context) => base.CanInteract(context)
        && !_pickedUp && Item != null && !string.IsNullOrWhiteSpace(Item.ItemId) && Quantity > 0;

    /// <summary>先尝试增加背包，成功后才改变场景表现；操作没有等待点，立即返回结果。</summary>
    protected override Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (Item == null || !context.Inventory.TryAdd(Item, Quantity)) return Task.FromResult(false);
        _pickedUp = true;
        Hide();
        // 固定道具不 QueueFree；切换区域保留此实例，隐藏状态和 _pickedUp 均继续有效。
        GetNode<CollisionShape2D>("CollisionShape2D").SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
        return Task.FromResult(true);
    }
}
