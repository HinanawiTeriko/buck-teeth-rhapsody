# nago-gamejam

Godot **4.7.2 Mono / C#**，目标框架 **.NET 10**。打开 `project.godot`，构建 C# 后按 **F5**；主场景是 `Scenes/Game.tscn`。

团队速查入口：[项目规范与工作流](docs/项目规范与工作流.md)，集中维护协作约定、目录职责、功能阅读路径、常见修改流程、验证命令与待确认事项。

首次理解项目可先读[项目结构与阅读路线](docs/项目结构与阅读路线.md)，其中包含场景包含树、基类／子类和模板关系，以及从按 F 到具体功能的调用路径。

探索音频已接入三种安全／附近怪物／索敌 BGM、玩家 walk／special_idle／idle 循环与怪物 walk／run 的距离衰减和左右声道；剧情音乐优先。默认附近与听音范围为同层 3000 世界像素，配置见[探索音频配置](docs/探索音频配置.md)。

```bash
dotnet build nago-gamejam.csproj
godot-mono --path .
```

## 在新设备继续开发

安装 Git、Godot **4.7.2 .NET（Mono）版**和 **.NET 10 SDK**，再克隆仓库。私有仓库需要使用有访问权限的 GitHub 账号认证；已配置 SSH 密钥时也可使用仓库的 SSH 地址。

```bash
git clone https://github.com/HinanawiTeriko/buck-teeth-rhapsody.git
cd buck-teeth-rhapsody
dotnet build nago-gamejam.csproj
```

用 Godot .NET 版打开克隆目录中的 `project.godot`，等待首次资源导入完成，再构建 C# 并按 F5。命令行中的 `godot-mono` 是本机引擎命令；其他设备可使用 Godot 编辑器或对应可执行文件。

图片、音频、场景、代码以及 `.uid` 和 `.import` 文件都随 Git 同步；`.godot/` 导入缓存和构建产物由新设备重新生成。游戏检查点 `user://cabinet-autosave.cfg` 位于 Godot 用户数据目录，需要保留试玩进度时单独复制。Windows 导出还需安装与引擎版本对应的导出模板。

切换设备前提交并推送当前改动，另一台设备开始开发前先拉取最新提交：

```bash
git add -A
git commit -m "Describe the current changes"
git push
# 在另一台设备的项目目录中执行
git pull --ff-only
```

## 基本操作

**A / D、← / →** 横向移动，按住 **Shift** 并移动可跑步，**F** 交互。玩家行走与跑步分别播放 `walk` 和 `run`，默认移动速度分别为 420 和 840 世界像素／秒，跑速随 `MoveSpeed` 保持两倍。静止时播放 `idle`。静止满 2 秒后播放一次 `special_idle`，播完回到 `idle`。首次触发后，玩家须再次实际跑动，再停止 2 秒，才能再次触发。

动画资源在 `Player.tscn → AnimatedSprite2D → SpriteFrames` 中配置。缺少可用的待机帧时，角色显示行走首帧。角色精灵、碰撞和地板高度沿用场景配置，`StandingHeight` 用于镜头取景。探索画面保留素材中原有的门牌与文字。

## 走廊与蒙版

- 一楼走廊：`Arts/Images/Worlds/map_layer1.png`。
- 二楼走廊：`Arts/Images/Worlds/map_layer2.png`。
- 两层共用前景：`Arts/Images/Grounds/foreground.png`。
- 当前可视范围：`Arts/Images/Masks/mask_min_plus.png`。
- `mask_max.png` 保留，暂未接入游戏逻辑。

每条走廊的固定 `Backdrop/Artwork` Sprite2D 使用整张背景，固定 `Foreground` Sprite2D 使用对应前景。两者同一原点、同一缩放，完整宽高一一对应；前景的 ZIndex 为 20，高于玩家的 10，所以会遮住角色。源图按高度映射到 1080 世界单位，走廊宽约 19196.21；镜头按窗口比例裁切显示，不把整条长走廊压缩成一屏，画面覆盖整个窗口。

17 个房间也已预置 `RoomForeground.tscn` 的 `Foreground` 实例，复用相连走廊的纹理、缩放与层级。房间前门 `Exits/FrontDoor` 的目标连接决定对应走廊门；两扇门处的前景采样严格对齐，使用实际门位，不依赖可能尚未同步的 `CorridorStart`。房间超出走廊或宽于一整条走廊时，前景按整张纹理首尾相接重复，绘制宽度保持与房间一致，不在运行时生成额外前景节点。

纵向按 `房间 WalkY − 走廊 WalkY` 平移，201 当前约向下偏移 75px；调整地板时同步变化。已连接房间在场景中保存了初始预览，运行时会按实际门和地板刷新；修改门连接后，在启动或再次进入房间时重新解析。107 前门尚未连接，前景节点保留但隐藏，补齐连接后自动启用。

`Scenes/Effects/VisibilityMask.tscn` 是主场景中预置的 CanvasLayer，包含固定 ColorRect 与 `Shaders/VisibilityMask.gdshader`。`VisibilityMask.cs` 在绘制前读取玩家实际画布坐标，移动、镜头跟随、上下楼、进入房间和窗口变化后均使用同一个玩家位置；蒙版范围之外也持续遮挡，避免边缘漏光。小房间改变镜头倍率时，可视开口仍保持相同的屏幕比例。

Inspector 可调整：

| 属性 | 用途 |
| --- | --- |
| `MaskTexture` | 当前实际使用的纹理，由档案切换自动更新 |
| `SourceSize` | 当前档案的源图尺寸，三张图均为 31496 × 1772 |
| `SourceAnchor` | 当前档案的开口锚点；不能跨档案复用 |
| `TargetOffset` | 蒙版相对玩家的偏移 |
| `RangeScale` | 当前档案的范围倍率 |
| `Profiles` | 预置 `min`、`min_plus`、`max` 三个档案 |

切换蒙版使用：

```csharp
game.VisibilityMask.SetMaskProfile("min");
game.VisibilityMask.SetMaskProfile("min_plus");
game.VisibilityMask.SetMaskProfile("max");
```

`SetMaskProfile()` 会同时更新纹理、原图尺寸、锚点和范围倍率，因此不会因为换图而沿用旧锚点。`SetMask(texture, sourceSize, sourceAnchor)` 仍保留给临时或外部生成的自定义蒙版；正式内容优先使用三个档案。

按 **L** 开关「聆听」。开启后消耗感知力，一档扩大视野，持续聆听进入二档后提高怪物索敌范围，并显示同层怪物方位。部分交互可通过 `DialogueInteractable.TierTwoDialogue` 指定二档专属台词。首次带着二档进入走廊或在走廊升到二档时会出现一次警告。感知力耗尽即关闭，地图里的豆奶拾取后存进背包。按 **B** 打开或收起背包，也可按 **Esc** 收起。点击豆奶并选择喝下可恢复感知力，201 房间内的占位豆奶默认恢复 40 点。档位与消耗参数位于 `Resources/Skills/DefaultSkillProfile.tres`。

## 对话与怪物

`Scenes/UI/DialogueBox.tscn` 是独立对话框场景。`DialoguePanel` 支持传入本次会话文本、运行时替换当前台词或追加台词；默认暂停场景树，也可以通过 `DialoguePausePolicy` 切换为只占用输入或允许世界继续运行。剧情文本资源放在 `Resources/Story/`。

对话框共用预置 `DialoguePortrait.tscn` 显示右侧半身立绘，情绪映射在 Inspector 配置。平和使用最新 `平和.png`，疑惑使用已改名的原问号图，紧张／应激／苦笑用同名图，感动／悲哀用 `悲伤.png`。`DialogueLine.PortraitPolicy` 可指定按情绪换图、保留当前图或隐藏；纸条等只保留同段已有立绘，录音与行李箱首次提示隐藏。`SetCurrentLine` 替换整句元数据，结束和取消会清理立绘。

`Scenes/Actors/Monster.tscn` 使用 `AnimatedSprite2D` 和可替换的 SpriteFrames。把任意数量的 `Scenes/World/MonsterPatrolMarker.tscn` 放到正式区域后，怪物会按 group 动态发现标记；巡逻／追击速度、仇恨距离、脱战距离、动画键和区域切换等待都可以在 Inspector 调整。怪物巡逻时播放 `walk`，追击时播放 `run`，默认 `ChaseSpeed` 为 600 世界像素／秒。

玩家过门或上下楼时，只有同区、画面内且正在追击玩家的怪物才会沿玩家刚使用的入口跟随。玩家淡入淡出期间冻结怪物，过场结束后怪物才走向源入口，等待 `TransitionFollowDelay`，再从目标入口中心进入并按索敌范围重新确认仇恨。玩家提前折返时，怪物留在同区继续追击。

玩家从 201 的 `Spawns/Initial` 出发，`World/Monsters/MainMonster` 从一楼男厕所门外出发。其 `school_corridors` 路线由 `World/Monsters/PatrolMarkers` 下的四个端点组成：一楼男厕所口 → 一楼右端 → 二楼左端 → 二楼右端 → 一楼男厕所口。跨层自动走现有楼梯。新增标记时沿用相同的 `RouteId`，并设置唯一的 `Order`。全局标记可按坐标匹配所在楼层走廊，室内标记放到对应房间下或显式填写 `AreaId`。

对话和怪物的单场景测试入口是 `Tests/MonsterDialogueTest.tscn`：

```bash
godot-mono --path . res://Tests/MonsterDialogueTest.tscn
```

测试场景沿用主场景的 201 出生点和怪物巡逻路线，并由测试夹具把蓝色的 `TestDialogueObject` 临时加入一楼走廊起始段。走到物体附近按 F，即可逐句测试 [Resources/Story/TestDialogue.tres](Resources/Story/TestDialogue.tres) 中的对话；测试物体不会写回正式地图。测试场景的 201 右侧床底下有乐谱和行李箱。它们进入最小视野且距玩家 160 世界像素以内时显示 F，最近的一项全亮，其余半透明；按 F 拾取乐谱或查看行李箱。

## 怪物警示与道具特写

二档技能用红边提示同层怪物的左右方位。怪物追击时使用更明显的红边；同区距离达到 `Game/MonsterWarning` 的 `NearestDistance`（默认 600 世界像素）时，使用最强警示。

拾取物通过 `PickupInteractable.Item` 指定 `ItemDefinition`。`ShowPickupCloseUp` 开启时，拾取后暂停并显示 `CloseUpArtwork`；未配置特写图时使用 `Icon`，两者均留空时显示道具名称。按 F、Esc 或点击继续按钮恢复游戏。钥匙、乐谱、日记、唱片和学姐的信的资源位于 `Resources/Items/`，在放置拾取物时可直接引用。

## 被怪物追上

调试时可在 `Scenes/World/World.tscn` 选中 `Player`，在 Inspector 勾选 `Debug Invincible`。默认关闭。开启时怪物会解除对玩家的追击，碰撞不会触发死亡。

玩家和怪物在同一区域、碰撞形状重叠时，游戏进入死亡流程并停止操作。画面在 1 秒内淡至全黑，再播放一次死亡影片。影片槽留空或影片播放完毕时保持黑屏。

在 `Scenes/Game.tscn` 中选中 `Death` 节点，在 Inspector 的 `DeathVideoStream` 中指定视频资源。Godot 内置支持 Ogg Theora（`.ogv`）。可先把 MP4 源片转为 `.ogv`，再把影片放入项目并拖到资源槽。直接使用 MP4 需要提供兼容的 GDExtension 解码器。[Godot 视频格式与转换说明](https://docs.godotengine.org/en/stable/tutorials/animation/playing_videos.html)

## 房间与入口编辑

每个房间和走廊的角色站位由 **`Solids/Ground` 碰撞形状的上边缘**决定。打开对应 `.tscn`，选中 `Solids/Ground`，调整 `Position.Y` 即可单独改变该区域的站立高度；矩形地板上边缘为 `中心 Y − 高度 / 2`，节点缩放和父节点位移也会参与换算。`WorldAreaBase.GroundPath` 可指定其他预置地板节点，当前要求地板保持水平。旧的固定 `WalkY` 场景字段已移除，代码中的只读 `WalkY` 现在实时返回地板高度。

角色进入区域、待机和横向移动时，脚底均对齐该地板；镜头和视野蒙版跟随新的位置。门／楼梯的到达点、距离锚点和范围碰撞也随地板同步，无需同步修改每扇门的 Y。门根节点和美术的变换保留原配置，角色尺寸也保持原配置；演出或躲藏期间允许单独控制角色位置，恢复探索后重新站回地板。

世界中预置 **18 个房间场景**：101–107、201–207、两层卫生间、二楼放映室（内部 ID `Broadcast2`）及校长室。当前 201、205、105、106、101、校长室有室内资源；12 个空房间的双向传送配置和走廊未知入口已删除，楼梯保留。106 在乐谱拼好后开放，101 在 106 视频剧情读完后开放。所有长期节点预置于场景树。

门牌能辨认的入口先连接到同名房间；未明确的无门牌门、其他房间后门、107 的对应关系等待设计方补充。201 已确认为只有前门，其后门节点已移除。其余待配置入口保留碰撞体，以 `InteractionEnabled = false` 及 `metadata/mapping_pending = true` 标记，不会误跳进其他房间。两层各 11 个画面门位均有独立节点，两层中央楼梯已对齐并互通。

编辑入口时直接打开：

- `Scenes/World/Corridor1.tscn` 或 `Corridor2.tscn`。
- `Doors/Door01` 至 `Doors/Door11` 按图片**从左到右**编号。
- `Exits/StairsLeft` 是图片**中央楼梯**；节点名保留用于已有接口兼容。
- 房间的 `Exits/FrontDoor` / `Exits/BackDoor` 保留固定交互区域；201 只有 `FrontDoor`。

移动入口根节点即可调整位置；展开入口后，可以继续编辑 `CollisionShape2D`。当前脚本不再在 `_Ready()` 或编辑器刷新时重摆节点，不会覆盖手动调整。

每个入口的关键字段：

| 字段 | 用途 |
| --- | --- |
| `TargetAreaId` | 目标区域，如 `room_101`、`corridor_1` |
| `TargetSpawnId` | 目标入口的 `ArrivalId`，如房间 `Front` 或走廊 `Door11` |
| `ArrivalId` | 其他入口返回这里时使用的标识，区域内应唯一 |
| `ArrivalOffset` | 相对入口的到达偏移；X 决定水平落点，最终 Y 统一投影到目标地板 |
| `InteractionEnabled` | 配置完成后启用 |
| `InteractionRadius` | 玩家距离交互锚点的最大距离 |

返回位置的 X 跟随入口根节点与 `ArrivalOffset.X`，Y 跟随目标区域地板，因此修改门位后不必再手动同步返回出生点。房门和楼梯共用入口节点作为落点。独立的 `Spawns/Initial` 标记用于 201 出生点和走廊测试位置。玩家全局楼层水平坐标由 `World.Location` 提供，区域切换保留已有实例与状态，并停用非当前区域的碰撞。

源图门位、世界坐标和待配置状态记录在 `docs/地图入口配置.json`。它是本轮接入记录；手动编辑场景后以场景为准，不会用 JSON 重置节点。

除已配置的 201 外，房间尺寸继续使用已有占位值；其他房间的正式大小、门位对应关系和室内资产等待后续设计配置。

## 201 宿舍的素材与楼层映射

`Scenes/World/Rooms/Room201.tscn` 采用现有 `dorm_base.png`，源尺寸 **3600 × 900**，`Artwork` 单独等比缩放 **1.2**，得到 **4320 × 1080**。`centered = false`、局部原点 `(0, 0)`，房间根节点保持 `Scale = (1, 1)`；`dorm_no_book.png` 尺寸相同，后续可以替换同一个 Sprite 的纹理并复用布局，不在本轮自动触发换图。

已确认 201 **只有前门**。素材门中心约在源 X=290，转换为房间局部 X=348。当前编辑器中的地板中心 Y≈1021.41、厚度 40，因此脚底高度为 **Y≈1001.41**；以后继续以场景中的 Ground 上边缘为准。前门根节点原有 Y≈926.41 保留，运行时交互范围和到达点自动对齐地板。左右墙分别对应局部 X=0、4320，地面碰撞覆盖完整房间，镜头使用该房间独立边界。

楼层水平坐标继续使用一比一距离映射，以前门作为室内外连接点：

```text
房间映射起点 = 走廊前门 X - 室内前门局部 X
             = 18467.268623 - 348
             = 18119.268623

楼层 X = 房间映射起点 + 室内局部 X
```

因此，201 的楼层映射范围为 **[18119.27, 22439.27]**，走廊右边界约 **19196.21**，约 **75%** 的房间范围位于走廊右端外。坐标不截断、不压缩回走廊长度；玩家在宿舍深处时，走廊大部分内容自然位于其左侧。前门楼层坐标仍严格对齐，离开时通过 `FrontDoor → corridor_2 / Door11` 返回原走廊门口。

```text
走廊：0 ──────────────────────────── 前门18467 ── 右边界19196
201：                           左边界18119 ─ 前门18467 ───────────── 右边界22439
```

`Room201.tres` 保存宽度、`CorridorStart` 和 `FrontDoorOffset`；`Room201.tscn` 保存实际根节点位置、贴图变换、门和边界碰撞。修改房间空间映射时须同步资源与场景；修改室内前门位置时应相应调整映射起点，使其仍对齐走廊门口。脚本不会在运行时覆盖编辑器手动布局。详细接入数值同时记录于 `docs/地图入口配置.json` 的 `room_layouts["201"]`。

## 导入报错修复

已分别复现并修复两类错误：

1. 走廊、蒙版及前景原尺寸均为 **31496 × 1772**，超过本机 GPU 的单张纹理尺寸限制，触发 `Texture dimensions exceed device maximum`，随后出现未初始化 RID 错误。现在六份 `.png.import`（含 `mask_min_plus.png`）都设置 `process/size_limit = 16384`，引擎内导入尺寸为 16384 × 921；源 PNG 不变。项目的纹理默认导入设置也使用该上限，后续新增图片会自动限制尺寸。Sprite2D 的变换补偿导入缩放，背景世界尺度和门位继续使用原图基准。
2. 原来的编辑器布局脚本引用自定义资源时，资源以普通 `Godot.Resource` 形式加载，触发向 `RoomDefinition` 的 `InvalidCastException`。资源类已补上 `[Tool]`，同时移除了编辑器自动重摆地图的行为。重新扫描资产和加载场景已验证无上述错误。

已有编辑器错误面板中的历史记录不会自动消失；可清空历史后重新导入或运行查看新增输出。

## 接口

公共协议在 `Scripts/Contracts/GameplayContracts.cs`。`InteractionContext` 提供玩家、区域、剧情状态、道具、谜题、对话与演出服务。探索时无 UI；对话与谜题的固定宿主仍预置在 Hud 中，默认隐藏，原型按钮文字也已清空。

| 接口／基类 | 接入入口 |
| --- | --- |
| `IInteractable` / `InteractableBase` | `Scenes/Interaction/Interactable.tscn` |
| `IWorldService` / `WorldAreaBase` | `Scenes/World/World.tscn` |
| `IInventory` / `InventoryService` | `ItemDefinition` |
| `IDialogueService` / `DialoguePanel` | `DialogueData` / `DialogueLine` |
| `IPuzzle` / `PuzzleBase` | `Scenes/Templates/Puzzle.tscn` |
| `ICutscene` / `CutsceneBase` | `Scenes/Cutscenes/AnimationCutscene.tscn` |

固定交互对象先在房间或走廊场景中实例化模板，再配置资源并附加脚本。临时谜题会话允许由 PuzzleHost 实例化其已有 PackedScene，关闭后释放。`GameState` 使用一次性输入占用句柄防止探索、对话、谜题、演出和切换同时接收玩家操作。

校长室的敲门资源与节奏配置位于 `Scenes/World/Rooms/PrincipalOffice.tscn` 的 `Story/DoorCutscene`：`KnockSound` 使用 `Arts/Audio/SFX/敲门_单声.ogg`，`SpeechDelaySeconds` 控制音乐开始到首次敲门前的等待，首声播完后显示「…谁？」。`KnockStartIntervalSeconds`、`KnockEndIntervalSeconds` 控制后续敲击开始之间的间隔，默认从 2.1 秒逐渐缩短至 0.3 秒，`KnockPeakLeadSeconds = 3` 使音乐最后 3 秒保持该间隔。`DoorSound.VolumeDb` 已从 -3 提高到 0（增加 3 dB）。保持单声资源不循环，使用预置 `DoorSound` 的四路叠加播放保留余音。音乐与后续敲门在设备特写期间继续播放。

205 音乐室背景使用 `Arts/Images/Rooms/MusicRoom/music_room_add_rule_board.png`，原讲台守则交互已移至墙上公告栏 `Room205/RuleBoard`，水平位置约 1110。公告栏使用预置 `DialogueInteractable` 直接显示课堂守则，`110` 为红字，不打开物品特写；黑板的音高表特写使用相同的新背景资源。

## 验证

105 拾取乐谱后出门会提示返回音乐室，205 最左谱架使用正式五片拼图，完成后单独展示乐谱特写。随后前往 106，拖放四拍音符解出 `7985`，直接进入 NPC-CG 视频剧情；读完后前往 101，按桌面划痕的长边数量输入 `1131`，领取唱片并阅读学姐的信。取消、重进保留进度，已拿物品不重复奖励。配置见[乐谱拼图配置](docs/乐谱拼图配置.md)与[106／101 剧情配置](docs/106与101剧情配置.md)。

```bash
dotnet build nago-gamejam.csproj
godot-mono --headless --editor --path . --quit
godot-mono --headless --path . res://Tests/Integration.tscn
godot-mono --headless --path . res://Tests/Fixtures/StaffNotePuzzleTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/Classroom106FlowTest.tscn
godot-mono --headless --path . res://Tests/Fixtures/Dorm101EndingTest.tscn
godot-mono --path . res://Tests/Fixtures/AssetImport.tscn --quit-after 8
```

C# 构建 0 警告、0 错误；当前无界面集成通过 2317 项断言，实际图形集成通过 2397 项断言。音符拖放、106 视频、101 保险柜的无头和图形专项均通过；五片拼图、空房间清理与 205／校长室专项复测通过。205 前后门到达点向室内偏移 24 像素，消除玩家碰撞体与墙重叠导致的约 9 像素移动；门根位置和角色碰撞配置保留。编辑器场景加载与测试日志无 ERROR 或 WARNING。

可保存引擎实际画面：

```bash
godot-mono --path . res://Tests/Integration.tscn -- --capture /absolute/output/directory
```
