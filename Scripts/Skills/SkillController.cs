using Godot;
using Nago.Core;

namespace Nago.Skills;

/// <summary>
/// 技能运行时状态机。
/// 控制器只发布蒙版和怪物索敌请求，不直接依赖 VisibilityMask 或 Monster 类型，
/// 因此可以由 GameRoot 在集成时接入现有服务或未来替换实现。
/// </summary>
public partial class SkillController : Node
{
    /// <summary>能量数值改变时发出当前值和最大值，供能量条或其他 HUD 订阅。</summary>
    [Signal] public delegate void EnergyChangedEventHandler(float energy, float maxEnergy);
    /// <summary>技能开关改变时发出当前是否开启。</summary>
    [Signal] public delegate void ActiveChangedEventHandler(bool active);
    /// <summary>档位改变时发出整数形式的 SkillTier，便于 Godot 信号转发。</summary>
    [Signal] public delegate void TierChangedEventHandler(int tier);
    /// <summary>请求外部蒙版服务切换到指定档案。</summary>
    [Signal] public delegate void MaskProfileRequestedEventHandler(string profileId);
    /// <summary>请求外部怪物系统调整索敌倍率；关闭技能时恢复为 1。</summary>
    [Signal] public delegate void MonsterDetectionMultiplierRequestedEventHandler(float multiplier);
    /// <summary>二档线索扩展点；当前不发送具体线索，只通知外部系统当前已进入二档。</summary>
    [Signal] public delegate void PuzzleHintRequestedEventHandler(int tier);

    /// <summary>技能参数资源；未指定时使用运行时默认资源。</summary>
    [Export] public SkillProfile? Profile { get; set; }
    /// <summary>可从 Inspector 或集成代码绑定会话输入状态；未绑定时仍可独立运行。</summary>
    [Export] public NodePath GameStatePath { get; set; } = new();

    /// <summary>技能当前是否开启。</summary>
    public bool IsActive { get; private set; }
    /// <summary>当前能量，范围始终为 0 到 MaxEnergy。</summary>
    public float Energy { get; private set; }
    /// <summary>当前档位；未开启时为 Inactive。</summary>
    public SkillTier Tier { get; private set; } = SkillTier.Inactive;
    /// <summary>技能开启后累计的有效时间。</summary>
    public double ActiveSeconds { get; private set; }
    /// <summary>供外部 HUD 查询的最大能量。</summary>
    public float MaxEnergy => Profile?.MaxEnergy ?? 100;

    private GameState? _state;
    private bool _isApplyingEffects;

    /// <summary>把技能接入已有 GameState；不会改变 GameState 的输入模式枚举。</summary>
    public void Bind(GameState state) => _state = state;

    public override void _Ready()
    {
        Profile ??= new SkillProfile();
        Profile.Normalize();
        Energy = Profile.MaxEnergy;
        EmitSignal(SignalName.EnergyChanged, Energy, Profile.MaxEnergy);
        EmitSignal(SignalName.ActiveChanged, false);
        EmitSignal(SignalName.TierChanged, (int)SkillTier.Inactive);
    }

    public override void _Process(double delta)
    {
        if (Profile == null || !IsActive || (_state != null && !_state.CanExplore)) return;
        float seconds = Mathf.Max(0, (float)delta);

        ActiveSeconds += seconds;
        SetEnergy(Energy - Profile.EnergyDrainPerSecond * seconds);
        if (Energy <= 0)
        {
            SetActive(false);
            return;
        }

        SkillTier nextTier = ResolveTier(ActiveSeconds);
        if (nextTier != Tier) SetTier(nextTier);
    }

    /// <summary>支持输入动作和备用按键；默认动作尚未注册时仍可用 L 调试。</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsEcho() || !IsTogglePressed(@event) || !CanToggle()) return;
        GetViewport().SetInputAsHandled();
        SetActive(!IsActive);
    }

    /// <summary>供 UI、剧情或其他系统直接切换技能，和按键路径共用同一套状态机。</summary>
    public void Toggle() => SetActive(!IsActive);

    /// <summary>尝试一次性消耗能量，供未来非持续型技能复用。</summary>
    public bool TryConsumeEnergy(float amount)
    {
        if (amount <= 0 || Energy < amount) return false;
        SetEnergy(Energy - amount);
        if (Energy <= 0) SetActive(false);
        return true;
    }

    /// <summary>补充能量并自动限制在最大值内，供道具或剧情奖励复用。</summary>
    public void RefillEnergy(float amount)
    {
        if (amount <= 0) return;
        SetEnergy(Energy + amount);
    }

    internal readonly record struct Checkpoint(float Energy, bool IsActive, double ActiveSeconds);

    internal Checkpoint CaptureCheckpoint() => new(Energy, IsActive, ActiveSeconds);

    internal void RestoreCheckpoint(Checkpoint checkpoint)
    {
        SetEnergy(checkpoint.Energy);
        SetActive(checkpoint.IsActive);
        if (!IsActive) return;
        ActiveSeconds = checkpoint.ActiveSeconds;
        SetTier(ResolveTier(ActiveSeconds));
    }

    /// <summary>外部调用的显式开关；关闭时恢复默认效果。</summary>
    public void SetActive(bool active)
    {
        Profile ??= new SkillProfile();
        Profile.Normalize();
        if (active == IsActive) return;
        if (active && (!CanToggle() || Energy <= 0.001f)) return;

        IsActive = active;
        if (active)
        {
            ActiveSeconds = 0;
            SetTier(SkillTier.One);
        }
        else
        {
            ActiveSeconds = 0;
            SetTier(SkillTier.Inactive);
            RequestMask(Profile!.DefaultMaskProfileId);
            RequestMonsterDetectionMultiplier(1);
        }

        EmitSignal(SignalName.ActiveChanged, IsActive);
    }

    private bool CanToggle()
    {
        return Profile != null && (_state == null || _state.CanExplore);
    }

    private bool IsTogglePressed(InputEvent @event)
    {
        if (Profile == null || @event is not InputEventKey key || !key.Pressed) return false;
        string action = Profile.ToggleActionName.Trim();
        if (!string.IsNullOrWhiteSpace(action) && InputMap.HasAction(action) && @event.IsActionPressed(action)) return true;
        return key.Keycode == Profile.ToggleKey || key.PhysicalKeycode == (Key)Profile.ToggleKey;
    }

    private SkillTier ResolveTier(double seconds)
    {
        if (Profile == null) return SkillTier.Inactive;
        if (seconds >= Profile.TierTwoAfterSeconds) return SkillTier.Two;
        return SkillTier.One;
    }

    private void SetTier(SkillTier tier)
    {
        if (Tier == tier) return;
        Tier = tier;
        if (tier != SkillTier.Inactive)
        {
            RequestMask(Profile!.TierOneMaskProfileId);
            RequestMonsterDetectionMultiplier(tier == SkillTier.Two ? Profile.TierTwoMonsterDetectionMultiplier : 1);
        }
        EmitSignal(SignalName.TierChanged, (int)Tier);
        if (tier == SkillTier.Two)
            EmitSignal(SignalName.PuzzleHintRequested, (int)tier);
    }

    private void SetEnergy(float value)
    {
        float max = Profile?.MaxEnergy ?? 100;
        float next = Mathf.Clamp(value, 0, max);
        if (Mathf.IsEqualApprox(next, Energy)) return;
        Energy = next;
        EmitSignal(SignalName.EnergyChanged, Energy, max);
    }

    private void RequestMask(string profileId)
    {
        if (_isApplyingEffects || string.IsNullOrWhiteSpace(profileId)) return;
        _isApplyingEffects = true;
        try { EmitSignal(SignalName.MaskProfileRequested, profileId); }
        finally { _isApplyingEffects = false; }
    }

    private void RequestMonsterDetectionMultiplier(float multiplier)
    {
        if (_isApplyingEffects) return;
        _isApplyingEffects = true;
        try { EmitSignal(SignalName.MonsterDetectionMultiplierRequested, Mathf.Max(0.1f, multiplier)); }
        finally { _isApplyingEffects = false; }
    }
}
