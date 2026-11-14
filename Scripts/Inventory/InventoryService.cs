using Godot;
using Nago.Contracts;

namespace Nago.Inventory;

/// <summary>主场景预置的会话背包，用道具标识分别保存数量和对应的内容资源。</summary>
public partial class InventoryService : Node, IInventory
{
    /// <summary>增减成功后的最终数量；数量变为 0 时也会发送。</summary>
    [Signal] public delegate void ItemChangedEventHandler(string itemId, int quantity);

    private readonly Dictionary<string, int> _quantities = [];
    private readonly Dictionary<string, ItemDefinition> _definitions = [];
    /// <summary>用于枚举的只读接口；调用方应通过 TryAdd/TryRemove 修改数量。</summary>
    public IReadOnlyDictionary<string, int> Items => _quantities;

    /// <summary>未持有的标识返回 0。</summary>
    public int GetQuantity(string itemId) => _quantities.GetValueOrDefault(itemId);
    /// <summary>至少持有 quantity 个道具才返回 true；不接受 0 或负数量。</summary>
    public bool Contains(string itemId, int quantity = 1) => quantity > 0 && GetQuantity(itemId) >= quantity;
    /// <summary>取得最近一次添加时登记的定义资源；清空数量后仍保留定义供查询。</summary>
    public ItemDefinition? GetDefinition(string itemId) => _definitions.GetValueOrDefault(itemId);

    /// <summary>校验参数及总数后增加道具，成功时才更新字典并发出变化信号。</summary>
    public bool TryAdd(ItemDefinition item, int quantity = 1)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.ItemId) || quantity <= 0) return false;
        // 使用 long 进行中间运算，防止 int 溢出后将合法正数变成负数。
        long total = (long)GetQuantity(item.ItemId) + quantity;
        if (total > int.MaxValue) return false;
        _definitions[item.ItemId] = item;
        _quantities[item.ItemId] = (int)total;
        EmitSignal(SignalName.ItemChanged, item.ItemId, (int)total);
        return true;
    }

    /// <summary>足量时一次扣除；不足不会部分扣除，归零时删除数量条目。</summary>
    public bool TryRemove(string itemId, int quantity = 1)
    {
        if (!Contains(itemId, quantity)) return false;
        int remaining = GetQuantity(itemId) - quantity;
        if (remaining == 0) _quantities.Remove(itemId);
        else _quantities[itemId] = remaining;
        EmitSignal(SignalName.ItemChanged, itemId, remaining);
        return true;
    }
}
