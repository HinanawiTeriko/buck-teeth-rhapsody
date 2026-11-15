# 聆听资源

`DefaultSkillProfile.tres` 保存感知力上限、消耗速度、升到二档所用时间和怪物索敌倍率。关闭后感知力保持当前值，拾取 `Resources/Items/SoyMilk.tres` 可按 `PerceptionRestore` 补充。

`SkillController` 通过 `MaskProfileRequested` 切换基础视野，通过 `MonsterDetectionMultiplierRequested` 调整怪物索敌，通过 `PuzzleHintRequested` 通知二档线索系统。`Game/MonsterWarning` 在二档按统一楼层坐标显示同层怪物方位。追击优先使用警示红边，近距阈值是 `NearestDistance`。

`DialogueInteractable.TierTwoDialogue` 可填入二档专属对白。默认对白放在 `Dialogue`。首次在走廊使用二档的警告由 `ListeningCorridorWarning` 播放，每局一次。
