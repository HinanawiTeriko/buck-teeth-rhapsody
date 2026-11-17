using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Monsters;

namespace Nago.Interaction;

/// <summary>同一玩家的当前躲藏点；F 进出、切区与场景退出恢复。入柜时记录哪些怪物看见了动作。</summary>
public partial class HidingService : Node
{
    /// <summary>进入后短暂禁用出柜 F 键，避免同次输入或连按立刻退出。</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public double ExitLockSeconds { get; set; } = 0.5;
    private GameRoot? _game;
    private ulong _enteredAt;
    public HidingSpot? CurrentSpot { get; private set; }
    public bool ExitLocked => CurrentSpot != null && (Time.GetTicksMsec() - _enteredAt) / 1000.0 < ExitLockSeconds;

    internal void Bind(GameRoot game)
    {
        _game = game;
        game.World.AreaChanged += OnAreaChanged;
    }

    internal bool Enter(HidingSpot spot)
    {
        if (_game == null || CurrentSpot != null || !_game.State.CanExplore || _game.World.Player.IsHidden) return false;
        CurrentSpot = spot;
        _enteredAt = Time.GetTicksMsec();
        _game.World.Player.WarpTo(spot.InteractionPosition);
        foreach (Node node in GetTree().GetNodesInGroup(MonsterController.GroupName))
            if (node is MonsterController monster)
                monster.ObserveHiding(_game.World.Player, _game.World.CurrentArea.AreaId, spot.InteractionPosition);
        _game.World.Player.SetHiddenState(true);
        _game.Interactions.ClearFocus();
        return true;
    }

    public void Leave()
    {
        if (CurrentSpot == null || _game == null) return;
        CurrentSpot.BeginCooldown();
        CurrentSpot.SetPromptVisible(false);
        CurrentSpot = null;
        _game.World.Player.SetHiddenState(false);
    }

    public override void _Process(double delta)
    {
        if (CurrentSpot == null || _game == null) return;
        CurrentSpot.SetPromptVisible(_game.State.CanExplore);
        CurrentSpot.SetFocused(!ExitLocked);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (CurrentSpot == null || _game == null || !_game.State.CanExplore || input.IsEcho()
            || !input.IsActionPressed("interact")) return;
        GetViewport().SetInputAsHandled();
        if (ExitLocked) return;
        Leave();
    }

    private void OnAreaChanged(string areaId, int floor, string name) => Leave();

    public override void _ExitTree()
    {
        Leave();
        if (_game != null && GodotObject.IsInstanceValid(_game.World)) _game.World.AreaChanged -= OnAreaChanged;
        _game = null;
    }
}
