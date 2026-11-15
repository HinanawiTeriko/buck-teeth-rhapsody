# nago-gamejam 项目交接

更新于 2026-11-15（北京时间）。当前剧情已接到教室 A（105）拾取乐谱碎片与学姐线索。

## 工作树与启动

- 当前开发目录为 `/home/teriko/Projects/games/nago-gamejam`，使用本地 `main`。剧情、美术、测试和导出配置从 `codex/cutscene-framework` 汇入。可用 `git log -1 --oneline` 查看当前提交，用 `git status --short` 查看新增改动。
- `/home/teriko/.codex/worktrees/player-death/nago-gamejam` 是早期死亡演出工作树。调试当前内容时，请从上面的开发目录打开 `project.godot`。Godot 读取打开的项目目录里的文件。
- 使用 Godot 4.7.2 Mono、C# 和 .NET 10，主场景为 `Scenes/Game.tscn`。A/D 或左右键移动，Shift 跑步，F 交互，L 聆听，B 开关豆奶背包，Esc 可关闭背包和课桌、密码箱等界面。
- 在玩家节点的检查器勾选 `DebugInvincible` 可避开常规索敌与死亡。验证 205 强制追逐的被抓重试时请关闭它。

## 已接入的剧情与配置

| 段落 | 可测试的流程与配置入口 |
| --- | --- |
| 宿舍 201 | 从 201 出生。右床下拾取乐谱，循环播放 `Dorm_a-Secret_Message` 并说「（什么声音？）」，二档聆听接「（琴声…）」。出房后音乐停止，返回时不会重播。行李箱先看特写，再进入四位密码界面。左右选位、上下在 1–7 循环，F 确认，Esc 退出。测试解为 `3515`，由 `SuitcaseLock.Combination` 配置。解开后依次查看日记、对白、宿舍钥匙。 |
| 聆听、豆奶与对话 | 一档扩大视野，持续开启到二档增加怪物索敌范围，并显示同层怪物方位。首次在走廊进入二档会出现红字警告。感知力靠背包里喝豆奶恢复。普通对话使用浅色框，显示说话人并逐字出现。 |
| 205 音乐室 | 首次靠近音乐地板触发开场。黑板、讲台和四音谜题可按任意顺序完成，两侧边界按 F 离开。讲台守则将 `110` 标红。当前四音序列为 `1, 3, 5, 7`，在 `Room205/Piano` 的 `NoteSequence` 配置。玩家根据黑板换算校长室电脑密码，当前为 `CEGB`。 |
| 205 至校长室追逐 | 解开四音后第一次离开 205 开始。怪物从右侧出现，往左跑到二楼 `Door04` 自动进入校长室，落在室内右侧。被抓时恢复本轮起点与聆听状态，再从「——！」重来。怪物在剧情追逐前待命，玩家入室后返回一楼第一个巡逻标记，开始两层循环。 |
| 校长室 | 电脑输入唱名字母，读完举报信才开放校规和三台设备。校规的 `120` 为红字。咖啡机首次调查给一片乐谱，空调与咖啡机开、除湿机关（合计 118）触发音乐与敲门。期间可移动、查看电脑和操作设备，音乐继续播放。音乐结束后等当前交互结束，再走砸门、对白和开锁。 |
| 一楼走廊 | 楼梯右侧黑幕和阻挡对齐楼梯贴图边缘，下楼后向左走。106 可按 F，只有「这是学姐的教室。」一句。右侧由 `story.floor_1.right_open` 控制，当前只有测试设置该标记，正式剧情尚无开放入口。 |
| 教室 A（105） | 首次进门后自动走到课桌前。桌面五张便签和中央划痕可点，右上角蓝色便签给出学姐的惊喜线索。首次关闭特写后播放独白、耳鸣和撕纸声，随后切换无便签远景。再次按 F 打开桌面，可点抽屉露出的乐谱。获得一份乐谱碎片后，「在这里。」叠在乐谱特写上，随后接学姐独白。以后仍能查看划痕。会话内回到 105 时保留无便签画面和已拾取状态。 |

105 的演出在 `Scenes/World/Rooms/Room105.tscn` 的 `Story`，课桌点击区在 `Scenes/Puzzles/ClassroomDesk105.tscn`。后续剧情可读取 `story.classroom_105.notes_removed` 和 `story.classroom_105.sheet_music_taken`。105 与校长室掉落共用 `item.sheet_music_fragment`，201 首次拾取的乐谱使用 `item.sheet_music`。

## 未完成与资产

| 项目 | 当前状态 |
| --- | --- |
| 教室 B 后续剧情 | 105 已给出便签和划痕线索。四道划痕对应的柜号、后续交互与开放条件仍需设计确认。 |
| 105 无便签远景 | 当前在原图上覆盖两块局部贴图。完整版本可沿用原图 3600 × 900 的画布和对齐，保留划痕，填入 `Room105/Story.CleanRoomArtwork`。带便签与无便签课桌特写、乐谱图均已有。 |
| 105 音效 | 耳鸣和撕纸使用占位 WAV。正式资源替换 `Room105/Story` 的 `TinnitusSound` 和 `TearSound`。 |
| 205 音效 | C 到 B 七个地板音目前由 `MusicRoomPuzzle` 合成。接入正式音色时保留唱名顺序和踩键、回放共用的逻辑。 |
| 校长室 | 敲门、砸门和开锁使用占位 WAV。电脑登录页使用原型控件，举报信正文和主配乐已接入。 |
| 死亡影片 | 常规被抓后淡至黑屏，影片未导入。主场景 `Death` 节点的 `DeathVideoStream` 已预留，可填写 Godot 支持的 `.ogv`。 |
| 豆奶图 | 正式 `Arts/Images/Objects/豆奶.png` 已导入。`Resources/Items/SoyMilk.tres` 仍指向占位图，背包和特写可共用正式图。 |
| 对话半身立绘 | 配表情绪已保存在 `DialogueLine.Emotion`，右侧立绘的运行时展示仍未接入。 |

## 构建、回归与导出

从项目开发目录运行：

```bash
dotnet build --nologo
godot-mono --headless --path . res://Tests/Fixtures/Room201PickupTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/PrincipalOfficeFlowTest.tscn -- --real-music
godot-mono --headless --path . res://Tests/Integration.tscn -- --classroom-105-only
godot-mono --path . --resolution 1280x720 res://Tests/Integration.tscn -- --classroom-105-only --capture /tmp/nago-classroom-105
godot-mono --headless --path . res://Tests/Integration.tscn
```

- 本次复测中，C# 构建零警告、零错误，201、205 至校长室、105 的无头专项均通过。此前使用校长室原曲的专项验证与 105 图形验证也已通过。105 专项覆盖音效时序、无便签状态、点击拾取和防重复领取。
- 全局集成在 `CheckWorldAndAllExits` 的「Portal arrives at its corresponding spawn marker.」断言处失败。此前也有相同失败记录，具体是哪扇门仍待定位。排查时可在断言输出源区域、门 ID、目标区域、期望落点和实际坐标。
- Windows Desktop x86_64 预设在 `export_presets.cfg`，输出为 `../output/声.zip`。目录内已有早期 ZIP，包含 EXE、PCK 和 .NET 运行文件。交付当前剧情前，用 Godot 4.7.2 Mono 对应模板重新导出，并在 Windows 解压验证启动。命令为 `godot-mono --headless --path . --export-release "Windows Desktop" "../output/声.zip"`。

## 资料入口

- [项目规范与工作流](docs/项目规范与工作流.md)与[项目结构与阅读路线](docs/项目结构与阅读路线.md)
- [演出描述规范](docs/演出描述规范.md)与[对白配表索引](Resources/Story/对白配表索引.md)
- [地图入口配置](docs/地图入口配置.json)。核对实际门位和出生点时，以当前 `Scenes/World/` 和 `Resources/World/` 配置为准。
- 旧会话历史可按会话 ID `01a1d95a-91be-7fd3-8f2c-c19e13f9c7a9` 查阅。本页记录的是当前工作树的状态。
