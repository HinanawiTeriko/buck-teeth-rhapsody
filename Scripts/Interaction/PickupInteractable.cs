using Godot;
using Nago.Actors;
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

    internal void MarkPickedUp()
    {
        _pickedUp = true;
        Hide();
        GetNode<CollisionShape2D>("CollisionShape2D").SetDeferred(CollisionShape2D.PropertyName.Disabled, true);
    }

    // 无 F 提示节点的拾取物仍以编辑器里的碰撞形状为交互范围。
    internal override bool IsPlayerInCollisionRange(PlayerController player) => OverlapsBody(player);

    /// <summary>独立于 OneShot 防止重复拾取，同时检查道具配置有效性。</summary>
    public override bool CanInteract(InteractionContext context) => base.CanInteract(context)
        && !_pickedUp && Item is { } item && !string.IsNullOrWhiteSpace(item.ItemId) && Quantity > 0;

    /// <summary>先将道具加入背包，再按道具配置展示拾取特写。</summary>
    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        if (Item is not { } item || !context.Inventory.TryAdd(item, Quantity)) return false;

        MarkPickedUp();
        if (item.ShowPickupCloseUp) await context.Game.ItemCloseUp.ShowAsync(item, cancellationToken);
        return true;
    }
}
