using Godot;

namespace Nago.Dialogue;

/// <summary>共享对话框的预置半身立绘；按主角情绪选图，支持环境文字保留和明确隐藏。</summary>
public partial class DialoguePortrait : TextureRect
{
    /// <summary>情绪原值到半身纹理的对应；可将配表别名指向同一张纹理。</summary>
    [Export] public Godot.Collections.Dictionary<string, Texture2D> Expressions { get; set; } = [];
    /// <summary>立绘出现时文字面板右边缘的锚点，避免文字和选项覆盖立绘。</summary>
    [Export(PropertyHint.Range, "0.4,0.9,0.01")] public float TextRightAnchor { get; set; } = 0.7f;

    private Control _textPanel = null!;
    private float _defaultTextRightAnchor;

    public override void _Ready()
    {
        _textPanel = GetNode<Control>("../Panel");
        _defaultTextRightAnchor = _textPanel.AnchorRight;
        Clear();
    }

    /// <summary>按本句策略选图；环境文字只保留已有图，未知情绪和明确无立绘的台词隐藏。</summary>
    public void ShowLine(DialogueLine line)
    {
        if (line.PortraitPolicy == DialogueLine.PortraitDisplay.KeepCurrent) return;
        if (line.PortraitPolicy == DialogueLine.PortraitDisplay.Hidden)
        {
            Clear();
            return;
        }
        bool protagonist = string.IsNullOrWhiteSpace(line.Speaker) || line.Speaker == "吴明视";
        Texture = protagonist && Expressions.TryGetValue(line.Emotion ?? "", out Texture2D? portrait)
            ? portrait : null;
        Visible = Texture != null;
        _textPanel.AnchorRight = Visible ? TextRightAnchor : _defaultTextRightAnchor;
    }

    /// <summary>会话结束或取消后清理纹理和文字宽度，避免下一段对白继承显示状态。</summary>
    public void Clear()
    {
        Texture = null;
        Hide();
        _textPanel.AnchorRight = _defaultTextRightAnchor;
    }
}
