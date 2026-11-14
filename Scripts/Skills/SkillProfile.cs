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
    /// <summary>技能关闭时每秒恢复的能量。</summary>
    [Export(PropertyHint.Range, "0,1000,0.1")] public float EnergyRegenPerSecond { get; set; } = 12;
    /// <summary>技能开启时每秒消耗的能量。</summary>
    [Export(PropertyHint.Range, "0,1000,0.1")] public float EnergyDrainPerSecond { get; set; } = 5;

    /// <summary>开启后进入二档所需的累计时间。</summary>
    [Export(PropertyHint.Range, "0,600,0.1")] public float TierTwoAfterSeconds { get; set; } = 5;
    /// <summary>开启后进入三档所需的累计时间。</summary>
    [Export(PropertyHint.Range, "0,600,0.1")] public float TierThreeAfterSeconds { get; set; } = 12;

    /// <summary>关闭技能或进入一档时恢复的默认蒙版档案。</summary>
    [Export] public string DefaultMaskProfileId { get; set; } = "min_plus";
    /// <summary>一档使用的蒙版档案。</summary>
    [Export] public string TierOneMaskProfileId { get; set; } = "min";
    /// <summary>三档使用的蒙版档案。</summary>
    [Export] public string TierThreeMaskProfileId { get; set; } = "max";

    /// <summary>二档传给怪物系统的索敌范围倍率；谜题线索暂由扩展接口处理。</summary>
    [Export(PropertyHint.Range, "0.1,10,0.05")] public float TierTwoMonsterDetectionMultiplier { get; set; } = 1.5f;
    /// <summary>三档进入后等待触发怪物锁定请求的秒数。</summary>
    [Export(PropertyHint.Range, "0,60,0.1")] public float TierThreeMonsterDelaySeconds { get; set; } = 2;
    /// <summary>是否让三档请求使用怪物自身的最大索敌距离，而不是固定距离。</summary>
    [Export] public bool TierThreeUsesMonsterMaxDetectionDistance { get; set; } = true;

    /// <summary>按配置校正不合法的暂定数值，避免运行时出现负能量或倒置阈值。</summary>
    public void Normalize()
    {
        MaxEnergy = Mathf.Max(1, MaxEnergy);
        EnergyRegenPerSecond = Mathf.Max(0, EnergyRegenPerSecond);
        EnergyDrainPerSecond = Mathf.Max(0, EnergyDrainPerSecond);
        TierTwoAfterSeconds = Mathf.Max(0, TierTwoAfterSeconds);
        TierThreeAfterSeconds = Mathf.Max(TierTwoAfterSeconds, TierThreeAfterSeconds);
        TierTwoMonsterDetectionMultiplier = Mathf.Max(0.1f, TierTwoMonsterDetectionMultiplier);
        TierThreeMonsterDelaySeconds = Mathf.Max(0, TierThreeMonsterDelaySeconds);
        DefaultMaskProfileId = string.IsNullOrWhiteSpace(DefaultMaskProfileId) ? "min_plus" : DefaultMaskProfileId.Trim();
        TierOneMaskProfileId = string.IsNullOrWhiteSpace(TierOneMaskProfileId) ? "min" : TierOneMaskProfileId.Trim();
        TierThreeMaskProfileId = string.IsNullOrWhiteSpace(TierThreeMaskProfileId) ? "max" : TierThreeMaskProfileId.Trim();
    }
}
