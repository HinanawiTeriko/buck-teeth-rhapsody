# 技能资源

`DefaultSkillProfile.tres` 保存技能的暂定默认参数，可在 Inspector 中复制或调整。

`SkillController` 只发布扩展事件，不直接依赖蒙版和怪物实现：

- `MaskProfileRequested`：交给 `VisibilityMask.SetMaskProfile()`。
- `MonsterDetectionMultiplierRequested`：交给怪物系统调整索敌范围。
- `MonsterCaptureRequested`：三档延迟结束后，请怪物系统按自身最大索敌距离传送并强制锁定。
- `PuzzleHintRequested`：二档线索扩展点，当前不提供具体线索。

`Scenes/Skills/SkillController.tscn` 和 `Scenes/UI/SkillHud.tscn` 都是可预置的固定节点；调度者接入 `Game.tscn` 时应保持场景优先原则。
