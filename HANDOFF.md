# nago-gamejam 项目交接

更新于 2026-11-15（北京时间）。已接通回音乐室拼乐谱、106 四拍音符密码与 NPC 视频剧情、101 宿舍保险柜和信件结尾。密码分别为 `7985` 与 `1131`；全局门落点回归已修复。

新增探索音频：三种 Hall BGM 在所有探索区域按安全／附近怪物／索敌切换，剧情音乐优先。玩家 walk、special_idle、idle 与怪物 walk、run 循环音效已接入；怪物用同层 3000 距离衰减及左右声道，参数可配。`player_walking.ogg` 是 Opus，已保留源并新增兼容 Vorbis 副本。配置与专项见 `docs/探索音频配置.md`。

音频验证：构建零警告、零错误；无头与实际图形音频专项通过真实混音的远近／左右声道验证，角色动作、37 项怪物契约及校长室流程复测通过。全局无头集成通过 2317 项；补齐最后一个测试演出 QueueFree 后的两帧收尾，退出资源警告复测已消失。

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
| 205 音乐室 | 已使用 `music_room_add_rule_board.png` 有公告栏版背景。首次靠近音乐地板触发开场。黑板、墙上公告栏和四音谜题可按任意顺序完成，两侧边界按 F 离开。公告栏交互点为 `Room205/RuleBoard`，按 F 直接显示「课堂守则：合唱音量必须大于110分贝」，`110` 标红，不打开物品特写。当前四音序列为 `1, 3, 5, 7`，在 `Room205/Piano` 的 `NoteSequence` 配置。玩家根据黑板换算校长室电脑密码，当前为 `CEGB`。 |
| 205 至校长室追逐 | 解开四音后第一次离开 205 开始。怪物从右侧出现，往左跑到二楼 `Door04` 自动进入校长室，落在室内右侧。被抓时恢复本轮起点与聆听状态，再从「——！」重来。怪物在剧情追逐前待命，玩家入室后返回一楼第一个巡逻标记，开始两层循环。 |
| 校长室 | 电脑输入唱名字母，读完举报信才开放校规和三台设备。校规的 `120` 为红字。咖啡机首次调查给一片乐谱，空调与咖啡机开、除湿机关（合计 118）触发音乐。默认等待 4 秒并等当前交互结束后，先完整播放 `敲门_单声.ogg`，再显示「…谁？」。后续敲门从 2.1 秒逐渐加快，在音乐结束前 3 秒达到 0.3 秒并保持至结束，允许余音叠加；DoorSound 音量从 -3 提高至 0 dB。期间可移动、查看电脑和操作设备，音乐与后续敲门继续播放。音乐结束后等当前交互结束，再走砸门、对白和开锁。 |
| 一楼走廊 | 楼梯右侧黑幕和阻挡对齐楼梯贴图边缘，下楼后向左走。拼好乐谱前，106 按 F 保留「这是学姐的教室。」；拼好后可进入。106 视频及主角后续对白完整读完后设置 `story.floor_1.right_open`，允许到右侧 101 宿舍。 |
| 教室 A（105） | 首次进门后自动走到课桌前。桌面五张便签可点，右上角蓝色便签给出学姐的惊喜线索；划痕说明对白和点击区已移除，图片中的划痕保留。首次关闭特写后播放独白、耳鸣和撕纸声，随后切换无便签远景。再次按 F 打开桌面，可点抽屉露出的乐谱。获得一份乐谱碎片后，「在这里。」叠在乐谱特写上，随后接学姐独白。以后仍能打开课桌特写。会话内回到 105 时保留无便签画面和已拾取状态。 |
| 回音乐室拼乐谱 | 105 拾取后首次成功出门，播放「乐谱碎片好像凑齐了，去音乐教室用乐谱架拼起来看看吧。」（平和）。205 最左谱架打开正式美术界面，点击外围「待拼图1–5」后，谱架上出现对应「拼图1–5」，退出保留进度。五片放好后单独放大展示「拼好的乐谱」与「这样就…完成了。」（平和），对白结束后继续查看，以后也可重看。详见 `docs/乐谱拼图配置.md`。 |
| 教室 B（106） | 使用正式「教室2.png」，室内右侧多媒体按 F 看视频备份特写后进入四拍拖放。五线谱从顶线到下线依次为 1–9，四拍从左至右放出 `7985` 后直接播放视频剧情。全程保留 NPC-CG，逐句对白隐藏主角立绘；「那我来划！」后有可配停顿和空音效入口。视频结束先停音频、隐藏 CG，再显示温柔声音和六句主角对白。已解锁后重看或中断重试无需重解音符密码。 |
| 宿舍 B（101） | 106 视频读完后开放右侧 Door11。复用无乐谱宿舍图，保险柜为预置占位。按四道划痕长边数输入 `1131`，首次依次领取并展示唱片和信；信件全文可滚动阅读，读到页尾后可按「读完」。取消、重进房间保留解锁与展示进度，物品不重复领取，信和唱片可重看。 |

空房间清理：12 个未接入室内背景的房间没有双向传送配置，走廊中未知目标的空入口也已删除。201、205、105、106、101、校长室与两层楼梯保留传送；106、101 随剧情开放。空房间场景和定义保留供后续接入资源。

105 的演出在 `Scenes/World/Rooms/Room105.tscn` 的 `Story`，课桌点击区在 `Scenes/Puzzles/ClassroomDesk105.tscn`。后续剧情可读取 `story.classroom_105.notes_removed` 和 `story.classroom_105.sheet_music_taken`。105 与校长室掉落共用 `item.sheet_music_fragment`，201 首次拾取的乐谱使用 `item.sheet_music`。

## 未完成与资产

| 项目 | 当前状态 |
| --- | --- |
| 教室 B（106）音频 | 录音与划木桌正式音效尚缺，按已确认方案留空。配置位于 `Room106/Recording` 的 `RecordingAudio`、`ScratchSound`、`ScratchPauseSeconds`。当前使用 NPC-CG 与手动推进对白。 |
| 宿舍 B（101）保险柜美术 | 已按确认复用 `dorm_no_book.png`，保险柜色块标记 `metadata/artwork_placeholder = true`；后续替换 `Room101/Safe/Visual` 与 `DormSafeLock/LockView`，保留密码、点击区和奖励逻辑。 |
| 105 无便签远景 | 当前在原图上覆盖两块局部贴图。完整版本可沿用原图 3600 × 900 的画布和对齐，保留划痕，填入 `Room105/Story.CleanRoomArtwork`。带便签与无便签课桌特写、乐谱图均已有。 |
| 105 音效 | 耳鸣和撕纸使用占位 WAV。正式资源替换 `Room105/Story` 的 `TinnitusSound` 和 `TearSound`。 |
| 205 音效 | C 到 B 七个地板音目前由 `MusicRoomPuzzle` 合成。接入正式音色时保留唱名顺序和踩键、回放共用的逻辑。 |
| 校长室 | 敲门已接入 `Arts/Audio/SFX/敲门_单声.ogg`，首声时机和递减间隔由 `Story/DoorCutscene` 控制，间隔可在 Inspector 调整。砸门和开锁仍使用占位 WAV。电脑登录页使用原型控件，举报信正文和主配乐已接入。 |
| 死亡影片 | 常规被抓后淡至黑屏，影片未导入。主场景 `Death` 节点的 `DeathVideoStream` 已预留，可填写 Godot 支持的 `.ogv`。 |
| 豆奶图 | 正式 `Arts/Images/Objects/豆奶.png` 已导入。`Resources/Items/SoyMilk.tres` 仍指向占位图，背包和特写可共用正式图。 |
| 对话半身立绘 | 已接入右侧半身立绘，按 `Emotion` 换图。平和使用最新 `平和.png`；原带问号的平和图已改名 `疑惑.png`；紧张、应激、苦笑使用同名图，感动／悲哀使用 `悲伤.png`。纸条等环境文字不主动显示立绘，同段已有则保留；录音与行李箱首次提示明确隐藏。低落1／2暂未分配。 |
| 乐谱与划痕密码 | 已确认：四拍谱位 `7985` 解锁 106 视频；四道划痕的长边数 `1131` 打开 101 保险柜。配置入口与剧情标记见 `docs/106与101剧情配置.md`。 |

## 构建、回归与导出

从项目开发目录运行：

```bash
dotnet build --nologo
godot-mono --headless --path . res://Tests/Fixtures/ExplorationAudioTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/StaffNotePuzzleTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/Classroom106FlowTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/Dorm101EndingTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/DialoguePortraitTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/SheetMusicAssemblyTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/EmptyRoomPortalsTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/Room201PickupTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/PrincipalOfficeFlowTest.tscn -- --real-music
godot-mono --headless --path . res://Tests/Integration.tscn -- --classroom-105-only
godot-mono --path . --resolution 1280x720 res://Tests/Integration.tscn -- --classroom-105-only --capture /tmp/nago-classroom-105
godot-mono --headless --path . res://Tests/Integration.tscn
```

- 本次复测中，C# 构建零警告、零错误，201、205 至校长室、105 的无头专项均通过。此前使用校长室原曲的专项验证与 105 图形验证也已通过。105 专项覆盖音效时序、无便签状态、点击拾取和防重复领取。
- 敲门节奏最新复测：短音轨与校长室原曲专项均通过，覆盖最后 3 秒的实际 0.3 秒敲击间隔、首声先于「…谁？」、设备特写期间继续播放和后续砸门／开锁；DoorSound 基础音量提高 3 dB。日志无 ERROR／WARNING。
- 立绘专项通过六种表情、环境文字保留、无立绘提示、替换／取消、道具与谜题叠层；图形验证已检查右侧半身、长对白与特写。五片拼图专项及图形验证通过；106 与 101 接入后，空房间专项复测通过，剩余 12 个空房间无传送点。
- 清理空房间传送后，怪物行为契约专项通过 37 项断言，验证走廊追击与跨层流程。
- 2026-11-15 续接验证：C# 构建零警告、零错误；四拍音符、106 完整流程、101 保险柜专项的无头与图形验证均通过。五片拼图、空房间清理及 205／校长室专项复测通过。
- 全局集成现已通过：无头 2317 项、真实图形 2397 项断言。原失败定位到 205 前门局部 X=72 与角色碰撞半径约 81 的重叠，物理恢复将玩家向右推约 9.3。保留门根位置，以 `ArrivalOffset.X = 24 / -24` 将前后门落点移入室内，消除重叠；测试失败消息也补齐源门、目标入口和坐标。
- Windows Desktop x86_64 预设在 `export_presets.cfg`，输出为 `../output/声.zip`。目录内已有早期 ZIP，包含 EXE、PCK 和 .NET 运行文件。交付当前剧情前，用 Godot 4.7.2 Mono 对应模板重新导出，并在 Windows 解压验证启动。命令为 `godot-mono --headless --path . --export-release "Windows Desktop" "../output/声.zip"`。

## 资料入口

- [项目规范与工作流](docs/项目规范与工作流.md)与[项目结构与阅读路线](docs/项目结构与阅读路线.md)
- [演出描述规范](docs/演出描述规范.md)与[对白配表索引](Resources/Story/对白配表索引.md)
- [对白核对与确认记录](docs/对白核对与待确认.md)，记录新版表同步结果与 E1–E5、U1–U17 的已确认情绪。
- [乐谱拼图配置](docs/乐谱拼图配置.md)。
- [106 与 101 剧情配置](docs/106与101剧情配置.md)，包括密码规则、音频和占位图入口。
- [探索音频配置](docs/探索音频配置.md)，包括三种 BGM 的优先级、角色循环与怪物距离声道。
- [地图入口配置](docs/地图入口配置.json)。核对实际门位和出生点时，以当前 `Scenes/World/` 和 `Resources/World/` 配置为准。
- 旧会话历史可按会话 ID `01a1d95a-91be-7fd3-8f2c-c19e13f9c7a9` 查阅。本页记录的是当前工作树的状态。
