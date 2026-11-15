using Godot;
using Nago.Contracts;
using Nago.Core;
using Nago.Inventory;

namespace Nago.UI;

/// <summary>展示成功获得的道具；关闭前持续暂停游戏并接管输入。</summary>
public partial class ItemCloseUp : Control
{
    private GameState _state = null!;
    private TextureRect _art = null!;
    private Label _description = null!;
    private Label _title = null!;
    private Button _continue = null!;
    private TaskCompletionSource? _dismissed;

    internal void Bind(GameState state) => _state = state;

    public override void _Ready()
    {
        _art = GetNode<TextureRect>("Artwork");
        _title = GetNode<Label>("Title");
        _description = GetNode<Label>("Description");
        _continue = GetNode<Button>("Continue");
        _continue.Pressed += Dismiss;
    }

    /// <summary>优先使用特写图，其次使用道具图标；缺图时显示道具名称。</summary>
    public async Task ShowAsync(ItemDefinition item, CancellationToken cancellationToken) =>
        await ShowAsync(item, overlay: null, cancellationToken);

    /// <summary>展示道具和蒙版，把界面输入交给上层对话。</summary>
    internal Task<bool?> ShowOverlayAsync(ItemDefinition item, Func<CancellationToken, Task<bool?>> overlay,
        CancellationToken cancellationToken) => ShowAsync(item, overlay, cancellationToken);

    private async Task<bool?> ShowAsync(ItemDefinition item, Func<CancellationToken, Task<bool?>>? overlay,
        CancellationToken cancellationToken)
    {
        if (!_state.TryAcquire(GameplayMode.ItemCloseUp, out IDisposable? lease)) return null;
        using (lease)
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(_state.Lifetime, cancellationToken))
        {
            SceneTree tree = GetTree();
            bool wasPaused = tree.Paused;
            try
            {
                if (linked.IsCancellationRequested) return null;

                bool showingPickup = overlay == null;
                _art.Texture = item.CloseUpArtwork ?? item.Icon;
                _title.Text = string.IsNullOrWhiteSpace(item.DisplayName) ? item.ItemId : item.DisplayName;
                _title.Visible = showingPickup || _art.Texture == null;
                _description.Text = item.Description;
                _description.Visible = showingPickup && !string.IsNullOrWhiteSpace(item.Description);
                _continue.Visible = showingPickup;
                if (showingPickup)
                    _dismissed = new(TaskCreationOptions.RunContinuationsAsynchronously);

                tree.Paused = true;
                Show();
                if (overlay != null) return await overlay(linked.Token);

                _continue.GrabFocus();
                await _dismissed!.Task.WaitAsync(linked.Token);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                // 已到账的道具保留。取消仅关闭特写，让拾取成功标记仍能写入。
            }
            finally
            {
                Hide();
                if (_continue.IsInsideTree()) _continue.ReleaseFocus();
                _art.Texture = null;
                _dismissed = null;
                if (GodotObject.IsInstanceValid(tree)) tree.Paused = wasPaused;
            }
            return null;
        }
    }

    public void Dismiss() => _dismissed?.TrySetResult();

    // 在 GUI 之前处理 F/Esc，防止同一次按键落到场景里的下一个交互物。
    public override void _Input(InputEvent input)
    {
        if (_dismissed == null || input.IsEcho()
            || (!input.IsActionPressed("interact") && !input.IsActionPressed("cancel"))) return;
        GetViewport().SetInputAsHandled();
        Dismiss();
    }
}
