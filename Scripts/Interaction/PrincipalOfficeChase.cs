using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Dialogue;
using Nago.Monsters;
using Nago.Skills;

namespace Nago.Interaction;

/// <summary>从 205 门口到校长室的剧情追逐。被抓时恢复本轮起点并重播惊吓对白。</summary>
public partial class PrincipalOfficeChase : Node
{
    private const string Corridor = "corridor_2";
    private const string MusicDoor = "Door06";
    private const string SoyMilkId = "item.soy_milk";

    [Export] public DialogueData Startled { get; set; } = null!;
    [Export] public float MonsterStartOffset { get; set; } = 710;
    [Export] public float EntranceRadius { get; set; } = 120;

    private GameRoot _game = null!;
    private MonsterController _monster = null!;
    private PortalInteractable _hallDoor = null!;
    private SkillController.Checkpoint _perception;
    private int _soyMilkCount;
    private bool _changingScene;
    public bool IsRunning { get; private set; }

    internal void Bind(GameRoot game)
    {
        _game = game;
        _monster = game.World.GetNode<MonsterController>("Monsters/MainMonster");
        _monster.AwaitScriptedPursuit();
        var hallExit = game.World.Areas["hall"].GetNode<PortalInteractable>("Exits/FrontDoor");
        _hallDoor = game.World.Areas[hallExit.TargetAreaId].GetInteractables().OfType<PortalInteractable>()
            .Single(portal => portal.ArrivalId == hallExit.TargetSpawnId);
    }

    internal async Task BeginAsync(CancellationToken cancellationToken)
    {
        if (IsRunning) return;
        _perception = _game.Skills.CaptureCheckpoint();
        _soyMilkCount = _game.Inventory.GetQuantity(SoyMilkId);
        IsRunning = true;
        await StartRoundAsync(retry: false, cancellationToken);
    }

    internal bool TryRetryCapture()
    {
        if (!IsRunning) return false;
        if (!_changingScene) _ = StartRoundAsync(retry: true, _game.State.Lifetime);
        return true;
    }

    public override void _Process(double delta)
    {
        if (!IsRunning || _changingScene || !_game.State.CanExplore || _game.World.CurrentArea.AreaId != Corridor) return;
        if (Mathf.Abs(_game.World.Player.GlobalPosition.X - _hallDoor.InteractionPosition.X) <= EntranceRadius)
            _ = EnterOfficeAsync(_game.State.Lifetime);
    }

    private async Task StartRoundAsync(bool retry, CancellationToken token)
    {
        _changingScene = true;
        try
        {
            if (retry)
            {
                if (!await _game.World.TravelAsync(Corridor, MusicDoor, token))
                {
                    AbortChase();
                    return;
                }

                _game.Skills.RestoreCheckpoint(_perception);
                int consumed = _soyMilkCount - _game.Inventory.GetQuantity(SoyMilkId);
                if (consumed > 0 && _game.Inventory.GetDefinition(SoyMilkId) is { } milk)
                    _game.Inventory.TryAdd(milk, consumed);
            }

            var player = _game.World.Player;
            var start = _game.World.CurrentArea.ProjectToGround(player.GlobalPosition + Vector2.Right * MonsterStartOffset);
            _monster.BeginScriptedPursuit(player, Corridor, start);
            if (!await _game.Dialogue.ShowAsync(Startled, token)) AbortChase();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { AbortChase(); }
        catch (Exception exception)
        {
            AbortChase();
            GD.PushError($"Principal office chase could not start: {exception}");
        }
        finally
        {
            _changingScene = false;
        }
    }

    private async Task EnterOfficeAsync(CancellationToken token)
    {
        _changingScene = true;
        try
        {
            _monster.AwaitScriptedPursuit();
            if (await _game.World.TravelAsync(_hallDoor.TargetAreaId, _hallDoor.TargetSpawnId, token))
                _monster.RestartPatrolAtFirstMarker();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) { GD.PushError($"Principal office entry failed: {exception}"); }
        finally
        {
            IsRunning = false;
            _changingScene = false;
        }
    }

    private void AbortChase()
    {
        IsRunning = false;
        if (GodotObject.IsInstanceValid(_monster) && _monster.IsInsideTree()) _monster.AwaitScriptedPursuit();
    }
}
