# 怪物行为契约

这个夹具只通过公开的 `WorldController`、`MonsterController` 和区域入口验证行为：

- 转场期间 `SceneTree.Paused` 为 true。
- 怪物完成楼梯转移后才更新 `CurrentAreaId`。
- 怪物从目标传送门中心进入，并保持 `Chasing`。

当前基线中的 `PortalEntryOffset` 会让最后一项失败；这是用户要求“任何传送门正中心进入”后应由怪物路径代理修复的回归基线。
