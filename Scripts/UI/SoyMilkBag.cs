using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Dialogue;
using Nago.Inventory;

namespace Nago.UI;

/// <summary>以一个格子展示持有的豆奶，打开时接管交互并暂停游戏。</summary>
public partial class SoyMilkBag : Control
{
    [Export] public ItemDefinition SoyMilk { get; set; } = null!;

    private GameRoot? _game;
    private Button _soyMilkButton = null!;
    private Label _count = null!;
    private IDisposable? _lease;
    private SceneTree? _pausedTree;
    private bool _usingSoyMilk;

    public override void _Ready()
    {
        _soyMilkButton = GetNode<Button>("SoyMilkButton");
        _count = _soyMilkButton.GetNode<Label>("Count");
        _soyMilkButton.Pressed += OnSoyMilkPressed;
    }

    internal void Bind(GameRoot game)
    {
        _game = game;
        game.Inventory.ItemChanged += OnItemChanged;
        RefreshSlot(game.Inventory.GetQuantity(SoyMilk.ItemId));
    }

    public override void _ExitTree()
    {
        if (_game is { } game && GodotObject.IsInstanceValid(game.Inventory))
            game.Inventory.ItemChanged -= OnItemChanged;
        CloseBag();
    }

    public override void _Input(InputEvent input)
    {
        if (input.IsEcho() || _game is not { } game) return;
        bool toggle = input.IsActionPressed("inventory");
        if (_lease != null)
        {
            if (!toggle && !input.IsActionPressed("cancel")) return;
            GetViewport().SetInputAsHandled();
            CloseBag();
            return;
        }

        SceneTree tree = GetTree();
        if (!toggle || tree.Paused || _usingSoyMilk || game.Interactions.IsExecuting
            || !game.State.TryAcquire(GameplayMode.Inventory, out _lease)) return;

        GetViewport().SetInputAsHandled();
        _pausedTree = tree;
        tree.Paused = true;
        Show();
    }

    private void CloseBag()
    {
        if (_lease is not { } lease) return;
        _lease = null;
        Hide();
        if (GodotObject.IsInstanceValid(_pausedTree)) _pausedTree!.Paused = false;
        _pausedTree = null;
        lease.Dispose();
    }

    private void OnItemChanged(string itemId, int quantity)
    {
        if (itemId == SoyMilk.ItemId) RefreshSlot(quantity);
    }

    private void RefreshSlot(int quantity)
    {
        _soyMilkButton.Visible = quantity > 0;
        _soyMilkButton.Icon = SoyMilk.Icon ?? SoyMilk.CloseUpArtwork;
        _soyMilkButton.Text = _soyMilkButton.Icon == null ? SoyMilk.DisplayName : "";
        _count.Text = $"×{quantity}";
    }

    private async void OnSoyMilkPressed()
    {
        if (_lease == null || _usingSoyMilk || _game is not { } game
            || !game.Inventory.Contains(SoyMilk.ItemId)) return;

        CancellationToken cancellationToken = game.State.Lifetime;
        _usingSoyMilk = true;
        CloseBag();
        try
        {
            bool? drink = await game.ItemCloseUp.ShowOverlayAsync(SoyMilk, token =>
                game.Dialogue.ShowChoiceOverItemAsync(
                    [new DialogueLine { Text = "（一瓶豆奶）", Emotion = "平和" }, new DialogueLine { Text = "（要喝吗）", Emotion = "平和" }],
                    "（吨吨吨）", "还是算了", token), cancellationToken);
            if (drink == true && game.Inventory.TryRemove(SoyMilk.ItemId))
                game.Skills.RefillEnergy(SoyMilk.PerceptionRestore);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            GD.PushError($"Soy milk inspection failed: {exception}");
        }
        finally
        {
            _usingSoyMilk = false;
        }
    }
}
