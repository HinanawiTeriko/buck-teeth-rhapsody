using Godot;

namespace Nago.Skills;

/// <summary>独立技能 HUD；默认隐藏，绑定 SkillController 后显示能量和当前档位。</summary>
public partial class SkillHud : Control
{
    [Export] public NodePath SkillControllerPath { get; set; } = new();
    [Export] public bool ShowOnlyWhileActive { get; set; } = true;

    private ProgressBar? _energyBar;
    private Label? _tierLabel;
    private SkillController? _controller;

    public override void _Ready()
    {
        _energyBar = GetNodeOrNull<ProgressBar>("EnergyBar");
        _tierLabel = GetNodeOrNull<Label>("TierLabel");
        SkillController? controller = GetNodeOrNull<SkillController>(SkillControllerPath);
        if (controller != null) Bind(controller);
        else Visible = false;
    }

    /// <summary>允许 GameRoot 在固定场景装配后显式绑定，不要求 HUD 自己搜索主场景。</summary>
    public void Bind(SkillController controller)
    {
        if (_controller != null)
        {
            _controller.EnergyChanged -= OnEnergyChanged;
            _controller.ActiveChanged -= OnActiveChanged;
            _controller.TierChanged -= OnTierChanged;
        }

        _controller = controller;
        _controller.EnergyChanged += OnEnergyChanged;
        _controller.ActiveChanged += OnActiveChanged;
        _controller.TierChanged += OnTierChanged;
        OnEnergyChanged(_controller.Energy, _controller.MaxEnergy);
        OnActiveChanged(_controller.IsActive);
        OnTierChanged((int)_controller.Tier);
    }

    private void OnEnergyChanged(float energy, float maxEnergy)
    {
        if (_energyBar == null) return;
        _energyBar.MaxValue = maxEnergy;
        _energyBar.Value = energy;
    }

    private void OnActiveChanged(bool active)
    {
        if (ShowOnlyWhileActive) Visible = active;
    }

    private void OnTierChanged(int tier)
    {
        if (_tierLabel == null) return;
        _tierLabel.Text = tier <= 0 ? string.Empty : $"聆听 {tier} 档 · 感知力";
    }

    public override void _ExitTree()
    {
        if (_controller == null) return;
        _controller.EnergyChanged -= OnEnergyChanged;
        _controller.ActiveChanged -= OnActiveChanged;
        _controller.TierChanged -= OnTierChanged;
    }
}
