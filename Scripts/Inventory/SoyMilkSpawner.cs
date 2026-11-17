using Godot;
using Nago.Interaction;
using Nago.World;

namespace Nago.Inventory;

/// <summary>开局从已有室内背景和有效前门的房间刷新点随机选八瓶，不动态生成长期道具节点。</summary>
public partial class SoyMilkSpawner : Node
{
    /// <summary>全局开局瓶数；候选点不足时最多激活已有候选点。</summary>
    [Export(PropertyHint.Range, "0,36,1,or_greater")] public int BottleCount { get; set; } = 8;
    /// <summary>正常游戏随机种子为零；非零可复现特定开局，供调试与验收。</summary>
    [Export] public long RandomSeed { get; set; }

    private bool _initialized;
    private SoyMilkSpawnPoint[] _points = [];
    /// <summary>所有十八个房间预置的点，包含将来接入背景的空房。</summary>
    public IReadOnlyList<SoyMilkSpawnPoint> Points => _points;
    /// <summary>本次开局实际选中的点；拿走瓶子后仍保留开局选择记录。</summary>
    public IReadOnlyList<SoyMilkSpawnPoint> SelectedPoints { get; private set; } = [];

    /// <summary>GameRoot 在进入初始区域前注入世界。重复绑定不重新刷新已拿走的豆奶。</summary>
    internal void Bind(WorldController world)
    {
        if (_initialized) return;
        _initialized = true;
        var rooms = world.Areas.Values.OfType<RoomArea>().ToArray();
        _points = rooms.SelectMany(room => room.GetInteractables().OfType<SoyMilkSpawnPoint>()).ToArray();
        var eligible = rooms.Where(room => room.HasNode("Artwork") && room.HasNode("Exits/FrontDoor"))
            .SelectMany(room => room.GetInteractables().OfType<SoyMilkSpawnPoint>()).ToArray();
        using var random = new RandomNumberGenerator();
        if (RandomSeed == 0) random.Randomize();
        else random.Seed = unchecked((ulong)RandomSeed);
        // Fisher–Yates 在候选点中无重复抽取，保持每个候选点同等概率。
        for (int i = eligible.Length - 1; i > 0; i--)
        {
            int other = random.RandiRange(0, i);
            (eligible[i], eligible[other]) = (eligible[other], eligible[i]);
        }
        SetSelectedPoints(eligible.Take(Math.Clamp(BottleCount, 0, eligible.Length)));
    }

    internal void SetSelectedPoints(IEnumerable<SoyMilkSpawnPoint> points)
    {
        SelectedPoints = points.ToArray();
        var chosen = SelectedPoints.ToHashSet();
        foreach (SoyMilkSpawnPoint point in _points) point.ActivateSpawn(chosen.Contains(point));
    }
}
