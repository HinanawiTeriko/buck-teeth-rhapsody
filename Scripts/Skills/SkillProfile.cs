using Godot;

namespace Nago.Skills;

/// <summary>
/// 技能的可编辑参数集合。把输入、能量、档位、视野和怪物联动参数放在资源中，
/// 方便策划在 Inspector 调整，也避免把暂定玩法数值散落到控制器逻辑里。
/// </summary>
[Tool, GlobalClass]
public partial class SkillProfile : Resource
{
    /// <summary>优先使用的输入动作；若动作尚未在项目中注册，控制器会回退到 ToggleKey。</summary>
    [Export] public string ToggleActionName { get; set; } = "skill_toggle";
    /// <summary>输入动作未注册时使用的默认按键；当前暂定为 L。</summary>
    [Export] public Key ToggleKey { get; set; } = Key.L;

    /// <summary>技能最大能量。</summary>
    [Export(PropertyHint.Range, "1,1000,1")] public float MaxEnergy { get; set; } = 100;
    /// <summary>技能开启时每秒消耗的能量。</summary>
    [Export(PropertyHint.Range, "0,1000,0.1")] public float EnergyDrainPerSecond { get; set; } = 5;

    /// <summary>开启后进入二档所需的累计时间。</summary>
    [Export(PropertyHint.Range, "0,600,0.1")] public float TierTwoAfterSeconds { get; set; } = 5;
    /// <summary>关闭聆听时使用的视野档案。</summary>
    [Export] public string DefaultMaskProfileId { get; set; } = "min_plus";
    /// <summary>一档扩大视野，二档沿用同一档案。</summary>
    [Export] public string TierOneMaskProfileId { get; set; } = "min";
    /// <summary>二档传给怪物系统的索敌范围倍率；谜题线索暂由扩展接口处理。</summary>
    [Export(PropertyHint.Range, "0.1,10,0.05")] public float TierTwoMonsterDetectionMultiplier { get; set; } = 1.5f;
    /// <summary>按配置校正不合法的暂定数值，避免运行时出现负能量或倒置阈值。</summary>
    public void Normalize()
    {
        MaxEnergy = Mathf.Max(1, MaxEnergy);
        EnergyDrainPerSecond = Mathf.Max(0, EnergyDrainPerSecond);
        TierTwoAfterSeconds = Mathf.Max(0, TierTwoAfterSeconds);
        TierTwoMonsterDetectionMultiplier = Mathf.Max(0.1f, TierTwoMonsterDetectionMultiplier);
        DefaultMaskProfileId = string.IsNullOrWhiteSpace(DefaultMaskProfileId) ? "min_plus" : DefaultMaskProfileId.Trim();
        TierOneMaskProfileId = string.IsNullOrWhiteSpace(TierOneMaskProfileId) ? "min" : TierOneMaskProfileId.Trim();
    }
}
