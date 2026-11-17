using Godot;
using Nago.Contracts;
using Nago.Dialogue;
using Nago.Inventory;

namespace Nago.Interaction;

/// <summary>可反复切换的校长室设备，咖啡机附带一次性拾取。</summary>
public partial class PrincipalDevice : InteractableBase
{
    [Export] public Texture2D? OffArtwork { get; set; }
    [Export] public Texture2D? OnArtwork { get; set; }
    [Export] public Texture2D? RewardArtwork { get; set; }
    [Export] public Texture2D? InspectionArtwork { get; set; }
    [Export] public DialogueData InspectionDialogue { get; set; } = null!;
    [Export] public DialogueData? RewardDialogue { get; set; }
    [Export] public ItemDefinition? FirstReward { get; set; }

    public bool IsOn { get; private set; }

    private Sprite2D _artwork = null!;
    private Label _status = null!;
    private bool _rewardGiven;

    internal Vector2I CaptureSettings() => new(IsOn ? 1 : 0, _rewardGiven ? 1 : 0);

    internal void RestoreSettings(Vector2I settings)
    {
        IsOn = settings.X != 0;
        _rewardGiven = settings.Y != 0;
        UpdateAppearance();
    }

    public override void _Ready()
    {
        base._Ready();
        _artwork = GetNode<Sprite2D>("DeviceArtwork");
        _status = GetNode<Label>("Status");
        UpdateAppearance();
    }

    protected override async Task<bool> PerformInteractionAsync(InteractionContext context, CancellationToken cancellationToken)
    {
        var game = context.Game;
        if (!_rewardGiven && FirstReward is { } reward)
        {
            var discovery = new DialogueData { Lines = [.. InspectionDialogue.Lines] };
            if (RewardDialogue != null)
                foreach (DialogueLine line in RewardDialogue.Lines) discovery.Lines.Add(line);

            if (await game.ItemCloseUp.ShowOverlayAsync(CreateInspectionItem(),
                token => game.Dialogue.ShowOverItemAsync(discovery, token), cancellationToken) != true) return false;
            if (!context.Inventory.TryAdd(reward)) return false;

            _rewardGiven = true;
            UpdateAppearance();
            await game.ItemCloseUp.ShowAsync(reward, cancellationToken);
        }

        bool? setting = await game.ItemCloseUp.ShowOverlayAsync(CreateInspectionItem(),
            token => game.Dialogue.ShowChoiceOverItemAsync(InspectionDialogue.Lines, "开", "关", token),
            cancellationToken);
        if (!setting.HasValue) return false;

        IsOn = setting.Value;
        UpdateAppearance();
        return true;
    }

    private ItemDefinition CreateInspectionItem() => new()
    {
        DisplayName = DisplayName,
        CloseUpArtwork = InspectionArtwork ?? _artwork.Texture,
    };

    private void UpdateAppearance()
    {
        _artwork.Texture = !_rewardGiven && RewardArtwork != null
            ? RewardArtwork
            : IsOn ? OnArtwork ?? OffArtwork : OffArtwork;
        _status.Text = IsOn ? "开" : "关";
        _status.Modulate = IsOn ? new Color(0.53f, 0.91f, 0.66f) : new Color(0.83f, 0.85f, 0.89f);
    }
}
