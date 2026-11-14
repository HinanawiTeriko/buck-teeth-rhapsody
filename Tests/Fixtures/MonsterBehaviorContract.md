# 怪物行为契约

运行 `godot-mono --headless --path . res://Tests/Fixtures/MonsterBehaviorContractTest.tscn` 验证以下行为。

- 玩家回到一楼测试出生点后保持静止，怪物经过男厕所门口仍留在走廊追击。
- 玩家转场时暂停场景树。切区前取消会恢复暂停状态并保留原追击。
- 怪物走到源楼梯后才切换区域，并从目标入口中心继续追击。
- 玩家在怪物抵达前折返时，怪物原地恢复追击，旧路径不会再次触发。玩家继续通过第二道门时，第一段追击路径也会撤销。
- 玩家从远处调用世界服务切区时，怪物不会被送进未使用的源门。
- 跨层巡逻途中玩家进入房间，怪物仍经楼梯前往自己的巡逻点。

`MonsterFloor2RoomTrace.tscn` 另外验证玩家静止在入口时的追击、二楼到 201 的完整路径，以及入室后的索敌范围和脱战退回走廊。

完整巡逻另用 `godot-mono --headless --fixed-fps 60 --path . res://Tests/Fixtures/MonsterBehaviorContractTest.tscn -- --patrol-loop` 验证。玩家原地留在 201，怪物以正式速度依次走完两层端点、两次楼梯并开始下一圈。
