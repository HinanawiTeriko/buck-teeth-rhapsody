using Godot;

namespace Nago.UI;

/// <summary>
/// 固定界面宿主，子场景包含默认隐藏的 Dialogue 与 Puzzles。
/// 当前探索画面不显示顶栏、操作提示或物品说明；此节点仅保留面板归属与 CanvasLayer 层级。
/// </summary>
public partial class Hud : CanvasLayer { }
