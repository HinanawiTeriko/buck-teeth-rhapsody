# 剧情文本资源

这里保存剧情、对话、线索和演出使用的文本资源。

- 当前运行时直接支持 Godot `Resource` 格式的 `.tres` 对话资源：根资源是 `DialogueData`，`Lines` 数组中的每项是 `DialogueLine`。
- `DialogueInteractable.Dialogue` 指向一个 `.tres` 后，按 F 时会交给 `DialoguePanel.ShowAsync()` 播放。
- 代码也可以绕过资源，调用 `ShowTextAsync()` 或 `ShowLinesAsync()` 传入临时文本。
- JSON、CSV、Markdown 和纯文本可以先作为剧情源文件放在这里，但当前没有自动解析器；要使用它们，需要后续增加导入脚本，把内容转换成 `DialogueData` 或运行时台词列表。
- 示例资源：[TestDialogue.tres](TestDialogue.tres)。

最小结构如下：

```text
DialogueData
└── Lines
	├── DialogueLine { Speaker, Text }
	├── DialogueLine { Speaker, Text }
	└── DialogueLine { Speaker, Text }
```

正式剧情内容应放在这里，不要散落到场景或业务脚本中。

演出段落、逐条台词和互动等待的填写示例见 [演出描述规范](../../docs/演出描述规范.md)。

配表中的对白资源位于 `Scripted/`。按房间、文本 ID 或触发时机查找，见 [对白配表索引](对白配表索引.md)。
